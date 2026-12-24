using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Waterblocks.Api.Models;

/// <summary>
/// One investment product: a deposit of the underlying asset gives the share asset. All workspaces use the same pools.
/// </summary>
public class SmartContractPool
{
    [Key]
    [MaxLength(50)]
    public string Id { get; set; } = Guid.NewGuid().ToString();

    [Required]
    [MaxLength(100)]
    public string Name { get; set; } = string.Empty;

    [Required]
    [MaxLength(50)]
    public string UnderlyingAssetId { get; set; } = string.Empty;

    [Required]
    [MaxLength(50)]
    public string ShareAssetId { get; set; } = string.Empty;

    /// <summary>
    /// The quantity of the underlying asset that one share gives.
    /// </summary>
    [Column(TypeName = "decimal(36,18)")]
    public decimal SharePrice { get; set; } = 1m;

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public Asset UnderlyingAsset { get; set; } = null!;
    public Asset ShareAsset { get; set; } = null!;
    public ICollection<SmartContract> Contracts { get; set; } = new List<SmartContract>();
}
