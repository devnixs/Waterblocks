using System.Net.Sockets;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Waterblocks.Api.Infrastructure.Db;
using Waterblocks.Api.Models;
using Waterblocks.Api.Services.ExchangeSimulators;
using Waterblocks.Api.Services.SmartContracts;
using Waterblocks.Api.Services.YieldProvider;

namespace Waterblocks.Api.Infrastructure;

public static class SeedData
{
    private static readonly HashSet<string> EvmNativeAssets = new(StringComparer.OrdinalIgnoreCase)
    {
        "ETH",
        "MATIC_POLYGON",
        "BNB_BSC",
        "AVAX_C",
        "BASECHAIN_ETH",
    };

    public static void SeedDatabase(IServiceProvider services, Microsoft.Extensions.Logging.ILogger logger)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<FireblocksDbContext>();
        MigrateWithRetry(db, logger);
        SeedHelpers.SeedWorkspaces(db, logger);
        SeedAssets(db, logger);
        SeedSmartContracts(db, logger);
        SeedYieldProducts(db, logger);
        SeedExchanges(db, logger);
        ApplyConfiguredSimulatorUrls(db, scope.ServiceProvider.GetRequiredService<IConfiguration>(), logger);
    }

    /// <summary>
    /// Adds the exchanges of all_exchanges.json that the catalog does not have. It never changes an existing exchange.
    /// </summary>
    private static void SeedExchanges(FireblocksDbContext db, Microsoft.Extensions.Logging.ILogger logger)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "all_exchanges.json");
        if (!File.Exists(path))
        {
            logger.LogWarning("Exchange seed file not found at {Path}", path);
            return;
        }

        var seeds = JsonSerializer.Deserialize<List<ExchangeSeed>>(File.ReadAllText(path), new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
        }) ?? new List<ExchangeSeed>();
        var existing = db.Exchanges.Select(exchange => exchange.ExchangeType).ToHashSet(StringComparer.Ordinal);
        var assetIds = db.Assets.Select(asset => asset.AssetId).ToHashSet(StringComparer.Ordinal);

        foreach (var seed in seeds)
        {
            if (string.IsNullOrWhiteSpace(seed.ExchangeType) || string.IsNullOrWhiteSpace(seed.Name) ||
                existing.Contains(seed.ExchangeType))
            {
                continue;
            }

            var exchange = new Exchange
            {
                ExchangeType = seed.ExchangeType,
                Name = seed.Name,
                OneAccountPerWorkspace = seed.OneAccountPerWorkspace,
            };
            foreach (var currency in seed.Currencies)
            {
                if (string.IsNullOrWhiteSpace(currency.AssetId) || string.IsNullOrWhiteSpace(currency.Currency) ||
                    !assetIds.Contains(currency.AssetId))
                {
                    logger.LogWarning(
                        "Skipping currency {Currency} of exchange {ExchangeType}: asset {AssetId} does not exist",
                        currency.Currency, seed.ExchangeType, currency.AssetId);
                    continue;
                }

                exchange.Currencies.Add(new ExchangeCurrency { AssetId = currency.AssetId, Currency = currency.Currency });
            }

            db.Exchanges.Add(exchange);
            existing.Add(seed.ExchangeType);
        }

        db.SaveChanges();
    }

    /// <summary>
    /// Adds the pools, contracts and functions of all_smart_contracts.json that the catalog does not have. It never changes
    /// an existing row, so that a share price that a tester changed stays after a restart.
    /// </summary>
    private static void SeedSmartContracts(FireblocksDbContext db, Microsoft.Extensions.Logging.ILogger logger)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "all_smart_contracts.json");
        if (!File.Exists(path))
        {
            logger.LogWarning("Smart contract seed file not found at {Path}", path);
            return;
        }

        var seeds = JsonSerializer.Deserialize<List<SmartContractPoolSeed>>(File.ReadAllText(path), new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
        }) ?? new List<SmartContractPoolSeed>();

        foreach (var seed in seeds)
        {
            var underlying = db.Assets.Find(seed.UnderlyingAssetId ?? string.Empty);
            var share = db.Assets.Find(seed.ShareAssetId ?? string.Empty);
            if (underlying == null || share == null)
            {
                logger.LogWarning(
                    "Skipping contract pool {PoolName}: asset {UnderlyingAssetId} or {ShareAssetId} does not exist",
                    seed.Name, seed.UnderlyingAssetId, seed.ShareAssetId);
                continue;
            }

            if (!SmartContractCatalog.TryValidateAssets(underlying, share, out var error) ||
                !SmartContractCatalog.TryParseSharePrice(seed.SharePrice, out var sharePrice, out error))
            {
                logger.LogWarning("Skipping contract pool {PoolName}: {Reason}", seed.Name, error);
                continue;
            }

            var pool = db.SmartContractPools
                .OrderBy(item => item.CreatedAt)
                .FirstOrDefault(item => item.ShareAssetId == share.AssetId);
            if (pool == null)
            {
                pool = new SmartContractPool
                {
                    Name = seed.Name ?? share.AssetId,
                    UnderlyingAssetId = underlying.AssetId,
                    ShareAssetId = share.AssetId,
                    SharePrice = sharePrice,
                };
                db.SmartContractPools.Add(pool);
            }

            foreach (var contractSeed in seed.Contracts)
            {
                SeedContract(db, logger, pool, underlying, contractSeed);
            }

            db.SaveChanges();
        }
    }

    private static void SeedContract(
        FireblocksDbContext db,
        Microsoft.Extensions.Logging.ILogger logger,
        SmartContractPool pool,
        Asset underlying,
        SmartContractSeed seed)
    {
        if (!EvmAddress.IsValid(seed.Address) ||
            !SmartContractFunctionRules.TryBuildAll(
                seed.Functions,
                SmartContractCatalog.IsNative(underlying),
                out var functions,
                out _))
        {
            logger.LogWarning("Skipping contract {ContractName}: its address or its functions are not valid", seed.Name);
            return;
        }

        var address = EvmAddress.Normalize(seed.Address!);
        var nativeAssetId = underlying.GetNativeAssetId();
        var contract = db.SmartContracts
            .Include(item => item.Functions)
            .FirstOrDefault(item => item.NativeAssetId == nativeAssetId && item.Address == address);
        if (contract == null)
        {
            contract = new SmartContract
            {
                Name = seed.Name ?? address,
                NativeAssetId = nativeAssetId,
                Address = address,
                PoolId = pool.Id,
            };
            db.SmartContracts.Add(contract);
        }
        else if (contract.PoolId != pool.Id)
        {
            // A tester uses this address for another pool. The functions of the seed do not belong to it.
            return;
        }

        foreach (var function in functions.Where(item => contract.Functions.All(other => other.Selector != item.Selector)))
        {
            contract.Functions.Add(function);
        }
    }

    /// <summary>
    /// Adds the products of all_yield_products.json that the catalog does not have. It never changes an existing product.
    /// </summary>
    private static void SeedYieldProducts(FireblocksDbContext db, Microsoft.Extensions.Logging.ILogger logger)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "all_yield_products.json");
        if (!File.Exists(path))
        {
            logger.LogWarning("Yield product seed file not found at {Path}", path);
            return;
        }

        var seeds = JsonSerializer.Deserialize<List<YieldProductSeed>>(File.ReadAllText(path), new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
        }) ?? new List<YieldProductSeed>();

        foreach (var seed in seeds)
        {
            var yieldId = seed.Product.YieldId;
            if (db.YieldProducts.Any(product => product.YieldId == yieldId))
            {
                continue;
            }

            var pool = db.SmartContractPools
                .AsNoTracking()
                .Include(item => item.UnderlyingAsset)
                .Include(item => item.ShareAsset)
                .Include(item => item.Contracts).ThenInclude(contract => contract.Functions)
                .OrderBy(item => item.CreatedAt)
                .FirstOrDefault(item => item.ShareAssetId == seed.ShareAssetId);
            if (pool == null)
            {
                logger.LogWarning(
                    "Skipping yield product {YieldId}: no pool has share asset {ShareAssetId}", yieldId, seed.ShareAssetId);
                continue;
            }

            try
            {
                var product = new YieldProduct { YieldId = YieldProductRules.RequireYieldId(yieldId), PoolId = pool.Id };
                YieldProductRules.Apply(
                    product,
                    seed.Product,
                    pool,
                    EvmAddress.Normalize(seed.EnterContractAddress ?? string.Empty),
                    EvmAddress.Normalize(seed.ExitContractAddress ?? string.Empty));
                db.YieldProducts.Add(product);
            }
            catch (AdminOperationException exception)
            {
                logger.LogWarning("Skipping yield product {YieldId}: {Reason}", yieldId, exception.Message);
            }
        }

        db.SaveChanges();
    }

    /// <summary>
    /// Fills an empty simulator URL from EXCHANGE_SIMULATORS__&lt;EXCHANGE_TYPE&gt;__BASE_URL. The Admin UI changes it after that.
    /// </summary>
    private static void ApplyConfiguredSimulatorUrls(
        FireblocksDbContext db,
        IConfiguration configuration,
        Microsoft.Extensions.Logging.ILogger logger)
    {
        foreach (var section in configuration.GetSection(ExchangeSimulatorSettings.Section).GetChildren())
        {
            var baseUrl = section[ExchangeSimulatorSettings.BaseUrlName]?.Trim();
            if (string.IsNullOrEmpty(baseUrl))
            {
                continue;
            }

            var exchange = db.Exchanges.Find(section.Key.ToUpperInvariant());
            if (exchange == null)
            {
                logger.LogWarning("Simulator URL setting for unknown exchange type {ExchangeType} is ignored", section.Key);
                continue;
            }

            if (string.IsNullOrWhiteSpace(exchange.SimulatorBaseUrl))
            {
                exchange.SimulatorBaseUrl = baseUrl;
                exchange.UpdatedAt = DateTimeOffset.UtcNow;
            }
        }

        db.SaveChanges();
    }

    private static void MigrateWithRetry(
        FireblocksDbContext db,
        Microsoft.Extensions.Logging.ILogger logger,
        int maxAttempts = 10,
        int delayMilliseconds = 2000)
    {
        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            try
            {
                db.Database.Migrate();
                return;
            }
            catch (Exception ex) when (attempt < maxAttempts && IsTransientStartupFailure(ex))
            {
                logger.LogWarning(
                    ex,
                    "Database not ready (attempt {Attempt}/{MaxAttempts}); retrying in {DelayMs}ms",
                    attempt,
                    maxAttempts,
                    delayMilliseconds);
                Thread.Sleep(delayMilliseconds);
            }
        }
    }

    private static bool IsTransientStartupFailure(Exception ex)
    {
        for (var current = ex; current is not null; current = current.InnerException)
        {
            if (current is SocketException or TimeoutException or Npgsql.NpgsqlException)
            {
                return true;
            }
        }

        return false;
    }

    private static void SeedAssets(FireblocksDbContext db, Microsoft.Extensions.Logging.ILogger logger)
    {
        var assetsPath = Path.Combine(AppContext.BaseDirectory, "all_assets.json");
        if (!File.Exists(assetsPath))
        {
            logger.LogWarning("Asset seed file not found at {Path}", assetsPath);
            return;
        }

        var json = File.ReadAllText(assetsPath);
        var allAssets = JsonSerializer.Deserialize<List<AssetSeed>>(json, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
        }) ?? new List<AssetSeed>();

        var existingSymbols = db.Assets
            .Select(a => a.Symbol)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var existingAssetIds = db.Assets
            .Select(a => a.AssetId)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var seed in allAssets)
        {
            var symbol = seed.Symbol ?? seed.ApiId ?? seed.Code;
            if (string.IsNullOrWhiteSpace(symbol) || symbol.Equals("N/A", StringComparison.OrdinalIgnoreCase))
            {
                logger.LogWarning("Skipping asset seed with missing symbol (name: {Name})", seed.Description ?? seed.Name ?? seed.Code ?? "unknown");
                continue;
            }

            if (existingSymbols.Contains(symbol))
            {
                continue;
            }

            if (!Enum.TryParse<Models.BlockchainType>(seed.BlockchainType ?? string.Empty, true, out var blockchainType))
            {
                blockchainType = Models.BlockchainType.AccountBased;
            }

            var assetId = symbol.Trim();
            if (existingAssetIds.Contains(assetId))
            {
                logger.LogWarning(
                    "Skipping asset seed with duplicate AssetId {AssetId} for symbol {Symbol}",
                    assetId, symbol);
                continue;
            }

            var asset = new Waterblocks.Api.Models.Asset
            {
                AssetId = assetId,
                Name = seed.Description ?? seed.Name ?? seed.Code ?? assetId,
                Symbol = symbol,
                Decimals = seed.Decimals ?? 0,
                Type = seed.Type,
                BlockchainType = blockchainType,
                ContractAddress = string.IsNullOrWhiteSpace(seed.ContractAddress) ? null : seed.ContractAddress,
                NativeAsset = string.IsNullOrWhiteSpace(seed.NativeAsset) ? null : seed.NativeAsset,
                BaseFee = seed.BaseFee ?? 0,
                FeeAssetId = string.IsNullOrWhiteSpace(seed.FuelAssetId) ? null : seed.FuelAssetId,
                IsCaseSensitive = seed.IsCaseSensitive ?? InferCaseSensitivity(seed),
                IsActive = true,
                CreatedAt = DateTimeOffset.UtcNow,
            };

            db.Assets.Add(asset);
            existingSymbols.Add(symbol);
            existingAssetIds.Add(assetId);
        }

        db.SaveChanges();
    }

    private static bool InferCaseSensitivity(AssetSeed seed)
    {
        if (!string.IsNullOrWhiteSpace(seed.ContractAddress) &&
            seed.ContractAddress.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(seed.NativeAsset) && EvmNativeAssets.Contains(seed.NativeAsset))
        {
            return false;
        }

        return true;
    }
}
