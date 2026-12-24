using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Waterblocks.Api.Models;

public enum CollateralDirection
{
    ADD,
    REMOVE,
}

public class Transaction
{
    public const string ContractCallOperation = "CONTRACT_CALL";
    public const int MaxFailureReasonLength = 500;

    [Key]
    [MaxLength(100)]
    public string Id { get; set; } = Guid.NewGuid().ToString();

    [Required]
    [MaxLength(50)]
    public string VaultAccountId { get; set; } = string.Empty;

    /// <summary>
    /// Optional workspace ID. Transactions can be cross-workspace, so this is kept
    /// for backwards compatibility but is not used for filtering.
    /// The workspace view of a transaction is determined by address ownership.
    /// </summary>
    [MaxLength(50)]
    public string? WorkspaceId { get; set; }

    [Required]
    [MaxLength(50)]
    public string AssetId { get; set; } = string.Empty;

    [Required]
    [MaxLength(500)]
    public string SourceAddress { get; set; } = string.Empty;

    /// <summary>
    /// True when Fireblocks cannot identify the external source of a BTC deposit.
    /// </summary>
    public bool IsSourceAddressUnavailable { get; set; }

    /// <summary>
    /// Fireblocks output ordinal for transactions that share an on-chain hash.
    /// </summary>
    public int? TransactionIndex { get; set; }

    [MaxLength(100)]
    public string? BlockHeight { get; set; }

    [MaxLength(100)]
    public string? BlockHash { get; set; }

    [Required]
    [Column(TypeName = "decimal(36,18)")]
    public decimal Amount { get; set; }

    [Column(TypeName = "decimal(36,18)")]
    public decimal RequestedAmount { get; set; }

    [Required]
    [MaxLength(500)]
    public string DestinationAddress { get; set; } = string.Empty;

    [MaxLength(100)]
    public string? DestinationTag { get; set; }

    [Required]
    public TransactionState State { get; set; } = TransactionState.SUBMITTED;

    [MaxLength(100)]
    public string? SubStatus { get; set; }

    [MaxLength(100)]
    public string? Hash { get; set; }

    [Column(TypeName = "decimal(36,18)")]
    public decimal Fee { get; set; } = 0;

    [Column(TypeName = "decimal(36,18)")]
    public decimal NetworkFee { get; set; } = 0;

    [Column(TypeName = "decimal(36,18)")]
    public decimal ServiceFee { get; set; } = 0;

    public bool IsFrozen { get; set; } = false;

    [MaxLength(MaxFailureReasonLength)]
    public string? FailureReason { get; set; }

    [MaxLength(100)]
    public string? ReplacedByTxId { get; set; }

    public int Confirmations { get; set; } = 0;

    [MaxLength(1000)]
    public string? Note { get; set; }

    [MaxLength(100)]
    public string? ExternalTxId { get; set; }

    [MaxLength(100)]
    public string? CustomerRefId { get; set; }

    /// <summary>
    /// Email of the admin UI user who initiated the transaction, or the API key used for Fireblocks API calls.
    /// </summary>
    [MaxLength(500)]
    public string? InitiatedBy { get; set; }

    [MaxLength(50)]
    public string Operation { get; set; } = "TRANSFER";

    [MaxLength(20)]
    public string? FeeCurrency { get; set; }

    /// <summary>
    /// If true, fee was deducted from the requested amount.
    /// Amount = RequestedAmount - NetworkFee
    /// If false, fee is added on top of the amount.
    /// </summary>
    public bool TreatAsGrossAmount { get; set; } = false;

    /// <summary>
    /// The exchange account on one side of a collateral transfer.
    /// </summary>
    [MaxLength(50)]
    public string? ExchangeAccountId { get; set; }

    [MaxLength(255)]
    public string? ExchangeAccountName { get; set; }

    [MaxLength(50)]
    public string? ExchangeType { get; set; }

    /// <summary>
    /// ADD moves funds from the vault to the collateral vault account. REMOVE moves them back.
    /// </summary>
    public CollateralDirection? CollateralDirection { get; set; }

    /// <summary>
    /// True when the exchange simulator must approve this removal before it can move forward.
    /// </summary>
    public bool RequiresExchangeApproval { get; set; }

    public DateTimeOffset? ExchangeApprovedAt { get; set; }

    /// <summary>
    /// The calldata of a contract call as the client sent it. Null for each other transaction.
    /// </summary>
    public string? ContractCallData { get; set; }

    /// <summary>
    /// The assets that a completed contract call moved. Null when no call moved an asset.
    /// </summary>
    public List<TransactionNetworkRecord>? NetworkRecords { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    [NotMapped]
    public bool IsCollateralTransfer => CollateralDirection != null;

    [NotMapped]
    public bool IsContractCall => ContractCallData != null;

    [NotMapped]
    public bool IsWaitingForExchangeApproval => RequiresExchangeApproval && ExchangeApprovedAt == null;

    /// <summary>
    /// The amount that leaves the collateral vault account in a removal.
    /// </summary>
    [NotMapped]
    public decimal CollateralOutflow => Amount + NetworkFee;

    // Navigation properties
    [ForeignKey(nameof(VaultAccountId))]
    public VaultAccount VaultAccount { get; set; } = null!;

    public void TransitionTo(TransactionState newState)
    {
        State.ValidateTransition(newState);
        State = newState;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void Freeze()
    {
        if (State.IsTerminal())
        {
            throw new InvalidOperationException($"Cannot freeze transaction in terminal state {State}");
        }
        IsFrozen = true;
        UpdatedAt = DateTimeOffset.UtcNow;
    }

    public void Unfreeze()
    {
        if (State.IsTerminal())
        {
            throw new InvalidOperationException($"Cannot unfreeze transaction in terminal state {State}");
        }
        IsFrozen = false;
        UpdatedAt = DateTimeOffset.UtcNow;
    }
}
