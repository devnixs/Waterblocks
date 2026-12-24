using Microsoft.EntityFrameworkCore;
using Waterblocks.Api.Infrastructure.Db;
using Waterblocks.Api.Models;

namespace Waterblocks.Api.Services;

public interface IDatabaseTransactionRunner
{
    Task<T> RunAsync<T>(Func<IServiceProvider, Task<T>> work, CancellationToken cancellationToken = default);
}

/// <summary>
/// Runs work in one database transaction, with a new service scope and database context for each attempt.
/// </summary>
public sealed class DatabaseTransactionRunner : IDatabaseTransactionRunner
{
    private readonly FireblocksDbContext _context;
    private readonly IServiceScopeFactory _scopeFactory;

    public DatabaseTransactionRunner(FireblocksDbContext context, IServiceScopeFactory scopeFactory)
    {
        _context = context;
        _scopeFactory = scopeFactory;
    }

    public Task<T> RunAsync<T>(Func<IServiceProvider, Task<T>> work, CancellationToken cancellationToken = default)
    {
        var strategy = _context.Database.CreateExecutionStrategy();
        return strategy.ExecuteAsync(
            async attemptToken =>
            {
                using var scope = _scopeFactory.CreateScope();
                var database = scope.ServiceProvider.GetRequiredService<FireblocksDbContext>();

                await using var transaction = await database.Database.BeginTransactionAsync(attemptToken);
                var result = await work(scope.ServiceProvider);
                await database.SaveChangesAsync(attemptToken);
                await transaction.CommitAsync(attemptToken);
                return result;
            },
            cancellationToken);
    }
}

public static class RowLocks
{
    /// <summary>
    /// Reads a transaction and holds its row until the database transaction ends.
    /// </summary>
    public static async Task<Transaction?> LockTransactionAsync(
        this FireblocksDbContext database,
        string transactionId,
        CancellationToken cancellationToken = default)
    {
        var rows = await database.Transactions
            .FromSqlInterpolated($"""SELECT * FROM "Transactions" WHERE "Id" = {transactionId} FOR UPDATE""")
            .ToListAsync(cancellationToken);

        return rows.SingleOrDefault();
    }

    /// <summary>
    /// Holds the wallet rows of a vault, so that parallel changes read current balances.
    /// </summary>
    public static Task LockVaultWalletsAsync(
        this FireblocksDbContext database,
        string vaultAccountId,
        CancellationToken cancellationToken = default)
    {
        return database.Wallets
            .FromSqlInterpolated($"""SELECT * FROM "Wallets" WHERE "VaultAccountId" = {vaultAccountId} ORDER BY "Id" FOR UPDATE""")
            .ToListAsync(cancellationToken);
    }
}
