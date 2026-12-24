namespace Waterblocks.Api.Models;

/// <summary>
/// One asset that a completed contract call moved between the vault and the contract.
/// </summary>
public sealed record TransactionNetworkRecord
{
    public int Index { get; init; }

    /// <summary>
    /// True when the asset left the vault. False when the vault received it.
    /// </summary>
    public bool IsSent { get; init; }

    public string AssetId { get; init; } = string.Empty;

    /// <summary>
    /// The amount as a decimal string in the unit of the asset.
    /// </summary>
    public string NetAmount { get; init; } = "0";

    public string VaultAccountId { get; init; } = string.Empty;
    public string VaultAccountName { get; init; } = string.Empty;
    public string VaultAddress { get; init; } = string.Empty;
    public string ContractAddress { get; init; } = string.Empty;
}
