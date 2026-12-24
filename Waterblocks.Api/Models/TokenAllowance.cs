using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Numerics;

namespace Waterblocks.Api.Models;

/// <summary>
/// The quantity of a token that a spender contract can take from a vault.
/// </summary>
public class TokenAllowance
{
    /// <summary>
    /// The maximum uint256 value. An allowance of this amount does not decrease.
    /// </summary>
    public static readonly BigInteger Unlimited = BigInteger.Pow(2, 256) - 1;

    [MaxLength(50)]
    public string VaultAccountId { get; set; } = string.Empty;

    [MaxLength(50)]
    public string AssetId { get; set; } = string.Empty;

    /// <summary>
    /// The spender address in lowercase.
    /// </summary>
    [MaxLength(42)]
    public string SpenderAddress { get; set; } = string.Empty;

    /// <summary>
    /// The amount in base units of the asset.
    /// </summary>
    [Column(TypeName = "numeric(78,0)")]
    public BigInteger Amount { get; set; }

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    [NotMapped]
    public bool IsUnlimited => Amount == Unlimited;
}
