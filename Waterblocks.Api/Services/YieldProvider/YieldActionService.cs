using System.Globalization;
using System.Net;
using System.Numerics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Waterblocks.Api.Dtos.YieldProvider;
using Waterblocks.Api.Infrastructure;
using Waterblocks.Api.Infrastructure.Db;
using Waterblocks.Api.Models;
using Waterblocks.Api.Services.SmartContracts;
using Waterblocks.Api.Utils;

namespace Waterblocks.Api.Services.YieldProvider;

/// <summary>
/// Makes the unsigned transactions of an enter call or an exit call. It changes no balance and no allowance, and it does
/// not store the action.
/// </summary>
public interface IYieldActionService
{
    Task<YieldProviderActionDto> CreateAsync(
        string workspaceId,
        YieldIntent intent,
        CreateYieldProviderActionDto request,
        CancellationToken cancellationToken);
}

public sealed class YieldActionService : IYieldActionService
{
    private const string WaitingStatus = "WAITING_FOR_SIGNATURE";
    private const string SkippedStatus = "SKIPPED";
    private const string NativeToken = "0x";
    private const int RateLimitRetrySeconds = 1;

    /// <summary>
    /// Waterblocks has no gas. With this limit, the gas prices give the fixed network fee that Waterblocks charges.
    /// </summary>
    private const int GasLimit = 500_000;

    /// <summary>
    /// An address that is never a contract of the catalog. A step of WRONG_CONTRACT calls it.
    /// </summary>
    private const string WrongContractAddress = "0x000000000000000000000000000000000000dEaD";

    private static readonly JsonSerializerOptions StepJson = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly FireblocksDbContext _context;
    private readonly IYieldProductCatalog _products;
    private readonly IYieldProviderFaultService _faults;
    private readonly IYieldVaultFinder _vaults;
    private readonly IBalanceService _balances;
    private readonly ITokenAllowanceService _allowances;

    public YieldActionService(
        FireblocksDbContext context,
        IYieldProductCatalog products,
        IYieldProviderFaultService faults,
        IYieldVaultFinder vaults,
        IBalanceService balances,
        ITokenAllowanceService allowances)
    {
        _context = context;
        _products = products;
        _faults = faults;
        _vaults = vaults;
        _balances = balances;
        _allowances = allowances;
    }

    private sealed record Quantities(BigInteger Assets, BigInteger Shares);

    private sealed record StepDraft(string Type, string Title, string To, string Data, BigInteger Value, bool IsSkipped = false);

    public async Task<YieldProviderActionDto> CreateAsync(
        string workspaceId,
        YieldIntent intent,
        CreateYieldProviderActionDto request,
        CancellationToken cancellationToken)
    {
        var product = await RequireListedAsync(request.YieldId!);
        var fault = await _faults.UseAsync(workspaceId, product.YieldId);
        switch (fault?.Kind)
        {
            case YieldProviderFaultKind.RATE_LIMITED:
                throw new YieldProviderException(HttpStatusCode.TooManyRequests, "Action creation rate limit exceeded")
                {
                    RetryAfterSeconds = RateLimitRetrySeconds,
                };
            case YieldProviderFaultKind.SERVER_ERROR:
                throw new YieldProviderException(HttpStatusCode.InternalServerError, "Internal server error");
            case YieldProviderFaultKind.SLOW:
                await Task.Delay(TimeSpan.FromSeconds(fault.DelaySeconds ?? 1), cancellationToken);

                // The reply uses the share price at its end, not at its start.
                product = await RequireListedAsync(product.YieldId);
                break;
        }

        var gasFeeAsset = await _context.Assets.FindAsync([product.Pool.UnderlyingAsset.GetNativeAssetId()], cancellationToken);
        if (gasFeeAsset == null || !YieldProviderMapper.TryBind(product, intent, out var binding))
        {
            var closedFor = intent == YieldIntent.Enter ? "new deposits" : "withdrawals";
            throw new YieldProviderException(
                HttpStatusCode.PreconditionFailed,
                $"{product.YieldId} is currently closed for {closedFor}");
        }

        var arguments = request.Arguments ?? new YieldProviderActionArgumentsDto();
        ValidateArguments(product, intent, arguments);
        var skipPrechecks = arguments.SkipPrechecks == true;
        var vaultId = await _vaults.FindVaultIdAsync(workspaceId, gasFeeAsset.AssetId, request.Address!);
        var quantities = intent == YieldIntent.Enter
            ? GetEnterQuantities(product, arguments)
            : await GetExitQuantitiesAsync(product, arguments, vaultId, skipPrechecks);

        var value = binding!.SendsValue ? quantities.Assets : BigInteger.Zero;
        var callData = binding.FillCallData(new CallDataValues(
            EvmAddress.ToWord(request.Address!),
            quantities.Assets,
            quantities.Shares,
            WithSlippage(quantities.Assets),
            WithSlippage(quantities.Shares)));
        var debit = binding.GetDebit(callData, value, SharePriceConverter.ForPool(product.Pool));

        var steps = new List<StepDraft>();
        if (binding.RequiresAllowance)
        {
            steps.Add(MakeApproval(product, binding, debit) with
            {
                IsSkipped = await HasAllowanceAsync(binding, vaultId, debit),
            });
        }

        var mainStepType = YieldProviderMapper.GetCall(product, intent).StepType;
        steps.Add(new StepDraft(
            mainStepType,
            $"{mainStepType[0]}{mainStepType[1..].Replace('_', ' ').ToLowerInvariant()} {GetSymbol(product, product.Pool.UnderlyingAsset)}",
            binding.Contract.Address,
            callData,
            value));

        if (!skipPrechecks)
        {
            await CheckVaultAsync(product, binding, vaultId, request.Address!, debit, value, gasFeeAsset, steps.Count(step => !step.IsSkipped));
        }

        if (fault?.Kind == YieldProviderFaultKind.WRONG_CONTRACT)
        {
            steps[^1] = steps[^1] with { To = WrongContractAddress };
        }

        return await MakeActionAsync(
            workspaceId,
            product,
            intent,
            request,
            quantities.Assets,
            gasFeeAsset,
            fault?.Kind == YieldProviderFaultKind.EMPTY_ACTION ? [] : steps);
    }

    private async Task<YieldProduct> RequireListedAsync(string yieldId)
    {
        var product = await _products.FindAsync(yieldId);
        return product is { IsListed: true }
            ? product
            : throw YieldProviderException.BadRequest(YieldProviderService.NotEnabledMessage(yieldId));
    }

    private static void ValidateArguments(YieldProduct product, YieldIntent intent, YieldProviderActionArgumentsDto arguments)
    {
        if (intent == YieldIntent.Enter && arguments.UseMaxAmount == true)
        {
            throw YieldProviderException.Validation("arguments.useMaxAmount is only for an exit");
        }

        if (arguments.ShareAmount != null && intent == YieldIntent.Enter)
        {
            throw YieldProviderException.Validation("arguments.shareAmount is only for an exit");
        }

        if (arguments.ShareAmount != null && arguments.Amount != null && arguments.UseMaxAmount != true)
        {
            throw YieldProviderException.Validation("arguments.shareAmount and arguments.amount cannot be used together");
        }

        if (arguments.InputToken == null)
        {
            return;
        }

        if (intent == YieldIntent.Exit)
        {
            throw YieldProviderException.Validation("arguments.inputToken is only for an enter");
        }

        var underlying = product.Pool.UnderlyingAsset;
        var expected = SmartContractCatalog.IsNative(underlying) ? NativeToken : underlying.ContractAddress;
        if (!string.Equals(arguments.InputToken, expected, StringComparison.OrdinalIgnoreCase))
        {
            throw YieldProviderException.Validation(
                $"arguments.inputToken must be {expected}, the underlying asset of {product.YieldId}");
        }
    }

    private static Quantities GetEnterQuantities(YieldProduct product, YieldProviderActionArgumentsDto arguments)
    {
        var assets = RequireAmount(product, arguments);
        var shares = SharePriceConverter.ForPool(product.Pool).ToShares(assets, UnitRounding.Down);
        return shares.IsZero
            ? throw YieldProviderException.Validation("arguments.amount is too small: it gives no share")
            : new Quantities(assets, shares);
    }

    private async Task<Quantities> GetExitQuantitiesAsync(
        YieldProduct product,
        YieldProviderActionArgumentsDto arguments,
        string? vaultId,
        bool skipPrechecks)
    {
        var converter = SharePriceConverter.ForPool(product.Pool);
        var shareBalance = vaultId == null ? (BigInteger?)null : await GetAvailableAsync(vaultId, product.Pool.ShareAsset);
        if (arguments.UseMaxAmount == true)
        {
            var maximum = shareBalance ?? BigInteger.Zero;
            var maximumAssets = converter.ToAssets(maximum, UnitRounding.Down);
            if (maximumAssets.IsZero)
            {
                throw YieldProviderException.BadRequest(maximum.IsZero
                    ? $"Insufficient balance: the address has no shares of {product.YieldId}"
                    : $"Insufficient balance: the shares of {product.YieldId} are too few to give an amount");
            }

            return new Quantities(maximumAssets, maximum);
        }

        Quantities quantities;
        if (arguments.ShareAmount != null)
        {
            var requested = RequireUnits(arguments.ShareAmount, product.Pool.ShareAsset, "arguments.shareAmount");
            quantities = new Quantities(converter.ToAssets(requested, UnitRounding.Down), requested);
            if (quantities.Assets.IsZero)
            {
                throw YieldProviderException.Validation("arguments.shareAmount is too small: it gives no amount");
            }
        }
        else
        {
            var assets = RequireAmount(product, arguments);
            quantities = new Quantities(assets, converter.ToShares(assets, UnitRounding.Up));
        }

        if (shareBalance == null || quantities.Shares <= shareBalance)
        {
            return quantities;
        }

        return skipPrechecks
            ? quantities with { Shares = shareBalance.Value }
            : throw InsufficientBalance(product, product.Pool.ShareAsset, quantities.Shares, shareBalance.Value);
    }

    private static BigInteger RequireAmount(YieldProduct product, YieldProviderActionArgumentsDto arguments)
    {
        return RequireUnits(arguments.Amount, product.Pool.UnderlyingAsset, "arguments.amount");
    }

    private static BigInteger RequireUnits(string? text, Asset asset, string fieldName)
    {
        if (!BaseUnits.TryParse(text, asset.Decimals, fieldName, out var amount, out var error))
        {
            throw YieldProviderException.Validation(error!);
        }

        return amount > 0
            ? BaseUnits.FromDecimal(amount, asset.Decimals)
            : throw YieldProviderException.Validation($"{fieldName} must be above 0");
    }

    /// <summary>
    /// Returns 99.5% of a quantity, rounded down, with a minimum of 1.
    /// </summary>
    private static BigInteger WithSlippage(BigInteger quantity)
    {
        return BigInteger.Max(quantity * 995 / 1000, BigInteger.One);
    }

    private async Task<bool> HasAllowanceAsync(YieldProductCallBinding binding, string? vaultId, BigInteger debit)
    {
        return vaultId != null &&
            await _allowances.GetAsync(vaultId, binding.DebitedAsset.AssetId, binding.Contract.Address) >= debit;
    }

    private static StepDraft MakeApproval(YieldProduct product, YieldProductCallBinding binding, BigInteger debit)
    {
        return new StepDraft(
            YieldProductRules.ApprovalStepType,
            $"Approve {GetSymbol(product, binding.DebitedAsset)}",
            binding.DebitedAsset.ContractAddress!,
            CallData.Build(ContractCallRules.ApproveSelector, new Dictionary<int, BigInteger>
            {
                [ContractCallRules.ApproveSpenderPath.Index] = EvmAddress.ToWord(binding.Contract.Address),
                [ContractCallRules.ApproveAmountPath.Index] = debit,
            }),
            BigInteger.Zero);
    }

    /// <summary>
    /// Checks that the vault can pay the debited asset, the native value and the network fee of each step.
    /// </summary>
    private async Task CheckVaultAsync(
        YieldProduct product,
        YieldProductCallBinding binding,
        string? vaultId,
        string address,
        BigInteger debit,
        BigInteger value,
        Asset gasFeeAsset,
        int stepCount)
    {
        if (vaultId == null)
        {
            throw YieldProviderException.BadRequest(
                $"Address {address} is not the address of a vault of this workspace on {product.Network}");
        }

        if (!binding.SendsValue)
        {
            var available = await GetAvailableAsync(vaultId, binding.DebitedAsset);
            if (available < debit)
            {
                throw InsufficientBalance(product, binding.DebitedAsset, debit, available);
            }
        }

        var necessary = value + stepCount * GetNetworkFee(gasFeeAsset);
        var availableNative = await GetAvailableAsync(vaultId, gasFeeAsset);
        if (availableNative < necessary)
        {
            throw InsufficientBalance(product, gasFeeAsset, necessary, availableNative, " with the network fees");
        }
    }

    private async Task<BigInteger> GetAvailableAsync(string vaultId, Asset asset)
    {
        var balance = await _balances.GetVaultBalanceAsync(vaultId, asset.AssetId);
        return BigInteger.Max(BaseUnits.FromDecimal(balance.Available, asset.Decimals), BigInteger.Zero);
    }

    private static BigInteger GetNetworkFee(Asset gasFeeAsset)
    {
        return BaseUnits.FromDecimal(gasFeeAsset.BaseFee, gasFeeAsset.Decimals);
    }

    private async Task<YieldProviderActionDto> MakeActionAsync(
        string workspaceId,
        YieldProduct product,
        YieldIntent intent,
        CreateYieldProviderActionDto request,
        BigInteger assets,
        Asset gasFeeAsset,
        List<StepDraft> steps)
    {
        // Each step has the nonce from the time of the action, as in the provider API.
        var nonce = await CountSentTransactionsAsync(workspaceId, request.Address!, gasFeeAsset.AssetId);
        var createdAt = YieldProviderMapper.FormatTime(DateTimeOffset.UtcNow);
        var maxFeePerGas = BigInteger.Max(GetNetworkFee(gasFeeAsset) / GasLimit, BigInteger.One);
        var gasEstimate = JsonSerializer.Serialize(
            new YieldProviderGasEstimateDto
            {
                Token = YieldProviderMapper.ToToken(gasFeeAsset, product.Network),
                Amount = BaseUnits.Format(GetNetworkFee(gasFeeAsset), gasFeeAsset.Decimals),
                GasLimit = GasLimit.ToString(CultureInfo.InvariantCulture),
            },
            StepJson);
        var amount = BaseUnits.Format(assets, product.Pool.UnderlyingAsset.Decimals);
        var arguments = request.Arguments!;
        var usesMaximum = arguments.UseMaxAmount == true;
        var shareAmount = usesMaximum || arguments.ShareAmount == null
            ? null
            : BaseUnits.Format(
                RequireUnits(arguments.ShareAmount, product.Pool.ShareAsset, "arguments.shareAmount"),
                product.Pool.ShareAsset.Decimals);

        return new YieldProviderActionDto
        {
            Id = Guid.NewGuid().ToString(),
            Intent = intent == YieldIntent.Enter ? "enter" : "exit",
            Type = intent == YieldIntent.Enter ? "STAKE" : "UNSTAKE",
            YieldId = product.YieldId,
            Address = request.Address!,
            Amount = amount,
            AmountRaw = assets.ToString(CultureInfo.InvariantCulture),
            RawArguments = new YieldProviderActionArgumentsDto
            {
                Amount = usesMaximum || shareAmount != null ? null : amount,
                ShareAmount = shareAmount,
                InputToken = arguments.InputToken,
                UseMaxAmount = arguments.UseMaxAmount,
                SkipPrechecks = arguments.SkipPrechecks,
            },
            CreatedAt = createdAt,
            Transactions = steps.Select((step, index) => new YieldProviderTransactionDto
            {
                Id = Guid.NewGuid().ToString(),
                Title = step.Title,
                Network = product.Network,
                Status = step.IsSkipped ? SkippedStatus : WaitingStatus,
                Type = step.Type,
                CreatedAt = createdAt,
                StepIndex = index,
                GasEstimate = gasEstimate,
                UnsignedTransaction = JsonSerializer.Serialize(
                    new YieldProviderUnsignedTransactionDto
                    {
                        From = request.Address!,
                        To = YieldProviderMapper.FormatAddress(step.To),
                        Data = step.Data,
                        Value = step.Value.IsZero ? null : ToHex(step.Value),
                        Nonce = nonce,
                        GasLimit = ToHex(GasLimit),
                        MaxFeePerGas = ToHex(maxFeePerGas),
                        MaxPriorityFeePerGas = ToHex(maxFeePerGas / 10),
                        ChainId = product.ChainId,
                    },
                    StepJson),
            }).ToList(),
        };
    }

    private Task<int> CountSentTransactionsAsync(string workspaceId, string address, string nativeAssetId)
    {
        var normalized = EvmAddress.Normalize(address);
        return _context.Transactions.CountAsync(transaction =>
            transaction.WorkspaceId == workspaceId &&
            transaction.State == TransactionState.COMPLETED &&
            transaction.SourceAddress.ToLower() == normalized &&
            _context.Assets.Any(asset => asset.AssetId == transaction.AssetId &&
                (asset.AssetId == nativeAssetId || asset.NativeAsset == nativeAssetId)));
    }

    private static string GetSymbol(YieldProduct product, Asset asset)
    {
        return YieldProviderMapper.ToToken(asset, product.Network).Symbol;
    }

    private static string ToHex(BigInteger value)
    {
        var digits = value.ToString("x", CultureInfo.InvariantCulture).TrimStart('0');
        return digits.Length == 0 ? "0x0" : $"0x{digits}";
    }

    private static YieldProviderException InsufficientBalance(
        YieldProduct product,
        Asset asset,
        BigInteger necessary,
        BigInteger available,
        string purpose = "")
    {
        var symbol = GetSymbol(product, asset);
        return YieldProviderException.BadRequest(
            $"Insufficient balance: the action needs {BaseUnits.Format(necessary, asset.Decimals)} {symbol}{purpose}, but the address has {BaseUnits.Format(available, asset.Decimals)} {symbol} available");
    }
}
