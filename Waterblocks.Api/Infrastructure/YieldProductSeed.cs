using Waterblocks.Api.Dtos.Admin;

namespace Waterblocks.Api.Infrastructure;

/// <summary>
/// One product of all_yield_products.json. The pool is the pool of the share asset, and the contracts have addresses,
/// because the ids of the contract catalog are different in each database.
/// </summary>
internal sealed class YieldProductSeed
{
    public string? ShareAssetId { get; set; }
    public string? EnterContractAddress { get; set; }
    public string? ExitContractAddress { get; set; }
    public CreateAdminYieldProductRequestDto Product { get; set; } = new();
}
