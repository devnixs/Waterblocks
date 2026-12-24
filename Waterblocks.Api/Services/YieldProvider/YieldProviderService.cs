using System.Net;
using System.Numerics;
using Microsoft.EntityFrameworkCore;
using Waterblocks.Api.Dtos.YieldProvider;
using Waterblocks.Api.Infrastructure;
using Waterblocks.Api.Infrastructure.Db;
using Waterblocks.Api.Models;
using Waterblocks.Api.Services.SmartContracts;
using Waterblocks.Api.Utils;

namespace Waterblocks.Api.Services.YieldProvider;

/// <summary>
/// The read calls of the yield provider simulator: products and balances.
/// </summary>
public interface IYieldProviderService
{
    Task<YieldProviderPageDto> ListYieldsAsync(YieldProviderListQueryDto query);
    Task<YieldProviderYieldDto> GetYieldAsync(string yieldId);
    Task<YieldProviderBalancesDto> GetBalancesAsync(string workspaceId, string yieldId, string address);
    Task<YieldProviderBalanceResultsDto> GetBalancesAsync(string workspaceId, IReadOnlyList<YieldProviderBalanceQueryDto> queries);
}

public sealed class YieldProviderService : IYieldProviderService
{
    private readonly FireblocksDbContext _context;
    private readonly IYieldProductCatalog _products;
    private readonly IBalanceService _balances;
    private readonly IYieldVaultFinder _vaults;

    public YieldProviderService(
        FireblocksDbContext context,
        IYieldProductCatalog products,
        IBalanceService balances,
        IYieldVaultFinder vaults)
    {
        _context = context;
        _products = products;
        _balances = balances;
        _vaults = vaults;
    }

    public static string NotEnabledMessage(string yieldId)
    {
        return $"Yield \"{yieldId}\" is not enabled for this project";
    }

    public async Task<YieldProviderPageDto> ListYieldsAsync(YieldProviderListQueryDto query)
    {
        var yieldIds = (query.YieldIds ?? [])
            .SelectMany(value => (value ?? string.Empty).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            .ToHashSet(StringComparer.Ordinal);
        var matches = (await _products.ListAsync())
            .Where(product =>
                product.IsListed &&
                (string.IsNullOrEmpty(query.YieldId) || product.YieldId == query.YieldId) &&
                (yieldIds.Count == 0 || yieldIds.Contains(product.YieldId)) &&
                (string.IsNullOrEmpty(query.Network) || product.Network == query.Network) &&
                (string.IsNullOrEmpty(query.ChainId) || product.ChainId.ToString() == query.ChainId))
            .ToList();
        var gasFeeAssets = await _context.Assets
            .AsNoTracking()
            .Where(asset => asset.NativeAsset == null || asset.NativeAsset == asset.AssetId)
            .ToDictionaryAsync(asset => asset.AssetId);

        return new YieldProviderPageDto
        {
            Items = matches
                .Skip(query.Offset)
                .Take(query.Limit)
                .Select(product => YieldProviderMapper.ToYield(
                    product,
                    gasFeeAssets.GetValueOrDefault(product.Pool.UnderlyingAsset.GetNativeAssetId())))
                .ToList(),
            Total = matches.Count,
            Offset = query.Offset,
            Limit = query.Limit,
        };
    }

    public async Task<YieldProviderYieldDto> GetYieldAsync(string yieldId)
    {
        var product = await _products.FindAsync(yieldId);
        return product is { IsListed: true }
            ? YieldProviderMapper.ToYield(product, await _context.Assets.FindAsync(product.Pool.UnderlyingAsset.GetNativeAssetId()))
            : throw new YieldProviderException(HttpStatusCode.NotFound, $"Yield \"{yieldId}\" not found");
    }

    public async Task<YieldProviderBalancesDto> GetBalancesAsync(string workspaceId, string yieldId, string address)
    {
        var product = await _products.FindAsync(yieldId);
        if (product is not { IsListed: true })
        {
            throw YieldProviderException.BadRequest(NotEnabledMessage(yieldId));
        }

        return new YieldProviderBalancesDto
        {
            YieldId = yieldId,
            Balances = await ReadBalancesAsync(workspaceId, product, address),
        };
    }

    /// <summary>
    /// A query with a yield id always gives an item. A query without one gives the products of its network in which the
    /// address has shares. The reply has one item for each product.
    /// </summary>
    public async Task<YieldProviderBalanceResultsDto> GetBalancesAsync(
        string workspaceId,
        IReadOnlyList<YieldProviderBalanceQueryDto> queries)
    {
        var products = (await _products.ListAsync()).Where(product => product.IsListed).ToList();
        var result = new YieldProviderBalanceResultsDto();
        var read = new HashSet<(string YieldId, string Address)>();

        foreach (var query in queries.OrderBy(query => string.IsNullOrEmpty(query.YieldId)))
        {
            var isScan = string.IsNullOrEmpty(query.YieldId);
            var matches = products
                .Where(product => isScan ? product.Network == query.Network : product.YieldId == query.YieldId)
                .ToList();
            if (matches.Count == 0 && !isScan && result.Errors.All(error => error.YieldId != query.YieldId))
            {
                result.Errors.Add(new YieldProviderBalanceErrorDto
                {
                    YieldId = query.YieldId!,
                    Error = NotEnabledMessage(query.YieldId!),
                });
            }

            foreach (var product in matches.Where(product => read.Add((product.YieldId, EvmAddress.Normalize(query.Address!)))))
            {
                var balances = await ReadBalancesAsync(workspaceId, product, query.Address!);
                var item = result.Items.SingleOrDefault(other => other.YieldId == product.YieldId);
                if (item == null && (!isScan || balances.Count > 0))
                {
                    item = new YieldProviderBalancesDto { YieldId = product.YieldId };
                    result.Items.Add(item);
                }

                item?.Balances.AddRange(balances);
            }
        }

        return result;
    }

    private async Task<List<YieldProviderBalanceDto>> ReadBalancesAsync(string workspaceId, YieldProduct product, string address)
    {
        var pool = product.Pool;
        var vaultId = await _vaults.FindVaultIdAsync(workspaceId, pool.UnderlyingAsset.GetNativeAssetId(), address);
        var shares = vaultId == null
            ? BigInteger.Zero
            : BaseUnits.FromDecimal(
                (await _balances.GetVaultBalanceAsync(vaultId, pool.ShareAssetId)).Balance,
                pool.ShareAsset.Decimals);
        if (shares.Sign <= 0)
        {
            return [];
        }

        var assets = SharePriceConverter.ForPool(pool).ToAssets(shares, UnitRounding.Down);
        return
        [
            new YieldProviderBalanceDto
            {
                Address = address,
                Amount = BaseUnits.Format(assets, pool.UnderlyingAsset.Decimals),
                AmountRaw = assets.ToString(),
                ShareAmount = BaseUnits.Format(shares, pool.ShareAsset.Decimals),
                ShareAmountRaw = shares.ToString(),
                Token = YieldProviderMapper.ToToken(pool.UnderlyingAsset, product.Network),
                ShareToken = YieldProviderMapper.ToToken(pool.ShareAsset, product.Network),
            },
        ];
    }
}
