using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Waterblocks.Api.Dtos.Admin;
using Waterblocks.Api.Dtos.Fireblocks;
using Waterblocks.Api.Infrastructure;
using Waterblocks.Api.Infrastructure.Db;
using Waterblocks.Api.Models;
using Waterblocks.Api.Services.SmartContracts;

namespace Waterblocks.Api.Services;

public interface ITransactionViewService
{
    Task<HashSet<string>> GetWorkspaceAddressesAsync(string workspaceId);
    IQueryable<Transaction> ApplyWorkspaceAddressFilter(IQueryable<Transaction> query, string workspaceId);
    Task<IReadOnlyDictionary<string, AddressOwnership>> BuildAddressOwnershipLookupAsync(IEnumerable<Transaction> transactions, string workspaceId);
    Task<IReadOnlyDictionary<string, AddressOwnership>> BuildAddressOwnershipLookupAsync(IEnumerable<Transaction> transactions, IEnumerable<string> workspaceIds);
    Task<IReadOnlyDictionary<string, AddressOwnership>> BuildAddressOwnershipLookupAsync(string assetId, IEnumerable<string> addresses);
    AddressOwnership? ResolveOwnership(IReadOnlyDictionary<string, AddressOwnership> lookup, string assetId, string? address);
    TransactionDto MapToFireblocksDto(Transaction transaction, IReadOnlyDictionary<string, AddressOwnership> addressLookup, string? workspaceId);
    AdminTransactionDto MapToAdminDto(Transaction transaction, IReadOnlyDictionary<string, AddressOwnership> addressLookup, string? workspaceId);
}

public sealed class TransactionViewService : ITransactionViewService
{
    private readonly FireblocksDbContext _context;

    public TransactionViewService(FireblocksDbContext context)
    {
        _context = context;
    }

    public async Task<HashSet<string>> GetWorkspaceAddressesAsync(string workspaceId)
    {
        if (string.IsNullOrWhiteSpace(workspaceId))
        {
            return new HashSet<string>();
        }

        var addresses = await _context.Addresses
            .Include(a => a.Wallet)
            .ThenInclude(w => w.VaultAccount)
            .Where(a => a.Wallet.VaultAccount.WorkspaceId == workspaceId)
            .Select(a => a.AddressValue)
            .ToListAsync();

        return addresses.ToHashSet();
    }

    public IQueryable<Transaction> ApplyWorkspaceAddressFilter(IQueryable<Transaction> query, string workspaceId)
    {
        if (string.IsNullOrWhiteSpace(workspaceId))
        {
            return query.Where(_ => false);
        }

        return query.Where(t =>
            _context.Addresses
                .Join(
                    _context.Assets,
                    address => address.Wallet.AssetId,
                    asset => asset.AssetId,
                    (address, asset) => new { Address = address, Asset = asset })
                .Any(entry =>
                    entry.Address.Wallet.VaultAccount.WorkspaceId == workspaceId &&
                    entry.Address.Wallet.AssetId == t.AssetId &&
                    (entry.Asset.IsCaseSensitive
                        ? (entry.Address.AddressValue == t.SourceAddress ||
                           entry.Address.AddressValue == t.DestinationAddress)
                        : (entry.Address.AddressValue.ToLower() == (t.SourceAddress ?? string.Empty).ToLower() ||
                           entry.Address.AddressValue.ToLower() == (t.DestinationAddress ?? string.Empty).ToLower()))));
    }

    public Task<IReadOnlyDictionary<string, AddressOwnership>> BuildAddressOwnershipLookupAsync(
        IEnumerable<Transaction> transactions,
        string workspaceId)
    {
        return BuildAddressOwnershipLookupAsync(transactions, new[] { workspaceId });
    }

    public async Task<IReadOnlyDictionary<string, AddressOwnership>> BuildAddressOwnershipLookupAsync(
        IEnumerable<Transaction> transactions,
        IEnumerable<string> workspaceIds)
    {
        var transactionList = transactions.ToList();
        if (transactionList.Count == 0)
        {
            return new Dictionary<string, AddressOwnership>();
        }

        var workspaceIdList = workspaceIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id!)
            .Distinct()
            .ToList();

        if (workspaceIdList.Count == 0)
        {
            return new Dictionary<string, AddressOwnership>();
        }

        var assetIds = transactionList
            .Select(t => t.AssetId)
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct()
            .ToList();

        if (assetIds.Count == 0)
        {
            return new Dictionary<string, AddressOwnership>();
        }

        var assetPolicies = await _context.Assets
            .Where(a => assetIds.Contains(a.AssetId))
            .Select(a => new { a.AssetId, a.IsCaseSensitive })
            .ToDictionaryAsync(a => a.AssetId, a => a.IsCaseSensitive);

        var requestedByAsset = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var transaction in transactionList)
        {
            var isCaseSensitive = assetPolicies.GetValueOrDefault(transaction.AssetId, true);
            if (!requestedByAsset.TryGetValue(transaction.AssetId, out var requested))
            {
                requested = new HashSet<string>(StringComparer.Ordinal);
                requestedByAsset[transaction.AssetId] = requested;
            }

            requested.Add(AddressComparison.Normalize(transaction.SourceAddress, isCaseSensitive));
            requested.Add(AddressComparison.Normalize(transaction.DestinationAddress, isCaseSensitive));
        }

        var addresses = await _context.Addresses
            .Include(a => a.Wallet)
            .ThenInclude(w => w.VaultAccount)
            .ThenInclude(v => v.Workspace)
            .Where(a =>
                workspaceIdList.Contains(a.Wallet.VaultAccount.WorkspaceId) &&
                assetIds.Contains(a.Wallet.AssetId))
            .ToListAsync();

        var filteredAddresses = addresses
            .Where(address =>
            {
                var assetId = address.Wallet.AssetId;
                if (!requestedByAsset.TryGetValue(assetId, out var requested))
                {
                    return false;
                }

                var isCaseSensitive = assetPolicies.GetValueOrDefault(assetId, true);
                return requested.Contains(AddressComparison.Normalize(address.AddressValue, isCaseSensitive));
            })
            .ToList();

        return BuildAddressOwnershipLookup(filteredAddresses, assetPolicies);
    }

    public async Task<IReadOnlyDictionary<string, AddressOwnership>> BuildAddressOwnershipLookupAsync(
        string assetId,
        IEnumerable<string> addresses)
    {
        var addressValues = addresses
            .Where(address => !string.IsNullOrWhiteSpace(address))
            .Select(address => address.Trim())
            .Distinct()
            .ToList();

        if (addressValues.Count == 0)
        {
            return new Dictionary<string, AddressOwnership>();
        }

        var asset = await _context.Assets.FindAsync(assetId);
        var isCaseSensitive = asset?.IsCaseSensitive ?? true;
        var blockchainId = asset?.NativeAsset ?? assetId;
        var normalizedRequested = addressValues
            .Select(address => AddressComparison.Normalize(address, isCaseSensitive))
            .ToHashSet(StringComparer.Ordinal);

        var addressEntities = await _context.Addresses
            .Include(a => a.Wallet)
            .ThenInclude(w => w.VaultAccount)
            .ThenInclude(v => v.Workspace)
            .Join(
                _context.Assets.Where(a =>
                    a.AssetId == blockchainId ||
                    a.NativeAsset == blockchainId),
                address => address.Wallet.AssetId,
                chainAsset => chainAsset.AssetId,
                (address, _) => address)
            .ToListAsync();

        var lookup = new Dictionary<string, AddressOwnership>();
        foreach (var addressEntity in addressEntities)
        {
            var wallet = addressEntity.Wallet;
            var vault = wallet?.VaultAccount;
            if (wallet == null || vault == null)
            {
                continue;
            }

            var normalizedAddress = AddressComparison.Normalize(addressEntity.AddressValue, isCaseSensitive);
            if (!normalizedRequested.Contains(normalizedAddress))
            {
                continue;
            }

            var key = BuildAddressKey(assetId, addressEntity.AddressValue);
            if (!lookup.ContainsKey(key))
            {
                lookup[key] = new AddressOwnership(
                    vault.Id,
                    vault.Name,
                    vault.WorkspaceId,
                    vault.Workspace.Name,
                    addressEntity.Description);
            }

            if (!isCaseSensitive)
            {
                var caseInsensitiveKey = BuildCaseInsensitiveAddressKey(assetId, addressEntity.AddressValue);
                if (!lookup.ContainsKey(caseInsensitiveKey))
                {
                    lookup[caseInsensitiveKey] = new AddressOwnership(
                        vault.Id,
                        vault.Name,
                        vault.WorkspaceId,
                        vault.Workspace.Name,
                        addressEntity.Description);
                }
            }
        }

        return lookup;
    }

    public AddressOwnership? ResolveOwnership(
        IReadOnlyDictionary<string, AddressOwnership> lookup,
        string assetId,
        string? address)
    {
        if (string.IsNullOrWhiteSpace(address))
        {
            return null;
        }

        if (lookup.TryGetValue(BuildAddressKey(assetId, address), out var ownership))
        {
            return ownership;
        }

        return lookup.TryGetValue(BuildCaseInsensitiveAddressKey(assetId, address), out var caseInsensitiveOwnership)
            ? caseInsensitiveOwnership
            : null;
    }

    public TransactionDto MapToFireblocksDto(
        Transaction transaction,
        IReadOnlyDictionary<string, AddressOwnership> addressLookup,
        string? workspaceId)
    {
        var createdAtUnix = (decimal)transaction.CreatedAt.ToUnixTimeMilliseconds();
        var lastUpdatedUnix = (decimal)transaction.UpdatedAt.ToUnixTimeMilliseconds();
        var amountStr = transaction.Amount.ToString("G29", CultureInfo.InvariantCulture);
        var requestedAmountStr = transaction.RequestedAmount.ToString("G29", CultureInfo.InvariantCulture);
        var networkFeeStr = transaction.NetworkFee.ToString("G29", CultureInfo.InvariantCulture);
        var serviceFeeStr = transaction.ServiceFee.ToString("G29", CultureInfo.InvariantCulture);
        // netAmount is what the recipient receives after any service fees
        // NetworkFee is paid to the network (miners/validators), not deducted from recipient
        // When TreatAsGrossAmount=true, the Amount already has fees deducted from the requested amount
        var netAmount = transaction.Amount - transaction.ServiceFee;
        var netAmountStr = netAmount.ToString("G29", CultureInfo.InvariantCulture);
        var sourceOwnership = ResolveOwnership(addressLookup, transaction.AssetId, transaction.SourceAddress);
        var destinationOwnership = ResolveDestinationOwnership(addressLookup, transaction);
        var sourceType = transaction.IsSourceAddressUnavailable
            ? TransferPeerType.UNKNOWN
            : sourceOwnership != null
                ? TransferPeerType.VAULT_ACCOUNT
                : TransferPeerType.ONE_TIME_ADDRESS;
        var destinationType = destinationOwnership != null ? TransferPeerType.VAULT_ACCOUNT : TransferPeerType.ONE_TIME_ADDRESS;
        var peerSubType = transaction.IsSourceAddressUnavailable ? string.Empty : "DEFAULT";
        var sourcePeer = new TransferPeerPathResponseDto
        {
            Type = sourceType,
            Id = sourceOwnership?.VaultAccountId ?? string.Empty,
            Name = transaction.IsSourceAddressUnavailable
                ? "External"
                : sourceOwnership?.VaultAccountName ?? string.Empty,
            SubType = peerSubType,
            VirtualType = transaction.IsSourceAddressUnavailable ? null : "UNKNOWN",
            VirtualId = transaction.IsSourceAddressUnavailable ? null : string.Empty,
        };
        var destinationPeer = new TransferPeerPathResponseDto
        {
            Type = destinationType,
            Id = destinationOwnership?.VaultAccountId ?? string.Empty,
            Name = destinationOwnership?.VaultAccountName ?? string.Empty,
            SubType = peerSubType,
            VirtualType = transaction.IsSourceAddressUnavailable ? null : "UNKNOWN",
            VirtualId = transaction.IsSourceAddressUnavailable ? null : string.Empty,
        };

        if (transaction.CollateralDirection == CollateralDirection.REMOVE)
        {
            sourcePeer = BuildExchangePeer(transaction);
        }
        else if (transaction.CollateralDirection == CollateralDirection.ADD)
        {
            destinationPeer = BuildExchangePeer(transaction);
        }

        return new TransactionDto
        {
            Id = TransactionCompositeId.Build(workspaceId, transaction.Id),
            AssetId = transaction.AssetId,
            Source = sourcePeer,
            Destination = destinationPeer,
            RequestedAmount = requestedAmountStr,
            Amount = amountStr,
            NetAmount = netAmountStr,
            AmountUSD = null,
            Fee = transaction.Fee.ToString("G29", CultureInfo.InvariantCulture),
            ServiceFee = serviceFeeStr,
            NetworkFee = networkFeeStr,
            CreatedAt = createdAtUnix,
            LastUpdated = lastUpdatedUnix,
            Status = transaction.State.ToString(),
            TxHash = transaction.Hash ?? string.Empty,
            Tag = transaction.DestinationTag ?? string.Empty,
            SubStatus = transaction.SubStatus,
            ErrorDescription = transaction.IsContractCall &&
                transaction.SubStatus == ContractCallRules.ExecutionFailedSubStatus
                    ? transaction.FailureReason
                    : null,
            DestinationAddress = transaction.DestinationAddress ?? string.Empty,
            SourceAddress = transaction.SourceAddress ?? string.Empty,
            DestinationAddressDescription = destinationOwnership?.AddressDescription ?? string.Empty,
            DestinationTag = transaction.DestinationTag ?? string.Empty,
            SignedBy = new List<string>(),
            CreatedBy = string.Empty,
            RejectedBy = string.Empty,
            AddressType = transaction.IsSourceAddressUnavailable ? string.Empty : "PERMANENT",
            Note = transaction.Note ?? string.Empty,
            ExchangeTxId = string.Empty,
            FeeCurrency = transaction.FeeCurrency ?? transaction.AssetId ?? string.Empty,
            Operation = transaction.Operation ?? "TRANSFER",
            NetworkRecords = MapNetworkRecords(transaction),
            AmlScreeningResult = new AmlScreeningResultDto
            {
                Provider = string.Empty,
                Payload = new Dictionary<string, object>(),
            },
            CustomerRefId = transaction.CustomerRefId ?? string.Empty,
            NumOfConfirmations = transaction.Confirmations,
            SignedMessages = new List<SignedMessageDto>(),
            ExtraParameters = transaction.ContractCallData == null
                ? new Dictionary<string, object>()
                : new Dictionary<string, object> { ["contractCallData"] = transaction.ContractCallData },
            ExternalTxId = transaction.ExternalTxId ?? string.Empty,
            ReplacedTxHash = transaction.ReplacedByTxId != null ? transaction.Hash ?? string.Empty : string.Empty,
            Destinations = new List<TransactionResponseDestinationDto>(),
            BlockInfo = new BlockInfoDto
            {
                BlockHeight = transaction.BlockHeight ?? "100",
                BlockHash = transaction.BlockHash ?? "xxxyyy",
            },
            AuthorizationInfo = new AuthorizationInfoDto
            {
                AllowOperatorAsAuthorizer = false,
                Logic = "AND",
                Groups = new List<AuthorizationGroupDto>(),
            },
            AmountInfo = new AmountInfoDto
            {
                Amount = amountStr,
                RequestedAmount = requestedAmountStr,
                NetAmount = netAmountStr,
                AmountUSD = string.Empty,
            },
            FeeInfo = new FeeInfoDto
            {
                NetworkFee = networkFeeStr,
                ServiceFee = transaction.ServiceFee == 0 ? null : serviceFeeStr,
            },
            Index = transaction.TransactionIndex,
            BlockchainIndex = string.Empty,
            AssetType = "BASE_ASSET",
        };
    }

    public AdminTransactionDto MapToAdminDto(
        Transaction transaction,
        IReadOnlyDictionary<string, AddressOwnership> addressLookup,
        string? workspaceId)
    {
        var sourceOwnership = ResolveOwnership(addressLookup, transaction.AssetId, transaction.SourceAddress);
        var destinationOwnership = ResolveDestinationOwnership(addressLookup, transaction);
        var sourceType = sourceOwnership != null ? AdminTransactionPartyType.INTERNAL : AdminTransactionPartyType.EXTERNAL;
        var destinationType = destinationOwnership != null ? AdminTransactionPartyType.INTERNAL : AdminTransactionPartyType.EXTERNAL;

        return new AdminTransactionDto
        {
            Id = TransactionCompositeId.Build(workspaceId, transaction.Id),
            VaultAccountId = transaction.VaultAccountId,
            AssetId = transaction.AssetId,
            SourceType = sourceType,
            SourceAddress = transaction.SourceAddress,
            IsSourceAddressUnavailable = transaction.IsSourceAddressUnavailable,
            SourceVaultAccountName = sourceOwnership?.VaultAccountName,
            DestinationType = destinationType,
            DestinationVaultAccountName = destinationOwnership?.VaultAccountName,
            Amount = transaction.Amount.ToString("F18", CultureInfo.InvariantCulture),
            DestinationAddress = transaction.DestinationAddress,
            DestinationTag = transaction.DestinationTag,
            State = transaction.State.ToString(),
            Hash = transaction.Hash,
            TransactionIndex = transaction.TransactionIndex,
            BlockHeight = transaction.BlockHeight,
            BlockHash = transaction.BlockHash,
            Fee = transaction.Fee.ToString("F18", CultureInfo.InvariantCulture),
            NetworkFee = transaction.NetworkFee.ToString("F18", CultureInfo.InvariantCulture),
            FeeCurrency = transaction.FeeCurrency ?? transaction.AssetId,
            TreatAsGrossAmount = transaction.TreatAsGrossAmount,
            IsFrozen = transaction.IsFrozen,
            FailureReason = transaction.FailureReason,
            ReplacedByTxId = transaction.ReplacedByTxId == null
                ? null
                : TransactionCompositeId.Build(workspaceId, transaction.ReplacedByTxId),
            Confirmations = transaction.Confirmations,
            CreatedAt = transaction.CreatedAt,
            UpdatedAt = transaction.UpdatedAt,
            InitiatedBy = transaction.InitiatedBy,
            ExchangeAccountId = transaction.ExchangeAccountId,
            ExchangeAccountName = transaction.ExchangeAccountName,
            CollateralDirection = transaction.CollateralDirection?.ToString(),
            Operation = transaction.Operation ?? "TRANSFER",
            ContractCallData = transaction.ContractCallData,
            NetworkRecords = MapNetworkRecords(transaction),
        };
    }

    /// <summary>
    /// The destination of a contract call is a contract, also when a vault has the same address.
    /// </summary>
    private AddressOwnership? ResolveDestinationOwnership(
        IReadOnlyDictionary<string, AddressOwnership> addressLookup,
        Transaction transaction)
    {
        return transaction.IsContractCall
            ? null
            : ResolveOwnership(addressLookup, transaction.AssetId, transaction.DestinationAddress);
    }

    private static List<NetworkRecordDto> MapNetworkRecords(Transaction transaction)
    {
        return (transaction.NetworkRecords ?? [])
            .Select(record =>
            {
                var vault = new TransferPeerPathResponseDto
                {
                    Type = TransferPeerType.VAULT_ACCOUNT,
                    Id = record.VaultAccountId,
                    Name = record.VaultAccountName,
                };
                var contract = new TransferPeerPathResponseDto
                {
                    Type = TransferPeerType.CONTRACT,
                    Id = string.Empty,
                    Name = string.Empty,
                };
                return new NetworkRecordDto
                {
                    Source = record.IsSent ? vault : contract,
                    Destination = record.IsSent ? contract : vault,
                    SourceAddress = record.IsSent ? record.VaultAddress : record.ContractAddress,
                    DestinationAddress = record.IsSent ? record.ContractAddress : record.VaultAddress,
                    AssetId = record.AssetId,
                    NetAmount = record.NetAmount,
                    NetworkFee = "0",
                    TxHash = transaction.Hash ?? string.Empty,
                    IsDropped = false,
                    Index = record.Index,
                };
            })
            .ToList();
    }

    private static TransferPeerPathResponseDto BuildExchangePeer(Transaction transaction)
    {
        return new TransferPeerPathResponseDto
        {
            Type = TransferPeerType.EXCHANGE_ACCOUNT,
            Id = transaction.ExchangeAccountId,
            Name = transaction.ExchangeAccountName,
            SubType = transaction.ExchangeType ?? string.Empty,
        };
    }

    private static IReadOnlyDictionary<string, AddressOwnership> BuildAddressOwnershipLookup(
        IEnumerable<Address> addresses,
        IReadOnlyDictionary<string, bool> assetPolicies)
    {
        var lookup = new Dictionary<string, AddressOwnership>();
        foreach (var address in addresses)
        {
            var wallet = address.Wallet;
            var vault = wallet?.VaultAccount;
            if (wallet == null || vault == null)
            {
                continue;
            }

            var isCaseSensitive = assetPolicies.GetValueOrDefault(wallet.AssetId, true);
            var key = BuildAddressKey(wallet.AssetId, address.AddressValue);
            if (!lookup.ContainsKey(key))
            {
                lookup[key] = new AddressOwnership(
                    vault.Id,
                    vault.Name,
                    vault.WorkspaceId,
                    vault.Workspace.Name,
                    address.Description);
            }

            if (!isCaseSensitive)
            {
                var caseInsensitiveKey = BuildCaseInsensitiveAddressKey(wallet.AssetId, address.AddressValue);
                if (!lookup.ContainsKey(caseInsensitiveKey))
                {
                    lookup[caseInsensitiveKey] = new AddressOwnership(
                        vault.Id,
                        vault.Name,
                        vault.WorkspaceId,
                        vault.Workspace.Name,
                        address.Description);
                }
            }
        }

        return lookup;
    }

    private static string BuildAddressKey(string assetId, string address)
    {
        return AddressComparison.BuildAssetAddressKey(assetId, address, isCaseSensitive: true);
    }

    private static string BuildCaseInsensitiveAddressKey(string assetId, string? address)
    {
        return AddressComparison.BuildAssetAddressKey(assetId, address, isCaseSensitive: false);
    }
}

public sealed record AddressOwnership(
    string VaultAccountId,
    string VaultAccountName,
    string WorkspaceId,
    string WorkspaceName,
    string? AddressDescription);
