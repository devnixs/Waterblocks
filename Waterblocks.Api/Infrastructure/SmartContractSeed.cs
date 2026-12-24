using Waterblocks.Api.Dtos.Admin;

namespace Waterblocks.Api.Infrastructure;

/// <summary>
/// One pool of all_smart_contracts.json, the first content of the contract catalog.
/// </summary>
internal sealed class SmartContractPoolSeed
{
    public string? Name { get; set; }
    public string? UnderlyingAssetId { get; set; }
    public string? ShareAssetId { get; set; }

    /// <summary>
    /// A decimal string, so that the file keeps all the digits.
    /// </summary>
    public string? SharePrice { get; set; }

    public List<SmartContractSeed> Contracts { get; set; } = new();
}

internal sealed class SmartContractSeed
{
    public string? Name { get; set; }
    public string? Address { get; set; }
    public List<AdminSmartContractFunctionDto> Functions { get; set; } = new();
}
