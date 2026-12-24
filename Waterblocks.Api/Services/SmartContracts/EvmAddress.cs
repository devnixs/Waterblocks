using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;

namespace Waterblocks.Api.Services.SmartContracts;

/// <summary>
/// Reads and writes EVM addresses: 0x and 40 hexadecimal characters.
/// </summary>
public static class EvmAddress
{
    private const int HexLength = 40;

    private static readonly Regex Format = new(@"\A0x[0-9a-fA-F]{40}\z", RegexOptions.Compiled);
    private static readonly BigInteger WordLimit = BigInteger.One << 160;

    public static bool IsValid(string? address)
    {
        return address != null && Format.IsMatch(address);
    }

    public static string Normalize(string address)
    {
        return address.ToLowerInvariant();
    }

    /// <summary>
    /// Returns the address of a calldata word in lowercase. A word with more than 20 bytes is not an address.
    /// </summary>
    public static bool TryFromWord(BigInteger word, out string address)
    {
        address = string.Empty;
        if (word.Sign < 0 || word >= WordLimit)
        {
            return false;
        }

        address = $"0x{CallData.FormatWord(word)[^HexLength..]}";
        return true;
    }

    public static BigInteger ToWord(string address)
    {
        if (!IsValid(address))
        {
            throw new ArgumentException($"{address} is not an EVM address", nameof(address));
        }

        return BigInteger.Parse($"0{address[2..]}", NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
    }
}
