using System.Numerics;
using Microsoft.EntityFrameworkCore;
using Waterblocks.Api.Infrastructure.Db;
using Waterblocks.Api.Models;

namespace Waterblocks.Api.Services.SmartContracts;

/// <summary>
/// Reads and changes the token allowances of vaults, in base units. The caller saves the changes.
/// </summary>
public interface ITokenAllowanceService
{
    Task<BigInteger> GetAsync(string vaultAccountId, string assetId, string spenderAddress);
    Task<List<TokenAllowance>> ListAsync(string vaultAccountId);

    /// <summary>
    /// Replaces the allowance. An amount of 0 removes it.
    /// </summary>
    Task SetAsync(string vaultAccountId, string assetId, string spenderAddress, BigInteger amount);

    /// <summary>
    /// Decreases the allowance by a debited amount. An unlimited allowance does not decrease.
    /// </summary>
    Task ConsumeAsync(string vaultAccountId, string assetId, string spenderAddress, BigInteger amount);
}

public sealed class TokenAllowanceService : ITokenAllowanceService
{
    private readonly FireblocksDbContext _context;

    public TokenAllowanceService(FireblocksDbContext context)
    {
        _context = context;
    }

    public async Task<BigInteger> GetAsync(string vaultAccountId, string assetId, string spenderAddress)
    {
        return (await FindAsync(vaultAccountId, assetId, spenderAddress))?.Amount ?? BigInteger.Zero;
    }

    public Task<List<TokenAllowance>> ListAsync(string vaultAccountId)
    {
        return _context.TokenAllowances
            .AsNoTracking()
            .Where(allowance => allowance.VaultAccountId == vaultAccountId)
            .OrderBy(allowance => allowance.AssetId)
            .ThenBy(allowance => allowance.SpenderAddress)
            .ToListAsync();
    }

    public async Task SetAsync(string vaultAccountId, string assetId, string spenderAddress, BigInteger amount)
    {
        var allowance = await FindAsync(vaultAccountId, assetId, spenderAddress);
        if (amount.IsZero)
        {
            if (allowance != null)
            {
                _context.TokenAllowances.Remove(allowance);
            }

            return;
        }

        if (allowance == null)
        {
            allowance = new TokenAllowance
            {
                VaultAccountId = vaultAccountId,
                AssetId = assetId,
                SpenderAddress = EvmAddress.Normalize(spenderAddress),
            };
            _context.TokenAllowances.Add(allowance);
        }

        allowance.Amount = amount;
        allowance.UpdatedAt = DateTimeOffset.UtcNow;
    }

    public async Task ConsumeAsync(string vaultAccountId, string assetId, string spenderAddress, BigInteger amount)
    {
        var allowance = await FindAsync(vaultAccountId, assetId, spenderAddress);
        if (allowance == null || allowance.Amount < amount)
        {
            throw new InvalidOperationException($"The allowance of {spenderAddress} for {assetId} is too low");
        }

        if (!allowance.IsUnlimited)
        {
            await SetAsync(vaultAccountId, assetId, spenderAddress, allowance.Amount - amount);
        }
    }

    private async Task<TokenAllowance?> FindAsync(string vaultAccountId, string assetId, string spenderAddress)
    {
        return await _context.TokenAllowances.FindAsync(vaultAccountId, assetId, EvmAddress.Normalize(spenderAddress));
    }
}
