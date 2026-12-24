using Microsoft.EntityFrameworkCore;
using Waterblocks.Api.Dtos.Admin;
using Waterblocks.Api.Infrastructure;
using Waterblocks.Api.Infrastructure.Db;
using Waterblocks.Api.Models;
using Waterblocks.Api.Utils;

namespace Waterblocks.Api.Services.SmartContracts;

/// <summary>
/// Reads and changes the contract catalog: pools, contracts and functions. All workspaces use the same catalog. The
/// contracts and pools that it returns are loaded with their assets and functions, and they are not tracked.
/// </summary>
public interface ISmartContractCatalog
{
    Task<SmartContract?> FindContractAsync(string nativeAssetId, string address);

    /// <summary>
    /// Returns the active asset of a chain whose token contract has the address.
    /// </summary>
    Task<Asset?> FindTokenAsync(string nativeAssetId, string address);

    Task<SmartContract> RequireContractAsync(string contractId);
    Task<SmartContractPool> RequirePoolAsync(string? poolId);
    Task<List<SmartContractPool>> ListPoolsAsync();

    Task<SmartContractPool> CreatePoolAsync(CreateAdminSmartContractPoolRequestDto request);
    Task<SmartContractPool> UpdatePoolAsync(string poolId, UpdateAdminSmartContractPoolRequestDto request);
    Task<SmartContract> CreateContractAsync(CreateAdminSmartContractRequestDto request);
    Task<SmartContract> UpdateContractAsync(string contractId, UpdateAdminSmartContractRequestDto request);
    Task DeleteContractAsync(string contractId);
}

public sealed class SmartContractCatalog : ISmartContractCatalog
{
    private const int MaxNameLength = 100;

    private readonly FireblocksDbContext _context;

    public SmartContractCatalog(FireblocksDbContext context)
    {
        _context = context;
    }

    private IQueryable<SmartContract> Contracts => _context.SmartContracts
        .AsNoTracking()
        .Include(contract => contract.Functions)
        .Include(contract => contract.Pool).ThenInclude(pool => pool.UnderlyingAsset)
        .Include(contract => contract.Pool).ThenInclude(pool => pool.ShareAsset);

    private IQueryable<SmartContractPool> Pools => _context.SmartContractPools
        .AsNoTracking()
        .Include(pool => pool.UnderlyingAsset)
        .Include(pool => pool.ShareAsset)
        .Include(pool => pool.Contracts).ThenInclude(contract => contract.Functions);

    public Task<SmartContract?> FindContractAsync(string nativeAssetId, string address)
    {
        var normalized = EvmAddress.Normalize(address);
        return Contracts.SingleOrDefaultAsync(contract =>
            contract.NativeAssetId == nativeAssetId && contract.Address == normalized);
    }

    public Task<Asset?> FindTokenAsync(string nativeAssetId, string address)
    {
        var normalized = EvmAddress.Normalize(address);
        return _context.Assets
            .AsNoTracking()
            .Where(asset => asset.IsActive &&
                asset.NativeAsset == nativeAssetId &&
                asset.ContractAddress != null &&
                asset.ContractAddress.ToLower() == normalized)
            .OrderBy(asset => asset.AssetId)
            .FirstOrDefaultAsync();
    }

    public async Task<SmartContract> RequireContractAsync(string contractId)
    {
        return await Contracts.SingleOrDefaultAsync(contract => contract.Id == contractId)
            ?? throw ContractNotFound(contractId);
    }

    public async Task<SmartContractPool> RequirePoolAsync(string? poolId)
    {
        return await Pools.SingleOrDefaultAsync(pool => pool.Id == poolId) ?? throw PoolNotFound(poolId);
    }

    public async Task<List<SmartContractPool>> ListPoolsAsync()
    {
        var pools = await Pools.ToListAsync();
        return pools
            .OrderBy(pool => pool.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(pool => pool.Id, StringComparer.Ordinal)
            .ToList();
    }

    public async Task<SmartContractPool> CreatePoolAsync(CreateAdminSmartContractPoolRequestDto request)
    {
        var name = RequireName(request.Name, "INVALID_POOL_NAME");
        var sharePrice = RequireSharePrice(request.SharePrice);
        var underlying = await RequireAssetAsync(request.UnderlyingAssetId, "underlyingAssetId");
        var share = await RequireAssetAsync(request.ShareAssetId, "shareAssetId");
        if (!TryValidateAssets(underlying, share, out var assetError))
        {
            throw AdminOperationException.BadRequest("INVALID_POOL_ASSETS", assetError!);
        }

        var pool = new SmartContractPool
        {
            Name = name,
            UnderlyingAssetId = underlying.AssetId,
            ShareAssetId = share.AssetId,
            SharePrice = sharePrice,
        };
        _context.SmartContractPools.Add(pool);
        await _context.SaveChangesAsync();
        return await RequirePoolAsync(pool.Id);
    }

    public async Task<SmartContractPool> UpdatePoolAsync(string poolId, UpdateAdminSmartContractPoolRequestDto request)
    {
        var pool = await _context.SmartContractPools.SingleOrDefaultAsync(item => item.Id == poolId)
            ?? throw PoolNotFound(poolId);
        if (IsOtherAsset(request.UnderlyingAssetId, pool.UnderlyingAssetId) ||
            IsOtherAsset(request.ShareAssetId, pool.ShareAssetId))
        {
            throw AdminOperationException.BadRequest(
                "POOL_ASSETS_READ_ONLY",
                "The assets of a pool cannot change after its creation. Add a new pool");
        }

        pool.Name = RequireName(request.Name, "INVALID_POOL_NAME");
        pool.SharePrice = RequireSharePrice(request.SharePrice);
        pool.UpdatedAt = DateTimeOffset.UtcNow;
        await _context.SaveChangesAsync();
        return await RequirePoolAsync(poolId);
    }

    public async Task<SmartContract> CreateContractAsync(CreateAdminSmartContractRequestDto request)
    {
        var pool = await RequirePoolAsync(request.PoolId);
        var name = RequireName(request.Name, "INVALID_CONTRACT_NAME");
        var address = request.Address?.Trim();
        if (!EvmAddress.IsValid(address))
        {
            throw AdminOperationException.BadRequest(
                "INVALID_CONTRACT_ADDRESS",
                "address must be 0x and 40 hexadecimal characters");
        }

        var contract = new SmartContract
        {
            Name = name,
            NativeAssetId = pool.UnderlyingAsset.GetNativeAssetId(),
            Address = EvmAddress.Normalize(address!),
            PoolId = pool.Id,
            IsPaused = request.IsPaused,
            Functions = RequireFunctions(request.Functions, pool.UnderlyingAsset),
        };
        if (await _context.SmartContracts.AnyAsync(item =>
            item.NativeAssetId == contract.NativeAssetId && item.Address == contract.Address))
        {
            throw DuplicateAddress(contract);
        }

        _context.SmartContracts.Add(contract);
        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException exception) when (exception.InnerException is Npgsql.PostgresException
        {
            SqlState: Npgsql.PostgresErrorCodes.UniqueViolation,
        })
        {
            throw DuplicateAddress(contract);
        }

        return await RequireContractAsync(contract.Id);
    }

    public async Task<SmartContract> UpdateContractAsync(string contractId, UpdateAdminSmartContractRequestDto request)
    {
        var contract = await _context.SmartContracts
            .Include(item => item.Functions)
            .Include(item => item.Pool).ThenInclude(pool => pool.UnderlyingAsset)
            .SingleOrDefaultAsync(item => item.Id == contractId)
            ?? throw ContractNotFound(contractId);

        contract.Name = RequireName(request.Name, "INVALID_CONTRACT_NAME");
        contract.IsPaused = request.IsPaused;
        contract.UpdatedAt = DateTimeOffset.UtcNow;

        // The rows change in place, so that a kept selector is never removed and added again with the same key.
        var wanted = RequireFunctions(request.Functions, contract.Pool.UnderlyingAsset)
            .ToDictionary(function => function.Selector, StringComparer.Ordinal);
        foreach (var current in contract.Functions.ToList())
        {
            if (wanted.Remove(current.Selector, out var replacement))
            {
                replacement.SmartContractId = contract.Id;
                _context.Entry(current).CurrentValues.SetValues(replacement);
            }
            else
            {
                _context.SmartContractFunctions.Remove(current);
            }
        }

        foreach (var function in wanted.Values)
        {
            contract.Functions.Add(function);
        }

        await _context.SaveChangesAsync();
        return await RequireContractAsync(contractId);
    }

    public async Task DeleteContractAsync(string contractId)
    {
        var contract = await _context.SmartContracts.SingleOrDefaultAsync(item => item.Id == contractId)
            ?? throw ContractNotFound(contractId);
        _context.SmartContracts.Remove(contract);
        await _context.SaveChangesAsync();
    }

    /// <summary>
    /// The rule for the two assets of a pool. The Admin API and the seed use it.
    /// </summary>
    public static bool TryValidateAssets(Asset underlying, Asset share, out string? errorMessage)
    {
        if (underlying.AssetId == share.AssetId)
        {
            errorMessage = "The underlying asset and the share asset must be different";
            return false;
        }

        if (underlying.GetNativeAssetId() != share.GetNativeAssetId())
        {
            errorMessage =
                $"The two assets must have the same native asset, but {underlying.AssetId} has {underlying.GetNativeAssetId()} and {share.AssetId} has {share.GetNativeAssetId()}";
            return false;
        }

        errorMessage = null;
        return true;
    }

    public static bool TryParseSharePrice(string? text, out decimal sharePrice, out string? errorMessage)
    {
        if (!BaseUnits.TryParse(text, DecimalColumnGuard.NumericScale, "sharePrice", out sharePrice, out errorMessage))
        {
            return false;
        }

        if (sharePrice > 0)
        {
            return true;
        }

        errorMessage = "sharePrice must be above 0";
        return false;
    }

    /// <summary>
    /// Returns true when the asset is the native asset of its chain, so that a transaction can send it as its amount.
    /// </summary>
    public static bool IsNative(Asset asset)
    {
        return asset.GetNativeAssetId() == asset.AssetId;
    }

    private static List<SmartContractFunction> RequireFunctions(
        List<AdminSmartContractFunctionDto>? functions,
        Asset underlyingAsset)
    {
        return SmartContractFunctionRules.TryBuildAll(functions, IsNative(underlyingAsset), out var result, out var error)
            ? result
            : throw AdminOperationException.BadRequest("INVALID_CONTRACT_FUNCTION", error!);
    }

    private async Task<Asset> RequireAssetAsync(string? assetId, string fieldName)
    {
        var trimmed = assetId?.Trim();
        var asset = string.IsNullOrEmpty(trimmed) ? null : await _context.Assets.FindAsync(trimmed);
        return asset ?? throw AdminOperationException.NotFound(
            "ASSET_NOT_FOUND",
            string.IsNullOrEmpty(trimmed) ? $"{fieldName} is required" : $"Asset {trimmed} not found");
    }

    private static bool IsOtherAsset(string? requested, string current)
    {
        return !string.IsNullOrWhiteSpace(requested) && requested.Trim() != current;
    }

    private static string RequireName(string? name, string code)
    {
        var trimmed = name?.Trim();
        return string.IsNullOrEmpty(trimmed) || trimmed.Length > MaxNameLength
            ? throw AdminOperationException.BadRequest(code, $"name must have 1 to {MaxNameLength} characters")
            : trimmed;
    }

    private static decimal RequireSharePrice(string? text)
    {
        return TryParseSharePrice(text, out var sharePrice, out var errorMessage)
            ? sharePrice
            : throw AdminOperationException.BadRequest("INVALID_SHARE_PRICE", errorMessage!);
    }

    private static AdminOperationException PoolNotFound(string? poolId)
    {
        return AdminOperationException.NotFound("POOL_NOT_FOUND", $"Pool {poolId} not found");
    }

    private static AdminOperationException ContractNotFound(string contractId)
    {
        return AdminOperationException.NotFound("CONTRACT_NOT_FOUND", $"Contract {contractId} not found");
    }

    private static AdminOperationException DuplicateAddress(SmartContract contract)
    {
        return AdminOperationException.BadRequest(
            "DUPLICATE_CONTRACT_ADDRESS",
            $"The catalog already has contract {contract.Address} on {contract.NativeAssetId}");
    }
}
