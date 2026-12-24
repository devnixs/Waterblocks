using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Waterblocks.Api.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SmartContractAction
{
    DEPOSIT,
    REDEEM,
}

/// <summary>
/// VALUE is the native amount of the transaction. ARGUMENT is a word of the calldata.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ContractAmountSource
{
    VALUE,
    ARGUMENT,
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ContractAmountUnit
{
    ASSET,
    SHARE,
}

/// <summary>
/// One function of a contract, and the rule that gives its action and its amount.
/// </summary>
public class SmartContractFunction
{
    [MaxLength(50)]
    public string SmartContractId { get; set; } = string.Empty;

    /// <summary>
    /// The first 4 bytes of the calldata: 0x and 8 lowercase hexadecimal characters.
    /// </summary>
    [MaxLength(10)]
    public string Selector { get; set; } = string.Empty;

    /// <summary>
    /// A label for the reader. No code uses it.
    /// </summary>
    [MaxLength(500)]
    public string Signature { get; set; } = string.Empty;

    public SmartContractAction Action { get; set; }

    public ContractAmountSource AmountSource { get; set; }

    [MaxLength(10)]
    public string? AmountArgumentPath { get; set; }

    public ContractAmountUnit AmountUnit { get; set; }

    [MaxLength(10)]
    public string? ReceiverArgumentPath { get; set; }

    [MaxLength(10)]
    public string? OwnerArgumentPath { get; set; }

    public SmartContract SmartContract { get; set; } = null!;
}
