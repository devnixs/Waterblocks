using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;

namespace Waterblocks.Api.Utils;

/// <summary>
/// Converts between decimal amounts and integer base units, the smallest units of an asset. No conversion uses
/// floating-point numbers.
/// </summary>
public static class BaseUnits
{
    private static readonly Regex PlainDecimal = new(@"\A(\d+(\.\d+)?|\.\d+)\z", RegexOptions.Compiled);
    private static readonly BigInteger MaxDecimalMantissa = new(decimal.MaxValue);

    /// <summary>
    /// Reads a plain decimal number of 0 or more, with no sign, exponent or group separator.
    /// </summary>
    public static bool TryParse(string? text, int decimals, string fieldName, out decimal value, out string? errorMessage)
    {
        value = 0m;
        var trimmed = text?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            errorMessage = $"{fieldName} is required";
            return false;
        }

        if (trimmed.StartsWith('-') && PlainDecimal.IsMatch(trimmed[1..]))
        {
            errorMessage = $"{fieldName} cannot be negative";
            return false;
        }

        if (!PlainDecimal.IsMatch(trimmed))
        {
            errorMessage = $"{fieldName} must be a decimal number, for example 1.5";
            return false;
        }

        // The digits are counted in the text, because decimal.Parse rounds the digits that it cannot store.
        var separator = trimmed.IndexOf('.');
        var fraction = separator < 0 ? string.Empty : trimmed[(separator + 1)..].TrimEnd('0');
        if (fraction.Length > decimals)
        {
            errorMessage = $"{fieldName} must have at most {decimals} decimal places";
            return false;
        }

        var whole = separator < 0 ? trimmed : trimmed[..separator];
        var plain = fraction.Length == 0 ? $"{whole}" : $"{whole}.{fraction}";
        if (!decimal.TryParse(plain, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value) ||
            value > DecimalColumnGuard.MaxReadableValue)
        {
            errorMessage = DecimalColumnGuard.TooLargeMessage(fieldName);
            return false;
        }

        errorMessage = null;
        return true;
    }

    /// <summary>
    /// Returns the whole base units of an amount. A part that is smaller than one base unit is dropped.
    /// </summary>
    public static BigInteger FromDecimal(decimal amount, int decimals)
    {
        var bits = decimal.GetBits(amount);
        var scale = (bits[3] >> 16) & 0x7F;
        var mantissa = new BigInteger(new decimal(bits[0], bits[1], bits[2], amount < 0, 0));
        return decimals >= scale
            ? mantissa * BigInteger.Pow(10, decimals - scale)
            : BigInteger.Divide(mantissa, BigInteger.Pow(10, scale - decimals));
    }

    /// <summary>
    /// Converts base units to an amount. Returns false when a balance column cannot store the exact amount.
    /// </summary>
    public static bool TryToDecimal(BigInteger units, int decimals, out decimal amount)
    {
        amount = 0m;
        var scale = decimals;
        while (scale > 0 && !units.IsZero && units % 10 == 0)
        {
            units /= 10;
            scale--;
        }

        if (units.IsZero)
        {
            return true;
        }

        if (scale > DecimalColumnGuard.NumericScale || BigInteger.Abs(units) > MaxDecimalMantissa)
        {
            return false;
        }

        var bits = decimal.GetBits((decimal)BigInteger.Abs(units));
        amount = new decimal(bits[0], bits[1], bits[2], units.Sign < 0, (byte)scale);
        return DecimalColumnGuard.TryValidateNumeric36Scale18(amount, "Amount", out _);
    }

    /// <summary>
    /// Writes base units as a decimal string in the unit of the asset. It has no upper limit.
    /// </summary>
    public static string Format(BigInteger units, int decimals)
    {
        var digits = BigInteger.Abs(units).ToString(CultureInfo.InvariantCulture).PadLeft(decimals + 1, '0');
        var whole = digits[..(digits.Length - decimals)];
        var fraction = digits[(digits.Length - decimals)..].TrimEnd('0');
        var sign = units.Sign < 0 ? "-" : string.Empty;
        return fraction.Length == 0 ? $"{sign}{whole}" : $"{sign}{whole}.{fraction}";
    }
}
