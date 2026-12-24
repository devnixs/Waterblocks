using System.Text.Json.Serialization;

namespace Waterblocks.Api.Dtos.Fireblocks;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TransferPeerType
{
    VAULT_ACCOUNT,
    ONE_TIME_ADDRESS,
    UNKNOWN,
    EXCHANGE_ACCOUNT,

    /// <summary>
    /// The contract side of a network record. No request accepts it.
    /// </summary>
    CONTRACT,
}
