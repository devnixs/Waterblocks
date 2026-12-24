using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using Waterblocks.Api.Services.SmartContracts;

namespace Waterblocks.Api.Services.YieldProvider;

/// <summary>
/// The values of one action, in base units.
/// </summary>
public sealed record CallDataValues(
    BigInteger Account,
    BigInteger Assets,
    BigInteger Shares,
    BigInteger MinAssets,
    BigInteger MinShares);

/// <summary>
/// The calldata of a product with placeholders: a selector, whole 32-byte words, and placeholders that are one word each.
/// </summary>
public sealed class CallDataTemplate
{
    private const int WordHexLength = CallData.WordBytes * 2;

    private static readonly Regex Format = new(@"\A0x[0-9a-fA-F]{8}(?:[0-9a-fA-F]|\{\w+\})*\z", RegexOptions.Compiled);
    private static readonly Regex Part = new(@"\{(?<name>\w+)\}|(?<hex>[0-9a-fA-F]+)", RegexOptions.Compiled);

    private static readonly Dictionary<string, Func<CallDataValues, BigInteger>> Placeholders = new(StringComparer.Ordinal)
    {
        ["account"] = values => values.Account,
        ["assets"] = values => values.Assets,
        ["shares"] = values => values.Shares,
        ["minAssets"] = values => values.MinAssets,
        ["minShares"] = values => values.MinShares,
    };

    private readonly List<(string? Hex, string? Placeholder)> _arguments;

    private CallDataTemplate(string selector, List<(string? Hex, string? Placeholder)> arguments)
    {
        Selector = selector;
        _arguments = arguments;
    }

    /// <summary>
    /// The selector as 0x and 8 lowercase hexadecimal characters.
    /// </summary>
    public string Selector { get; }

    /// <summary>
    /// Reads a template. It ignores white space, and it writes the hexadecimal characters in lowercase.
    /// </summary>
    public static bool TryParse(string? text, out CallDataTemplate? template, out string? errorMessage)
    {
        template = null;
        var compact = string.Concat((text ?? string.Empty).Where(character => !char.IsWhiteSpace(character)));
        if (!Format.IsMatch(compact))
        {
            errorMessage =
                "The calldata template must be 0x, a selector of 8 hexadecimal characters, and then hexadecimal words or placeholders such as {assets}";
            return false;
        }

        const int selectorLength = 2 + CallData.SelectorBytes * 2;
        var arguments = new List<(string? Hex, string? Placeholder)>();
        var length = CallData.SelectorBytes;
        foreach (Match part in Part.Matches(compact[selectorLength..]))
        {
            if (part.Groups["name"].Success)
            {
                var name = part.Groups["name"].Value;
                if (!Placeholders.ContainsKey(name))
                {
                    errorMessage =
                        $"The calldata template has the unknown placeholder {{{name}}}. The known placeholders are {string.Join(", ", Placeholders.Keys.Select(key => $"{{{key}}}"))}";
                    return false;
                }

                arguments.Add((null, name));
                length += CallData.WordBytes;
                continue;
            }

            if (part.Length % WordHexLength != 0)
            {
                errorMessage =
                    $"The calldata template must have whole 32-byte words, but '{Shorten(part.Value)}' has {part.Length} hexadecimal characters";
                return false;
            }

            arguments.Add((part.Value.ToLowerInvariant(), null));
            length += part.Length / 2;
        }

        if (length > CallData.MaxBytes)
        {
            errorMessage = $"The calldata of the template must have at most {CallData.MaxBytes} bytes, but it has {length}";
            return false;
        }

        template = new CallDataTemplate(compact[..selectorLength].ToLowerInvariant(), arguments);
        errorMessage = null;
        return true;
    }

    public string Fill(CallDataValues values)
    {
        var result = new StringBuilder(Selector);
        foreach (var (hex, placeholder) in _arguments)
        {
            result.Append(hex ?? CallData.FormatWord(Placeholders[placeholder!](values)));
        }

        return result.ToString();
    }

    public override string ToString()
    {
        return Selector + string.Concat(_arguments.Select(argument => argument.Hex ?? $"{{{argument.Placeholder}}}"));
    }

    private static string Shorten(string hex)
    {
        return hex.Length <= 16 ? hex : $"{hex[..16]}...";
    }
}
