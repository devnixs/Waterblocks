using System.Numerics;
using Waterblocks.Api.Models;
using Waterblocks.Api.Services.SmartContracts;

namespace Waterblocks.Api.Services.YieldProvider;

public enum YieldIntent
{
    Enter,
    Exit,
}

/// <summary>
/// The reason that a product cannot use a contract, with its Admin API error code.
/// </summary>
public sealed record YieldProductCallProblem(string Code, string Message);

/// <summary>
/// One direction of a product together with the contract function that runs it. A binding exists only when the contract
/// catalog can run the call, so the simulator never gives a step that has no function.
/// </summary>
public sealed class YieldProductCallBinding
{
    private static readonly CallDataValues SampleValues = new(1, 1, 1, 1, 1);

    private readonly CallDataTemplate _template;
    private readonly SmartContractFunction _function;

    private YieldProductCallBinding(
        CallDataTemplate template,
        SmartContract contract,
        SmartContractFunction function)
    {
        _template = template;
        _function = function;
        Contract = contract;
    }

    public SmartContract Contract { get; }

    public string CalldataTemplate => _template.ToString();

    /// <summary>
    /// The asset that the call takes from the vault.
    /// </summary>
    public Asset DebitedAsset => ContractCallRules.GetDebitedAsset(Contract, _function);

    /// <summary>
    /// True when the call sends the amount as the native value of the transaction.
    /// </summary>
    public bool SendsValue => _function.AmountSource == ContractAmountSource.VALUE;

    public bool RequiresAllowance => ContractCallRules.RequiresAllowance(Contract, _function);

    /// <summary>
    /// Finds the function of a call. The pool must be loaded with its assets, contracts and functions.
    /// </summary>
    public static bool TryCreate(
        SmartContractPool pool,
        string contractAddress,
        string? calldataTemplate,
        YieldIntent intent,
        out YieldProductCallBinding? binding,
        out YieldProductCallProblem? problem)
    {
        binding = null;
        var contract = pool.Contracts.SingleOrDefault(item => item.Address == contractAddress);
        if (contract == null)
        {
            problem = new YieldProductCallProblem(
                "INVALID_CONTRACT_FUNCTION",
                $"Pool {pool.Name} has no contract with address {contractAddress}");
            return false;
        }

        if (!CallDataTemplate.TryParse(calldataTemplate, out var template, out var templateError))
        {
            problem = InvalidTemplate(templateError!);
            return false;
        }

        var function = contract.Functions.SingleOrDefault(item => item.Selector == template!.Selector);
        if (function == null)
        {
            problem = InvalidTemplate($"Contract {contract.Name} has no function with selector {template!.Selector}");
            return false;
        }

        var action = intent == YieldIntent.Enter ? SmartContractAction.DEPOSIT : SmartContractAction.REDEEM;
        if (function.Action != action)
        {
            problem = new YieldProductCallProblem(
                "INVALID_CONTRACT_FUNCTION",
                $"Function {function.Selector} of contract {contract.Name} is a {function.Action} function, but this direction needs {action}");
            return false;
        }

        var candidate = new YieldProductCallBinding(template!, contract, function);
        if (candidate.RequiresAllowance && string.IsNullOrEmpty(candidate.DebitedAsset.ContractAddress))
        {
            problem = new YieldProductCallProblem(
                "INVALID_CONTRACT_FUNCTION",
                $"Function {function.Selector} needs an allowance of {candidate.DebitedAsset.AssetId}, but this asset has no token contract");
            return false;
        }

        if (!candidate.HasAllArguments())
        {
            problem = InvalidTemplate($"The calldata template is too short for the arguments of function {function.Selector}");
            return false;
        }

        binding = candidate;
        problem = null;
        return true;
    }

    public string FillCallData(CallDataValues values)
    {
        return _template.Fill(values);
    }

    /// <summary>
    /// Returns the base units of the debited asset that this calldata takes, with the rules of the contract execution.
    /// </summary>
    public BigInteger GetDebit(string callData, BigInteger value, SharePriceConverter converter)
    {
        var amount = value;
        if (!SendsValue && !Parse(callData).TryReadWord(ArgumentPath.Parse(_function.AmountArgumentPath!), out amount))
        {
            throw new InvalidOperationException($"The calldata has no amount for function {_function.Selector}");
        }

        var (assets, shares) = converter.Convert(_function.Action, _function.AmountUnit, amount);
        return _function.Action == SmartContractAction.DEPOSIT ? assets : shares;
    }

    private bool HasAllArguments()
    {
        var callData = Parse(_template.Fill(SampleValues));
        return new[] { _function.AmountArgumentPath, _function.ReceiverArgumentPath, _function.OwnerArgumentPath }
            .All(path => path == null || callData.TryReadWord(ArgumentPath.Parse(path), out _));
    }

    private static CallData Parse(string callData)
    {
        return CallData.TryParse(callData, out var result, out var error)
            ? result!
            : throw new InvalidOperationException(error);
    }

    private static YieldProductCallProblem InvalidTemplate(string message)
    {
        return new YieldProductCallProblem("INVALID_CALLDATA_TEMPLATE", message);
    }
}
