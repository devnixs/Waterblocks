using Microsoft.EntityFrameworkCore;
using Waterblocks.Api.Dtos.Admin;
using Waterblocks.Api.Infrastructure;
using Waterblocks.Api.Infrastructure.Db;
using Waterblocks.Api.Models;

namespace Waterblocks.Api.Services.YieldProvider;

/// <summary>
/// Reads and changes the simulated faults. Each fault belongs to one product and one workspace.
/// </summary>
public interface IYieldProviderFaultService
{
    Task<Dictionary<string, YieldProviderFault>> ListAsync(string workspaceId);
    Task SetAsync(string workspaceId, string yieldId, SetAdminYieldProviderFaultRequestDto request);
    Task RemoveAsync(string workspaceId, string yieldId);

    /// <summary>
    /// Returns the fault of an enter or exit call, and counts the call. The fault is removed with its last call.
    /// </summary>
    Task<YieldProviderFault?> UseAsync(string workspaceId, string yieldId);
}

public sealed class YieldProviderFaultService : IYieldProviderFaultService
{
    private const int MaxDelaySeconds = 60;

    private readonly FireblocksDbContext _context;
    private readonly IDatabaseTransactionRunner _runner;

    public YieldProviderFaultService(FireblocksDbContext context, IDatabaseTransactionRunner runner)
    {
        _context = context;
        _runner = runner;
    }

    public Task<Dictionary<string, YieldProviderFault>> ListAsync(string workspaceId)
    {
        return _context.YieldProviderFaults
            .AsNoTracking()
            .Where(fault => fault.WorkspaceId == workspaceId)
            .ToDictionaryAsync(fault => fault.YieldId);
    }

    public async Task SetAsync(string workspaceId, string yieldId, SetAdminYieldProviderFaultRequestDto request)
    {
        await RequireProductAsync(yieldId);
        if (!Enum.GetNames<YieldProviderFaultKind>().Contains(request.Kind, StringComparer.Ordinal))
        {
            throw InvalidFault($"kind must be one of {string.Join(", ", Enum.GetNames<YieldProviderFaultKind>())}");
        }

        var isSlow = request.Kind == nameof(YieldProviderFaultKind.SLOW);
        if (isSlow && !IsWholeNumber(request.DelaySeconds, MaxDelaySeconds))
        {
            throw InvalidFault($"delaySeconds must be a whole number from 1 to {MaxDelaySeconds} for SLOW");
        }

        if (!isSlow && request.DelaySeconds != null)
        {
            throw InvalidFault("Only SLOW has delaySeconds");
        }

        if (request.RemainingCalls != null && !IsWholeNumber(request.RemainingCalls, int.MaxValue))
        {
            throw InvalidFault("remainingCalls must be a whole number of 1 or more, or null for no limit");
        }

        var delaySeconds = (int?)request.DelaySeconds;
        var remainingCalls = (int?)request.RemainingCalls;
        var updatedAt = DateTimeOffset.UtcNow;
        await _context.Database.ExecuteSqlAsync($"""
            INSERT INTO "YieldProviderFaults" ("WorkspaceId", "YieldId", "Kind", "DelaySeconds", "RemainingCalls", "UpdatedAt")
            VALUES ({workspaceId}, {yieldId}, {request.Kind}, {delaySeconds}, {remainingCalls}, {updatedAt})
            ON CONFLICT ("WorkspaceId", "YieldId") DO UPDATE
            SET "Kind" = EXCLUDED."Kind", "DelaySeconds" = EXCLUDED."DelaySeconds",
                "RemainingCalls" = EXCLUDED."RemainingCalls", "UpdatedAt" = EXCLUDED."UpdatedAt"
            """);
    }

    public async Task RemoveAsync(string workspaceId, string yieldId)
    {
        await RequireProductAsync(yieldId);
        await _context.YieldProviderFaults
            .Where(fault => fault.WorkspaceId == workspaceId && fault.YieldId == yieldId)
            .ExecuteDeleteAsync();
    }

    public async Task<YieldProviderFault?> UseAsync(string workspaceId, string yieldId)
    {
        if (!await _context.YieldProviderFaults.AnyAsync(fault => fault.WorkspaceId == workspaceId && fault.YieldId == yieldId))
        {
            return null;
        }

        // The row lock counts parallel calls one by one.
        return await _runner.RunAsync(async services =>
        {
            var database = services.GetRequiredService<FireblocksDbContext>();
            var rows = await database.YieldProviderFaults
                .FromSqlInterpolated($"""SELECT * FROM "YieldProviderFaults" WHERE "WorkspaceId" = {workspaceId} AND "YieldId" = {yieldId} FOR UPDATE""")
                .ToListAsync();
            var fault = rows.SingleOrDefault();
            if (fault?.RemainingCalls == 1)
            {
                database.YieldProviderFaults.Remove(fault);
            }
            else if (fault?.RemainingCalls != null)
            {
                fault.RemainingCalls--;
            }

            return fault;
        });
    }

    private async Task RequireProductAsync(string yieldId)
    {
        if (!await _context.YieldProducts.AnyAsync(product => product.YieldId == yieldId))
        {
            throw AdminOperationException.NotFound("YIELD_PRODUCT_NOT_FOUND", $"Yield product {yieldId} not found");
        }
    }

    private static bool IsWholeNumber(decimal? value, int maximum)
    {
        return value >= 1 && value <= maximum && value == decimal.Truncate(value.Value);
    }

    private static AdminOperationException InvalidFault(string message)
    {
        return AdminOperationException.BadRequest("INVALID_FAULT", message);
    }
}
