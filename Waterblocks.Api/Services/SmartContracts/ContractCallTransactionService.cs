using Waterblocks.Api.Infrastructure.Db;
using Waterblocks.Api.Models;
using Waterblocks.Api.Utils;

namespace Waterblocks.Api.Services.SmartContracts;

public sealed record ContractCallCommand
{
    public required string WorkspaceId { get; init; }

    /// <summary>
    /// A vault of the workspace. The caller checks this.
    /// </summary>
    public required string VaultAccountId { get; init; }

    public required string AssetId { get; init; }
    public string? Amount { get; init; }
    public string? ContractAddress { get; init; }
    public string? CallData { get; init; }
    public string? Note { get; init; }
    public string? ExternalTxId { get; init; }
    public string? CustomerRefId { get; init; }
    public string? InitiatedBy { get; init; }
    public TransactionState InitialState { get; init; } = TransactionState.SUBMITTED;
}

/// <summary>
/// The vault cannot pay the native amount or the fee of a contract call.
/// </summary>
public sealed class ContractCallReservationException : InvalidOperationException
{
    public ContractCallReservationException(string code, string message)
        : base(message)
    {
        Code = code;
    }

    public string Code { get; }
}

/// <summary>
/// Validates a contract call request, reserves its native amount and its fee, and stores it. Each API surface uses it.
/// It does not check the contract catalog, because a call to an unknown contract fails only when it runs.
/// </summary>
public interface IContractCallTransactionService
{
    Task<Transaction> CreateAsync(ContractCallCommand command);
}

public sealed class ContractCallTransactionService : IContractCallTransactionService
{
    private const int MaxNoteLength = 1000;
    private const int MaxReferenceLength = 100;
    private const int MaxInitiatedByLength = 500;

    private readonly IDatabaseTransactionRunner _runner;
    private readonly ILogger<ContractCallTransactionService> _logger;

    public ContractCallTransactionService(
        IDatabaseTransactionRunner runner,
        ILogger<ContractCallTransactionService> logger)
    {
        _runner = runner;
        _logger = logger;
    }

    public async Task<Transaction> CreateAsync(ContractCallCommand command)
    {
        ValidateRequest(command);

        var transactionId = Guid.NewGuid().ToString();
        var transaction = await _runner.RunAsync(services => BuildAsync(services, command, transactionId));

        _logger.LogInformation(
            "Created contract call {TransactionId} to {ContractAddress} with {Amount} {AssetId} from vault {VaultAccountId}",
            transaction.Id, transaction.DestinationAddress, transaction.Amount, transaction.AssetId, transaction.VaultAccountId);
        return transaction;
    }

    private static async Task<Transaction> BuildAsync(
        IServiceProvider services,
        ContractCallCommand command,
        string transactionId)
    {
        var database = services.GetRequiredService<FireblocksDbContext>();
        var factory = services.GetRequiredService<ITransactionFactory>();

        // A retry after a lost commit must not create a second transaction.
        var committed = await database.Transactions.FindAsync(transactionId);
        if (committed != null)
        {
            return committed;
        }

        var asset = await factory.RequireAssetAsync(command.AssetId);
        if (!asset.IsEvmNativeAsset())
        {
            throw new ArgumentException(
                $"A CONTRACT_CALL needs the native asset of an EVM chain as assetId, for example ETH. {asset.AssetId} is not one");
        }

        if (!BaseUnits.TryParse(command.Amount, asset.Decimals, "amount", out var amount, out var amountError))
        {
            throw new ArgumentException(amountError);
        }

        await factory.EnsureExternalTxIdIsFreeAsync(command.ExternalTxId);
        await database.LockVaultWalletsAsync(command.VaultAccountId);
        var sourceAddress = await factory.RequireSourceAddressAsync(command.VaultAccountId, asset, command.WorkspaceId);

        var transaction = factory.Create(new TransactionDraft
        {
            Id = transactionId,
            VaultAccountId = command.VaultAccountId,
            WorkspaceId = command.WorkspaceId,
            Asset = asset,
            SourceAddress = sourceAddress,
            DestinationAddress = command.ContractAddress!,
            Amounts = factory.CalculateAmounts(asset, amount, treatAsGrossAmount: false),
            Note = command.Note,
            ExternalTxId = command.ExternalTxId,
            CustomerRefId = command.CustomerRefId,
            Operation = Transaction.ContractCallOperation,
            InitiatedBy = command.InitiatedBy,
        });
        transaction.ContractCallData = command.CallData;
        transaction.State = command.InitialState;

        var reservation = await services.GetRequiredService<IBalanceService>().ReserveFundsAsync(transaction);
        if (!reservation.Success)
        {
            throw new ContractCallReservationException(reservation.ErrorCode!, reservation.ErrorMessage!);
        }

        database.Transactions.Add(transaction);
        return transaction;
    }

    private static void ValidateRequest(ContractCallCommand command)
    {
        if (!EvmAddress.IsValid(command.ContractAddress))
        {
            throw new ArgumentException("The contract address must be 0x and 40 hexadecimal characters");
        }

        if (!CallData.TryParse(command.CallData, out _, out var callDataError))
        {
            throw new ArgumentException(callDataError);
        }

        RequireMaxLength(command.Note, MaxNoteLength, "note");
        RequireMaxLength(command.ExternalTxId, MaxReferenceLength, "externalTxId");
        RequireMaxLength(command.CustomerRefId, MaxReferenceLength, "customerRefId");
        RequireMaxLength(command.InitiatedBy, MaxInitiatedByLength, "initiatedBy");
    }

    private static void RequireMaxLength(string? value, int maxLength, string fieldName)
    {
        if (value?.Length > maxLength)
        {
            throw new ArgumentException($"{fieldName} must have at most {maxLength} characters");
        }
    }
}
