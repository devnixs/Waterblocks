using System.ComponentModel.DataAnnotations;

namespace Waterblocks.Api.Models;

/// <summary>
/// One address on one chain that accepts calls for a pool.
/// </summary>
public class SmartContract
{
    [Key]
    [MaxLength(50)]
    public string Id { get; set; } = Guid.NewGuid().ToString();

    [Required]
    [MaxLength(100)]
    public string Name { get; set; } = string.Empty;

    [Required]
    [MaxLength(50)]
    public string NativeAssetId { get; set; } = string.Empty;

    /// <summary>
    /// The contract address in lowercase.
    /// </summary>
    [Required]
    [MaxLength(42)]
    public string Address { get; set; } = string.Empty;

    [Required]
    [MaxLength(50)]
    public string PoolId { get; set; } = string.Empty;

    public bool IsPaused { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public SmartContractPool Pool { get; set; } = null!;
    public ICollection<SmartContractFunction> Functions { get; set; } = new List<SmartContractFunction>();
}
