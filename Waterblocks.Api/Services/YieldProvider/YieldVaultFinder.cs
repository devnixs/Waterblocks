using Microsoft.EntityFrameworkCore;
using Waterblocks.Api.Infrastructure.Db;
using Waterblocks.Api.Services.SmartContracts;

namespace Waterblocks.Api.Services.YieldProvider;

public interface IYieldVaultFinder
{
    /// <summary>
    /// Returns the vault of the workspace that has the address on the chain of the native asset, or null.
    /// </summary>
    Task<string?> FindVaultIdAsync(string workspaceId, string nativeAssetId, string address);
}

public sealed class YieldVaultFinder : IYieldVaultFinder
{
    private readonly FireblocksDbContext _context;

    public YieldVaultFinder(FireblocksDbContext context)
    {
        _context = context;
    }

    public Task<string?> FindVaultIdAsync(string workspaceId, string nativeAssetId, string address)
    {
        // Every wallet of a vault has the same address on one EVM chain.
        var normalized = EvmAddress.Normalize(address);
        return _context.Addresses
            .Where(item => item.AddressValue.ToLower() == normalized &&
                item.Wallet.VaultAccount.WorkspaceId == workspaceId &&
                !item.Wallet.VaultAccount.IsArchived &&
                _context.Assets.Any(asset => asset.AssetId == item.Wallet.AssetId &&
                    (asset.AssetId == nativeAssetId || asset.NativeAsset == nativeAssetId)))
            .OrderBy(item => item.Id)
            .Select(item => (string?)item.Wallet.VaultAccountId)
            .FirstOrDefaultAsync();
    }
}
