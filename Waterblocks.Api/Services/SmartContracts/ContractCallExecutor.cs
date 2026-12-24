using System.Numerics;
using Microsoft.EntityFrameworkCore;
using Waterblocks.Api.Infrastructure.Db;
using Waterblocks.Api.Models;
using Waterblocks.Api.Utils;

namespace Waterblocks.Api.Services.SmartContracts;

/// <summary>
/// The result of one contract call. A failed call has a sub-status and a reason, and it changed nothing.
/// </summary>
public sealed record ContractCallOutcome(
    bool Success,
    List<TransactionNetworkRecord>? NetworkRecords,
    string? SubStatus,
    string? FailureReason)
{
    public static ContractCallOutcome Completed(List<TransactionNetworkRecord>? networkRecords = null)
    {
        return new ContractCallOutcome(true, networkRecords, null, null);
    }

    public static ContractCallOutcome Failed(
        string reason,
        string subStatus = ContractCallRules.ExecutionFailedSubStatus)
    {
        var stored = reason.Length > Transaction.MaxFailureReasonLength
            ? reason[..Transaction.MaxFailureReasonLength]
            : reason;
        return new ContractCallOutcome(false, null, subStatus, stored);
    }

    public static ContractCallOutcome InvalidCallData(string reason)
    {
        return Failed(reason, ContractCallRules.InvalidCallDataSubStatus);
    }
}

/// <summary>
/// Runs the calldata of a transaction: it moves the tokens and changes the allowances. The native amount and the fee of
/// the transaction are not part of it. The caller holds the wallet rows of the vault in a database transaction.
/// </summary>
public interface IContractCallExecutor
{
    Task<ContractCallOutcome> ExecuteAsync(Transaction transaction);
}

public sealed class ContractCallExecutor : IContractCallExecutor
{
    private readonly FireblocksDbContext _context;
    private readonly ISmartContractCatalog _catalog;
    private readonly IBalanceService _balances;
    private readonly ITokenAllowanceService _allowances;

    public ContractCallExecutor(
        FireblocksDbContext context,
        ISmartContractCatalog catalog,
        IBalanceService balances,
        ITokenAllowanceService allowances)
    {
        _context = context;
        _catalog = catalog;
        _balances = balances;
        _allowances = allowances;
    }

    public async Task<ContractCallOutcome> ExecuteAsync(Transaction transaction)
    {
        if (!CallData.TryParse(transaction.ContractCallData, out var callData, out var callDataError))
        {
            return ContractCallOutcome.InvalidCallData(callDataError!);
        }

        var token = await _catalog.FindTokenAsync(transaction.AssetId, transaction.DestinationAddress);
        if (token != null && callData!.Selector == ContractCallRules.ApproveSelector)
        {
            return await ApproveAsync(transaction, callData, token);
        }

        var contract = await _catalog.FindContractAsync(transaction.AssetId, transaction.DestinationAddress);
        if (contract == null && token == null)
        {
            return ContractCallOutcome.Failed(
                $"Unknown contract address {transaction.DestinationAddress} on {transaction.AssetId}");
        }

        var function = contract?.Functions.SingleOrDefault(item => item.Selector == callData!.Selector);
        if (contract == null || function == null)
        {
            return ContractCallOutcome.Failed(
                $"Unknown function selector {callData!.Selector} for contract {contract?.Name ?? token!.AssetId} ({transaction.DestinationAddress})");
        }

        return contract.IsPaused
            ? ContractCallOutcome.Failed($"Contract {contract.Name} ({contract.Address}) is paused")
            : await MoveAssetsAsync(transaction, callData!, contract, function);
    }

    private async Task<ContractCallOutcome> ApproveAsync(Transaction transaction, CallData callData, Asset token)
    {
        if (!callData.TryReadWord(ContractCallRules.ApproveSpenderPath, out var spenderWord) ||
            !callData.TryReadWord(ContractCallRules.ApproveAmountPath, out var amount))
        {
            return ContractCallOutcome.InvalidCallData("The calldata is too short for approve(address,uint256)");
        }

        if (!EvmAddress.TryFromWord(spenderWord, out var spender))
        {
            return ContractCallOutcome.InvalidCallData("The spender in argument 0 is not a valid address");
        }

        if (transaction.Amount > 0)
        {
            return AmountNotAccepted(transaction, "approve(address,uint256)");
        }

        await _allowances.SetAsync(transaction.VaultAccountId, token.AssetId, spender, amount);
        return ContractCallOutcome.Completed();
    }

    private async Task<ContractCallOutcome> MoveAssetsAsync(
        Transaction transaction,
        CallData callData,
        SmartContract contract,
        SmartContractFunction function)
    {
        var usesValue = function.AmountSource == ContractAmountSource.VALUE;
        var amount = BigInteger.Zero;
        if (!usesValue && !callData.TryReadWord(ArgumentPath.Parse(function.AmountArgumentPath!), out amount))
        {
            return MissingArgument("amount", function.AmountArgumentPath!);
        }

        var addressFailure =
            CheckVaultAddress(transaction, callData, function.ReceiverArgumentPath, "receiver") ??
            CheckVaultAddress(transaction, callData, function.OwnerArgumentPath, "owner");
        if (addressFailure != null)
        {
            return addressFailure;
        }

        if (usesValue)
        {
            amount = BaseUnits.FromDecimal(transaction.Amount, contract.Pool.UnderlyingAsset.Decimals);
        }
        else if (transaction.Amount > 0)
        {
            return AmountNotAccepted(transaction, FunctionName(function));
        }

        if (amount.IsZero)
        {
            return ContractCallOutcome.Failed($"The amount of {FunctionName(function)} is 0");
        }

        var debited = ContractCallRules.GetDebitedAsset(contract, function);
        var credited = ContractCallRules.GetCreditedAsset(contract, function);
        var (assets, shares) = SharePriceConverter.ForPool(contract.Pool).Convert(function.Action, function.AmountUnit, amount);
        var (debitUnits, creditUnits) = function.Action == SmartContractAction.DEPOSIT ? (assets, shares) : (shares, assets);
        if (debitUnits.IsZero || creditUnits.IsZero)
        {
            var empty = debitUnits.IsZero ? debited : credited;
            return ContractCallOutcome.Failed(
                $"The calculated amount of {empty.AssetId} is 0. The amount of {FunctionName(function)} is too small for the share price {AmountText.Format(contract.Pool.SharePrice)}");
        }

        var needsAllowance = ContractCallRules.RequiresAllowance(contract, function);
        if (needsAllowance)
        {
            var allowance = await _allowances.GetAsync(transaction.VaultAccountId, debited.AssetId, contract.Address);
            if (allowance < debitUnits)
            {
                return ContractCallOutcome.Failed(
                    $"The allowance is too low: the call needs {FormatAmount(debitUnits, debited)}, but the allowance of spender {contract.Address} is {FormatAmount(allowance, debited)}");
            }
        }

        if (!usesValue)
        {
            var available = BaseUnits.FromDecimal(
                (await _balances.GetVaultBalanceAsync(transaction.VaultAccountId, debited.AssetId)).Available,
                debited.Decimals);
            if (available < debitUnits)
            {
                return ContractCallOutcome.Failed(
                    $"The token balance is too low: the call needs {FormatAmount(debitUnits, debited)}, but the vault has {FormatAmount(available, debited)} available");
            }
        }

        var creditedBalance = await _balances.GetVaultBalanceAsync(transaction.VaultAccountId, credited.AssetId);
        if (!BaseUnits.TryToDecimal(debitUnits, debited.Decimals, out var debitAmount) ||
            !BaseUnits.TryToDecimal(creditUnits, credited.Decimals, out var creditAmount) ||
            !DecimalColumnGuard.TryValidateNumeric36Scale18(creditedBalance.Balance + creditAmount, "Balance", out _))
        {
            return ContractCallOutcome.Failed(
                $"The result is too large to store: {FormatAmount(debitUnits, debited)} for {FormatAmount(creditUnits, credited)}");
        }

        var vaultName = await _context.VaultAccounts
            .IgnoreQueryFilters()
            .Where(vault => vault.Id == transaction.VaultAccountId)
            .Select(vault => vault.Name)
            .SingleAsync();

        // Every check passed. The native amount of the transaction is debited with its fee, not here.
        if (needsAllowance)
        {
            await _allowances.ConsumeAsync(transaction.VaultAccountId, debited.AssetId, contract.Address, debitUnits);
        }

        if (!usesValue)
        {
            await _balances.DebitVaultAsync(transaction.VaultAccountId, debited.AssetId, debitAmount);
        }

        await _balances.CreditVaultAsync(transaction.VaultAccountId, credited.AssetId, creditAmount);

        TransactionNetworkRecord Record(int index, bool isSent, BigInteger units, Asset asset) => new()
        {
            Index = index,
            IsSent = isSent,
            AssetId = asset.AssetId,
            NetAmount = BaseUnits.Format(units, asset.Decimals),
            VaultAccountId = transaction.VaultAccountId,
            VaultAccountName = vaultName,
            VaultAddress = transaction.SourceAddress,
            ContractAddress = transaction.DestinationAddress,
        };

        return ContractCallOutcome.Completed(
        [
            Record(0, isSent: true, debitUnits, debited),
            Record(1, isSent: false, creditUnits, credited),
        ]);
    }

    private static ContractCallOutcome? CheckVaultAddress(
        Transaction transaction,
        CallData callData,
        string? argumentPath,
        string role)
    {
        if (argumentPath == null)
        {
            return null;
        }

        if (!callData.TryReadWord(ArgumentPath.Parse(argumentPath), out var word))
        {
            return MissingArgument(role, argumentPath);
        }

        if (!EvmAddress.TryFromWord(word, out var address))
        {
            return ContractCallOutcome.InvalidCallData($"The {role} in argument {argumentPath} is not a valid address");
        }

        return AddressComparison.Equals(address, transaction.SourceAddress, isCaseSensitive: false)
            ? null
            : ContractCallOutcome.Failed(
                $"Wrong {role}: argument {argumentPath} is {address}, but it must be the vault address {transaction.SourceAddress}");
    }

    private static ContractCallOutcome MissingArgument(string role, string argumentPath)
    {
        return ContractCallOutcome.InvalidCallData($"The calldata is too short for the {role} in argument {argumentPath}");
    }

    private static ContractCallOutcome AmountNotAccepted(Transaction transaction, string functionName)
    {
        return ContractCallOutcome.Failed(
            $"{functionName} does not accept a native amount, but the transaction sends {AmountText.Format(transaction.Amount)} {transaction.AssetId}. Set amount to 0");
    }

    private static string FunctionName(SmartContractFunction function)
    {
        var name = function.Signature.Split('(')[0];
        return name.Length == 0 ? function.Selector : name;
    }

    private static string FormatAmount(BigInteger units, Asset asset)
    {
        return $"{BaseUnits.Format(units, asset.Decimals)} {asset.AssetId}";
    }
}
