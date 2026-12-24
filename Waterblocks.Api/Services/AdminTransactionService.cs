using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Waterblocks.Api.Dtos.Admin;
using Waterblocks.Api.Infrastructure;
using Waterblocks.Api.Infrastructure.Db;
using Waterblocks.Api.Models;
using Waterblocks.Api.Services.SmartContracts;
using Waterblocks.Api.Utils;

namespace Waterblocks.Api.Services;

public interface IAdminTransactionService
{
    Task<AdminServiceResult<List<AdminTransactionDto>>> GetTransactionsAsync();
    Task<AdminServiceResult<AdminTransactionsPageDto>> GetTransactionsPagedAsync(int pageIndex, int pageSize, string? assetId, string? transactionId, string? hash);
    Task<AdminServiceResult<PendingTransactionsSummaryDto>> GetPendingTransactionsSummaryAsync();
    Task<AdminServiceResult<AdminTransactionDto>> GetTransactionAsync(string id);
    Task<AdminServiceResult<AdminTransactionDto>> CreateTransactionAsync(CreateAdminTransactionRequestDto request);
    Task<AdminServiceResult<TransactionStateDto>> ApproveAsync(string id);
    Task<AdminServiceResult<TransactionStateDto>> SignAsync(string id);
    Task<AdminServiceResult<TransactionStateDto>> BroadcastAsync(string id);
    Task<AdminServiceResult<TransactionStateDto>> ConfirmAsync(string id);
    Task<AdminServiceResult<TransactionStateDto>> CompleteAsync(string id);
    Task<AdminServiceResult<TransactionStateDto>> FailAsync(string id, string? reason);
    Task<AdminServiceResult<TransactionStateDto>> RejectAsync(string id);
    Task<AdminServiceResult<TransactionStateDto>> CancelAsync(string id);
    Task<AdminServiceResult<TransactionStateDto>> TimeoutAsync(string id);
}

public sealed class AdminTransactionService : AdminServiceBase, IAdminTransactionService
{
    private readonly FireblocksDbContext _context;
    private readonly ILogger<AdminTransactionService> _logger;
    private readonly IBalanceService _balanceService;
    private readonly ITransactionViewService _transactionView;
    private readonly IAddressGenerator _addressGenerator;
    private readonly ITransactionIdResolver _transactionIdResolver;
    private readonly IAdminTransactionMapper _transactionMapper;
    private readonly IAdminTransactionNotifier _transactionNotifier;
    private readonly IAdminTransactionTransitioner _transactionTransitioner;
    private readonly ITransactionStateService _transactionState;
    private readonly IContractCallTransactionService _contractCalls;

    public AdminTransactionService(
        FireblocksDbContext context,
        ILogger<AdminTransactionService> logger,
        WorkspaceContext workspace,
        IBalanceService balanceService,
        IAddressGenerator addressGenerator,
        ITransactionViewService transactionView,
        ITransactionIdResolver transactionIdResolver,
        IAdminTransactionMapper transactionMapper,
        IAdminTransactionNotifier transactionNotifier,
        IAdminTransactionTransitioner transactionTransitioner,
        ITransactionStateService transactionState,
        IContractCallTransactionService contractCalls)
        : base(workspace)
    {
        _context = context;
        _logger = logger;
        _balanceService = balanceService;
        _addressGenerator = addressGenerator;
        _transactionView = transactionView;
        _transactionIdResolver = transactionIdResolver;
        _transactionMapper = transactionMapper;
        _transactionNotifier = transactionNotifier;
        _transactionTransitioner = transactionTransitioner;
        _transactionState = transactionState;
        _contractCalls = contractCalls;
    }

    public async Task<AdminServiceResult<List<AdminTransactionDto>>> GetTransactionsAsync()
    {
        if (!TryGetWorkspaceId<List<AdminTransactionDto>>(out var workspaceId, out var failure))
        {
            return failure;
        }

        // Find transactions where source OR destination address belongs to this workspace
        var transactions = await _transactionView.ApplyWorkspaceAddressFilter(_context.Transactions, workspaceId)
            .OrderByDescending(t => t.CreatedAt)
            .ToListAsync();

        var dtos = await _transactionMapper.MapAsync(transactions, workspaceId);
        return Success(dtos);
    }

    public async Task<AdminServiceResult<AdminTransactionsPageDto>> GetTransactionsPagedAsync(
        int pageIndex,
        int pageSize,
        string? assetId,
        string? transactionId,
        string? hash)
    {
        if (!TryGetWorkspaceId<AdminTransactionsPageDto>(out var workspaceId, out var failure))
        {
            return failure;
        }

        var safePageIndex = Math.Max(0, pageIndex);
        var safePageSize = Math.Clamp(pageSize, 1, 200);

        // Find transactions where source OR destination address belongs to this workspace
        var query = _transactionView.ApplyWorkspaceAddressFilter(_context.Transactions, workspaceId);

        var normalizedAsset = assetId?.Trim();
        if (!string.IsNullOrWhiteSpace(normalizedAsset))
        {
            var assetLower = normalizedAsset.ToLowerInvariant();
            query = query.Where(t => t.AssetId.ToLower().Contains(assetLower));
        }

        var normalizedId = transactionId?.Trim();
        if (!string.IsNullOrWhiteSpace(normalizedId))
        {
            if (!_transactionIdResolver.TryUnwrap(normalizedId, out var rawId))
            {
                query = query.Where(_ => false);
            }
            else
            {
                var idLower = rawId.ToLowerInvariant();
                query = query.Where(t => t.Id.ToLower().Contains(idLower));
            }
        }

        var normalizedHash = hash?.Trim();
        if (!string.IsNullOrWhiteSpace(normalizedHash))
        {
            var hashLower = normalizedHash.ToLowerInvariant();
            query = query.Where(t => t.Hash != null && t.Hash.ToLower().Contains(hashLower));
        }

        var totalCount = await query.CountAsync();

        var transactions = await query
            .OrderByDescending(t => t.CreatedAt)
            .Skip(safePageIndex * safePageSize)
            .Take(safePageSize)
            .ToListAsync();

        var dtos = await _transactionMapper.MapAsync(transactions, workspaceId);

        var page = new AdminTransactionsPageDto
        {
            Items = dtos,
            TotalCount = totalCount,
            PageIndex = safePageIndex,
            PageSize = safePageSize,
        };

        return Success(page);
    }

    public async Task<AdminServiceResult<PendingTransactionsSummaryDto>> GetPendingTransactionsSummaryAsync()
    {
        var activeWorkspaces = await _context.Workspaces
            .AsNoTracking()
            .Where(workspace => !workspace.IsDeleted)
            .Select(workspace => new { workspace.Id, workspace.Name })
            .ToListAsync();

        if (activeWorkspaces.Count == 0)
        {
            return Success(new PendingTransactionsSummaryDto());
        }

        var activeWorkspaceIds = activeWorkspaces
            .Select(workspace => workspace.Id)
            .ToList();

        var pendingTransactions = await _context.Transactions
            .AsNoTracking()
            .Where(transaction => TransactionStateMachine.Instance.NonTerminalStates.Contains(transaction.State))
            .OrderByDescending(transaction => transaction.CreatedAt)
            .ToListAsync();

        if (pendingTransactions.Count == 0)
        {
            return Success(new PendingTransactionsSummaryDto());
        }

        var addressLookup = await _transactionView.BuildAddressOwnershipLookupAsync(pendingTransactions, activeWorkspaceIds);
        var items = pendingTransactions
            .Select(transaction => MapPendingSummaryItem(transaction, addressLookup))
            .Where(item => item != null)
            .Select(item => item!)
            .ToList();

        return Success(new PendingTransactionsSummaryDto
        {
            Count = items.Count,
            Items = items,
        });
    }

    public async Task<AdminServiceResult<AdminTransactionDto>> GetTransactionAsync(string id)
    {
        if (!TryGetWorkspaceId<AdminTransactionDto>(out var workspaceId, out var failure))
        {
            return failure;
        }

        var transaction = await _transactionIdResolver.FindWorkspaceTransactionAsync(id);
        if (transaction == null)
        {
            return NotFound<AdminTransactionDto>($"Transaction {id} not found", "TRANSACTION_NOT_FOUND");
        }

        return Success(await _transactionMapper.MapAsync(transaction, workspaceId));
    }

    public async Task<AdminServiceResult<AdminTransactionDto>> CreateTransactionAsync(CreateAdminTransactionRequestDto request)
    {
        if (!TryGetWorkspaceId<AdminTransactionDto>(out var workspaceId, out var failure))
        {
            return failure;
        }

        if (request.Operation == Transaction.ContractCallOperation)
        {
            return await CreateContractCallAsync(request, workspaceId);
        }

        var asset = await _context.Assets.FindAsync(request.AssetId);
        if (asset == null)
        {
            return Failure<AdminTransactionDto>($"Asset {request.AssetId} not found", "ASSET_NOT_FOUND");
        }

        if (!DecimalColumnGuard.TryParsePositiveNumeric36Scale18(request.Amount,"Amount", out var amount, out var amountError))
        {
            return Failure<AdminTransactionDto>(amountError!, "INVALID_AMOUNT");
        }

        // Validate hash uniqueness if provided
        var providedHash = request.Hash?.Trim();
        if (!string.IsNullOrWhiteSpace(providedHash))
        {
            var hashExists = await _context.Transactions
                .AnyAsync(t => t.Hash == providedHash);
            if (hashExists)
            {
                return Failure<AdminTransactionDto>(
                    $"Transaction with hash {providedHash} already exists",
                    "DUPLICATE_HASH");
            }
        }

        var sourceAddress = request.SourceAddress?.Trim();
        var destinationAddress = request.DestinationAddress?.Trim();
        var destinationTag = request.DestinationTag?.Trim();
        var isSourceAddressUnavailable = request.IsSourceAddressUnavailable == true;

        if (isSourceAddressUnavailable)
        {
            var nativeAsset = asset.NativeAsset ?? asset.AssetId;
            if (asset.BlockchainType != BlockchainType.AddressBased ||
                !string.Equals(nativeAsset, "BTC", StringComparison.OrdinalIgnoreCase))
            {
                return Failure<AdminTransactionDto>(
                    "Source-less exchange deposits are supported only for BTC-family assets",
                    "SOURCELESS_ASSET_UNSUPPORTED");
            }

            if (!string.IsNullOrWhiteSpace(sourceAddress))
            {
                return Failure<AdminTransactionDto>(
                    "A source-less exchange deposit cannot include a source address",
                    "SOURCELESS_SOURCE_ADDRESS_INVALID");
            }

            if (request.TransactionIndex is < 0)
            {
                return Failure<AdminTransactionDto>(
                    "Transaction index must be zero or greater",
                    "TRANSACTION_INDEX_INVALID");
            }

            if (request.BlockHeight?.Trim().Length > 100 || request.BlockHash?.Trim().Length > 100)
            {
                return Failure<AdminTransactionDto>(
                    "Block height and block hash must not exceed 100 characters",
                    "BLOCK_INFO_INVALID");
            }

            sourceAddress = string.Empty;
        }

        if (!isSourceAddressUnavailable && string.IsNullOrWhiteSpace(sourceAddress))
        {
            sourceAddress = _addressGenerator.GenerateExternalAddress(request.AssetId);
        }

        if (string.IsNullOrWhiteSpace(destinationAddress))
        {
            if (isSourceAddressUnavailable)
            {
                return Failure<AdminTransactionDto>(
                    "A source-less exchange deposit requires an existing destination vault address",
                    "SOURCELESS_DESTINATION_REQUIRED");
            }

            destinationAddress = _addressGenerator.GenerateExternalAddress(request.AssetId);
        }

        if (!isSourceAddressUnavailable && string.IsNullOrWhiteSpace(sourceAddress))
        {
            return Failure<AdminTransactionDto>("Source address is required", "SOURCE_ADDRESS_REQUIRED");
        }

        if (string.IsNullOrWhiteSpace(destinationAddress))
        {
            return Failure<AdminTransactionDto>("Destination address is required", "DESTINATION_ADDRESS_REQUIRED");
        }

        if (asset.BlockchainType == BlockchainType.MemoBased && string.IsNullOrWhiteSpace(destinationTag))
        {
            destinationTag = null;
        }

        var addressLookup = await _transactionView.BuildAddressOwnershipLookupAsync(
            request.AssetId,
            new[] { sourceAddress ?? string.Empty, destinationAddress ?? string.Empty });

        var sourceOwnership = _transactionView.ResolveOwnership(addressLookup, request.AssetId, sourceAddress);
        var destinationOwnership = _transactionView.ResolveOwnership(addressLookup, request.AssetId, destinationAddress);

        var sourceInternal = sourceOwnership != null;
        var destinationInternal = destinationOwnership != null;

        if (isSourceAddressUnavailable && !destinationInternal)
        {
            return Failure<AdminTransactionDto>(
                "A source-less exchange deposit requires an existing destination vault address",
                "SOURCELESS_DESTINATION_REQUIRED");
        }

        if (sourceInternal)
        {
            sourceAddress = await ResolveCanonicalInternalAddressAsync(asset, sourceAddress!, sourceOwnership!.VaultAccountId);
        }

        if (destinationInternal)
        {
            destinationAddress = await ResolveCanonicalInternalAddressAsync(asset, destinationAddress!, destinationOwnership!.VaultAccountId);
        }

        if (!sourceInternal && !destinationInternal)
        {
            return Failure<AdminTransactionDto>(
                "You are trying to create a transaction from an external address to another external address. Are you sure the destination address exists?",
                "INVALID_TRANSACTION_SCOPE");
        }

        var transactionVaultId = sourceInternal
            ? sourceOwnership!.VaultAccountId
            : destinationOwnership!.VaultAccountId;

        // Calculate network fee
        var feeResult = TryCalculateNetworkFee(request, asset, out var networkFee, out var feeError);
        if (!feeResult)
        {
            return Failure<AdminTransactionDto>(feeError!, "INVALID_NETWORK_FEE");
        }
        if (isSourceAddressUnavailable && request.NetworkFee == null)
        {
            networkFee = 0;
        }

        // Determine fee currency (for tokens, fee is paid in native asset)
        var feeCurrency = asset.GetFeeAssetId();

        var requestedAmount = amount;
        var treatAsGrossAmount = request.TreatAsGrossAmount ?? false;
        var transferAmount = amount;

        if (treatAsGrossAmount && feeCurrency == request.AssetId)
        {
            transferAmount = requestedAmount - networkFee;
            if (transferAmount <= 0)
            {
                return Failure<AdminTransactionDto>(
                    $"Amount ({requestedAmount}) must be greater than fee ({networkFee})",
                    "AMOUNT_BELOW_FEE");
            }
        }

        if (!TryValidateTransactionAmounts(requestedAmount, transferAmount, networkFee, out var amountValidationError))
        {
            return Failure<AdminTransactionDto>(amountValidationError!, "UNSAFE_DECIMAL_VALUE");
        }

        var transaction = new Transaction
        {
            Id = Guid.NewGuid().ToString(),
            VaultAccountId = transactionVaultId!,
            WorkspaceId = workspaceId,
            AssetId = request.AssetId,
            SourceAddress = sourceAddress ?? string.Empty,
            IsSourceAddressUnavailable = isSourceAddressUnavailable,
            TransactionIndex = request.TransactionIndex,
            BlockHeight = request.BlockHeight?.Trim(),
            BlockHash = request.BlockHash?.Trim(),
            Amount = transferAmount,
            RequestedAmount = requestedAmount,
            DestinationAddress = destinationAddress!,
            DestinationTag = destinationTag,
            Fee = networkFee,
            NetworkFee = networkFee,
            FeeCurrency = feeCurrency,
            TreatAsGrossAmount = treatAsGrossAmount,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
            Hash = !string.IsNullOrWhiteSpace(providedHash)
                ? providedHash
                : TransactionHashGenerator.Generate(request.AssetId, asset.BlockchainType),
            InitiatedBy = request.InitiatedBy?.Trim(),
        };

        var derivedType = sourceInternal && !destinationInternal
            ? "OUTGOING"
            : !sourceInternal && destinationInternal
                ? "INCOMING"
                : "TRANSFER";

        var completeImmediately = ShouldCompleteImmediately(request.InitialState, request.CompleteImmediately);
        var shouldCompleteOnCreate = completeImmediately && derivedType != "INCOMING";

        if (derivedType == "INCOMING")
        {
            transaction.State = isSourceAddressUnavailable
                ? TransactionState.COMPLETED
                : completeImmediately
                ? TransactionState.COMPLETED
                : ResolveInitialState(request.InitialState, TransactionState.COMPLETED);
        }
        else
        {
            transaction.State = shouldCompleteOnCreate
                ? TransactionState.CONFIRMING
                : ResolveInitialState(request.InitialState, TransactionState.SUBMITTED);
        }

        try
        {
            if (derivedType == "INCOMING")
            {
                if (transaction.State == TransactionState.COMPLETED)
                {
                    transaction.Confirmations = isSourceAddressUnavailable ? 1 : 6;
                    if (isSourceAddressUnavailable)
                    {
                        transaction.SubStatus = "CONFIRMED";
                    }
                    await _balanceService.CreditIncomingAsync(transaction);
                }

                _logger.LogInformation("Created INCOMING transaction {TxId} for {Amount} {AssetId}",
                    transaction.Id, amount, request.AssetId);
            }
            else
            {
                var reserveResult = await _balanceService.ReserveFundsAsync(transaction);
                if (!reserveResult.Success)
                {
                    return Failure<AdminTransactionDto>(reserveResult.ErrorMessage!, reserveResult.ErrorCode!);
                }

                _logger.LogInformation("Created OUTGOING transaction {TxId} in state {State}",
                    transaction.Id, transaction.State);
            }

            _context.Transactions.Add(transaction);
            await _context.SaveChangesAsync();
        }
        catch (UnsafeNumericValueException ex)
        {
            return Failure<AdminTransactionDto>(ex.Message, "UNSAFE_DECIMAL_VALUE");
        }
        catch (OverflowException)
        {
            return Failure<AdminTransactionDto>(
                "The transaction amount or resulting wallet balances are too large to store safely. Reduce the amount or fee and try again.",
                "UNSAFE_DECIMAL_VALUE");
        }

        if (shouldCompleteOnCreate)
        {
            var completionResult = await TransitionTransactionAsync(transaction, TransactionState.COMPLETED, workspaceId);
            if (completionResult.Response.Error != null)
            {
                return Failure<AdminTransactionDto>(
                    completionResult.Response.Error.Message,
                    completionResult.Response.Error.Code);
            }

            return Success(await _transactionMapper.MapAsync(transaction, workspaceId));
        }

        var dto = await _transactionNotifier.NotifyUpsertAsync(transaction, workspaceId);
        return Success(dto);
    }

    private async Task<AdminServiceResult<AdminTransactionDto>> CreateContractCallAsync(
        CreateAdminTransactionRequestDto request,
        string workspaceId)
    {
        const string invalidContractCall = "INVALID_CONTRACT_CALL";
        if (request.TreatAsGrossAmount == true)
        {
            return Failure<AdminTransactionDto>(
                "A CONTRACT_CALL does not support treatAsGrossAmount",
                invalidContractCall);
        }

        var completeImmediately = ShouldCompleteImmediately(request.InitialState, request.CompleteImmediately);
        var initialState = completeImmediately
            ? TransactionState.CONFIRMING
            : ResolveInitialState(request.InitialState, TransactionState.SUBMITTED);
        if (initialState.IsTerminal())
        {
            return Failure<AdminTransactionDto>(
                $"A CONTRACT_CALL cannot start in state {initialState}",
                "INVALID_INITIAL_STATE");
        }

        var sourceAddress = request.SourceAddress?.Trim();
        var addressLookup = await _transactionView.BuildAddressOwnershipLookupAsync(
            request.AssetId,
            new[] { sourceAddress ?? string.Empty });
        var source = _transactionView.ResolveOwnership(addressLookup, request.AssetId, sourceAddress);
        if (source == null || source.WorkspaceId != workspaceId)
        {
            return Failure<AdminTransactionDto>(
                "A CONTRACT_CALL needs a source address of a vault of this workspace",
                "SOURCE_ADDRESS_REQUIRED");
        }

        Transaction transaction;
        try
        {
            transaction = await _contractCalls.CreateAsync(new ContractCallCommand
            {
                WorkspaceId = workspaceId,
                VaultAccountId = source.VaultAccountId,
                AssetId = request.AssetId,
                Amount = request.Amount,
                ContractAddress = request.DestinationAddress?.Trim(),
                CallData = request.ContractCallData,
                InitiatedBy = request.InitiatedBy?.Trim(),
                InitialState = initialState,
            });
        }
        catch (ContractCallReservationException exception)
        {
            return Failure<AdminTransactionDto>(exception.Message, exception.Code);
        }
        catch (Exception exception) when (exception is ArgumentException or KeyNotFoundException)
        {
            return Failure<AdminTransactionDto>(exception.Message, invalidContractCall);
        }

        if (completeImmediately)
        {
            var change = await _transactionState.ChangeAsync(
                transaction,
                new TransactionStateRequest(TransactionState.COMPLETED));
            if (!change.Success)
            {
                return Failure<AdminTransactionDto>(change.ErrorMessage!, change.ErrorCode!);
            }

            transaction = change.Transaction!;
        }

        return Success(await _transactionNotifier.NotifyUpsertAsync(transaction, workspaceId));
    }

    public Task<AdminServiceResult<TransactionStateDto>> ApproveAsync(string id)
    {
        return TransitionTransactionAsync(id, TransactionState.PENDING_AUTHORIZATION);
    }

    public Task<AdminServiceResult<TransactionStateDto>> SignAsync(string id)
    {
        return TransitionTransactionAsync(id, TransactionState.QUEUED);
    }

    public async Task<AdminServiceResult<TransactionStateDto>> BroadcastAsync(string id)
    {
        if (!TryGetWorkspaceId<TransactionStateDto>(out var workspaceId, out var failure))
        {
            return failure;
        }

        var transaction = await _transactionIdResolver.FindWorkspaceTransactionAsync(id);
        if (transaction == null)
        {
            return NotFound<TransactionStateDto>($"Transaction {id} not found", "TRANSACTION_NOT_FOUND");
        }

        if (string.IsNullOrEmpty(transaction.Hash))
        {
            var asset = await _context.Assets.FindAsync(transaction.AssetId);
            if (asset == null)
            {
                return Failure<TransactionStateDto>($"Asset {transaction.AssetId} not found", "ASSET_NOT_FOUND");
            }

            // Generate hash and ensure uniqueness (retry if collision occurs)
            string generatedHash;
            int maxRetries = 10;
            int attempt = 0;
            do
            {
                generatedHash = TransactionHashGenerator.Generate(transaction.AssetId, asset.BlockchainType);
                attempt++;

                if (attempt >= maxRetries)
                {
                    return Failure<TransactionStateDto>(
                        "Failed to generate unique transaction hash after multiple attempts",
                        "HASH_GENERATION_FAILED");
                }
            }
            while (await _context.Transactions.AnyAsync(t => t.Hash == generatedHash && t.Id != transaction.Id));

            transaction.Hash = generatedHash;
        }

        return await TransitionTransactionAsync(transaction, TransactionState.BROADCASTING, workspaceId);
    }

    public async Task<AdminServiceResult<TransactionStateDto>> ConfirmAsync(string id)
    {
        if (!TryGetWorkspaceId<TransactionStateDto>(out var workspaceId, out var failure))
        {
            return failure;
        }

        var transaction = await _transactionIdResolver.FindWorkspaceTransactionAsync(id);
        if (transaction == null)
        {
            return NotFound<TransactionStateDto>($"Transaction {id} not found", "TRANSACTION_NOT_FOUND");
        }

        transaction.Confirmations++;
        return await TransitionTransactionAsync(transaction, TransactionState.CONFIRMING, workspaceId);
    }

    public Task<AdminServiceResult<TransactionStateDto>> CompleteAsync(string id)
    {
        // Balance updates are handled in AdminTransactionTransitioner when transitioning to COMPLETED
        return TransitionTransactionAsync(id, TransactionState.COMPLETED);
    }

    public async Task<AdminServiceResult<TransactionStateDto>> FailAsync(string id, string? reason)
    {
        if (!TryGetWorkspaceId<TransactionStateDto>(out var workspaceId, out var failure))
        {
            return failure;
        }

        var transaction = await _transactionIdResolver.FindWorkspaceTransactionAsync(id);
        if (transaction == null)
        {
            return NotFound<TransactionStateDto>($"Transaction {id} not found", "TRANSACTION_NOT_FOUND");
        }

        if (transaction.State.IsTerminal())
        {
            return Failure<TransactionStateDto>(
                $"Cannot fail transaction in terminal state {transaction.State}",
                "INVALID_STATE_TRANSITION");
        }

        var change = await _transactionState.ChangeAsync(
            transaction,
            new TransactionStateRequest(
                TransactionState.FAILED,
                transaction.IsContractCall
                    ? ContractCallRules.ExecutionFailedSubStatus
                    : "DROPPED_BY_BLOCKCHAIN",
                reason ?? "NETWORK_ERROR"));
        if (!change.Success)
        {
            return Failure<TransactionStateDto>(change.ErrorMessage!, change.ErrorCode!);
        }

        var updated = change.Transaction!;
        await _transactionNotifier.NotifyUpsertAsync(updated, workspaceId);

        _logger.LogInformation("Failed transaction {TxId} with reason {Reason}",
            id, updated.FailureReason);

        var result = new TransactionStateDto
        {
            Id = TransactionCompositeId.Build(workspaceId, updated.Id),
            State = updated.State.ToString(),
        };

        return Success(result);
    }

    public Task<AdminServiceResult<TransactionStateDto>> RejectAsync(string id)
    {
        return TransitionTransactionAsync(id, TransactionState.REJECTED);
    }

    public Task<AdminServiceResult<TransactionStateDto>> CancelAsync(string id)
    {
        return TransitionTransactionAsync(id, TransactionState.CANCELLED);
    }

    public Task<AdminServiceResult<TransactionStateDto>> TimeoutAsync(string id)
    {
        return TransitionTransactionAsync(id, TransactionState.TIMEOUT);
    }

    private async Task<AdminServiceResult<TransactionStateDto>> TransitionTransactionAsync(string id, TransactionState newState)
    {
        if (!TryGetWorkspaceId<TransactionStateDto>(out var workspaceId, out var failure))
        {
            return failure;
        }

        var transaction = await _transactionIdResolver.FindWorkspaceTransactionAsync(id);
        if (transaction == null)
        {
            return NotFound<TransactionStateDto>($"Transaction {id} not found", "TRANSACTION_NOT_FOUND");
        }

        return await TransitionTransactionAsync(transaction, newState, workspaceId);
    }

    private async Task<AdminServiceResult<TransactionStateDto>> TransitionTransactionAsync(
        Transaction transaction,
        TransactionState newState,
        string workspaceId)
    {
        var outcome = await _transactionTransitioner.TransitionAsync(transaction, newState, workspaceId);
        if (!outcome.Success)
        {
            return Failure<TransactionStateDto>(outcome.ErrorMessage!, outcome.ErrorCode!);
        }

        return Success(outcome.Result!);
    }







    private static TransactionState ResolveInitialState(string? initialState, TransactionState fallback)
    {
        if (!string.IsNullOrEmpty(initialState) &&
            Enum.TryParse<TransactionState>(initialState, out var parsed))
        {
            return parsed;
        }

        return fallback;
    }

    private static bool ShouldCompleteImmediately(string? initialState, bool? completeImmediately)
    {
        if (completeImmediately == true)
        {
            return true;
        }

        return !string.IsNullOrEmpty(initialState)
            && Enum.TryParse<TransactionState>(initialState, out var parsed)
            && parsed == TransactionState.COMPLETED;
    }

    private static bool TryCalculateNetworkFee(
        CreateAdminTransactionRequestDto request,
        Asset asset,
        out decimal networkFee,
        out string? errorMessage)
    {
        networkFee = 0m;
        errorMessage = null;

        // If explicit network fee is provided, use it
        if (!string.IsNullOrEmpty(request.NetworkFee) &&
            !DecimalColumnGuard.TryParseNonNegativeNumeric36Scale18(
                request.NetworkFee,
                "Network fee",
                out networkFee,
                out errorMessage))
        {
            return false;
        }

        if (!string.IsNullOrEmpty(request.NetworkFee))
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(request.FeeLevel))
        {
            return true;
        }

        // Calculate based on fee level using asset's base fee
        var multiplier = request.FeeLevel.ToUpperInvariant() switch
        {
            "LOW" => 1.0m,
            "HIGH" => 2.5m,
            _ => 1.5m, // MEDIUM is default
        };

        networkFee = asset.BaseFee * multiplier;
        return DecimalColumnGuard.TryValidateNumeric36Scale18(networkFee, "Network fee", out errorMessage);
    }

    private static bool TryValidateTransactionAmounts(
        decimal requestedAmount,
        decimal transferAmount,
        decimal networkFee,
        out string? errorMessage)
    {
        if (!DecimalColumnGuard.TryValidateNumeric36Scale18(requestedAmount, "Requested amount", out errorMessage))
        {
            return false;
        }

        if (!DecimalColumnGuard.TryValidateNumeric36Scale18(transferAmount, "Transfer amount", out errorMessage))
        {
            return false;
        }

        if (!DecimalColumnGuard.TryValidateNumeric36Scale18(networkFee, "Network fee", out errorMessage))
        {
            return false;
        }

        if (!DecimalColumnGuard.TryValidateNumeric36Scale18(networkFee, "Fee", out errorMessage))
        {
            return false;
        }

        return DecimalColumnGuard.TryValidateNumeric36Scale18(0m, "Service fee", out errorMessage);
    }

    private async Task<string> ResolveCanonicalInternalAddressAsync(Asset asset, string address, string vaultAccountId)
    {
        var normalizedAddress = AddressComparison.Normalize(address, asset.IsCaseSensitive);
        var blockchainId = asset.NativeAsset ?? asset.AssetId;

        var addresses = _context.Addresses
            .Include(a => a.Wallet)
            .Join(
                _context.Assets.Where(a => a.AssetId == blockchainId || a.NativeAsset == blockchainId),
                addressEntity => addressEntity.Wallet.AssetId,
                chainAsset => chainAsset.AssetId,
                (addressEntity, _) => addressEntity)
            .Where(a => a.Wallet.VaultAccountId == vaultAccountId);

        var canonicalAddress = asset.IsCaseSensitive
            ? await addresses
                .Where(a => a.AddressValue == address)
                .Select(a => a.AddressValue)
                .FirstOrDefaultAsync()
            : await addresses
                .Where(a => a.AddressValue.ToLower() == normalizedAddress)
                .Select(a => a.AddressValue)
                .FirstOrDefaultAsync();

        return canonicalAddress ?? address;
    }

    private static PendingTransactionSummaryItemDto? MapPendingSummaryItem(
        Transaction transaction,
        IReadOnlyDictionary<string, AddressOwnership> addressLookup)
    {
        var sourceOwnership = ResolveSummaryOwnership(addressLookup, transaction.AssetId, transaction.SourceAddress);
        var destinationOwnership = ResolveSummaryOwnership(addressLookup, transaction.AssetId, transaction.DestinationAddress);
        var navigationWorkspaceId = sourceOwnership?.WorkspaceId ?? destinationOwnership?.WorkspaceId;
        if (string.IsNullOrWhiteSpace(navigationWorkspaceId))
        {
            return null;
        }

        return new PendingTransactionSummaryItemDto
        {
            Id = TransactionCompositeId.Build(navigationWorkspaceId, transaction.Id),
            Amount = transaction.Amount.ToString("F18", CultureInfo.InvariantCulture),
            AssetId = transaction.AssetId,
            State = transaction.State.ToString(),
            SourceWorkspaceId = sourceOwnership?.WorkspaceId,
            SourceWorkspaceName = sourceOwnership?.WorkspaceName,
            SourceAddressName = transaction.CollateralDirection == CollateralDirection.REMOVE
                ? transaction.ExchangeAccountName
                : sourceOwnership?.AddressDescription,
            SourceAddress = transaction.SourceAddress,
            DestinationWorkspaceId = destinationOwnership?.WorkspaceId,
            DestinationWorkspaceName = destinationOwnership?.WorkspaceName,
            DestinationAddressName = transaction.CollateralDirection == CollateralDirection.ADD
                ? transaction.ExchangeAccountName
                : destinationOwnership?.AddressDescription,
            DestinationAddress = transaction.DestinationAddress,
            CreatedAt = transaction.CreatedAt,
        };
    }

    private static AddressOwnership? ResolveSummaryOwnership(
        IReadOnlyDictionary<string, AddressOwnership> addressLookup,
        string assetId,
        string? address)
    {
        if (string.IsNullOrWhiteSpace(address))
        {
            return null;
        }

        if (addressLookup.TryGetValue(AddressComparison.BuildAssetAddressKey(assetId, address, isCaseSensitive: true), out var ownership))
        {
            return ownership;
        }

        return addressLookup.TryGetValue(
            AddressComparison.BuildAssetAddressKey(assetId, address, isCaseSensitive: false),
            out var caseInsensitiveOwnership)
            ? caseInsensitiveOwnership
            : null;
    }

}
