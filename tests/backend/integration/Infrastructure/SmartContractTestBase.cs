using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Numerics;
using System.Text.Json;
using FluentAssertions;
using Xunit;

namespace Waterblocks.IntegrationTests.Infrastructure;

/// <summary>
/// Base for the contract call tests: funded vaults, calldata that the test builds word by word, and exact balances.
/// </summary>
public abstract class SmartContractTestBase : IAsyncLifetime
{
    protected const string UsdcVault = "0xbeef088055857739C12CD3765F20b7679Def0f51";
    protected const string UsdtVault = "0xbeef003C68896c7D2c3c60d363e8d71a49Ab2bf9";
    protected const string EthRouter = "0x16D5A408e807db8eF7c578279BEeEe6b228f1c1C";
    protected const string EthShareToken = "0xae78736Cd615f374D3085123A210448E74Fc6393";
    protected const string EthAggregator = "0x1231DEB6f5749EF6cE6943a275A1D3E7486F4EaE";
    protected const string UsdcToken = "0xa0b86991c6218b36c1d19d4a2e9eb0ce3606eb48";
    protected const string UsdtToken = "0xdac17f958d2ee523a2206206994597c13d831ec7";
    protected const string UsdcShare = "STEAKUSDC_ETH_9L5X";
    protected const string UsdtShare = "STEAKUSDT_ETH_R95O";
    protected const string EthShare = "RETH";

    protected const string Approve = "0x095ea7b3";
    protected const string Deposit = "0x6e553f65";
    protected const string Mint = "0x94bf804d";
    protected const string Withdraw = "0xb460af94";
    protected const string Redeem = "0xba087652";
    protected const string Burn = "0x42966c68";
    protected const string SwapTo = "0x55362f4d";
    protected const string SwapToNative = "0x733214a3";

    protected const string ExecutionFailed = "SMART_CONTRACT_EXECUTION_FAILED";
    protected const string InvalidCallData = "INVALID_CONTRACT_CALL_DATA";

    /// <summary>
    /// The network fee of one ETH transaction in all_assets.json.
    /// </summary>
    protected const decimal EthFee = 0.002m;

    protected static readonly BigInteger MaxUint256 = BigInteger.Pow(2, 256) - 1;
    protected static readonly BigInteger OneShare = BigInteger.Pow(10, 18);

    protected IntegrationTestFixture Fixture { get; } = new();
    protected HttpClient Http => Fixture.HttpClient;

    public virtual Task InitializeAsync() => Fixture.InitializeAsync();
    public virtual Task DisposeAsync() => Fixture.DisposeAsync();

    protected sealed record Vault(string Id, string Address);

    /// <summary>
    /// Creates a vault with an ETH wallet and the given balances.
    /// </summary>
    protected async Task<Vault> CreateVaultAsync(decimal eth = 1m, params (string AssetId, decimal Amount)[] balances)
    {
        var vault = await Fixture.AdminClient.CreateVaultAsync($"Yield vault {Guid.NewGuid():N}");
        var wallet = await Fixture.AdminClient.CreateWalletAsync(vault.Data!.Id, "ETH");
        var result = new Vault(vault.Data.Id, wallet.Data!.DepositAddress!);
        if (eth > 0)
        {
            await FundAsync(result, "ETH", eth);
        }

        foreach (var (assetId, amount) in balances)
        {
            await FundAsync(result, assetId, amount);
        }

        return result;
    }

    protected async Task FundAsync(Vault vault, string assetId, decimal amount)
    {
        var deposit = await Fixture.AdminClient.CreateTransactionAsync(new CreateTransactionRequest
        {
            AssetId = assetId,
            DestinationAddress = vault.Address,
            Amount = amount.ToString(CultureInfo.InvariantCulture),
        });
        deposit.IsSuccess.Should().BeTrue(deposit.Error?.Message);
        deposit.Data!.State.Should().Be("COMPLETED");
    }

    protected static string Word(BigInteger value) => value.ToString("x", CultureInfo.InvariantCulture).TrimStart('0').PadLeft(64, '0');

    protected static string Word(string address) => address[2..].ToLowerInvariant().PadLeft(64, '0');

    protected static string Encode(string selector, params string[] words) => selector + string.Concat(words);

    protected static string ApproveData(string spender, BigInteger amount) => Encode(Approve, Word(spender), Word(amount));

    protected static string DepositData(BigInteger assets, Vault vault) => Encode(Deposit, Word(assets), Word(vault.Address));

    protected static string RedeemData(BigInteger shares, Vault vault) =>
        Encode(Redeem, Word(shares), Word(vault.Address), Word(vault.Address));

    /// <summary>
    /// A swap of the share token to ETH. The shares are word 4 of the dynamic tuple of argument 5.
    /// </summary>
    protected static string SwapToNativeData(BigInteger shares, string receiver) => Encode(
        SwapToNative,
        Word(0), Word(0xc0), Word(0xe0), Word(receiver), Word(1), Word(0x100), Word(0), Word(0),
        Word(EthRouter), Word(EthRouter), Word(EthShareToken), Word(0), Word(shares), Word(0xe0), Word(1), Word(0));

    protected static Dictionary<string, object?> CallBody(
        string vaultId,
        string contractAddress,
        string? callData,
        string amount = "0",
        string? externalTxId = null)
    {
        return new Dictionary<string, object?>
        {
            ["operation"] = "CONTRACT_CALL",
            ["assetId"] = "ETH",
            ["source"] = new { type = "VAULT_ACCOUNT", id = vaultId },
            ["destination"] = new { type = "ONE_TIME_ADDRESS", oneTimeAddress = new { address = contractAddress } },
            ["amount"] = amount,
            ["extraParameters"] = new { contractCallData = callData },
            ["externalTxId"] = externalTxId,
        };
    }

    protected async Task<string> SubmitCallAsync(
        Vault vault,
        string contractAddress,
        string callData,
        string amount = "0",
        string? externalTxId = null)
    {
        var reply = await ReadOkAsync(await Http.PostAsJsonAsync(
            "/transactions",
            CallBody(vault.Id, contractAddress, callData, amount, externalTxId)));
        reply.GetProperty("status").GetString().Should().Be("SUBMITTED");
        return reply.GetProperty("id").GetString()!;
    }

    /// <summary>
    /// Submits a call, completes it with the admin actions and returns the Fireblocks-compatible read.
    /// </summary>
    protected async Task<JsonElement> RunCallAsync(
        Vault vault,
        string contractAddress,
        string callData,
        string amount = "0")
    {
        var id = await SubmitCallAsync(vault, contractAddress, callData, amount);
        var result = await Fixture.AdminClient.CompleteTransactionFullCycleAsync(id);
        result.IsSuccess.Should().BeTrue(result.Error?.Message);
        return await GetTransactionAsync(id);
    }

    protected async Task<JsonElement> RunCompletedCallAsync(
        Vault vault,
        string contractAddress,
        string callData,
        string amount = "0")
    {
        var transaction = await RunCallAsync(vault, contractAddress, callData, amount);
        transaction.GetProperty("status").GetString().Should().Be("COMPLETED", transaction.ToString());
        return transaction;
    }

    protected async Task<JsonElement> GetTransactionAsync(string id)
    {
        return await ReadOkAsync(await Http.GetAsync($"/transactions/{id}"));
    }

    protected async Task<decimal> BalanceAsync(Vault vault, string assetId) => (await WalletAsync(vault, assetId))?.Balance ?? 0m;

    protected async Task<decimal> PendingAsync(Vault vault, string assetId) => (await WalletAsync(vault, assetId))?.Pending ?? 0m;

    protected async Task<(decimal Balance, decimal Pending)?> WalletAsync(Vault vault, string assetId)
    {
        var reply = await Fixture.AdminClient.GetVaultAsync(vault.Id);
        var wallet = reply.Data!.Wallets.SingleOrDefault(item => item.AssetId == assetId);
        return wallet == null
            ? null
            : (decimal.Parse(wallet.Balance, CultureInfo.InvariantCulture), decimal.Parse(wallet.Pending, CultureInfo.InvariantCulture));
    }

    protected static void AssertRecord(
        JsonElement transaction,
        int index,
        bool isSent,
        Vault vault,
        string contractAddress,
        string assetId,
        string netAmount)
    {
        var record = transaction.GetProperty("networkRecords")[index];
        var vaultPeer = record.GetProperty(isSent ? "source" : "destination");
        var contractPeer = record.GetProperty(isSent ? "destination" : "source");
        vaultPeer.GetProperty("type").GetString().Should().Be("VAULT_ACCOUNT");
        vaultPeer.GetProperty("id").GetString().Should().Be(vault.Id);
        vaultPeer.GetProperty("name").GetString().Should().StartWith("Yield vault ");
        contractPeer.GetProperty("type").GetString().Should().Be("CONTRACT");
        contractPeer.GetProperty("id").GetString().Should().BeEmpty();
        record.GetProperty(isSent ? "sourceAddress" : "destinationAddress").GetString().Should().Be(vault.Address);
        record.GetProperty(isSent ? "destinationAddress" : "sourceAddress").GetString().Should().Be(contractAddress);
        record.GetProperty("assetId").GetString().Should().Be(assetId);
        record.GetProperty("netAmount").GetString().Should().Be(netAmount);
        record.GetProperty("networkFee").GetString().Should().Be("0");
        record.GetProperty("isDropped").GetBoolean().Should().BeFalse();
        record.GetProperty("index").GetInt32().Should().Be(index);
        record.GetProperty("txHash").GetString().Should().Be(transaction.GetProperty("txHash").GetString());
    }

    protected async Task<List<JsonElement>> GetPoolsAsync()
    {
        return (await ReadOkAsync(await Http.GetAsync("/admin/smart-contracts/pools")))
            .GetProperty("data").EnumerateArray().ToList();
    }

    protected async Task<JsonElement> GetPoolAsync(string shareAssetId)
    {
        return (await GetPoolsAsync()).Single(pool => pool.GetProperty("shareAssetId").GetString() == shareAssetId);
    }

    protected async Task SetSharePriceAsync(string shareAssetId, string sharePrice)
    {
        var pool = await GetPoolAsync(shareAssetId);
        await ReadOkAsync(await Http.PutAsJsonAsync(
            $"/admin/smart-contracts/pools/{pool.GetProperty("id").GetString()}",
            new { name = pool.GetProperty("name").GetString(), sharePrice }));
    }

    protected async Task<List<JsonElement>> GetAllowancesAsync(Vault vault)
    {
        return (await ReadOkAsync(await Http.GetAsync($"/admin/smart-contracts/allowances?vaultAccountId={vault.Id}")))
            .GetProperty("data").EnumerateArray().ToList();
    }

    protected async Task SetAutoTransitionsAsync(bool enabled)
    {
        await ReadOkAsync(await Http.PostAsJsonAsync("/admin/settings/auto-transitions", new { enabled }));
    }

    protected async Task<JsonElement> WaitForFinalStateAsync(Func<Task<JsonElement>> read)
    {
        var deadline = DateTimeOffset.UtcNow + TimeSpan.FromSeconds(45);
        while (DateTimeOffset.UtcNow < deadline)
        {
            var transaction = await read();
            if (transaction.GetProperty("status").GetString() is "COMPLETED" or "FAILED")
            {
                return transaction;
            }

            await Task.Delay(200);
        }

        throw new TimeoutException("The transaction did not reach a final state");
    }

    protected static async Task<JsonElement> ReadOkAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        response.IsSuccessStatusCode.Should().BeTrue(text);
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }

    protected static async Task AssertAdminErrorAsync(HttpResponseMessage response, HttpStatusCode statusCode, string code)
    {
        var text = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(statusCode, text);
        using var document = JsonDocument.Parse(text);
        var error = document.RootElement.GetProperty("error");
        error.GetProperty("code").GetString().Should().Be(code);
        error.GetProperty("message").GetString().Should().NotBeNullOrWhiteSpace();
    }
}
