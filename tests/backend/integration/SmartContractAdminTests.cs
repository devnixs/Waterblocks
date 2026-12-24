using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Waterblocks.IntegrationTests.Infrastructure;
using Xunit;

namespace Waterblocks.IntegrationTests;

/// <summary>
/// Tests the seed of the contract catalog and its Admin API (TEST-036).
/// </summary>
public class SmartContractAdminTests : SmartContractTestBase
{
    private const string NewContract = "0xAbCdEf0000000000000000000000000000000001";

    [Fact]
    public async Task Restart_Keeps_Changed_Rows_And_Restores_Only_Missing_Rows()
    {
        var pool = await GetPoolAsync(UsdcShare);
        var poolId = pool.GetProperty("id").GetString();
        await ReadOkAsync(await Http.PutAsJsonAsync(PoolUrl(poolId), new { name = "Renamed pool", sharePrice = "1.5" }));
        var contract = pool.GetProperty("contracts")[0];
        await ReadOkAsync(await Http.PutAsJsonAsync(ContractUrl(contract), new
        {
            name = "Renamed contract",
            isPaused = true,
            functions = contract.GetProperty("functions"),
        }));
        var router = (await GetPoolAsync(EthShare)).GetProperty("contracts").EnumerateArray()
            .Single(item => item.GetProperty("name").GetString() == "ETH router");
        await ReadOkAsync(await Http.DeleteAsync(ContractUrl(router)));

        using var restarted = Fixture.CreateFactory();
        var pools = (await ReadOkAsync(await restarted.CreateClient().GetAsync("/admin/smart-contracts/pools")))
            .GetProperty("data").EnumerateArray().ToList();

        pools.Should().HaveCount(3);
        var kept = pools.Single(item => item.GetProperty("shareAssetId").GetString() == UsdcShare);
        kept.GetProperty("id").GetString().Should().Be(poolId);
        kept.GetProperty("name").GetString().Should().Be("Renamed pool");
        kept.GetProperty("sharePrice").GetString().Should().Be("1.5");
        kept.GetProperty("contracts").GetArrayLength().Should().Be(1);
        kept.GetProperty("contracts")[0].GetProperty("name").GetString().Should().Be("Renamed contract");
        kept.GetProperty("contracts")[0].GetProperty("isPaused").GetBoolean().Should().BeTrue();
        kept.GetProperty("contracts")[0].GetProperty("functions").GetArrayLength().Should().Be(4);
        pools.Single(item => item.GetProperty("shareAssetId").GetString() == EthShare)
            .GetProperty("contracts").GetArrayLength().Should().Be(3);
    }

    [Fact]
    public async Task Pool_List_Needs_No_Workspace_And_Is_Ordered_By_Name()
    {
        await CreatePoolAsync("aaa pool", "USDT_ERC20", "USDC", "1");

        var reply = await ReadOkAsync(await Fixture.CreateAnonymousHttpClient().GetAsync("/admin/smart-contracts/pools"));

        reply.GetProperty("data").EnumerateArray().Select(pool => pool.GetProperty("name").GetString())
            .Should().Equal("aaa pool", "ETH liquid staking", "USDC Prime", "USDT Prime");
    }

    [Fact]
    public async Task New_Product_From_The_Admin_Api_Accepts_A_Deposit_And_A_Redemption()
    {
        // The product needs no code: its share token is an asset that has no other pool.
        var pool = await CreatePoolAsync("New product", "USDC", "USDT_ERC20", "2");
        var contract = await CreateContractAsync(pool, NewContract, new object[]
        {
            Function("0xb6b55f25", "deposit(uint256)", "DEPOSIT", "ARGUMENT", "0", "ASSET"),
            Function("0x2e1a7d4d", "withdraw(uint256)", "REDEEM", "ARGUMENT", "0", "SHARE"),
        });
        contract.GetProperty("address").GetString().Should().Be(NewContract.ToLowerInvariant());
        contract.GetProperty("nativeAssetId").GetString().Should().Be("ETH");
        var vault = await CreateVaultAsync(1m, ("USDC", 100m));

        await RunCompletedCallAsync(vault, UsdcToken, ApproveData(NewContract, 100_000_000));
        var deposit = await RunCompletedCallAsync(vault, NewContract, Encode("0xb6b55f25", Word(100_000_000)));
        AssertRecord(deposit, 1, isSent: false, vault, NewContract, "USDT_ERC20", "50");
        await RunCompletedCallAsync(vault, UsdtToken, ApproveData(NewContract, 20_000_000));
        var redeem = await RunCompletedCallAsync(vault, NewContract, Encode("0x2e1a7d4d", Word(20_000_000)));

        AssertRecord(redeem, 1, isSent: false, vault, NewContract, "USDC", "40");
        (await BalanceAsync(vault, "USDC")).Should().Be(40m);
        (await BalanceAsync(vault, "USDT_ERC20")).Should().Be(30m);

        await ReadOkAsync(await Http.DeleteAsync(ContractUrl(contract)));
        var stored = await GetTransactionAsync(deposit.GetProperty("id").GetString()!);
        stored.GetProperty("networkRecords").ToString().Should().Be(deposit.GetProperty("networkRecords").ToString());
        (await RunCallAsync(vault, NewContract, Encode("0x2e1a7d4d", Word(1)))).GetProperty("status").GetString()
            .Should().Be("FAILED", "the contract does not exist after its deletion");
    }

    public static TheoryData<string?, string?, string?, string?, HttpStatusCode, string> InvalidPools => new()
    {
        { " ", "USDC", UsdcShare, "1", HttpStatusCode.BadRequest, "INVALID_POOL_NAME" },
        { new string('n', 101), "USDC", UsdcShare, "1", HttpStatusCode.BadRequest, "INVALID_POOL_NAME" },
        { "Pool", "USDC", UsdcShare, null, HttpStatusCode.BadRequest, "INVALID_SHARE_PRICE" },
        { "Pool", "USDC", UsdcShare, "0", HttpStatusCode.BadRequest, "INVALID_SHARE_PRICE" },
        { "Pool", "USDC", UsdcShare, "-1", HttpStatusCode.BadRequest, "INVALID_SHARE_PRICE" },
        { "Pool", "USDC", UsdcShare, "1e2", HttpStatusCode.BadRequest, "INVALID_SHARE_PRICE" },
        { "Pool", "USDC", UsdcShare, "1.0000000000000000001", HttpStatusCode.BadRequest, "INVALID_SHARE_PRICE" },
        { "Pool", "USDC", UsdcShare, "99999999999999999999", HttpStatusCode.BadRequest, "INVALID_SHARE_PRICE" },
        { "Pool", "USDC", "USDC", "1", HttpStatusCode.BadRequest, "INVALID_POOL_ASSETS" },
        { "Pool", "USDC", "BTC", "1", HttpStatusCode.BadRequest, "INVALID_POOL_ASSETS" },
        { "Pool", "NO_ASSET", UsdcShare, "1", HttpStatusCode.NotFound, "ASSET_NOT_FOUND" },
        { "Pool", "USDC", null, "1", HttpStatusCode.NotFound, "ASSET_NOT_FOUND" },
    };

    [Theory]
    [MemberData(nameof(InvalidPools))]
    public async Task Invalid_Pool_Gets_Its_Code(
        string? name,
        string? underlyingAssetId,
        string? shareAssetId,
        string? sharePrice,
        HttpStatusCode statusCode,
        string code)
    {
        var response = await Http.PostAsJsonAsync(
            "/admin/smart-contracts/pools",
            new { name, underlyingAssetId, shareAssetId, sharePrice });

        await AssertAdminErrorAsync(response, statusCode, code);
        (await GetPoolsAsync()).Should().HaveCount(3);
    }

    [Fact]
    public async Task Pool_Update_Validates_Its_Data_And_Keeps_The_Assets()
    {
        var url = PoolUrl((await GetPoolAsync(UsdcShare)).GetProperty("id").GetString());

        await AssertAdminErrorAsync(
            await Http.PutAsJsonAsync(url, new { name = "Pool", sharePrice = "2", shareAssetId = EthShare }),
            HttpStatusCode.BadRequest, "POOL_ASSETS_READ_ONLY");
        await AssertAdminErrorAsync(
            await Http.PutAsJsonAsync(url, new { name = "", sharePrice = "2" }),
            HttpStatusCode.BadRequest, "INVALID_POOL_NAME");
        await AssertAdminErrorAsync(
            await Http.PutAsJsonAsync(url, new { name = "Pool", sharePrice = "0" }),
            HttpStatusCode.BadRequest, "INVALID_SHARE_PRICE");
        await AssertAdminErrorAsync(
            await Http.PutAsJsonAsync(PoolUrl("missing"), new { name = "Pool", sharePrice = "2" }),
            HttpStatusCode.NotFound, "POOL_NOT_FOUND");
        (await GetPoolAsync(UsdcShare)).GetProperty("sharePrice").GetString().Should().Be("1.031307");

        var saved = await ReadOkAsync(await Http.PutAsJsonAsync(
            url,
            new { name = "Pool", sharePrice = "1.123456789012345678", underlyingAssetId = "USDC", shareAssetId = UsdcShare }));
        saved.GetProperty("data").GetProperty("sharePrice").GetString().Should().Be("1.123456789012345678");
    }

    public static TheoryData<string, HttpStatusCode, string> InvalidContracts => new()
    {
        { "no name", HttpStatusCode.BadRequest, "INVALID_CONTRACT_NAME" },
        { "bad address", HttpStatusCode.BadRequest, "INVALID_CONTRACT_ADDRESS" },
        { "duplicate address", HttpStatusCode.BadRequest, "DUPLICATE_CONTRACT_ADDRESS" },
        { "unknown pool", HttpStatusCode.NotFound, "POOL_NOT_FOUND" },
        { "no functions", HttpStatusCode.BadRequest, "INVALID_CONTRACT_FUNCTION" },
        { "bad selector", HttpStatusCode.BadRequest, "INVALID_CONTRACT_FUNCTION" },
        { "duplicate selector", HttpStatusCode.BadRequest, "INVALID_CONTRACT_FUNCTION" },
        { "unknown action", HttpStatusCode.BadRequest, "INVALID_CONTRACT_FUNCTION" },
        { "numeric action", HttpStatusCode.BadRequest, "INVALID_CONTRACT_FUNCTION" },
        { "no amount path", HttpStatusCode.BadRequest, "INVALID_CONTRACT_FUNCTION" },
        { "bad amount path", HttpStatusCode.BadRequest, "INVALID_CONTRACT_FUNCTION" },
        { "path of three indexes", HttpStatusCode.BadRequest, "INVALID_CONTRACT_FUNCTION" },
        { "value with token pool", HttpStatusCode.BadRequest, "INVALID_CONTRACT_FUNCTION" },
        { "same path twice", HttpStatusCode.BadRequest, "INVALID_CONTRACT_FUNCTION" },
    };

    [Theory]
    [MemberData(nameof(InvalidContracts))]
    public async Task Invalid_Contract_Gets_Its_Code(string invalidPart, HttpStatusCode statusCode, string code)
    {
        var poolId = (await GetPoolAsync(UsdcShare)).GetProperty("id").GetString();
        var name = "Contract";
        var address = NewContract;
        var valid = Function("0xb6b55f25", "deposit(uint256)", "DEPOSIT", "ARGUMENT", "0", "ASSET");
        var functions = new List<object> { valid };
        switch (invalidPart)
        {
            case "no name": name = ""; break;
            case "bad address": address = NewContract[..^1]; break;
            case "duplicate address": address = UsdcVault.ToUpperInvariant().Replace("0X", "0x"); break;
            case "unknown pool": poolId = "missing"; break;
            case "no functions": functions.Clear(); break;
            case "bad selector": functions = [Function("0xb6b55f2", "", "DEPOSIT", "ARGUMENT", "0", "ASSET")]; break;
            case "duplicate selector": functions = [valid, Function("0xB6B55F25", "", "REDEEM", "ARGUMENT", "0", "ASSET")]; break;
            case "unknown action": functions = [Function("0xb6b55f25", "", "SWAP", "ARGUMENT", "0", "ASSET")]; break;
            case "numeric action": functions = [Function("0xb6b55f25", "", "1", "ARGUMENT", "0", "ASSET")]; break;
            case "no amount path": functions = [Function("0xb6b55f25", "", "DEPOSIT", "ARGUMENT", null, "ASSET")]; break;
            case "bad amount path": functions = [Function("0xb6b55f25", "", "DEPOSIT", "ARGUMENT", "-1", "ASSET")]; break;
            case "path of three indexes": functions = [Function("0xb6b55f25", "", "DEPOSIT", "ARGUMENT", "1.2.3", "ASSET")]; break;
            case "value with token pool": functions = [Function("0xb6b55f25", "", "DEPOSIT", "VALUE", null, "ASSET")]; break;
            case "same path twice": functions = [Function("0xb6b55f25", "", "DEPOSIT", "ARGUMENT", "0", "ASSET", "0")]; break;
            default: throw new ArgumentOutOfRangeException(nameof(invalidPart));
        }

        var response = await Http.PostAsJsonAsync("/admin/smart-contracts/contracts", new { poolId, name, address, functions });

        await AssertAdminErrorAsync(response, statusCode, code);
    }

    [Fact]
    public async Task Contract_Update_Replaces_The_Functions_And_The_Paused_Flag()
    {
        var contract = (await GetPoolAsync(UsdcShare)).GetProperty("contracts")[0];
        var updated = (await ReadOkAsync(await Http.PutAsJsonAsync(ContractUrl(contract), new
        {
            name = "Changed",
            isPaused = true,
            functions = new[]
            {
                Function(Deposit, "changed", "DEPOSIT", "ARGUMENT", "1", "SHARE"),
                Function("0xb6b55f25", "added", "DEPOSIT", "ARGUMENT", "0", "ASSET"),
            },
        }))).GetProperty("data");

        updated.GetProperty("name").GetString().Should().Be("Changed");
        updated.GetProperty("isPaused").GetBoolean().Should().BeTrue();
        updated.GetProperty("address").GetString().Should().Be(contract.GetProperty("address").GetString());
        updated.GetProperty("functions").EnumerateArray()
            .Select(function => $"{function.GetProperty("selector").GetString()} {function.GetProperty("amountArgumentPath").GetString()}")
            .Should().BeEquivalentTo($"{Deposit} 1", "0xb6b55f25 0");

        var missing = new { name = "Changed", functions = new[] { Function(Deposit, "", "DEPOSIT", "ARGUMENT", "0", "ASSET") } };
        await AssertAdminErrorAsync(
            await Http.PutAsJsonAsync("/admin/smart-contracts/contracts/missing", missing),
            HttpStatusCode.NotFound, "CONTRACT_NOT_FOUND");
        await AssertAdminErrorAsync(
            await Http.DeleteAsync("/admin/smart-contracts/contracts/missing"),
            HttpStatusCode.NotFound, "CONTRACT_NOT_FOUND");
    }

    [Theory]
    [InlineData(Redeem, "10", "10", "10.31307")]
    [InlineData(Withdraw, "10", "9.696433748631590788", "10")]
    public async Task Redeem_Action_Makes_The_CallData(string selector, string amount, string sentShares, string receivedAssets)
    {
        var vault = await CreateVaultAsync(1m, (UsdcShare, 20m));
        var contract = (await GetPoolAsync(UsdcShare)).GetProperty("contracts")[0];
        var units = selector == Redeem ? 10 * OneShare : 10_000_000;

        var created = (await ReadOkAsync(await Http.PostAsJsonAsync(ContractUrl(contract) + "/redeem", new
        {
            vaultAccountId = vault.Id,
            functionSelector = selector,
            amount,
            externalTxId = "manual-withdrawal-1",
            initiatedBy = "operator@example.test",
        }))).GetProperty("data");

        created.GetProperty("state").GetString().Should().Be("SUBMITTED");
        created.GetProperty("operation").GetString().Should().Be("CONTRACT_CALL");
        created.GetProperty("initiatedBy").GetString().Should().Be("operator@example.test");
        created.GetProperty("contractCallData").GetString().Should().Be(
            Encode(selector, Word(units), Word(vault.Address), Word(vault.Address)));
        var id = created.GetProperty("id").GetString()!;
        await Fixture.AdminClient.CompleteTransactionFullCycleAsync(id);
        var transaction = await GetTransactionAsync(id);
        transaction.GetProperty("externalTxId").GetString().Should().Be("manual-withdrawal-1");
        AssertRecord(transaction, 0, isSent: true, vault, UsdcVault.ToLowerInvariant(), UsdcShare, sentShares);
        AssertRecord(transaction, 1, isSent: false, vault, UsdcVault.ToLowerInvariant(), "USDC", receivedAssets);
    }

    [Fact]
    public async Task Redeem_Action_Refuses_Invalid_Requests()
    {
        var vault = await CreateVaultAsync(1m, (UsdcShare, 20m));
        var contract = (await GetPoolAsync(UsdcShare)).GetProperty("contracts")[0];
        var aggregator = (await GetPoolAsync(EthShare)).GetProperty("contracts").EnumerateArray()
            .Single(item => item.GetProperty("address").GetString() == EthAggregator.ToLowerInvariant());
        var (otherWorkspaceId, _) = await Fixture.CreateWorkspaceAsync("Other workspace");
        var otherVault = (await Fixture.CreateAdminClientForWorkspace(otherWorkspaceId).CreateVaultAsync("Other vault")).Data!.Id;
        var noWallet = (await Fixture.AdminClient.CreateVaultAsync("Vault with no wallet")).Data!.Id;

        async Task AssertRefusedAsync(
            string url,
            string vaultId,
            string selector,
            string? amount,
            HttpStatusCode statusCode,
            string code)
        {
            var response = await Http.PostAsJsonAsync(
                url + "/redeem",
                new { vaultAccountId = vaultId, functionSelector = selector, amount });
            await AssertAdminErrorAsync(response, statusCode, code);
        }

        var url = ContractUrl(contract);
        await AssertRefusedAsync(url, vault.Id, Deposit, "1", HttpStatusCode.BadRequest, "INVALID_CONTRACT_FUNCTION");
        await AssertRefusedAsync(url, vault.Id, "0x12345678", "1", HttpStatusCode.BadRequest, "INVALID_CONTRACT_FUNCTION");
        await AssertRefusedAsync(ContractUrl(aggregator), vault.Id, SwapToNative, "1", HttpStatusCode.BadRequest, "INVALID_CONTRACT_FUNCTION");
        await AssertRefusedAsync(url, vault.Id, Redeem, "0", HttpStatusCode.BadRequest, "INVALID_AMOUNT");
        await AssertRefusedAsync(url, vault.Id, Redeem, null, HttpStatusCode.BadRequest, "INVALID_AMOUNT");
        await AssertRefusedAsync(url, vault.Id, Withdraw, "0.0000001", HttpStatusCode.BadRequest, "INVALID_AMOUNT");
        await AssertRefusedAsync(url, noWallet, Redeem, "1", HttpStatusCode.BadRequest, "WALLET_NOT_FOUND");
        await AssertRefusedAsync(url, otherVault, Redeem, "1", HttpStatusCode.NotFound, "VAULT_NOT_FOUND");
        await AssertRefusedAsync(
            "/admin/smart-contracts/contracts/missing", vault.Id, Redeem, "1", HttpStatusCode.NotFound, "CONTRACT_NOT_FOUND");
        await AssertAdminErrorAsync(
            await Http.GetAsync($"/admin/smart-contracts/allowances?vaultAccountId={otherVault}"),
            HttpStatusCode.NotFound, "VAULT_NOT_FOUND");
        await AssertAdminErrorAsync(
            await Fixture.CreateAnonymousHttpClient().GetAsync($"/admin/smart-contracts/allowances?vaultAccountId={vault.Id}"),
            HttpStatusCode.NotFound, "VAULT_NOT_FOUND");
        (await PendingAsync(vault, "ETH")).Should().Be(0m);
    }

    [Fact]
    public async Task Redeem_Action_Refuses_A_Duplicate_External_Id()
    {
        var vault = await CreateVaultAsync(1m, (UsdcShare, 20m));
        var url = ContractUrl((await GetPoolAsync(UsdcShare)).GetProperty("contracts")[0]) + "/redeem";
        var body = new { vaultAccountId = vault.Id, functionSelector = Redeem, amount = "1", externalTxId = "same-id" };
        await ReadOkAsync(await Http.PostAsJsonAsync(url, body));

        await AssertAdminErrorAsync(await Http.PostAsJsonAsync(url, body), HttpStatusCode.Conflict, "DUPLICATE_EXTERNAL_TX_ID");
    }

    [Fact]
    public async Task Allowance_Of_An_Unknown_Spender_Has_No_Contract_Name()
    {
        var vault = await CreateVaultAsync();
        await RunCompletedCallAsync(vault, UsdcToken, ApproveData(NewContract, MaxUint256));

        var allowance = (await GetAllowancesAsync(vault)).Single();

        allowance.GetProperty("spenderAddress").GetString().Should().Be(NewContract.ToLowerInvariant());
        allowance.TryGetProperty("contractName", out _).Should().BeFalse();
        allowance.GetProperty("isUnlimited").GetBoolean().Should().BeTrue();
    }

    private async Task<string> CreatePoolAsync(string name, string underlyingAssetId, string shareAssetId, string sharePrice)
    {
        var reply = await ReadOkAsync(await Http.PostAsJsonAsync(
            "/admin/smart-contracts/pools",
            new { name, underlyingAssetId, shareAssetId, sharePrice }));
        return reply.GetProperty("data").GetProperty("id").GetString()!;
    }

    private async Task<JsonElement> CreateContractAsync(string poolId, string address, object[] functions)
    {
        var reply = await ReadOkAsync(await Http.PostAsJsonAsync(
            "/admin/smart-contracts/contracts",
            new { poolId, name = "New contract", address, functions }));
        return reply.GetProperty("data");
    }

    private static object Function(
        string selector,
        string signature,
        string action,
        string amountSource,
        string? amountArgumentPath,
        string amountUnit,
        string? receiverArgumentPath = null)
    {
        return new { selector, signature, action, amountSource, amountArgumentPath, amountUnit, receiverArgumentPath };
    }

    private static string PoolUrl(string? poolId) => $"/admin/smart-contracts/pools/{poolId}";

    private static string ContractUrl(JsonElement contract) =>
        $"/admin/smart-contracts/contracts/{contract.GetProperty("id").GetString()}";
}
