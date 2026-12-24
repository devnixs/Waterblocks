using System.Numerics;
using Microsoft.EntityFrameworkCore;
using Waterblocks.Api.Dtos.Admin;
using Waterblocks.Api.Infrastructure;
using Waterblocks.Api.Infrastructure.Db;
using Waterblocks.Api.Models;
using Waterblocks.Api.Utils;

namespace Waterblocks.Api.Services.SmartContracts;

/// <summary>
/// The operator actions that join the contract catalog to a vault of the caller's workspace.
/// </summary>
public interface ISmartContractVaultService
{
    /// <summary>
    /// Makes the calldata of a redemption and creates its contract call transaction.
    /// </summary>
    Task<AdminTransactionDto> RedeemAsync(string workspaceId, string contractId, AdminSmartContractRedeemRequestDto request);

    Task<List<AdminTokenAllowanceDto>> ListAllowancesAsync(string workspaceId, string? vaultAccountId);
}

public sealed class SmartContractVaultService : ISmartContractVaultService
{
    private readonly FireblocksDbContext _context;
    private readonly ISmartContractCatalog _catalog;
    private readonly IContractCallTransactionService _contractCalls;
    private readonly ITokenAllowanceService _allowances;
    private readonly IAdminTransactionNotifier _notifier;

    public SmartContractVaultService(
        FireblocksDbContext context,
        ISmartContractCatalog catalog,
        IContractCallTransactionService contractCalls,
        ITokenAllowanceService allowances,
        IAdminTransactionNotifier notifier)
    {
        _context = context;
        _catalog = catalog;
        _contractCalls = contractCalls;
        _allowances = allowances;
        _notifier = notifier;
    }

    public async Task<AdminTransactionDto> RedeemAsync(
        string workspaceId,
        string contractId,
        AdminSmartContractRedeemRequestDto request)
    {
        var contract = await _catalog.RequireContractAsync(contractId);
        await RequireVaultAsync(workspaceId, request.VaultAccountId);
        var selector = request.FunctionSelector?.Trim().ToLowerInvariant();
        var function = contract.Functions.SingleOrDefault(item => item.Selector == selector)
            ?? throw InvalidFunction($"Contract {contract.Name} has no function with selector {request.FunctionSelector}");
        if (function.Action != SmartContractAction.REDEEM)
        {
            throw InvalidFunction($"Function {function.Selector} is not a REDEEM function");
        }

        var unitAsset = function.AmountUnit == ContractAmountUnit.SHARE
            ? contract.Pool.ShareAsset
            : contract.Pool.UnderlyingAsset;
        if (!BaseUnits.TryParse(request.Amount, unitAsset.Decimals, "amount", out var amount, out var amountError))
        {
            throw AdminOperationException.BadRequest("INVALID_AMOUNT", amountError!);
        }

        if (amount == 0)
        {
            throw AdminOperationException.BadRequest("INVALID_AMOUNT", "amount must be above 0");
        }

        var sourceAddress = await FindChainAddressAsync(request.VaultAccountId!, contract.NativeAssetId)
            ?? throw AdminOperationException.BadRequest(
                "WALLET_NOT_FOUND",
                $"The vault has no {contract.NativeAssetId} wallet to pay the network fee");
        var words = new Dictionary<int, BigInteger>
        {
            [RequireSimpleIndex(function, function.AmountArgumentPath!)] = BaseUnits.FromDecimal(amount, unitAsset.Decimals),
        };
        foreach (var path in new[] { function.ReceiverArgumentPath, function.OwnerArgumentPath })
        {
            if (path != null)
            {
                words[RequireSimpleIndex(function, path)] = EvmAddress.ToWord(sourceAddress);
            }
        }

        var transaction = await _contractCalls.CreateAsync(new ContractCallCommand
        {
            WorkspaceId = workspaceId,
            VaultAccountId = request.VaultAccountId!,
            AssetId = contract.NativeAssetId,
            Amount = "0",
            ContractAddress = contract.Address,
            CallData = CallData.Build(function.Selector, words),
            ExternalTxId = NullIfBlank(request.ExternalTxId),
            InitiatedBy = NullIfBlank(request.InitiatedBy),
        });
        return await _notifier.NotifyUpsertAsync(transaction, workspaceId);
    }

    public async Task<List<AdminTokenAllowanceDto>> ListAllowancesAsync(string workspaceId, string? vaultAccountId)
    {
        await RequireVaultAsync(workspaceId, vaultAccountId);
        var allowances = await _allowances.ListAsync(vaultAccountId!);
        var assetIds = allowances.Select(allowance => allowance.AssetId).ToList();
        var assets = await _context.Assets
            .AsNoTracking()
            .Where(asset => assetIds.Contains(asset.AssetId))
            .ToDictionaryAsync(asset => asset.AssetId);
        var spenders = allowances.Select(allowance => allowance.SpenderAddress).ToList();
        var contracts = await _context.SmartContracts
            .AsNoTracking()
            .Where(contract => spenders.Contains(contract.Address))
            .ToListAsync();

        return allowances
            .Select(allowance =>
            {
                var asset = assets[allowance.AssetId];
                return new AdminTokenAllowanceDto
                {
                    AssetId = allowance.AssetId,
                    SpenderAddress = allowance.SpenderAddress,
                    ContractName = contracts
                        .SingleOrDefault(contract =>
                            contract.NativeAssetId == asset.GetNativeAssetId() &&
                            contract.Address == allowance.SpenderAddress)
                        ?.Name,
                    Amount = BaseUnits.Format(allowance.Amount, asset.Decimals),
                    IsUnlimited = allowance.IsUnlimited,
                };
            })
            .ToList();
    }

    private async Task RequireVaultAsync(string workspaceId, string? vaultAccountId)
    {
        if (!await _context.VaultAccounts.AnyAsync(vault => vault.Id == vaultAccountId && vault.WorkspaceId == workspaceId))
        {
            throw AdminOperationException.NotFound("VAULT_NOT_FOUND", $"Vault {vaultAccountId} not found");
        }
    }

    private Task<string?> FindChainAddressAsync(string vaultAccountId, string nativeAssetId)
    {
        return _context.Addresses
            .Where(address => address.Wallet.VaultAccountId == vaultAccountId && address.Wallet.AssetId == nativeAssetId)
            .OrderBy(address => address.Id)
            .Select(address => address.AddressValue)
            .FirstOrDefaultAsync();
    }

    private static int RequireSimpleIndex(SmartContractFunction function, string argumentPath)
    {
        var path = ArgumentPath.Parse(argumentPath);
        return path.TupleIndex == null
            ? path.Index
            : throw InvalidFunction(
                $"Waterblocks cannot make calldata for {function.Selector}, because argument path {argumentPath} is in a tuple");
    }

    private static AdminOperationException InvalidFunction(string message)
    {
        return AdminOperationException.BadRequest("INVALID_CONTRACT_FUNCTION", message);
    }

    private static string? NullIfBlank(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
