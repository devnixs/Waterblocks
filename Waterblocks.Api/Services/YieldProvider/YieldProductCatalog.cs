using Microsoft.EntityFrameworkCore;
using Waterblocks.Api.Dtos.Admin;
using Waterblocks.Api.Infrastructure;
using Waterblocks.Api.Infrastructure.Db;
using Waterblocks.Api.Models;
using Waterblocks.Api.Services.SmartContracts;

namespace Waterblocks.Api.Services.YieldProvider;

/// <summary>
/// Reads and changes the products of the yield provider simulator. All workspaces use the same products. The products that
/// it returns are not tracked, and they are loaded with their pool, its assets, its contracts and their functions.
/// </summary>
public interface IYieldProductCatalog
{
    /// <summary>
    /// Returns all the products, ordered by yield id.
    /// </summary>
    Task<List<YieldProduct>> ListAsync();

    Task<YieldProduct?> FindAsync(string yieldId);
    Task<YieldProduct> RequireAsync(string yieldId);
    Task<YieldProduct> CreateAsync(CreateAdminYieldProductRequestDto request);
    Task<YieldProduct> UpdateAsync(string yieldId, UpdateAdminYieldProductRequestDto request);
    Task DeleteAsync(string yieldId);
}

public sealed class YieldProductCatalog : IYieldProductCatalog
{
    private readonly FireblocksDbContext _context;
    private readonly ISmartContractCatalog _contracts;

    public YieldProductCatalog(FireblocksDbContext context, ISmartContractCatalog contracts)
    {
        _context = context;
        _contracts = contracts;
    }

    private IQueryable<YieldProduct> Products => _context.YieldProducts
        .AsNoTracking()
        .Include(product => product.Pool).ThenInclude(pool => pool.UnderlyingAsset)
        .Include(product => product.Pool).ThenInclude(pool => pool.ShareAsset)
        .Include(product => product.Pool).ThenInclude(pool => pool.Contracts).ThenInclude(contract => contract.Functions)
        .AsSplitQuery();

    public async Task<List<YieldProduct>> ListAsync()
    {
        // The database can have a collation that ignores '-', so the order is made here.
        return (await Products.ToListAsync()).OrderBy(product => product.YieldId, StringComparer.Ordinal).ToList();
    }

    public Task<YieldProduct?> FindAsync(string yieldId)
    {
        return Products.SingleOrDefaultAsync(product => product.YieldId == yieldId);
    }

    public async Task<YieldProduct> RequireAsync(string yieldId)
    {
        return await FindAsync(yieldId) ?? throw ProductNotFound(yieldId);
    }

    public async Task<YieldProduct> CreateAsync(CreateAdminYieldProductRequestDto request)
    {
        var yieldId = YieldProductRules.RequireYieldId(request.YieldId);
        if (await _context.YieldProducts.AnyAsync(product => product.YieldId == yieldId))
        {
            throw DuplicateYieldId(yieldId);
        }

        var product = new YieldProduct { YieldId = yieldId };
        await ApplyAsync(product, request, await _contracts.RequirePoolAsync(request.PoolId));
        _context.YieldProducts.Add(product);
        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException exception) when (exception.InnerException is Npgsql.PostgresException
        {
            SqlState: Npgsql.PostgresErrorCodes.UniqueViolation,
        })
        {
            throw DuplicateYieldId(yieldId);
        }

        return await RequireAsync(yieldId);
    }

    public async Task<YieldProduct> UpdateAsync(string yieldId, UpdateAdminYieldProductRequestDto request)
    {
        var product = await _context.YieldProducts.SingleOrDefaultAsync(item => item.YieldId == yieldId)
            ?? throw ProductNotFound(yieldId);
        await ApplyAsync(product, request, await _contracts.RequirePoolAsync(product.PoolId));
        product.UpdatedAt = DateTimeOffset.UtcNow;
        await _context.SaveChangesAsync();
        return await RequireAsync(yieldId);
    }

    public async Task DeleteAsync(string yieldId)
    {
        if (await _context.YieldProducts.Where(product => product.YieldId == yieldId).ExecuteDeleteAsync() == 0)
        {
            throw ProductNotFound(yieldId);
        }
    }

    private async Task ApplyAsync(YieldProduct product, UpdateAdminYieldProductRequestDto request, SmartContractPool pool)
    {
        product.PoolId = pool.Id;
        YieldProductRules.Apply(
            product,
            request,
            pool,
            await RequireContractAddressAsync(request.Enter, "enter"),
            await RequireContractAddressAsync(request.Exit, "exit"));
    }

    private async Task<string> RequireContractAddressAsync(AdminYieldProductCallRequestDto? request, string direction)
    {
        return string.IsNullOrWhiteSpace(request?.ContractId)
            ? throw AdminOperationException.NotFound("CONTRACT_NOT_FOUND", $"{direction}: contractId is required")
            : (await _contracts.RequireContractAsync(request.ContractId)).Address;
    }

    private static AdminOperationException ProductNotFound(string yieldId)
    {
        return AdminOperationException.NotFound("YIELD_PRODUCT_NOT_FOUND", $"Yield product {yieldId} not found");
    }

    private static AdminOperationException DuplicateYieldId(string yieldId)
    {
        return AdminOperationException.BadRequest("DUPLICATE_YIELD_ID", $"The catalog already has yield product {yieldId}");
    }
}
