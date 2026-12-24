using System.Globalization;
using Nethereum.Util;
using Waterblocks.Api.Dtos.YieldProvider;
using Waterblocks.Api.Models;
using Waterblocks.Api.Services.SmartContracts;
using Waterblocks.Api.Utils;

namespace Waterblocks.Api.Services.YieldProvider;

/// <summary>
/// Writes products and assets in the format of the yield provider API.
/// </summary>
public static class YieldProviderMapper
{
    public static YieldProviderYieldDto ToYield(YieldProduct product, Asset? gasFeeAsset)
    {
        var token = ToToken(product.Pool.UnderlyingAsset, product.Network);
        var shareToken = ToToken(product.Pool.ShareAsset, product.Network);
        return new YieldProviderYieldDto
        {
            Id = product.YieldId,
            Network = product.Network,
            ChainId = product.ChainId.ToString(CultureInfo.InvariantCulture),
            ProviderId = product.ProviderId,
            Token = token,
            Tokens = [token],
            InputTokens = [token],
            OutputToken = shareToken,
            RewardRate = new YieldProviderRewardRateDto
            {
                Total = TrimZeros(product.RewardRate),
                Components =
                [
                    new YieldProviderRewardDto
                    {
                        Rate = TrimZeros(product.RewardRate),
                        Token = token,
                        YieldSource = GetYieldSource(product.Type),
                    },
                ],
            },
            Statistics = new YieldProviderStatisticsDto
            {
                TvlUsd = product.TvlUsd == null ? null : AmountText.Format(product.TvlUsd.Value),
            },
            Status = new YieldProviderStatusDto
            {
                Enter = TryBind(product, YieldIntent.Enter, out _),
                Exit = TryBind(product, YieldIntent.Exit, out _),
            },
            Metadata = new YieldProviderMetadataDto
            {
                Name = product.Name,
                LogoURI = product.LogoUrl,
                Description = product.Description,
            },
            Mechanics = new YieldProviderMechanicsDto
            {
                Type = product.Type,
                GasFeeToken = gasFeeAsset == null ? null : ToToken(gasFeeAsset, product.Network),
            },
            State = new YieldProviderStateDto
            {
                PricePerShareState = new YieldProviderPricePerShareDto
                {
                    Price = TrimZeros(product.Pool.SharePrice),
                    ShareToken = shareToken,
                    QuoteToken = token,
                },
            },
            ExecutionContracts = new YieldProviderExecutionContractsDto
            {
                Enter = product.Enter.ExecutionContracts.Select(FormatAddress).ToList(),
                Exit = product.Exit.ExecutionContracts.Select(FormatAddress).ToList(),
            },
        };
    }

    /// <summary>
    /// Returns true when a direction is open: the tester did not close it, and the contract catalog can run its call.
    /// </summary>
    public static bool TryBind(YieldProduct product, YieldIntent intent, out YieldProductCallBinding? binding)
    {
        binding = null;
        var isEnabled = intent == YieldIntent.Enter ? product.EnterEnabled : product.ExitEnabled;
        var call = GetCall(product, intent);
        return isEnabled &&
            YieldProductCallBinding.TryCreate(product.Pool, call.ContractAddress, call.CalldataTemplate, intent, out binding, out _);
    }

    public static YieldProductCall GetCall(YieldProduct product, YieldIntent intent)
    {
        return intent == YieldIntent.Enter ? product.Enter : product.Exit;
    }

    public static YieldProviderTokenDto ToToken(Asset asset, string network)
    {
        return new YieldProviderTokenDto
        {
            Symbol = GetCommonSymbol(asset),
            Name = asset.Name,
            Decimals = asset.Decimals,
            Network = network,
            Address = SmartContractCatalog.IsNative(asset) || !EvmAddress.IsValid(asset.ContractAddress)
                ? null
                : FormatAddress(asset.ContractAddress!),
        };
    }

    /// <summary>
    /// Writes an address with its checksum, as the provider API does.
    /// </summary>
    public static string FormatAddress(string address)
    {
        return new AddressUtil().ConvertToChecksumAddress(address);
    }

    public static string FormatTime(DateTimeOffset time)
    {
        return time.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// The asset catalog has only the asset id as its symbol, for example USDT_ERC20. The common symbol is the part before
    /// the chain. The native asset of a layer 2 chain has the chain first, for example BASECHAIN_ETH.
    /// </summary>
    private static string GetCommonSymbol(Asset asset)
    {
        if (asset.Symbol != asset.AssetId)
        {
            return asset.Symbol;
        }

        var parts = asset.Symbol.Split('_', StringSplitOptions.RemoveEmptyEntries);
        var isChainFirst = SmartContractCatalog.IsNative(asset) && parts.Length == 2 && parts[1] == "ETH";
        return parts.Length == 0 ? asset.Symbol : parts[isChainFirst ? 1 : 0];
    }

    private static string? GetYieldSource(string yieldType)
    {
        return yieldType switch
        {
            "staking" or "liquid_staking" or "restaking" or "lending" or "vault" => yieldType,
            "real_world_asset" => "real_world_asset_yield",
            _ => null,
        };
    }

    /// <summary>
    /// The database gives 18 decimal places. The JSON number has only the digits of the value.
    /// </summary>
    private static decimal TrimZeros(decimal value)
    {
        return decimal.Parse(AmountText.Format(value), CultureInfo.InvariantCulture);
    }
}
