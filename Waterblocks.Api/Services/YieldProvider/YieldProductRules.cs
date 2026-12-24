using System.Globalization;
using System.Text.RegularExpressions;
using Waterblocks.Api.Dtos.Admin;
using Waterblocks.Api.Infrastructure;
using Waterblocks.Api.Models;
using Waterblocks.Api.Services.SmartContracts;
using Waterblocks.Api.Utils;

namespace Waterblocks.Api.Services.YieldProvider;

/// <summary>
/// Validates the data of a product. The Admin API and the seed use the same rules.
/// </summary>
public static class YieldProductRules
{
    public const string ApprovalStepType = "APPROVAL";

    /// <summary>
    /// The largest integer that every JSON client reads without a change.
    /// </summary>
    private const long MaxChainId = 9_007_199_254_740_991;

    private const string InvalidRequest = "INVALID_REQUEST";

    private static readonly Regex YieldIdFormat = new(@"\A[A-Za-z0-9_+-]{1,200}\z", RegexOptions.Compiled);
    private static readonly Regex NetworkFormat = new(@"\A[a-z0-9-]{1,50}\z", RegexOptions.Compiled);

    private static readonly HashSet<string> YieldTypes = new(StringComparer.Ordinal)
    {
        "staking", "restaking", "lending", "vault", "fixed_yield", "real_world_asset", "concentrated_liquidity_pool",
        "liquidity_pool", "liquid_staking",
    };

    /// <summary>
    /// The transaction types of the provider API that move an investment. APPROVAL is only for the approval step.
    /// </summary>
    private static readonly HashSet<string> StepTypes = new(StringComparer.Ordinal)
    {
        "SWAP", "DEPOSIT", "STAKE", "UNSTAKE", "SUPPLY", "WITHDRAW", "WITHDRAW_ALL", "REDEEM", "CLAIM_UNSTAKED",
        "CLAIM_REWARDS", "RESTAKE_REWARDS", "RESTAKE", "REBOND", "MIGRATE", "BATCH", "DELEGATE", "UNDELEGATE", "LOCK",
        "UNLOCK", "ADD_LIQUIDITY", "REMOVE_LIQUIDITY", "BRIDGE", "WRAP", "UNWRAP",
    };

    public static string RequireYieldId(string? yieldId)
    {
        return yieldId != null && YieldIdFormat.IsMatch(yieldId)
            ? yieldId
            : throw AdminOperationException.BadRequest(
                "INVALID_YIELD_ID",
                "yieldId must have 1 to 200 letters, digits, '-', '_' or '+'");
    }

    /// <summary>
    /// Replaces the data of a product, but not its yield id and its pool. The pool must be loaded with its assets,
    /// contracts and functions. The addresses are the contracts of the two directions, in lowercase.
    /// </summary>
    public static void Apply(
        YieldProduct product,
        UpdateAdminYieldProductRequestDto request,
        SmartContractPool pool,
        string enterContractAddress,
        string exitContractAddress)
    {
        var rewardRate = RequireRewardRate(request.RewardRate);
        var enter = BuildCall(request.Enter, pool, enterContractAddress, YieldIntent.Enter);
        var exit = BuildCall(request.Exit, pool, exitContractAddress, YieldIntent.Exit);

        product.Network = request.Network?.Trim() is { } network && NetworkFormat.IsMatch(network)
            ? network
            : throw Invalid("network must have 1 to 50 lowercase letters, digits or '-', for example ethereum");
        product.ChainId = RequireChainId(request.ChainId);
        product.ProviderId = RequireText(request.ProviderId, "providerId", 100);
        product.Type = request.Type?.Trim() is { } type && YieldTypes.Contains(type)
            ? type
            : throw Invalid($"type must be one of {string.Join(", ", YieldTypes)}");
        product.Name = RequireText(request.Name, "name", 200);
        product.Description = RequireText(request.Description, "description", 2000);
        product.LogoUrl = OptionalUrl(request.LogoUrl);
        product.TvlUsd = OptionalTvl(request.TvlUsd);
        product.RewardRate = rewardRate;
        product.EnterEnabled = request.EnterEnabled;
        product.ExitEnabled = request.ExitEnabled;
        product.IsListed = request.IsListed;
        CopyCall(enter, product.Enter);
        CopyCall(exit, product.Exit);
    }

    private static YieldProductCall BuildCall(
        AdminYieldProductCallRequestDto? request,
        SmartContractPool pool,
        string contractAddress,
        YieldIntent intent)
    {
        var direction = intent == YieldIntent.Enter ? "enter" : "exit";
        if (!YieldProductCallBinding.TryCreate(
            pool, contractAddress, request?.CalldataTemplate, intent, out var binding, out var problem))
        {
            throw AdminOperationException.BadRequest(problem!.Code, $"{direction}: {problem.Message}");
        }

        var stepType = request!.StepType?.Trim() ?? string.Empty;
        if (!StepTypes.Contains(stepType))
        {
            throw AdminOperationException.BadRequest(
                "INVALID_STEP_TYPE",
                $"{direction}: stepType must be one of {string.Join(", ", StepTypes)}");
        }

        var executionContracts = (request.ExecutionContracts ?? []).Select(address => address?.Trim()).ToList();
        if (!executionContracts.All(EvmAddress.IsValid))
        {
            throw Invalid($"{direction}: each execution contract must be 0x and 40 hexadecimal characters");
        }

        return new YieldProductCall
        {
            ContractAddress = contractAddress,
            CalldataTemplate = binding!.CalldataTemplate,
            StepType = stepType,
            ExecutionContracts = executionContracts.Count == 0
                ? [contractAddress]
                : executionContracts.Select(address => EvmAddress.Normalize(address!)).Distinct().ToList(),
        };
    }

    private static void CopyCall(YieldProductCall source, YieldProductCall target)
    {
        target.ContractAddress = source.ContractAddress;
        target.CalldataTemplate = source.CalldataTemplate;
        target.StepType = source.StepType;
        target.ExecutionContracts = source.ExecutionContracts;
    }

    private static decimal RequireRewardRate(string? text)
    {
        return BaseUnits.TryParse(text, DecimalColumnGuard.NumericScale, "rewardRate", out var rate, out var error)
            ? rate
            : throw AdminOperationException.BadRequest("INVALID_REWARD_RATE", error!);
    }

    private static long RequireChainId(string? text)
    {
        return long.TryParse(text?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var chainId) &&
            chainId is > 0 and <= MaxChainId
            ? chainId
            : throw Invalid("chainId must be the number of an EVM chain, for example 1");
    }

    private static decimal? OptionalTvl(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        return BaseUnits.TryParse(text, DecimalColumnGuard.NumericScale, "tvlUsd", out var tvl, out var error)
            ? tvl
            : throw Invalid(error!);
    }

    private static string? OptionalUrl(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var trimmed = text.Trim();
        return trimmed.Length <= 500 &&
            Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
            ? trimmed
            : throw Invalid("logoUrl must be an http or https URL with at most 500 characters");
    }

    private static string RequireText(string? text, string fieldName, int maxLength)
    {
        var trimmed = text?.Trim();
        return string.IsNullOrEmpty(trimmed) || trimmed.Length > maxLength
            ? throw Invalid($"{fieldName} must have 1 to {maxLength} characters")
            : trimmed;
    }

    private static AdminOperationException Invalid(string message)
    {
        return AdminOperationException.BadRequest(InvalidRequest, message);
    }
}
