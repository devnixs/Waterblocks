using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Waterblocks.Api.Models;

/// <summary>
/// One yield of the yield provider simulator. It uses one pool of the contract catalog, and it has no copy of the share
/// price. All workspaces use the same products.
/// </summary>
public class YieldProduct
{
    [Key]
    [MaxLength(200)]
    public string YieldId { get; set; } = string.Empty;

    [Required]
    [MaxLength(50)]
    public string PoolId { get; set; } = string.Empty;

    [Required]
    [MaxLength(50)]
    public string Network { get; set; } = string.Empty;

    public long ChainId { get; set; }

    [Required]
    [MaxLength(100)]
    public string ProviderId { get; set; } = string.Empty;

    /// <summary>
    /// The yield type of the provider API, for example vault.
    /// </summary>
    [Required]
    [MaxLength(50)]
    public string Type { get; set; } = string.Empty;

    [Required]
    [MaxLength(200)]
    public string Name { get; set; } = string.Empty;

    [Required]
    [MaxLength(2000)]
    public string Description { get; set; } = string.Empty;

    [MaxLength(500)]
    public string? LogoUrl { get; set; }

    /// <summary>
    /// The yearly rate as a decimal fraction, for example 0.043 for 4.3%. It does not change the share price.
    /// </summary>
    [Column(TypeName = "decimal(36,18)")]
    public decimal RewardRate { get; set; }

    [Column(TypeName = "decimal(36,18)")]
    public decimal? TvlUsd { get; set; }

    public bool EnterEnabled { get; set; } = true;

    public bool ExitEnabled { get; set; } = true;

    public bool IsListed { get; set; } = true;

    public YieldProductCall Enter { get; set; } = new();
    public YieldProductCall Exit { get; set; } = new();

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public SmartContractPool Pool { get; set; } = null!;
    public ICollection<YieldProviderFault> Faults { get; set; } = new List<YieldProviderFault>();
}

/// <summary>
/// The main step of one direction of a product.
/// </summary>
public class YieldProductCall
{
    /// <summary>
    /// The lowercase address of the contract on the chain of the pool. It is not a foreign key: a tester can delete the
    /// contract, and the product works again when the catalog has a contract with this address.
    /// </summary>
    [Required]
    [MaxLength(42)]
    public string ContractAddress { get; set; } = string.Empty;

    /// <summary>
    /// A selector and 32-byte words. A placeholder such as {assets} is one word.
    /// </summary>
    [Required]
    public string CalldataTemplate { get; set; } = string.Empty;

    [Required]
    [MaxLength(50)]
    public string StepType { get; set; } = string.Empty;

    /// <summary>
    /// The addresses that the product gives as its execution contracts, in lowercase.
    /// </summary>
    public List<string> ExecutionContracts { get; set; } = new();
}
