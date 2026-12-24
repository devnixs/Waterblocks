using Microsoft.EntityFrameworkCore;
using Waterblocks.Api.Infrastructure.Db;
using Waterblocks.Api.Models;
using Waterblocks.Api.Utils;

namespace Waterblocks.Api.Services;

public interface IBalanceService
{
    /// <summary>
    /// Validates and reserves funds for an outgoing transaction.
    /// Updates the Pending amount for the source wallet.
    /// Also reserves fee in the appropriate wallet (same or different for ERC20).
    /// </summary>
    Task<BalanceResult> ReserveFundsAsync(Transaction transaction);

    /// <summary>
    /// Completes a transaction by updating balances.
    /// Source wallet: Balance -= amount, Pending -= amount
    /// Fee wallet: Balance -= fee, Pending -= fee (may be same as source)
    /// Destination wallet (if internal): Balance += amount
    /// </summary>
    Task CompleteTransactionAsync(Transaction transaction);

    /// <summary>
    /// Rolls back a failed/cancelled transaction.
    /// Releases the reserved funds and fees from Pending.
    /// </summary>
    Task RollbackTransactionAsync(Transaction transaction);

    /// <summary>
    /// Credits funds for an incoming transaction (from external source).
    /// Destination wallet: Balance += amount
    /// </summary>
    Task CreditIncomingAsync(Transaction transaction);

    /// <summary>
    /// Returns the balance of one asset of a vault. A vault with no wallet for the asset has 0.
    /// </summary>
    Task<VaultBalance> GetVaultBalanceAsync(string vaultAccountId, string assetId);

    /// <summary>
    /// Debits an asset that a contract takes from a vault. The amount is not reserved before.
    /// </summary>
    Task DebitVaultAsync(string vaultAccountId, string assetId, decimal amount);

    /// <summary>
    /// Credits an asset that a contract gives to a vault. A missing wallet is created with the chain address of the vault.
    /// </summary>
    Task CreditVaultAsync(string vaultAccountId, string assetId, decimal amount);
}

/// <summary>
/// The balance of one asset of a vault. Available is the balance without the reserved funds.
/// </summary>
public readonly record struct VaultBalance(decimal Balance, decimal Available);

public class BalanceResult
{
    public bool Success { get; init; }
    public string? ErrorMessage { get; init; }
    public string? ErrorCode { get; init; }

    public static BalanceResult Ok() => new() { Success = true };
    public static BalanceResult Fail(string message, string code) => new()
    {
        Success = false,
        ErrorMessage = message,
        ErrorCode = code,
    };
}

public class BalanceService : IBalanceService
{
    private readonly FireblocksDbContext _context;
    private readonly ILogger<BalanceService> _logger;
    private readonly IWalletAddressService _walletAddressService;
    private readonly IExchangeCollateralLedger _collateralLedger;

    public BalanceService(
        FireblocksDbContext context,
        ILogger<BalanceService> logger,
        IWalletAddressService walletAddressService,
        IExchangeCollateralLedger collateralLedger)
    {
        _context = context;
        _logger = logger;
        _walletAddressService = walletAddressService;
        _collateralLedger = collateralLedger;
    }

    public async Task<BalanceResult> ReserveFundsAsync(Transaction transaction)
    {
        if (transaction.CollateralDirection == CollateralDirection.REMOVE)
        {
            if (await _collateralLedger.TryLockRemovalAsync(transaction))
            {
                return BalanceResult.Ok();
            }

            var free = await _collateralLedger.GetFreeCollateralAsync(transaction);
            return BalanceResult.Fail(CollateralNotFreeMessage(transaction, free), "COLLATERAL_NOT_AVAILABLE");
        }

        // Address-based lookup - no workspace filter needed since addresses are globally unique
        var sourceWallet = await GetWalletByAddressAsync(
            transaction.SourceAddress,
            transaction.AssetId);

        if (sourceWallet == null)
        {
            return BalanceResult.Ok();
        }

        var sourceVaultId = sourceWallet.VaultAccountId;

        // Check if fee is paid in a different asset
        var feeCurrency = transaction.FeeCurrency ?? transaction.AssetId;
        var feeAmount = transaction.NetworkFee;
        var hasSeparateFeeWallet = feeCurrency != transaction.AssetId;
        Wallet? feeWallet = null;

        if (hasSeparateFeeWallet && feeAmount > 0)
        {
            feeWallet = await GetOrCreateWalletAsync(
                sourceVaultId,
                feeCurrency);

            if (feeWallet == null)
            {
                return BalanceResult.Fail(
                    $"Fee wallet ({feeCurrency}) not found for vault {sourceVaultId}",
                    "FEE_WALLET_NOT_FOUND");
            }

            // Check fee wallet balance
            var availableFeeBalance = feeWallet.Balance - feeWallet.Pending;
            if (availableFeeBalance < feeAmount)
            {
                _logger.LogWarning(
                    "Insufficient {FeeCurrency} balance for fee: available {Available}, required {Fee}",
                    feeCurrency, availableFeeBalance, feeAmount);

                return BalanceResult.Fail(
                $"Insufficient {feeCurrency} for fee. Available: {availableFeeBalance:G29}, Required: {feeAmount:G29}",
                "INSUFFICIENT_FEE_BALANCE");
        }
        }

        // Calculate total amount to reserve from source wallet
        // If fee is in same asset, include fee in the reservation
        var amountToReserve = hasSeparateFeeWallet ? transaction.Amount : transaction.Amount + feeAmount;
        var availableBalance = sourceWallet.Balance - sourceWallet.Pending;

        if (availableBalance < amountToReserve)
        {
            _logger.LogWarning(
            "Insufficient balance for transaction {TxId}: available {Available}, requested {Amount}",
            transaction.Id, availableBalance, amountToReserve);

            return BalanceResult.Fail(
                $"Insufficient balance. Available: {availableBalance:G29}, Requested: {amountToReserve:G29}",
                "INSUFFICIENT_BALANCE");
        }

        // Reserve the transfer amount
        var newSourcePending = sourceWallet.Pending + transaction.Amount;
        DecimalColumnGuard.EnsureNumeric36Scale18(newSourcePending, $"Pending balance for wallet {sourceWallet.Id}");
        sourceWallet.Pending = newSourcePending;
        sourceWallet.UpdatedAt = DateTimeOffset.UtcNow;

        _logger.LogInformation(
            "Reserved {Amount} {AssetId} for transaction {TxId}. New pending: {Pending}",
            transaction.Amount, transaction.AssetId, transaction.Id, sourceWallet.Pending);

        // Reserve fee separately if in different wallet
        if (hasSeparateFeeWallet && feeWallet != null && feeAmount > 0)
        {
            var newFeePending = feeWallet.Pending + feeAmount;
            DecimalColumnGuard.EnsureNumeric36Scale18(newFeePending, $"Pending fee balance for wallet {feeWallet.Id}");
            feeWallet.Pending = newFeePending;
            feeWallet.UpdatedAt = DateTimeOffset.UtcNow;

            _logger.LogInformation(
                "Reserved {Fee} {FeeCurrency} for fee on transaction {TxId}. New pending: {Pending}",
                feeAmount, feeCurrency, transaction.Id, feeWallet.Pending);
        }
        else if (!hasSeparateFeeWallet && feeAmount > 0)
        {
            // Fee is in same asset, add to pending
            newSourcePending = sourceWallet.Pending + feeAmount;
            DecimalColumnGuard.EnsureNumeric36Scale18(newSourcePending, $"Pending balance for wallet {sourceWallet.Id}");
            sourceWallet.Pending = newSourcePending;

            _logger.LogInformation(
                "Reserved {Fee} {AssetId} for fee on transaction {TxId}. Total pending: {Pending}",
                feeAmount, transaction.AssetId, transaction.Id, sourceWallet.Pending);
        }

        return BalanceResult.Ok();
    }

    private static string CollateralNotFreeMessage(Transaction transaction, decimal free)
    {
        var assetId = transaction.AssetId;
        var needed = $"{AmountText.Format(transaction.CollateralOutflow)} {assetId}";
        var freeAmount = $"{AmountText.Format(Math.Max(free, 0m))} {assetId}";
        if (transaction.TreatAsGrossAmount)
        {
            return $"The removal needs {needed} from the collateral account, but only {freeAmount} is free.";
        }

        var amount = $"{AmountText.Format(transaction.Amount)} {assetId}";
        var fee = $"{AmountText.Format(transaction.NetworkFee)} {assetId}";
        return $"The removal needs {needed} from the collateral account ({amount} plus the {fee} network fee), but only {freeAmount} is free.";
    }

    public async Task CompleteTransactionAsync(Transaction transaction)
    {
        if (transaction.CollateralDirection == CollateralDirection.REMOVE)
        {
            await _collateralLedger.SettleRemovalAsync(transaction);
        }
        else
        {
            await DebitSourceWalletAsync(transaction);
        }

        if (transaction.CollateralDirection == CollateralDirection.ADD)
        {
            await _collateralLedger.SettleAddAsync(transaction);
        }
        else if (!transaction.IsContractCall)
        {
            await CreditDestinationWalletAsync(transaction);
        }
    }

    private async Task DebitSourceWalletAsync(Transaction transaction)
    {
        var feeCurrency = transaction.FeeCurrency ?? transaction.AssetId;
        var feeAmount = transaction.NetworkFee;
        var hasSeparateFeeWallet = feeCurrency != transaction.AssetId;

        // Address-based lookup - no workspace filter needed since addresses are globally unique
        var sourceWallet = await GetWalletByAddressAsync(
            transaction.SourceAddress,
            transaction.AssetId);

        if (sourceWallet != null)
        {
            var sourceVaultId = sourceWallet.VaultAccountId;

            var newSourceBalance = sourceWallet.Balance - transaction.Amount;
            var newSourcePending = sourceWallet.Pending - transaction.Amount;
            DecimalColumnGuard.EnsureNumeric36Scale18(newSourceBalance, $"Balance for wallet {sourceWallet.Id}");
            DecimalColumnGuard.EnsureNumeric36Scale18(newSourcePending, $"Pending balance for wallet {sourceWallet.Id}");
            sourceWallet.Balance = newSourceBalance;
            sourceWallet.Pending = newSourcePending;
            sourceWallet.UpdatedAt = DateTimeOffset.UtcNow;

            _logger.LogInformation(
                "Deducted {Amount} {AssetId} from vault {VaultId}. New balance: {Balance}",
                transaction.Amount, transaction.AssetId, sourceVaultId, sourceWallet.Balance);

            if (!hasSeparateFeeWallet && feeAmount > 0)
            {
                newSourceBalance = sourceWallet.Balance - feeAmount;
                newSourcePending = sourceWallet.Pending - feeAmount;
                DecimalColumnGuard.EnsureNumeric36Scale18(newSourceBalance, $"Balance for wallet {sourceWallet.Id}");
                DecimalColumnGuard.EnsureNumeric36Scale18(newSourcePending, $"Pending balance for wallet {sourceWallet.Id}");
                sourceWallet.Balance = newSourceBalance;
                sourceWallet.Pending = newSourcePending;

                _logger.LogInformation(
                    "Deducted fee {Fee} {AssetId} from vault {VaultId}. New balance: {Balance}",
                    feeAmount, transaction.AssetId, sourceVaultId, sourceWallet.Balance);
            }

            if (hasSeparateFeeWallet && feeAmount > 0)
            {
                var feeWallet = await GetWalletAsync(
                    sourceVaultId,
                    feeCurrency);

                if (feeWallet != null)
                {
                    var newFeeBalance = feeWallet.Balance - feeAmount;
                    var newFeePending = feeWallet.Pending - feeAmount;
                    DecimalColumnGuard.EnsureNumeric36Scale18(newFeeBalance, $"Balance for wallet {feeWallet.Id}");
                    DecimalColumnGuard.EnsureNumeric36Scale18(newFeePending, $"Pending balance for wallet {feeWallet.Id}");
                    feeWallet.Balance = newFeeBalance;
                    feeWallet.Pending = newFeePending;
                    feeWallet.UpdatedAt = DateTimeOffset.UtcNow;

                    _logger.LogInformation(
                        "Deducted fee {Fee} {FeeCurrency} from vault {VaultId}. New balance: {Balance}",
                        feeAmount, feeCurrency, sourceVaultId, feeWallet.Balance);
                }
            }
        }
    }

    private async Task CreditDestinationWalletAsync(Transaction transaction)
    {
        // Credit destination wallet (may be in different workspace for cross-workspace transactions)
        var destinationWallet = await GetOrCreateWalletByDestinationAddressAsync(
            transaction.DestinationAddress,
            transaction.AssetId);

        if (destinationWallet != null)
        {
            var newDestinationBalance = destinationWallet.Balance + transaction.Amount;
            DecimalColumnGuard.EnsureNumeric36Scale18(newDestinationBalance, $"Balance for wallet {destinationWallet.Id}");
            destinationWallet.Balance = newDestinationBalance;
            destinationWallet.UpdatedAt = DateTimeOffset.UtcNow;

            _logger.LogInformation(
                "Credited {Amount} {AssetId} to vault {VaultId}. New balance: {Balance}",
                transaction.Amount, transaction.AssetId, destinationWallet.VaultAccountId, destinationWallet.Balance);
        }
    }

    public async Task RollbackTransactionAsync(Transaction transaction)
    {
        if (transaction.CollateralDirection == CollateralDirection.REMOVE)
        {
            await _collateralLedger.ReleaseRemovalAsync(transaction);
            return;
        }

        var feeCurrency = transaction.FeeCurrency ?? transaction.AssetId;
        var feeAmount = transaction.NetworkFee;
        var hasSeparateFeeWallet = feeCurrency != transaction.AssetId;

        // Address-based lookup - no workspace filter needed since addresses are globally unique
        var wallet = await GetWalletByAddressAsync(
            transaction.SourceAddress,
            transaction.AssetId);

        if (wallet == null)
        {
            return;
        }

        var sourceVaultId = wallet.VaultAccountId;

        // Rollback transfer amount
        var newPending = wallet.Pending - transaction.Amount;

        // Rollback fee if in same wallet
        if (!hasSeparateFeeWallet && feeAmount > 0)
        {
            newPending -= feeAmount;
        }

        if (newPending < 0) newPending = 0; // Safety guard
        DecimalColumnGuard.EnsureNumeric36Scale18(newPending, $"Pending balance for wallet {wallet.Id}");
        wallet.Pending = newPending;
        wallet.UpdatedAt = DateTimeOffset.UtcNow;

        _logger.LogInformation(
            "Rolled back {Amount} {AssetId} pending for vault {VaultId}. New pending: {Pending}",
            transaction.Amount, transaction.AssetId, sourceVaultId, wallet.Pending);

        // Rollback fee from separate wallet if applicable
        if (hasSeparateFeeWallet && feeAmount > 0)
        {
            var feeWallet = await GetWalletAsync(
                sourceVaultId,
                feeCurrency);

            if (feeWallet != null)
            {
                var newFeePending = feeWallet.Pending - feeAmount;
                if (newFeePending < 0) newFeePending = 0; // Safety guard
                DecimalColumnGuard.EnsureNumeric36Scale18(newFeePending, $"Pending balance for wallet {feeWallet.Id}");
                feeWallet.Pending = newFeePending;
                feeWallet.UpdatedAt = DateTimeOffset.UtcNow;

                _logger.LogInformation(
                    "Rolled back fee {Fee} {FeeCurrency} pending for vault {VaultId}. New pending: {Pending}",
                    feeAmount, feeCurrency, feeWallet.VaultAccountId, feeWallet.Pending);
            }
        }
    }

    public async Task CreditIncomingAsync(Transaction transaction)
    {
        // Address-based lookup - no workspace filter needed since addresses are globally unique
        var wallet = await GetOrCreateWalletByDestinationAddressAsync(
            transaction.DestinationAddress,
            transaction.AssetId);

        if (wallet != null)
        {
            var newBalance = wallet.Balance + transaction.Amount;
            DecimalColumnGuard.EnsureNumeric36Scale18(newBalance, $"Balance for wallet {wallet.Id}");
            wallet.Balance = newBalance;
            wallet.UpdatedAt = DateTimeOffset.UtcNow;

            _logger.LogInformation(
                "Credited incoming {Amount} {AssetId} to vault {VaultId}. New balance: {Balance}",
                transaction.Amount, transaction.AssetId, wallet.VaultAccountId, wallet.Balance);
        }
    }

    public async Task<VaultBalance> GetVaultBalanceAsync(string vaultAccountId, string assetId)
    {
        var wallet = await GetWalletAsync(vaultAccountId, assetId, includeArchived: true);
        return wallet == null
            ? default
            : new VaultBalance(wallet.Balance, wallet.Balance - wallet.Pending);
    }

    public async Task DebitVaultAsync(string vaultAccountId, string assetId, decimal amount)
    {
        var wallet = await GetWalletAsync(vaultAccountId, assetId, includeArchived: true)
            ?? throw new InvalidOperationException($"Vault {vaultAccountId} has no wallet for {assetId}");
        ChangeBalance(wallet, -amount);
    }

    public async Task CreditVaultAsync(string vaultAccountId, string assetId, decimal amount)
    {
        var wallet = await GetOrCreateWalletAsync(vaultAccountId, assetId, includeArchived: true)
            ?? throw new InvalidOperationException($"Vault {vaultAccountId} not found");
        ChangeBalance(wallet, amount);
    }

    private void ChangeBalance(Wallet wallet, decimal change)
    {
        var newBalance = wallet.Balance + change;
        DecimalColumnGuard.EnsureNumeric36Scale18(newBalance, $"Balance for wallet {wallet.Id}");
        wallet.Balance = newBalance;
        wallet.UpdatedAt = DateTimeOffset.UtcNow;

        _logger.LogInformation(
            "Changed {AssetId} of vault {VaultId} by {Change} for a contract call. New balance: {Balance}",
            wallet.AssetId, wallet.VaultAccountId, change, wallet.Balance);
    }

    /// <summary>
    /// Finds a wallet by its address. No workspace filtering needed since addresses are globally unique.
    /// </summary>
    private async Task<Wallet?> GetWalletByAddressAsync(string? address, string assetId)
    {
        if (string.IsNullOrWhiteSpace(address))
        {
            return null;
        }

        var asset = await _context.Assets.FindAsync(assetId);
        var isCaseSensitive = asset?.IsCaseSensitive ?? true;
        var normalizedAddress = AddressComparison.Normalize(address, isCaseSensitive);

        if (isCaseSensitive)
        {
            return await _context.Addresses
                .Include(a => a.Wallet)
                .ThenInclude(w => w.VaultAccount)
                .Where(a => a.AddressValue == normalizedAddress
                            && a.Wallet.AssetId == assetId)
                .Select(a => a.Wallet)
                .FirstOrDefaultAsync();
        }

        return await _context.Addresses
            .Include(a => a.Wallet)
            .ThenInclude(w => w.VaultAccount)
            .Where(a => a.AddressValue.ToLower() == normalizedAddress
                        && a.Wallet.AssetId == assetId)
            .Select(a => a.Wallet)
            .FirstOrDefaultAsync();
    }

    /// <summary>
    /// Resolves destination wallet by exact asset/address and falls back to same-blockchain ownership.
    /// If a matching vault is found on the same blockchain, creates the missing wallet for assetId.
    /// </summary>
    private async Task<Wallet?> GetOrCreateWalletByDestinationAddressAsync(string? address, string assetId)
    {
        var exactWallet = await GetWalletByAddressAsync(address, assetId);
        if (exactWallet != null)
        {
            return exactWallet;
        }

        var blockchainWallet = await GetWalletByAddressOnSameBlockchainAsync(address, assetId);
        if (blockchainWallet == null)
        {
            return null;
        }

        var destinationWallet = await GetOrCreateWalletAsync(blockchainWallet.VaultAccountId, assetId);
        if (destinationWallet == null)
        {
            return null;
        }

        var destinationAsset = await _context.Assets.FindAsync(assetId);
        if (destinationAsset == null)
        {
            return destinationWallet;
        }

        // Ensure the created wallet receives the shared chain address (ETH/USDC/USDT, etc.)
        await _walletAddressService.EnsurePrimaryAddressAsync(
            destinationWallet,
            destinationAsset,
            destinationWallet.VaultAccount?.WorkspaceId);

        return destinationWallet;
    }

    private async Task<Wallet?> GetWalletByAddressOnSameBlockchainAsync(string? address, string assetId)
    {
        if (string.IsNullOrWhiteSpace(address))
        {
            return null;
        }

        var asset = await _context.Assets.FindAsync(assetId);
        var isCaseSensitive = asset?.IsCaseSensitive ?? true;
        var normalizedAddress = AddressComparison.Normalize(address, isCaseSensitive);
        var blockchainId = asset?.NativeAsset ?? assetId;

        if (isCaseSensitive)
        {
            return await _context.Addresses
                .Include(a => a.Wallet)
                .ThenInclude(w => w.VaultAccount)
                .Where(a => a.AddressValue == normalizedAddress)
                .Join(
                    _context.Assets.Where(a =>
                        a.AssetId == blockchainId ||
                        a.NativeAsset == blockchainId),
                    addressEntity => addressEntity.Wallet.AssetId,
                    chainAsset => chainAsset.AssetId,
                    (addressEntity, _) => addressEntity.Wallet)
                .FirstOrDefaultAsync();
        }

        return await _context.Addresses
            .Include(a => a.Wallet)
            .ThenInclude(w => w.VaultAccount)
            .Where(a => a.AddressValue.ToLower() == normalizedAddress)
            .Join(
                _context.Assets.Where(a =>
                    a.AssetId == blockchainId ||
                    a.NativeAsset == blockchainId),
                addressEntity => addressEntity.Wallet.AssetId,
                chainAsset => chainAsset.AssetId,
                (addressEntity, _) => addressEntity.Wallet)
            .FirstOrDefaultAsync();
    }

    /// <summary>
    /// Finds a wallet by vault account ID and asset ID. No workspace filtering needed since vault IDs are globally unique.
    /// </summary>
    private async Task<Wallet?> GetWalletAsync(string vaultAccountId, string assetId, bool includeArchived = false)
    {
        var wallets = includeArchived ? _context.Wallets.IgnoreQueryFilters() : _context.Wallets;
        return await wallets
            .Include(w => w.Addresses)
            .Include(w => w.VaultAccount)
            .FirstOrDefaultAsync(w =>
                w.VaultAccountId == vaultAccountId &&
                w.AssetId == assetId);
    }

    /// <summary>
    /// Gets or creates a wallet for the given vault and asset. No workspace filtering needed since vault IDs are globally unique.
    /// </summary>
    private async Task<Wallet?> GetOrCreateWalletAsync(string vaultAccountId, string assetId, bool includeArchived = false)
    {
        var wallet = await GetWalletAsync(vaultAccountId, assetId, includeArchived);
        string? workspaceId = wallet?.VaultAccount?.WorkspaceId;

        if (wallet == null)
        {
            // Verify vault exists
            var vaults = includeArchived ? _context.VaultAccounts.IgnoreQueryFilters() : _context.VaultAccounts;
            var vault = await vaults.FirstOrDefaultAsync(v => v.Id == vaultAccountId);

            if (vault == null)
            {
                return null;
            }
            workspaceId = vault.WorkspaceId;

            wallet = new Wallet
            {
                VaultAccountId = vaultAccountId,
                AssetId = assetId,
                Balance = 0,
                Pending = 0,
                LockedAmount = 0,
                CreatedAt = DateTimeOffset.UtcNow,
                UpdatedAt = DateTimeOffset.UtcNow,
            };

            _context.Wallets.Add(wallet);
            await _context.SaveChangesAsync();

            _logger.LogInformation(
                "Created wallet for vault {VaultId} and asset {AssetId}",
                vaultAccountId, assetId);
        }

        if (!wallet.Addresses.Any())
        {
            var asset = await _context.Assets.FindAsync(assetId);
            if (asset != null)
            {
                await _walletAddressService.EnsurePrimaryAddressAsync(
                    wallet,
                    asset,
                    workspaceId);
            }
        }

        return wallet;
    }
}
