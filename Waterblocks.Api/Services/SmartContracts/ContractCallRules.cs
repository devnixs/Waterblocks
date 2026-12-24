using Waterblocks.Api.Models;

namespace Waterblocks.Api.Services.SmartContracts;

/// <summary>
/// The names and rules that the parts of the contract call simulation share.
/// </summary>
public static class ContractCallRules
{
    public const string ExecutionFailedSubStatus = "SMART_CONTRACT_EXECUTION_FAILED";
    public const string InvalidCallDataSubStatus = "INVALID_CONTRACT_CALL_DATA";

    /// <summary>
    /// The selector of approve(address,uint256). It works on each token contract, with no catalog entry.
    /// </summary>
    public const string ApproveSelector = "0x095ea7b3";

    public static readonly ArgumentPath ApproveSpenderPath = new(0, null);
    public static readonly ArgumentPath ApproveAmountPath = new(1, null);

    /// <summary>
    /// Returns the asset that a call takes from the vault. The contract must be loaded with its pool and assets.
    /// </summary>
    public static Asset GetDebitedAsset(SmartContract contract, SmartContractFunction function)
    {
        return function.Action == SmartContractAction.DEPOSIT
            ? contract.Pool.UnderlyingAsset
            : contract.Pool.ShareAsset;
    }

    /// <summary>
    /// Returns the asset that a call gives to the vault. The contract must be loaded with its pool and assets.
    /// </summary>
    public static Asset GetCreditedAsset(SmartContract contract, SmartContractFunction function)
    {
        return function.Action == SmartContractAction.DEPOSIT
            ? contract.Pool.ShareAsset
            : contract.Pool.UnderlyingAsset;
    }

    /// <summary>
    /// Returns true when the contract needs an allowance of the vault for the debited asset. A native asset that the
    /// transaction sends needs none, and a share token contract needs none for its own token.
    /// </summary>
    public static bool RequiresAllowance(SmartContract contract, SmartContractFunction function)
    {
        if (function.Action == SmartContractAction.DEPOSIT)
        {
            return function.AmountSource != ContractAmountSource.VALUE;
        }

        return !AddressComparison.Equals(contract.Pool.ShareAsset.ContractAddress, contract.Address, isCaseSensitive: false);
    }
}
