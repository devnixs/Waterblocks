using Waterblocks.Api.Infrastructure.Db;
using Waterblocks.Api.Models;

namespace Waterblocks.Api.Services;

/// <summary>
/// The services of one database transaction for a collateral change.
/// </summary>
public sealed class CollateralUnitOfWork
{
    public CollateralUnitOfWork(
        FireblocksDbContext database,
        IBalanceService balance,
        ITransactionFactory transactions,
        IExchangeCollateralLedger ledger)
    {
        Database = database;
        Balance = balance;
        Transactions = transactions;
        Ledger = ledger;
    }

    public FireblocksDbContext Database { get; }
    public IBalanceService Balance { get; }
    public ITransactionFactory Transactions { get; }
    public IExchangeCollateralLedger Ledger { get; }

    /// <summary>
    /// Reads a transaction and holds its row until the database transaction ends.
    /// </summary>
    public Task<Transaction?> LockTransactionAsync(string transactionId, CancellationToken cancellationToken = default)
    {
        return Database.LockTransactionAsync(transactionId, cancellationToken);
    }

    /// <summary>
    /// Holds the wallet rows of a vault, so that parallel collateral changes read current balances.
    /// </summary>
    public Task LockVaultWalletsAsync(string vaultAccountId, CancellationToken cancellationToken = default)
    {
        return Database.LockVaultWalletsAsync(vaultAccountId, cancellationToken);
    }
}

public interface ICollateralTransactionRunner
{
    Task<T> RunAsync<T>(Func<CollateralUnitOfWork, Task<T>> work, CancellationToken cancellationToken = default);
}

/// <summary>
/// Runs collateral work in one database transaction, with a new database context for each attempt.
/// </summary>
public sealed class CollateralTransactionRunner : ICollateralTransactionRunner
{
    private readonly IDatabaseTransactionRunner _runner;

    public CollateralTransactionRunner(IDatabaseTransactionRunner runner)
    {
        _runner = runner;
    }

    public Task<T> RunAsync<T>(Func<CollateralUnitOfWork, Task<T>> work, CancellationToken cancellationToken = default)
    {
        return _runner.RunAsync(
            services => work(new CollateralUnitOfWork(
                services.GetRequiredService<FireblocksDbContext>(),
                services.GetRequiredService<IBalanceService>(),
                services.GetRequiredService<ITransactionFactory>(),
                services.GetRequiredService<IExchangeCollateralLedger>())),
            cancellationToken);
    }
}
