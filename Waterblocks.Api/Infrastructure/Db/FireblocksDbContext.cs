using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Waterblocks.Api.Models;

namespace Waterblocks.Api.Infrastructure.Db;

public class FireblocksDbContext : DbContext
{
    private static readonly JsonSerializerOptions NetworkRecordJson = new(JsonSerializerDefaults.Web);

    private static readonly ValueComparer<List<TransactionNetworkRecord>?> NetworkRecordComparer = new(
        (left, right) => left == right || (left != null && right != null && left.SequenceEqual(right)),
        records => records == null ? 0 : records.Aggregate(0, (hash, record) => HashCode.Combine(hash, record)),
        records => records == null ? null : records.ToList());

    public FireblocksDbContext(DbContextOptions<FireblocksDbContext> options)
        : base(options)
    {
    }

    public DbSet<VaultAccount> VaultAccounts { get; set; }
    public DbSet<Wallet> Wallets { get; set; }
    public DbSet<Address> Addresses { get; set; }
    public DbSet<Asset> Assets { get; set; }
    public DbSet<Transaction> Transactions { get; set; }
    public DbSet<Workspace> Workspaces { get; set; }
    public DbSet<ApiKey> ApiKeys { get; set; }
    public DbSet<AdminSetting> AdminSettings { get; set; }
    public DbSet<Exchange> Exchanges { get; set; }
    public DbSet<ExchangeCurrency> ExchangeCurrencies { get; set; }
    public DbSet<ExchangeAccount> ExchangeAccounts { get; set; }
    public DbSet<ExchangeAccountAsset> ExchangeAccountAssets { get; set; }
    public DbSet<ExchangeMirrorEvent> ExchangeMirrorEvents { get; set; }
    public DbSet<IdempotencyRecord> IdempotencyRecords { get; set; }
    public DbSet<SmartContractPool> SmartContractPools { get; set; }
    public DbSet<SmartContract> SmartContracts { get; set; }
    public DbSet<SmartContractFunction> SmartContractFunctions { get; set; }
    public DbSet<TokenAllowance> TokenAllowances { get; set; }
    public DbSet<YieldProduct> YieldProducts { get; set; }
    public DbSet<YieldProviderFault> YieldProviderFaults { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Workspace>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.Name)
                .IsUnique()
                .HasFilter("\"IsDeleted\" = false");
        });

        modelBuilder.Entity<ApiKey>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.Key).IsUnique();
            entity.HasOne(e => e.Workspace)
                .WithMany(w => w.ApiKeys)
                .HasForeignKey(e => e.WorkspaceId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // Configure VaultAccount
        modelBuilder.Entity<VaultAccount>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.CustomerRefId);
            entity.HasQueryFilter(e => !e.IsArchived);
            entity.HasMany(e => e.Wallets)
                .WithOne(w => w.VaultAccount)
                .HasForeignKey(w => w.VaultAccountId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Workspace)
                .WithMany(w => w.VaultAccounts)
                .HasForeignKey(e => e.WorkspaceId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // Configure Wallet - allows multiple wallets per asset (UTXO model)
        modelBuilder.Entity<Wallet>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => new { e.VaultAccountId, e.AssetId }); // Non-unique to allow multiple wallets per asset
            entity.HasMany(e => e.Addresses)
                .WithOne(a => a.Wallet)
                .HasForeignKey(a => a.WalletId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // Configure Address
        modelBuilder.Entity<Address>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.AddressValue);
        });

        // Configure Asset
        modelBuilder.Entity<Asset>(entity =>
        {
            entity.HasKey(e => e.AssetId);
        });

        // Configure Transaction
        modelBuilder.Entity<Transaction>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.ExternalTxId)
                .IsUnique()
                .HasFilter("\"ExternalTxId\" IS NOT NULL");
            entity.HasIndex(e => e.State);
            entity.HasIndex(e => e.Hash);
            entity.HasIndex(e => e.CreatedAt);
            // Keep index on WorkspaceId for backwards compatibility, but no FK constraint
            // Transactions are cross-workspace and determined by address ownership
            entity.HasIndex(e => e.WorkspaceId);
            entity.HasIndex(e => e.ExchangeAccountId);
            entity.Property(e => e.State).HasConversion<string>();
            entity.Property(e => e.CollateralDirection).HasConversion<string>().HasMaxLength(10);
            entity.Property(e => e.NetworkRecords)
                .HasColumnType("jsonb")
                .HasConversion(
                    records => JsonSerializer.Serialize(records, NetworkRecordJson),
                    json => JsonSerializer.Deserialize<List<TransactionNetworkRecord>>(json, NetworkRecordJson)!,
                    NetworkRecordComparer);
        });

        modelBuilder.Entity<AdminSetting>(entity =>
        {
            entity.HasKey(e => e.Key);
        });

        modelBuilder.Entity<Exchange>(entity =>
        {
            entity.HasKey(e => e.ExchangeType);
            entity.HasMany(e => e.Currencies)
                .WithOne(c => c.Exchange)
                .HasForeignKey(c => c.ExchangeType)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ExchangeCurrency>(entity =>
        {
            entity.HasKey(e => new { e.ExchangeType, e.AssetId });
        });

        modelBuilder.Entity<ExchangeAccount>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.CollateralAccountId).IsUnique();
            entity.HasIndex(
                    e => new { e.ExchangeType, e.SimulatorAccountId },
                    ExchangeAccount.OneConnectionPerSimulatorAccountIndex)
                .IsUnique()
                .HasFilter("\"SimulatorAccountId\" IS NOT NULL");
            entity.HasOne(e => e.Workspace)
                .WithMany()
                .HasForeignKey(e => e.WorkspaceId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(e => e.Assets)
                .WithOne(a => a.ExchangeAccount)
                .HasForeignKey(a => a.ExchangeAccountId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ExchangeAccountAsset>(entity =>
        {
            entity.HasKey(e => new { e.ExchangeAccountId, e.AssetId });
        });

        modelBuilder.Entity<ExchangeMirrorEvent>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => new { e.Status, e.ExchangeType, e.CreatedAt });
            entity.HasIndex(e => e.TransactionId);
            entity.Property(e => e.Status).HasConversion<string>().HasMaxLength(20);
        });

        modelBuilder.Entity<IdempotencyRecord>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => new { e.WorkspaceId, e.Route, e.Key }).IsUnique();
        });

        modelBuilder.Entity<SmartContractPool>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.ShareAssetId);
            entity.HasOne(e => e.UnderlyingAsset)
                .WithMany()
                .HasForeignKey(e => e.UnderlyingAssetId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.ShareAsset)
                .WithMany()
                .HasForeignKey(e => e.ShareAssetId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasMany(e => e.Contracts)
                .WithOne(c => c.Pool)
                .HasForeignKey(c => c.PoolId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SmartContract>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => new { e.NativeAssetId, e.Address }).IsUnique();
            entity.HasMany(e => e.Functions)
                .WithOne(f => f.SmartContract)
                .HasForeignKey(f => f.SmartContractId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SmartContractFunction>(entity =>
        {
            entity.HasKey(e => new { e.SmartContractId, e.Selector });
            entity.Property(e => e.Action).HasConversion<string>().HasMaxLength(20);
            entity.Property(e => e.AmountSource).HasConversion<string>().HasMaxLength(20);
            entity.Property(e => e.AmountUnit).HasConversion<string>().HasMaxLength(20);
        });

        modelBuilder.Entity<TokenAllowance>(entity =>
        {
            entity.HasKey(e => new { e.VaultAccountId, e.AssetId, e.SpenderAddress });
            entity.HasOne<VaultAccount>()
                .WithMany()
                .HasForeignKey(e => e.VaultAccountId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<YieldProduct>(entity =>
        {
            entity.HasKey(e => e.YieldId);
            entity.HasOne(e => e.Pool)
                .WithMany()
                .HasForeignKey(e => e.PoolId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.OwnsOne(e => e.Enter, call => MapYieldProductCall(call, nameof(YieldProduct.Enter)));
            entity.OwnsOne(e => e.Exit, call => MapYieldProductCall(call, nameof(YieldProduct.Exit)));
            entity.Navigation(e => e.Enter).IsRequired();
            entity.Navigation(e => e.Exit).IsRequired();
        });

        modelBuilder.Entity<YieldProviderFault>(entity =>
        {
            entity.HasKey(e => new { e.WorkspaceId, e.YieldId });
            entity.Property(e => e.Kind).HasConversion<string>().HasMaxLength(20);
            entity.HasOne<Workspace>()
                .WithMany()
                .HasForeignKey(e => e.WorkspaceId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<YieldProduct>()
                .WithMany(product => product.Faults)
                .HasForeignKey(e => e.YieldId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // Seed timestamps must be static so the EF model hash is stable across builds
        // (PendingModelChangesWarning in EF Core 9+).
        var seededAt = new DateTimeOffset(2026, 2, 13, 9, 58, 44, 395, TimeSpan.Zero);

        // Seed some common assets
        modelBuilder.Entity<Asset>().HasData(
            new Asset
            {
                AssetId = "BTC",
                Name = "Bitcoin",
                Symbol = "BTC",
                Decimals = 8,
                Type = "BASE_ASSET",
                BlockchainType = BlockchainType.AddressBased,
                NativeAsset = "BTC",
                BaseFee = 0.0001m, // Fee in BTC
                FeeAssetId = "BTC",
                IsCaseSensitive = true,
                IsActive = true,
                CreatedAt = seededAt.AddTicks(2812),
            },
            new Asset
            {
                AssetId = "ETH",
                Name = "Ethereum",
                Symbol = "ETH",
                Decimals = 18,
                Type = "BASE_ASSET",
                BlockchainType = BlockchainType.AccountBased,
                NativeAsset = "ETH",
                BaseFee = 0.002m, // Fee in ETH
                FeeAssetId = "ETH",
                IsCaseSensitive = false,
                IsActive = true,
                CreatedAt = seededAt.AddTicks(2824),
            },
            new Asset
            {
                AssetId = "USDT",
                Name = "Tether",
                Symbol = "USDT",
                Decimals = 6,
                Type = "ERC20",
                BlockchainType = BlockchainType.AccountBased,
                NativeAsset = "ETH",
                BaseFee = 0.005m, // Fee in ETH (gas for ERC20 transfer)
                FeeAssetId = "ETH", // ERC20 fees are paid in ETH
                IsCaseSensitive = false,
                IsActive = true,
                CreatedAt = seededAt.AddTicks(2827),
            },
            new Asset
            {
                AssetId = "USDC",
                Name = "USD Coin",
                Symbol = "USDC",
                Decimals = 6,
                Type = "ERC20",
                BlockchainType = BlockchainType.AccountBased,
                NativeAsset = "ETH",
                BaseFee = 0.005m, // Fee in ETH (gas for ERC20 transfer)
                FeeAssetId = "ETH", // ERC20 fees are paid in ETH
                IsCaseSensitive = false,
                IsActive = true,
                CreatedAt = seededAt.AddTicks(2829),
            }
        );
    }

    private static void MapYieldProductCall(
        Microsoft.EntityFrameworkCore.Metadata.Builders.OwnedNavigationBuilder<YieldProduct, YieldProductCall> call,
        string direction)
    {
        call.Property(e => e.ContractAddress).HasColumnName($"{direction}{nameof(YieldProductCall.ContractAddress)}");
        call.Property(e => e.CalldataTemplate).HasColumnName($"{direction}{nameof(YieldProductCall.CalldataTemplate)}");
        call.Property(e => e.StepType).HasColumnName($"{direction}{nameof(YieldProductCall.StepType)}");
        call.Property(e => e.ExecutionContracts).HasColumnName($"{direction}{nameof(YieldProductCall.ExecutionContracts)}");
    }
}
