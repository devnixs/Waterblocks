using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Waterblocks.Api.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum YieldProviderFaultKind
{
    RATE_LIMITED,
    SERVER_ERROR,
    SLOW,
    EMPTY_ACTION,
    WRONG_CONTRACT,
}

/// <summary>
/// One simulated fault of a product. It applies to the enter and exit calls of one workspace.
/// </summary>
public class YieldProviderFault
{
    [MaxLength(50)]
    public string WorkspaceId { get; set; } = string.Empty;

    [MaxLength(200)]
    public string YieldId { get; set; } = string.Empty;

    public YieldProviderFaultKind Kind { get; set; }

    /// <summary>
    /// Only SLOW has a delay.
    /// </summary>
    public int? DelaySeconds { get; set; }

    /// <summary>
    /// The number of calls until the fault stops. Null has no limit.
    /// </summary>
    public int? RemainingCalls { get; set; }

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
