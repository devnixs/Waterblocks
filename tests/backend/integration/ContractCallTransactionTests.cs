using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Waterblocks.IntegrationTests.Infrastructure;
using Xunit;

namespace Waterblocks.IntegrationTests;

/// <summary>
/// Tests the CONTRACT_CALL request, its reads and its reserved funds (TEST-031), and code 1439 of an unknown external id.
/// </summary>
public class ContractCallTransactionTests : SmartContractTestBase
{
    private const string UnknownContract = "0x89c6340B1a1f4b25D36cd8B063D49045caF3f818";
    private const string AnyCallData = "0xDEADbeef00";

    [Fact]
    public async Task Call_With_Amount_Zero_Is_Accepted_And_All_Reads_Return_The_CallData()
    {
        var vault = await CreateVaultAsync();
        var externalTxId = $"{Guid.NewGuid()}-0";

        var id = await SubmitCallAsync(vault, UnknownContract, AnyCallData, externalTxId: externalTxId);

        var byId = await GetTransactionAsync(id);
        var byExternalId = await ReadOkAsync(await Http.GetAsync($"/transactions/external_tx_id/{externalTxId}"));
        var list = await ReadOkAsync(await Http.GetAsync("/transactions"));
        var byHash = await ReadOkAsync(await Http.GetAsync($"/transactions?txHash={byId.GetProperty("txHash").GetString()}"));
        byHash.GetArrayLength().Should().Be(1);
        var fromList = list.EnumerateArray().Single(item => item.GetProperty("id").GetString() == id);
        foreach (var read in new[] { byId, byExternalId, fromList, byHash[0] })
        {
            read.GetProperty("id").GetString().Should().Be(id);
            read.GetProperty("operation").GetString().Should().Be("CONTRACT_CALL");
            read.GetProperty("extraParameters").GetProperty("contractCallData").GetString().Should().Be(AnyCallData);
            read.GetProperty("destination").GetProperty("type").GetString().Should().Be("ONE_TIME_ADDRESS");
            read.GetProperty("destinationAddress").GetString().Should().Be(UnknownContract);
            read.GetProperty("source").GetProperty("id").GetString().Should().Be(vault.Id);
            read.GetProperty("assetId").GetString().Should().Be("ETH");
            read.GetProperty("amount").GetString().Should().Be("0");
            read.GetProperty("networkFee").GetString().Should().Be("0.002");
            read.GetProperty("externalTxId").GetString().Should().Be(externalTxId);
            read.GetProperty("networkRecords").GetArrayLength().Should().Be(0);
            read.TryGetProperty("errorDescription", out _).Should().BeFalse();
        }

        var admin = (await ReadOkAsync(await Http.GetAsync($"/admin/transactions/{id}"))).GetProperty("data");
        admin.GetProperty("operation").GetString().Should().Be("CONTRACT_CALL");
        admin.GetProperty("contractCallData").GetString().Should().Be(AnyCallData);
        admin.GetProperty("networkRecords").GetArrayLength().Should().Be(0);
    }

    public static TheoryData<string, string> InvalidRequests => new()
    {
        { "no extraParameters", "contractCallData" },
        { "null calldata", "contractCallData" },
        { "numeric calldata", "contractCallData" },
        { "no prefix", "0x" },
        { "not hexadecimal", "hexadecimal" },
        { "odd length", "even number" },
        { "three bytes", "4 to 16384 bytes" },
        { "too many bytes", "4 to 16384 bytes" },
        { "token asset", "native asset" },
        { "bitcoin asset", "native asset" },
        { "solana asset", "native asset" },
        { "exchange source", "VAULT_ACCOUNT" },
        { "vault destination", "ONE_TIME_ADDRESS" },
        { "no destination", "ONE_TIME_ADDRESS" },
        { "contract destination", "ONE_TIME_ADDRESS" },
        { "short address", "contract address" },
        { "address without prefix", "contract address" },
        { "no address", "contract address" },
        { "negative amount", "negative" },
        { "no amount", "amount" },
        { "text amount", "amount" },
        { "too many decimals", "decimal places" },
        { "gross amount", "treatAsGrossAmount" },
    };

    [Theory]
    [MemberData(nameof(InvalidRequests))]
    public async Task Invalid_Call_Gets_400_And_Creates_No_Transaction(string invalidPart, string messagePart)
    {
        var vault = await CreateVaultAsync(1m, ("USDC", 10m));
        var body = CallBody(vault.Id, UnknownContract, AnyCallData);
        var vaultPeer = new { type = "VAULT_ACCOUNT", id = vault.Id };
        switch (invalidPart)
        {
            case "no extraParameters": body.Remove("extraParameters"); break;
            case "null calldata": body["extraParameters"] = new { contractCallData = (string?)null }; break;
            case "numeric calldata": body["extraParameters"] = new { contractCallData = 12345678 }; break;
            case "no prefix": body["extraParameters"] = new { contractCallData = "deadbeef" }; break;
            case "not hexadecimal": body["extraParameters"] = new { contractCallData = "0xdeadbeeg" }; break;
            case "odd length": body["extraParameters"] = new { contractCallData = "0xdeadbeef0" }; break;
            case "three bytes": body["extraParameters"] = new { contractCallData = "0xdeadbe" }; break;
            case "too many bytes": body["extraParameters"] = new { contractCallData = "0x" + new string('a', 16_385 * 2) }; break;
            case "token asset": body["assetId"] = "USDC"; break;
            case "bitcoin asset": body["assetId"] = "BTC"; break;
            case "solana asset": body["assetId"] = "SOL"; break;
            case "exchange source": body["source"] = new { type = "EXCHANGE_ACCOUNT", id = vault.Id }; break;
            case "vault destination": body["destination"] = vaultPeer; break;
            case "no destination": body.Remove("destination"); break;
            case "contract destination":
                body["destination"] = new { type = "CONTRACT", oneTimeAddress = new { address = UnknownContract } };
                break;
            case "short address": SetAddress(body, UnknownContract[..^1]); break;
            case "address without prefix": SetAddress(body, UnknownContract[2..] + "00"); break;
            case "no address": body["destination"] = new { type = "ONE_TIME_ADDRESS" }; break;
            case "negative amount": body["amount"] = "-0.1"; break;
            case "no amount": body.Remove("amount"); break;
            case "text amount": body["amount"] = "ten"; break;
            case "too many decimals": body["amount"] = "0.0000000000000000001"; break;
            case "gross amount": body["treatAsGrossAmount"] = true; break;
            default: throw new ArgumentOutOfRangeException(nameof(invalidPart));
        }

        var before = await CountTransactionsAsync();

        var response = await Http.PostAsJsonAsync("/transactions", body);

        var text = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, text);
        using var document = JsonDocument.Parse(text);
        document.RootElement.GetProperty("message").GetString().Should().Contain(messagePart);
        document.RootElement.GetProperty("code").GetDecimal().Should().Be(400);
        (await CountTransactionsAsync()).Should().Be(before);
        (await PendingAsync(vault, "ETH")).Should().Be(0);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(16_384)]
    public async Task CallData_Limits_Are_Accepted(int bytes)
    {
        var vault = await CreateVaultAsync();
        var callData = "0x" + new string('a', bytes * 2);

        var id = await SubmitCallAsync(vault, UnknownContract, callData);

        (await GetTransactionAsync(id)).GetProperty("extraParameters").GetProperty("contractCallData").GetString()
            .Should().Be(callData);
    }

    [Fact]
    public async Task A_Contract_Peer_Is_Refused_For_A_Transfer()
    {
        var vault = await CreateVaultAsync();
        var body = CallBody(vault.Id, UnknownContract, null, "0.1");
        body.Remove("operation");
        body["destination"] = new { type = "CONTRACT", oneTimeAddress = new { address = UnknownContract } };

        (await Http.PostAsJsonAsync("/transactions", body)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await PendingAsync(vault, "ETH")).Should().Be(0);
    }

    [Fact]
    public async Task A_Transfer_Still_Refuses_Amount_Zero_And_Returns_No_Contract_Fields()
    {
        var vault = await CreateVaultAsync();
        var body = CallBody(vault.Id, UnknownContract, null);
        body["operation"] = "TRANSFER";
        (await Http.PostAsJsonAsync("/transactions", body)).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        body["amount"] = "0.1";
        body["extraParameters"] = new { contractCallData = AnyCallData };
        var id = (await ReadOkAsync(await Http.PostAsJsonAsync("/transactions", body))).GetProperty("id").GetString()!;
        await Fixture.AdminClient.FailTransactionAsync(id, "Test failure");

        var transfer = await GetTransactionAsync(id);
        transfer.GetProperty("operation").GetString().Should().Be("TRANSFER");
        transfer.GetProperty("extraParameters").EnumerateObject().Should().BeEmpty();
        transfer.GetProperty("networkRecords").GetArrayLength().Should().Be(0);
        transfer.GetProperty("subStatus").GetString().Should().Be("DROPPED_BY_BLOCKCHAIN");
        transfer.TryGetProperty("errorDescription", out _).Should().BeFalse();
        var admin = (await ReadOkAsync(await Http.GetAsync($"/admin/transactions/{id}"))).GetProperty("data");
        admin.TryGetProperty("contractCallData", out _).Should().BeFalse("null fields are not in the reply");
        admin.GetProperty("networkRecords").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Call_Reserves_Its_Amount_And_Its_Fee_And_Cancel_Releases_Them()
    {
        var vault = await CreateVaultAsync();

        var id = await SubmitCallAsync(vault, UnknownContract, AnyCallData, "0.25");

        (await WalletAsync(vault, "ETH")).Should().Be((1m, 0.25m + EthFee));
        await ReadOkAsync(await Http.PostAsync($"/transactions/{id}/cancel", null));
        (await GetTransactionAsync(id)).GetProperty("status").GetString().Should().Be("CANCELLED");
        (await WalletAsync(vault, "ETH")).Should().Be((1m, 0m));
    }

    [Theory]
    [InlineData("reject", new string[0], "REJECTED")]
    [InlineData("cancel", new string[0], "CANCELLED")]
    [InlineData("timeout", new[] { "approve", "sign" }, "TIMEOUT")]
    public async Task Admin_Final_Actions_Release_The_Funds(string action, string[] steps, string state)
    {
        var vault = await CreateVaultAsync();
        var id = await SubmitCallAsync(vault, UnknownContract, AnyCallData, "0.25");
        foreach (var step in steps.Append(action))
        {
            await ReadOkAsync(await Http.PostAsync($"/admin/transactions/{id}/{step}", null));
        }

        (await GetTransactionAsync(id)).GetProperty("status").GetString().Should().Be(state);
        (await WalletAsync(vault, "ETH")).Should().Be((1m, 0m));
    }

    [Theory]
    [InlineData("1")]
    [InlineData("0.9990")]
    public async Task Call_Without_Sufficient_Native_Funds_Gets_400(string amount)
    {
        var vault = await CreateVaultAsync();
        var before = await CountTransactionsAsync();

        var response = await Http.PostAsJsonAsync("/transactions", CallBody(vault.Id, UnknownContract, AnyCallData, amount));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Contain("Insufficient balance");
        (await CountTransactionsAsync()).Should().Be(before);
    }

    [Fact]
    public async Task Drop_Is_Refused_And_Keeps_The_Call()
    {
        var vault = await CreateVaultAsync();
        var id = await SubmitCallAsync(vault, UnknownContract, AnyCallData);

        var response = await Http.PostAsync($"/transactions/{id}/drop", null);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Contain("contract calls");
        (await GetTransactionAsync(id)).GetProperty("status").GetString().Should().Be("SUBMITTED");
    }

    [Fact]
    public async Task Call_To_An_Unknown_Contract_Fails_When_It_Runs()
    {
        var vault = await CreateVaultAsync();

        var transaction = await RunCallAsync(vault, UnknownContract, AnyCallData, "0.25");

        transaction.GetProperty("status").GetString().Should().Be("FAILED");
        transaction.GetProperty("subStatus").GetString().Should().Be(ExecutionFailed);
        transaction.GetProperty("errorDescription").GetString().Should().Contain("Unknown contract address").And.Contain(UnknownContract);
        (await WalletAsync(vault, "ETH")).Should().Be((1m, 0m), "a failed call has no fee");
    }

    [Fact]
    public async Task Contract_Address_Of_A_Vault_Receives_No_Credit_And_Stays_A_One_Time_Address()
    {
        var vault = await CreateVaultAsync();
        var other = await CreateVaultAsync(0m);

        var transaction = await RunCallAsync(vault, other.Address, AnyCallData, "0.25");

        transaction.GetProperty("status").GetString().Should().Be("FAILED");
        transaction.GetProperty("destination").GetProperty("type").GetString().Should().Be("ONE_TIME_ADDRESS");
        (await BalanceAsync(other, "ETH")).Should().Be(0);
        (await BalanceAsync(vault, "ETH")).Should().Be(1);
    }

    [Fact]
    public async Task Admin_Fail_Simulates_A_Revert_With_The_Given_Reason()
    {
        var vault = await CreateVaultAsync();
        var id = await SubmitCallAsync(vault, UnknownContract, AnyCallData, "0.25");

        await Fixture.AdminClient.FailTransactionAsync(id, "execution reverted: paused");

        var transaction = await GetTransactionAsync(id);
        transaction.GetProperty("status").GetString().Should().Be("FAILED");
        transaction.GetProperty("subStatus").GetString().Should().Be(ExecutionFailed);
        transaction.GetProperty("errorDescription").GetString().Should().Be("execution reverted: paused");
        (await WalletAsync(vault, "ETH")).Should().Be((1m, 0m));
    }

    [Fact]
    public async Task Duplicate_External_Id_Gets_1438()
    {
        var vault = await CreateVaultAsync();
        var externalTxId = $"{Guid.NewGuid()}-1";
        await SubmitCallAsync(vault, UnknownContract, AnyCallData, externalTxId: externalTxId);

        var response = await Http.PostAsJsonAsync(
            "/transactions",
            CallBody(vault.Id, UnknownContract, AnyCallData, externalTxId: externalTxId));

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetDecimal().Should().Be(1438);
        (await PendingAsync(vault, "ETH")).Should().Be(EthFee);
    }

    [Fact]
    public async Task Unknown_External_Id_Gets_404_With_Code_1439()
    {
        var externalTxId = $"{Guid.NewGuid()}-0";

        var response = await Http.GetAsync($"/transactions/external_tx_id/{externalTxId}");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        var error = await response.Content.ReadFromJsonAsync<JsonElement>();
        error.GetProperty("code").GetDecimal().Should().Be(1439);
        error.GetProperty("message").GetString().Should().Contain(externalTxId);
    }

    [Fact]
    public async Task External_Id_Of_Another_Workspace_Gets_1439()
    {
        var vault = await CreateVaultAsync();
        var externalTxId = Guid.NewGuid().ToString();
        await SubmitCallAsync(vault, UnknownContract, AnyCallData, externalTxId: externalTxId);
        var (_, otherApiKey) = await Fixture.CreateWorkspaceAsync("Other workspace");
        var other = Fixture.CreateAnonymousHttpClient();
        other.DefaultRequestHeaders.Add("X-API-Key", otherApiKey);

        var response = await other.GetAsync($"/transactions/external_tx_id/{externalTxId}");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetDecimal().Should().Be(1439);
    }

    private static void SetAddress(Dictionary<string, object?> body, string address)
    {
        body["destination"] = new { type = "ONE_TIME_ADDRESS", oneTimeAddress = new { address } };
    }

    private Task<int> CountTransactionsAsync()
    {
        return Fixture.GetDbContext().Transactions.CountAsync();
    }
}
