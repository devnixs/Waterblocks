using System.Numerics;
using Waterblocks.Api.Models;
using Waterblocks.Api.Utils;

namespace Waterblocks.Api.Services.SmartContracts;

public enum UnitRounding
{
    Down,
    Up,
}

/// <summary>
/// Converts between base units of the underlying asset and base units of the share asset of a pool.
/// </summary>
public readonly struct SharePriceConverter
{
    private const int PriceDecimals = 18;

    private readonly BigInteger _assetFactor;
    private readonly BigInteger _shareFactor;

    public SharePriceConverter(decimal sharePrice, int assetDecimals, int shareDecimals)
    {
        if (sharePrice <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sharePrice), "The share price must be above 0");
        }

        // assets * _shareFactor = shares * _assetFactor
        _assetFactor = BaseUnits.FromDecimal(sharePrice, PriceDecimals) * BigInteger.Pow(10, assetDecimals);
        _shareFactor = BigInteger.Pow(10, PriceDecimals + shareDecimals);
    }

    /// <summary>
    /// Makes the converter of a pool that is loaded with its two assets.
    /// </summary>
    public static SharePriceConverter ForPool(SmartContractPool pool)
    {
        return new SharePriceConverter(pool.SharePrice, pool.UnderlyingAsset.Decimals, pool.ShareAsset.Decimals);
    }

    public BigInteger ToShares(BigInteger assets, UnitRounding rounding)
    {
        return Divide(assets * _shareFactor, _assetFactor, rounding);
    }

    public BigInteger ToAssets(BigInteger shares, UnitRounding rounding)
    {
        return Divide(shares * _assetFactor, _shareFactor, rounding);
    }

    /// <summary>
    /// Returns the assets and the shares of one call. The rounding is always in favor of the pool.
    /// </summary>
    public (BigInteger Assets, BigInteger Shares) Convert(
        SmartContractAction action,
        ContractAmountUnit unit,
        BigInteger amount)
    {
        return (action, unit) switch
        {
            (SmartContractAction.DEPOSIT, ContractAmountUnit.ASSET) => (amount, ToShares(amount, UnitRounding.Down)),
            (SmartContractAction.DEPOSIT, _) => (ToAssets(amount, UnitRounding.Up), amount),
            (_, ContractAmountUnit.SHARE) => (ToAssets(amount, UnitRounding.Down), amount),
            _ => (amount, ToShares(amount, UnitRounding.Up)),
        };
    }

    private static BigInteger Divide(BigInteger dividend, BigInteger divisor, UnitRounding rounding)
    {
        var quotient = BigInteger.DivRem(dividend, divisor, out var remainder);
        return rounding == UnitRounding.Up && !remainder.IsZero ? quotient + 1 : quotient;
    }
}
