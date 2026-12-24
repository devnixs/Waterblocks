using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.SignalR;
using Waterblocks.Api.Infrastructure.Db;
using Waterblocks.Api.Models;
using Waterblocks.Api.Hubs;
using Waterblocks.Api.Utils;

namespace Waterblocks.Api.Services;

public class AutoTransitionService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<AutoTransitionService> _logger;
    private readonly IHubContext<AdminHub> _hub;
    private readonly TransactionStateMachine _stateMachine;

    public AutoTransitionService(
        IServiceScopeFactory scopeFactory,
        ILogger<AutoTransitionService> logger,
        IHubContext<AdminHub> hub,
        TransactionStateMachine stateMachine)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _hub = hub;
        _stateMachine = stateMachine;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<FireblocksDbContext>();
                var transactionView = scope.ServiceProvider.GetRequiredService<ITransactionViewService>();

                var enabledWorkspaceIds = await db.Workspaces
                    .AsNoTracking()
                    .Where(w => !w.IsDeleted && w.AutoTransitionEnabled)
                    .Select(w => w.Id)
                    .ToListAsync(stoppingToken);

                if (enabledWorkspaceIds.Count == 0)
                {
                    await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
                    continue;
                }

                var transactions = await db.Transactions
                    .AsNoTracking()
                    .Where(t => _stateMachine.NonTerminalStates.Contains(t.State)
                        && t.WorkspaceId != null
                        && enabledWorkspaceIds.Contains(t.WorkspaceId))
                    .OrderBy(t => t.CreatedAt)
                    .Select(t => t.Id)
                    .ToListAsync(stoppingToken);

                if (transactions.Count == 0)
                {
                    await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
                    continue;
                }

                var updated = new List<Transaction>();
                foreach (var transactionId in transactions)
                {
                    var advanced = await AdvanceTransactionAsync(transactionId, stoppingToken);
                    if (advanced != null)
                    {
                        updated.Add(advanced);
                    }
                }

                if (updated.Count > 0)
                {
                    var allWorkspaceIds = await db.Workspaces
                        .AsNoTracking()
                        .Where(workspace => !workspace.IsDeleted)
                        .Select(workspace => workspace.Id)
                        .ToListAsync(stoppingToken);

                    var addressLookup = await transactionView.BuildAddressOwnershipLookupAsync(updated, allWorkspaceIds);
                    var notifiedWorkspaces = new HashSet<string>(StringComparer.Ordinal);

                    foreach (var tx in updated)
                    {
                        var recipientWorkspaceIds = GetRecipientWorkspaceIds(tx, addressLookup);
                        foreach (var workspaceId in recipientWorkspaceIds)
                        {
                            notifiedWorkspaces.Add(workspaceId);

                            await _hub.Clients.Group(workspaceId).SendAsync(
                                "transactionUpserted",
                                transactionView.MapToAdminDto(tx, addressLookup, workspaceId),
                                stoppingToken);
                        }
                    }

                    foreach (var workspaceId in notifiedWorkspaces)
                    {
                        await _hub.Clients.Group(workspaceId).SendAsync("transactionsUpdated", cancellationToken: stoppingToken);
                        await _hub.Clients.Group(workspaceId).SendAsync("vaultsUpdated", cancellationToken: stoppingToken);
                    }

                    await _hub.Clients.Group(AdminHub.PendingTransactionsGroup)
                        .SendAsync("pendingTransactionsUpdated", cancellationToken: stoppingToken);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Auto-transition loop failed");
            }

            await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
        }
    }

    /// <summary>
    /// Moves one transaction to its next state in its own service scope. An error of this transaction changes nothing and
    /// does not stop the others.
    /// </summary>
    private async Task<Transaction?> AdvanceTransactionAsync(string transactionId, CancellationToken stoppingToken)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<FireblocksDbContext>();
            var transactionState = scope.ServiceProvider.GetRequiredService<ITransactionStateService>();

            var tx = await db.Transactions.FindAsync([transactionId], stoppingToken);
            var next = tx == null ? null : _stateMachine.GetNextAutoState(tx.State);
            if (tx == null || next == null || !_stateMachine.CanTransition(tx.State, next.Value) ||
                (tx.IsCollateralTransfer && tx.IsWaitingForExchangeApproval))
            {
                return null;
            }

            // These two kinds change in a database transaction that holds their row.
            if (!tx.IsCollateralTransfer && !tx.IsContractCall)
            {
                if (next == TransactionState.BROADCASTING && string.IsNullOrEmpty(tx.Hash))
                {
                    var asset = await db.Assets.FindAsync([tx.AssetId], stoppingToken);
                    if (asset == null)
                    {
                        _logger.LogWarning("Asset {AssetId} not found for transaction {TxId}, skipping hash generation", tx.AssetId, tx.Id);
                        return null;
                    }

                    tx.Hash = TransactionHashGenerator.Generate(tx.AssetId, asset.BlockchainType);
                }

                if (next == TransactionState.CONFIRMING)
                {
                    tx.Confirmations = Math.Max(tx.Confirmations + 1, 1);
                }
            }

            var change = await transactionState.ChangeAsync(tx, new TransactionStateRequest(next.Value), stoppingToken);
            return change.Success ? change.Transaction : null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Auto-transition failed for transaction {TxId}", transactionId);
            return null;
        }
    }

    private static IReadOnlyCollection<string> GetRecipientWorkspaceIds(
        Transaction transaction,
        IReadOnlyDictionary<string, AddressOwnership> addressLookup)
    {
        var recipients = new HashSet<string>(StringComparer.Ordinal);
        var sourceOwnership = ResolveOwnership(addressLookup, transaction.AssetId, transaction.SourceAddress);
        var destinationOwnership = ResolveOwnership(addressLookup, transaction.AssetId, transaction.DestinationAddress);

        if (!string.IsNullOrWhiteSpace(transaction.WorkspaceId))
        {
            recipients.Add(transaction.WorkspaceId);
        }

        if (!string.IsNullOrWhiteSpace(sourceOwnership?.WorkspaceId))
        {
            recipients.Add(sourceOwnership.WorkspaceId);
        }

        if (!string.IsNullOrWhiteSpace(destinationOwnership?.WorkspaceId))
        {
            recipients.Add(destinationOwnership.WorkspaceId);
        }

        return recipients;
    }

    private static AddressOwnership? ResolveOwnership(
        IReadOnlyDictionary<string, AddressOwnership> addressLookup,
        string assetId,
        string? address)
    {
        if (string.IsNullOrWhiteSpace(address))
        {
            return null;
        }

        if (addressLookup.TryGetValue(AddressComparison.BuildAssetAddressKey(assetId, address, isCaseSensitive: true), out var ownership))
        {
            return ownership;
        }

        return addressLookup.TryGetValue(
            AddressComparison.BuildAssetAddressKey(assetId, address, isCaseSensitive: false),
            out var caseInsensitiveOwnership)
            ? caseInsensitiveOwnership
            : null;
    }

}


