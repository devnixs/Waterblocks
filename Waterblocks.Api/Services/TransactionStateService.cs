using Waterblocks.Api.Infrastructure.Db;
using Waterblocks.Api.Models;
using Waterblocks.Api.Services.SmartContracts;

namespace Waterblocks.Api.Services;

public sealed record TransactionStateRequest(
    TransactionState NewState,
    string? SubStatus = null,
    string? FailureReason = null);

public sealed record TransactionStateChange(
    bool Success,
    Transaction? Transaction,
    string? ErrorMessage,
    string? ErrorCode)
{
    public static TransactionStateChange Changed(Transaction transaction)
    {
        return new TransactionStateChange(true, transaction, null, null);
    }

    public static TransactionStateChange Failure(string message, string code)
    {
        return new TransactionStateChange(false, null, message, code);
    }
}

/// <summary>
/// The shared path for a state change and its balance effects.
/// </summary>
public interface ITransactionStateService
{
    Task<TransactionStateChange> ChangeAsync(
        Transaction transaction,
        TransactionStateRequest request,
        CancellationToken cancellationToken = default);

    Task<TransactionStateChange> ApplyCollateralChangeAsync(
        CollateralUnitOfWork unitOfWork,
        Transaction transaction,
        TransactionStateRequest request);
}

public sealed class TransactionStateService : ITransactionStateService
{
    private readonly FireblocksDbContext _context;
    private readonly IBalanceService _balanceService;
    private readonly ICollateralTransactionRunner _collateralRunner;
    private readonly IDatabaseTransactionRunner _transactionRunner;
    private readonly TransactionStateMachine _stateMachine;

    public TransactionStateService(
        FireblocksDbContext context,
        IBalanceService balanceService,
        ICollateralTransactionRunner collateralRunner,
        IDatabaseTransactionRunner transactionRunner,
        TransactionStateMachine stateMachine)
    {
        _context = context;
        _balanceService = balanceService;
        _collateralRunner = collateralRunner;
        _transactionRunner = transactionRunner;
        _stateMachine = stateMachine;
    }

    public Task<TransactionStateChange> ChangeAsync(
        Transaction transaction,
        TransactionStateRequest request,
        CancellationToken cancellationToken = default)
    {
        if (transaction.IsContractCall)
        {
            return ChangeContractCallAsync(transaction.Id, request, cancellationToken);
        }

        return transaction.IsCollateralTransfer
            ? ChangeCollateralTransferAsync(transaction.Id, request, cancellationToken)
            : ChangeStandardTransactionAsync(transaction, request, cancellationToken);
    }

    public async Task<TransactionStateChange> ApplyCollateralChangeAsync(
        CollateralUnitOfWork unitOfWork,
        Transaction transaction,
        TransactionStateRequest request)
    {
        var newState = request.NewState;
        if (transaction.State == newState)
        {
            return TransactionStateChange.Changed(transaction);
        }

        if (!_stateMachine.CanTransition(transaction.State, newState))
        {
            return TransactionStateChange.Failure(
                $"Invalid transition from {transaction.State} to {newState}",
                "INVALID_STATE_TRANSITION");
        }

        if (!newState.IsFailure() && transaction.IsWaitingForExchangeApproval)
        {
            return TransactionStateChange.Failure(
                "The removal is waiting for the approval of the exchange",
                "EXCHANGE_APPROVAL_PENDING");
        }

        CountConfirmation(transaction, newState);

        if (newState.IsFailure() || newState == TransactionState.COMPLETED)
        {
            await unitOfWork.LockVaultWalletsAsync(transaction.VaultAccountId);
        }

        await ApplyBalanceEffectsAsync(unitOfWork.Balance, transaction, newState);
        ApplyState(transaction, request);
        return TransactionStateChange.Changed(transaction);
    }

    private async Task<TransactionStateChange> ChangeStandardTransactionAsync(
        Transaction transaction,
        TransactionStateRequest request,
        CancellationToken cancellationToken)
    {
        _stateMachine.ValidateTransition(transaction.State, request.NewState);
        await ApplyBalanceEffectsAsync(_balanceService, transaction, request.NewState);
        ApplyState(transaction, request);
        await _context.SaveChangesAsync(cancellationToken);
        return TransactionStateChange.Changed(transaction);
    }

    private Task<TransactionStateChange> ChangeCollateralTransferAsync(
        string transactionId,
        TransactionStateRequest request,
        CancellationToken cancellationToken)
    {
        return _collateralRunner.RunAsync(
            async unitOfWork =>
            {
                var transaction = await unitOfWork.LockTransactionAsync(transactionId, cancellationToken)
                    ?? throw new KeyNotFoundException($"Transaction {transactionId} not found");
                return await ApplyCollateralChangeAsync(unitOfWork, transaction, request);
            },
            cancellationToken);
    }

    /// <summary>
    /// Changes the state of a contract call in one database transaction that holds its row, so that the call runs one time.
    /// COMPLETED runs the call. When the call fails, the state goes to FAILED instead.
    /// </summary>
    private Task<TransactionStateChange> ChangeContractCallAsync(
        string transactionId,
        TransactionStateRequest request,
        CancellationToken cancellationToken)
    {
        return _transactionRunner.RunAsync(
            async services =>
            {
                var database = services.GetRequiredService<FireblocksDbContext>();
                var transaction = await database.LockTransactionAsync(transactionId, cancellationToken)
                    ?? throw new KeyNotFoundException($"Transaction {transactionId} not found");
                if (transaction.State == request.NewState)
                {
                    return TransactionStateChange.Changed(transaction);
                }

                if (!_stateMachine.CanTransition(transaction.State, request.NewState))
                {
                    return TransactionStateChange.Failure(
                        $"Invalid transition from {transaction.State} to {request.NewState}",
                        "INVALID_STATE_TRANSITION");
                }

                CountConfirmation(transaction, request.NewState);
                var applied = request;
                if (request.NewState.IsTerminal())
                {
                    await database.LockVaultWalletsAsync(transaction.VaultAccountId, cancellationToken);
                }

                if (request.NewState == TransactionState.COMPLETED)
                {
                    var outcome = await services.GetRequiredService<IContractCallExecutor>().ExecuteAsync(transaction);
                    transaction.NetworkRecords = outcome.NetworkRecords;
                    if (!outcome.Success)
                    {
                        applied = new TransactionStateRequest(TransactionState.FAILED, outcome.SubStatus, outcome.FailureReason);
                    }
                }

                await ApplyBalanceEffectsAsync(services.GetRequiredService<IBalanceService>(), transaction, applied.NewState);
                ApplyState(transaction, applied);
                return TransactionStateChange.Changed(transaction);
            },
            cancellationToken);
    }

    private static void CountConfirmation(Transaction transaction, TransactionState newState)
    {
        if (newState == TransactionState.CONFIRMING)
        {
            transaction.Confirmations = Math.Max(transaction.Confirmations + 1, 1);
        }
    }

    private static async Task ApplyBalanceEffectsAsync(
        IBalanceService balanceService,
        Transaction transaction,
        TransactionState newState)
    {
        if (newState.IsFailure())
        {
            await balanceService.RollbackTransactionAsync(transaction);
        }

        if (newState == TransactionState.COMPLETED)
        {
            if (transaction.Confirmations == 0)
            {
                transaction.Confirmations = 6;
            }

            await balanceService.CompleteTransactionAsync(transaction);
        }
    }

    private static void ApplyState(Transaction transaction, TransactionStateRequest request)
    {
        transaction.TransitionTo(request.NewState);
        if (request.SubStatus != null)
        {
            transaction.SubStatus = request.SubStatus;
        }

        if (request.FailureReason != null)
        {
            transaction.FailureReason = request.FailureReason;
        }
    }
}
