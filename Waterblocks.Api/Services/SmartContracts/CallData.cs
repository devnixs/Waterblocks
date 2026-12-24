using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;

namespace Waterblocks.Api.Services.SmartContracts;

/// <summary>
/// The position of one 32-byte word in the arguments of a call: an argument index, or an argument index and a word index
/// in the dynamic tuple of that argument, for example 5.4.
/// </summary>
public readonly record struct ArgumentPath(int Index, int? TupleIndex)
{
    private const int MaxIndex = (CallData.MaxBytes - CallData.SelectorBytes) / CallData.WordBytes - 1;

    private static readonly Regex Format = new(@"\A(0|[1-9]\d{0,2})(?:\.(0|[1-9]\d{0,2}))?\z", RegexOptions.Compiled);

    public static bool TryParse(string? text, out ArgumentPath path)
    {
        path = default;
        var match = Format.Match(text ?? string.Empty);
        if (!match.Success)
        {
            return false;
        }

        var index = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
        int? tupleIndex = match.Groups[2].Success
            ? int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture)
            : null;
        path = new ArgumentPath(index, tupleIndex);
        return index <= MaxIndex && (tupleIndex ?? 0) <= MaxIndex;
    }

    public static ArgumentPath Parse(string text)
    {
        return TryParse(text, out var path) ? path : throw new FormatException($"Argument path {text} is not valid");
    }

    public override string ToString()
    {
        return TupleIndex == null ? $"{Index}" : $"{Index}.{TupleIndex}";
    }
}

/// <summary>
/// The calldata of one contract call: a 4-byte selector and 32-byte words.
/// </summary>
public sealed class CallData
{
    public const int SelectorBytes = 4;
    public const int WordBytes = 32;
    public const int MaxBytes = 16_384;

    private readonly byte[] _bytes;

    private CallData(byte[] bytes)
    {
        _bytes = bytes;
    }

    /// <summary>
    /// The selector as 0x and 8 lowercase hexadecimal characters.
    /// </summary>
    public string Selector => $"0x{Convert.ToHexStringLower(_bytes, 0, SelectorBytes)}";

    public static bool TryParse(string? text, out CallData? callData, out string? errorMessage)
    {
        callData = null;
        if (string.IsNullOrEmpty(text))
        {
            errorMessage = "contractCallData is required";
            return false;
        }

        if (!text.StartsWith("0x", StringComparison.Ordinal))
        {
            errorMessage = "contractCallData must start with 0x";
            return false;
        }

        var hex = text.AsSpan(2);
        if (hex.ContainsAnyExcept("0123456789abcdefABCDEF"))
        {
            errorMessage = "contractCallData must be hexadecimal";
            return false;
        }

        if (hex.Length % 2 != 0)
        {
            errorMessage = "contractCallData must have an even number of hexadecimal characters";
            return false;
        }

        var length = hex.Length / 2;
        if (length < SelectorBytes || length > MaxBytes)
        {
            errorMessage = $"contractCallData must have {SelectorBytes} to {MaxBytes} bytes, but it has {length}";
            return false;
        }

        callData = new CallData(Convert.FromHexString(hex));
        errorMessage = null;
        return true;
    }

    /// <summary>
    /// Reads the word of an argument path. Returns false when the calldata does not have all the bytes of the word.
    /// </summary>
    public bool TryReadWord(ArgumentPath path, out BigInteger word)
    {
        if (!TryReadWordAt((long)path.Index * WordBytes, out word))
        {
            return false;
        }

        if (path.TupleIndex == null)
        {
            return true;
        }

        var offset = word;
        word = BigInteger.Zero;
        return offset <= _bytes.Length &&
            TryReadWordAt((long)offset + (long)path.TupleIndex.Value * WordBytes, out word);
    }

    /// <summary>
    /// Builds calldata from a selector and the words of its arguments. Each argument that is not in the words is 0.
    /// </summary>
    public static string Build(string selector, IReadOnlyDictionary<int, BigInteger> words)
    {
        var count = words.Count == 0 ? 0 : words.Keys.Max() + 1;
        var arguments = Enumerable.Range(0, count)
            .Select(index => FormatWord(words.TryGetValue(index, out var word) ? word : BigInteger.Zero));
        return selector + string.Concat(arguments);
    }

    /// <summary>
    /// Writes an unsigned number as the 64 hexadecimal characters of one word.
    /// </summary>
    public static string FormatWord(BigInteger value)
    {
        if (value.Sign < 0 || value.GetByteCount(isUnsigned: true) > WordBytes)
        {
            throw new ArgumentOutOfRangeException(nameof(value), "The value does not fit in one word");
        }

        return Convert.ToHexStringLower(value.ToByteArray(isUnsigned: true, isBigEndian: true)).PadLeft(WordBytes * 2, '0');
    }

    private bool TryReadWordAt(long argumentOffset, out BigInteger word)
    {
        var start = SelectorBytes + argumentOffset;
        if (start + WordBytes > _bytes.Length)
        {
            word = BigInteger.Zero;
            return false;
        }

        word = new BigInteger(_bytes.AsSpan((int)start, WordBytes), isUnsigned: true, isBigEndian: true);
        return true;
    }
}
