using System.Text.RegularExpressions;
using Waterblocks.Api.Dtos.Admin;
using Waterblocks.Api.Models;

namespace Waterblocks.Api.Services.SmartContracts;

/// <summary>
/// Validates the functions of a contract. The Admin API and the seed use the same rules.
/// </summary>
public static class SmartContractFunctionRules
{
    private const int MaxSignatureLength = 500;

    private static readonly Regex SelectorFormat = new(@"\A0x[0-9a-fA-F]{8}\z", RegexOptions.Compiled);

    /// <summary>
    /// Builds the function rows of a contract. Returns false and one clear message when a function is not valid.
    /// </summary>
    public static bool TryBuildAll(
        IReadOnlyCollection<AdminSmartContractFunctionDto>? functions,
        bool isUnderlyingAssetNative,
        out List<SmartContractFunction> result,
        out string? errorMessage)
    {
        result = new List<SmartContractFunction>();
        if (functions == null || functions.Count == 0)
        {
            errorMessage = "A contract needs one or more functions";
            return false;
        }

        foreach (var item in functions)
        {
            if (!TryBuild(item, isUnderlyingAssetNative, out var function, out errorMessage))
            {
                return false;
            }

            if (result.Any(other => other.Selector == function!.Selector))
            {
                errorMessage = $"Selector {function!.Selector} occurs more than one time";
                return false;
            }

            result.Add(function!);
        }

        errorMessage = null;
        return true;
    }

    private static bool TryBuild(
        AdminSmartContractFunctionDto? item,
        bool isUnderlyingAssetNative,
        out SmartContractFunction? function,
        out string? errorMessage)
    {
        function = null;
        var selector = item?.Selector?.Trim() ?? string.Empty;
        if (item == null || !SelectorFormat.IsMatch(selector))
        {
            errorMessage = $"Selector '{selector}' must be 0x and 8 hexadecimal characters";
            return false;
        }

        var signature = item.Signature?.Trim() ?? string.Empty;
        if (signature.Length > MaxSignatureLength)
        {
            errorMessage = $"The signature of {selector} must have at most {MaxSignatureLength} characters";
            return false;
        }

        if (!TryParseName<SmartContractAction>(item.Action, out var action) ||
            !TryParseName<ContractAmountSource>(item.AmountSource, out var amountSource) ||
            !TryParseName<ContractAmountUnit>(item.AmountUnit, out var amountUnit))
        {
            errorMessage =
                $"Function {selector} needs action DEPOSIT or REDEEM, amountSource VALUE or ARGUMENT, and amountUnit ASSET or SHARE";
            return false;
        }

        var amountPath = NormalizePath(item.AmountArgumentPath);
        var receiverPath = NormalizePath(item.ReceiverArgumentPath);
        var ownerPath = NormalizePath(item.OwnerArgumentPath);
        var invalidPath = new[] { amountPath, receiverPath, ownerPath }
            .FirstOrDefault(path => path != null && !ArgumentPath.TryParse(path, out _));
        if (invalidPath != null)
        {
            errorMessage =
                $"Argument path '{invalidPath}' of {selector} must be one index, for example 0, or two indexes with a dot, for example 5.4";
            return false;
        }

        if (amountSource == ContractAmountSource.VALUE &&
            (action != SmartContractAction.DEPOSIT || amountUnit != ContractAmountUnit.ASSET || !isUnderlyingAssetNative))
        {
            errorMessage =
                $"Function {selector} can use VALUE only for a DEPOSIT in ASSET units into a pool with a native underlying asset";
            return false;
        }

        if ((amountSource == ContractAmountSource.ARGUMENT) != (amountPath != null))
        {
            errorMessage = amountPath == null
                ? $"Function {selector} needs an amountArgumentPath, because its amount source is ARGUMENT"
                : $"Function {selector} cannot have an amountArgumentPath, because its amount source is VALUE";
            return false;
        }

        if (amountPath != null && (amountPath == receiverPath || amountPath == ownerPath))
        {
            errorMessage = $"Function {selector} reads its amount and an address from the same argument {amountPath}";
            return false;
        }

        function = new SmartContractFunction
        {
            Selector = selector.ToLowerInvariant(),
            Signature = signature,
            Action = action,
            AmountSource = amountSource,
            AmountArgumentPath = amountPath,
            AmountUnit = amountUnit,
            ReceiverArgumentPath = receiverPath,
            OwnerArgumentPath = ownerPath,
        };
        errorMessage = null;
        return true;
    }

    private static string? NormalizePath(string? path)
    {
        return string.IsNullOrWhiteSpace(path) ? null : path.Trim();
    }

    private static bool TryParseName<TEnum>(string? name, out TEnum value)
        where TEnum : struct, Enum
    {
        value = default;
        return name != null && Enum.GetNames<TEnum>().Contains(name, StringComparer.Ordinal) && Enum.TryParse(name, out value);
    }
}
