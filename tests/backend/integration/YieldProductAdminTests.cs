using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Waterblocks.IntegrationTests.Infrastructure;
using Xunit;

namespace Waterblocks.IntegrationTests;

/// <summary>
/// Tests the seed of the yield products and their Admin API (TEST-042).
/// </summary>
public class YieldProductAdminTests : YieldProviderTestBase
{
    private const string NewContract = "0xAbCdEf0000000000000000000000000000000002";
    private const string NewYield = "ethereum-usdc-new_product+1";
    private const string EnterTemplate = "0xb6b55f25{assets}";
    private const string ExitTemplate = "0x2e1a7d4d{shares}";

    [Fact]
    public async Task Seed_Has_The_Three_Products()
    {
        var products = await GetProductsAsync();

        products.Select(product => product.GetProperty("yieldId").GetString()).Should().Equal(EthYield, UsdcYield, UsdtYield);
        products.Select(product => product.GetProperty("rewardRate").GetString())
            .Should().Equal("0.0219", "0.043013403072318025", "0.02502308601726791");
        products.Select(product => product.GetProperty("poolName").GetString())
            .Should().Equal("ETH liquid staking", "USDC Prime", "USDT Prime");
        products.Should().OnlyContain(product =>
            product.GetProperty("network").GetString() == "ethereum" && product.GetProperty("chainId").GetString() == "1");
        products[1].GetProperty("enter").GetProperty("calldataTemplate").GetString().Should().Be("0x6e553f65{assets}{account}");
        products[1].GetProperty("exit").GetProperty("stepType").GetString().Should().Be("WITHDRAW");
        products[1].GetProperty("exit").GetProperty("contractName").GetString().Should().Be("USDC Prime");
    }

    [Fact]
    public async Task Restart_Keeps_Changed_Products_And_Restores_Only_Missing_Products()
    {
        await ChangeProductAsync(UsdcYield, ("rewardRate", "0.5"), ("enterEnabled", false), ("name", "Renamed"));
        await SetFaultAsync(UsdtYield, new { kind = "SERVER_ERROR" });
        await ReadOkAsync(await Http.DeleteAsync($"{AdminUrl}/{UsdtYield}"));

        using var restarted = Fixture.CreateFactory();
        var client = restarted.CreateClient();
        client.DefaultRequestHeaders.Add("X-Workspace-Id", Fixture.WorkspaceId);
        var products = await GetProductsAsync(client);

        products.Should().HaveCount(3);
        products[1].GetProperty("rewardRate").GetString().Should().Be("0.5");
        products[1].GetProperty("enterEnabled").GetBoolean().Should().BeFalse();
        products[1].GetProperty("name").GetString().Should().Be("Renamed");
        products[2].TryGetProperty("fault", out _).Should().BeFalse("the faults are deleted with their product");
    }

    [Fact]
    public async Task Seed_Skips_A_Product_Of_An_Unknown_Contract()
    {
        var pool = await GetPoolAsync(UsdcShare);
        await ReadOkAsync(await Http.DeleteAsync($"/admin/smart-contracts/contracts/{ContractId(pool)}"));
        await ReadOkAsync(await Http.DeleteAsync($"{AdminUrl}/{UsdcYield}"));
        var other = await CreatePoolAsync("Other pool", "USDC", "USDT_ERC20", "1");
        await CreateContractAsync(other, UsdcVault);

        // The address belongs to another pool now, so the contract seed does not restore the contract.
        using var restarted = Fixture.CreateFactory();

        (await GetProductsAsync(restarted.CreateClient())).Select(product => product.GetProperty("yieldId").GetString())
            .Should().Equal(EthYield, UsdtYield);
    }

    [Fact]
    public async Task New_Product_From_The_Admin_Api_Accepts_An_Enter_And_An_Exit()
    {
        var pool = await CreatePoolAsync("New pool", "USDC", "USDT_ERC20", "2");
        var contract = await CreateContractAsync(pool, NewContract);

        var created = (await ReadOkAsync(await Http.PostAsJsonAsync(AdminUrl, NewProduct(pool, contract)))).GetProperty("data");

        created.GetProperty("yieldId").GetString().Should().Be(NewYield);
        created.GetProperty("poolName").GetString().Should().Be("New pool");
        created.GetProperty("enter").GetProperty("calldataTemplate").GetString().Should().Be(EnterTemplate);
        var product = await GetYieldAsync(Uri.EscapeDataString(NewYield));
        product.GetProperty("statistics").GetProperty("tvlUsd").GetString().Should().Be("1200000.5");
        product.GetProperty("executionContracts").GetProperty("enter")[0].GetString().Should().BeEquivalentTo(NewContract);

        var vault = await CreateVaultAsync(1m, ("USDC", 100m));
        var enter = await CreateActionAsync(EnterUrl, NewYield, vault.Address, Amount("100"));
        StepTypes(enter).Should().Equal("APPROVAL", "DEPOSIT");
        await RunStepsAsync(vault, enter);
        (await BalanceAsync(vault, "USDT_ERC20")).Should().Be(50m);

        // This contract is not the share token, so an exit needs an approval of the shares.
        var exit = await CreateActionAsync(ExitUrl, NewYield, vault.Address, Amount("30"));
        StepTypes(exit).Should().Equal("APPROVAL", "UNSTAKE");
        await RunStepsAsync(vault, exit);
        (await BalanceAsync(vault, "USDC")).Should().Be(30m);
        (await BalanceAsync(vault, "USDT_ERC20")).Should().Be(35m);

        await ReadOkAsync(await Http.DeleteAsync($"{AdminUrl}/{Uri.EscapeDataString(NewYield)}"));
        (await Http.GetAsync($"{YieldsUrl}/{Uri.EscapeDataString(NewYield)}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Approval_Has_The_Amount_That_A_Share_Function_Takes()
    {
        // mint(shares) takes the assets of the shares, rounded up. It is not always the amount of the request.
        var pool = await CreatePoolAsync("Mint pool", "USDC", "USDT_ERC20", "3");
        var contract = await CreateContractAsync(pool, NewContract);
        var product = NewProduct(pool, contract);
        product["enter"] = Call(contract, "DEPOSIT", "0x94bf804d {shares} {account}");
        await ReadOkAsync(await Http.PostAsJsonAsync(AdminUrl, product));
        var vault = await CreateVaultAsync(1m, ("USDC", 1m));

        var enter = await CreateActionAsync(EnterUrl, NewYield, vault.Address, Amount("1"));

        Unsigned(Steps(enter)[0]).GetProperty("data").GetString().Should().Be(ApproveData(NewContract, 999_999));
        await RunStepsAsync(vault, enter);
        (await BalanceAsync(vault, "USDT_ERC20")).Should().Be(0.333333m);
        (await BalanceAsync(vault, "USDC")).Should().Be(0.000001m);
        (await GetAllowancesAsync(vault)).Should().BeEmpty();
    }

    public static TheoryData<string, object?, HttpStatusCode, string> InvalidProducts => new()
    {
        { "yieldId", null, HttpStatusCode.BadRequest, "INVALID_YIELD_ID" },
        { "yieldId", "", HttpStatusCode.BadRequest, "INVALID_YIELD_ID" },
        { "yieldId", "with space", HttpStatusCode.BadRequest, "INVALID_YIELD_ID" },
        { "yieldId", "with/slash", HttpStatusCode.BadRequest, "INVALID_YIELD_ID" },
        { "yieldId", new string('y', 201), HttpStatusCode.BadRequest, "INVALID_YIELD_ID" },
        { "yieldId", UsdcYield, HttpStatusCode.BadRequest, "DUPLICATE_YIELD_ID" },
        { "poolId", null, HttpStatusCode.NotFound, "POOL_NOT_FOUND" },
        { "poolId", "unknown", HttpStatusCode.NotFound, "POOL_NOT_FOUND" },
        { "rewardRate", null, HttpStatusCode.BadRequest, "INVALID_REWARD_RATE" },
        { "rewardRate", "4.3%", HttpStatusCode.BadRequest, "INVALID_REWARD_RATE" },
        { "rewardRate", "-0.1", HttpStatusCode.BadRequest, "INVALID_REWARD_RATE" },
        { "rewardRate", "0.0000000000000000001", HttpStatusCode.BadRequest, "INVALID_REWARD_RATE" },
        { "name", " ", HttpStatusCode.BadRequest, "INVALID_REQUEST" },
        { "network", "Ethereum Mainnet", HttpStatusCode.BadRequest, "INVALID_REQUEST" },
        { "chainId", "0x1", HttpStatusCode.BadRequest, "INVALID_REQUEST" },
        { "type", "savings", HttpStatusCode.BadRequest, "INVALID_REQUEST" },
        { "logoUrl", "javascript:alert(1)", HttpStatusCode.BadRequest, "INVALID_REQUEST" },
        { "tvlUsd", "1,200", HttpStatusCode.BadRequest, "INVALID_REQUEST" },
        { "enter", null, HttpStatusCode.NotFound, "CONTRACT_NOT_FOUND" },
    };

    [Theory]
    [MemberData(nameof(InvalidProducts))]
    public async Task Invalid_Product_Gets_Its_Code(string field, object? value, HttpStatusCode statusCode, string code)
    {
        var pool = await GetPoolAsync(UsdcShare);
        var product = NewProduct(pool, pool.GetProperty("contracts")[0], "0x6e553f65{assets}{account}", "0xb460af94{assets}{account}{account}");
        product[field] = value;

        await AssertAdminErrorAsync(await Http.PostAsJsonAsync(AdminUrl, product), statusCode, code);
        if (field is not ("yieldId" or "poolId"))
        {
            var body = await ProductBodyAsync(UsdcYield, (field, value));
            await AssertAdminErrorAsync(await Http.PutAsJsonAsync($"{AdminUrl}/{UsdcYield}", body), statusCode, code);
        }

        (await GetProductsAsync()).Should().HaveCount(3);
    }

    [Theory]
    [InlineData("SUPPLY", null, "INVALID_CALLDATA_TEMPLATE")]
    [InlineData("SUPPLY", "6e553f65{assets}{account}", "INVALID_CALLDATA_TEMPLATE")]
    [InlineData("SUPPLY", "0x6e553f", "INVALID_CALLDATA_TEMPLATE")]
    [InlineData("SUPPLY", "0x12345678{assets}{account}", "INVALID_CALLDATA_TEMPLATE")]
    [InlineData("SUPPLY", "0x6e553f65{assets}{receiver}", "INVALID_CALLDATA_TEMPLATE")]
    [InlineData("SUPPLY", "0x6e553f65{Assets}{account}", "INVALID_CALLDATA_TEMPLATE")]
    [InlineData("SUPPLY", "0x6e553f65{assets}00{account}", "INVALID_CALLDATA_TEMPLATE")]
    [InlineData("SUPPLY", "0x6e553f65{assets}", "INVALID_CALLDATA_TEMPLATE")]
    [InlineData("SUPPLY", "0x6e553f65{assets}{account", "INVALID_CALLDATA_TEMPLATE")]
    [InlineData("SUPPLY", "0xb460af94{assets}{account}{account}", "INVALID_CONTRACT_FUNCTION")]
    [InlineData("supply", "0x6e553f65{assets}{account}", "INVALID_STEP_TYPE")]
    [InlineData("APPROVAL", "0x6e553f65{assets}{account}", "INVALID_STEP_TYPE")]
    [InlineData(null, "0x6e553f65{assets}{account}", "INVALID_STEP_TYPE")]
    public async Task Invalid_Enter_Call_Gets_Its_Code(string? stepType, string? template, string code)
    {
        var contract = (await GetPoolAsync(UsdcShare)).GetProperty("contracts")[0];
        var body = await ProductBodyAsync(UsdcYield, ("enter", Call(contract, stepType, template)));

        await AssertAdminErrorAsync(await Http.PutAsJsonAsync($"{AdminUrl}/{UsdcYield}", body), HttpStatusCode.BadRequest, code);
    }

    [Fact]
    public async Task Long_Invalid_Template_Gets_A_Fast_Reply()
    {
        var contract = (await GetPoolAsync(UsdcShare)).GetProperty("contracts")[0];
        var body = await ProductBodyAsync(UsdcYield, ("enter", Call(contract, "SUPPLY", $"0x6e553f65{new string('0', 40_000)}!")));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));

        await AssertAdminErrorAsync(
            await Http.PutAsJsonAsync($"{AdminUrl}/{UsdcYield}", body, timeout.Token),
            HttpStatusCode.BadRequest,
            "INVALID_CALLDATA_TEMPLATE");
    }

    [Fact]
    public async Task Product_Needs_A_Contract_Of_Its_Pool()
    {
        var other = (await GetPoolAsync(UsdtShare)).GetProperty("contracts")[0];
        var body = await ProductBodyAsync(UsdcYield, ("enter", Call(other, "SUPPLY", "0x6e553f65{assets}{account}")));
        await AssertAdminErrorAsync(
            await Http.PutAsJsonAsync($"{AdminUrl}/{UsdcYield}", body), HttpStatusCode.BadRequest, "INVALID_CONTRACT_FUNCTION");

        body["enter"] = new { contractId = "unknown", stepType = "SUPPLY", calldataTemplate = "0x6e553f65{assets}{account}" };
        await AssertAdminErrorAsync(
            await Http.PutAsJsonAsync($"{AdminUrl}/{UsdcYield}", body), HttpStatusCode.NotFound, "CONTRACT_NOT_FOUND");
    }

    [Fact]
    public async Task Update_Keeps_The_Yield_Id_And_The_Pool()
    {
        var other = await GetPoolAsync(UsdtShare);
        await ChangeProductAsync(
            UsdcYield, ("yieldId", "other"), ("poolId", other.GetProperty("id").GetString()), ("description", "New text"));

        var product = await GetProductAsync(UsdcYield);
        product.GetProperty("poolName").GetString().Should().Be("USDC Prime");
        product.GetProperty("description").GetString().Should().Be("New text");
        (await GetYieldAsync(UsdcYield)).GetProperty("metadata").GetProperty("description").GetString().Should().Be("New text");
    }

    [Fact]
    public async Task Unknown_Product_Gets_Its_Code()
    {
        const string url = $"{AdminUrl}/unknown";
        var body = await ProductBodyAsync(UsdcYield);

        await AssertAdminErrorAsync(await Http.PutAsJsonAsync(url, body), HttpStatusCode.NotFound, "YIELD_PRODUCT_NOT_FOUND");
        await AssertAdminErrorAsync(await Http.DeleteAsync(url), HttpStatusCode.NotFound, "YIELD_PRODUCT_NOT_FOUND");
        await AssertAdminErrorAsync(
            await Http.PutAsJsonAsync($"{url}/fault", new { kind = "SERVER_ERROR" }), HttpStatusCode.NotFound, "YIELD_PRODUCT_NOT_FOUND");
        await AssertAdminErrorAsync(await Http.DeleteAsync($"{url}/fault"), HttpStatusCode.NotFound, "YIELD_PRODUCT_NOT_FOUND");
    }

    [Theory]
    [InlineData("""{}""")]
    [InlineData("""{"kind":"BROKEN"}""")]
    [InlineData("""{"kind":"slow","delaySeconds":1}""")]
    [InlineData("""{"kind":"0"}""")]
    [InlineData("""{"kind":"SLOW"}""")]
    [InlineData("""{"kind":"SLOW","delaySeconds":0}""")]
    [InlineData("""{"kind":"SLOW","delaySeconds":61}""")]
    [InlineData("""{"kind":"SLOW","delaySeconds":1.5}""")]
    [InlineData("""{"kind":"SERVER_ERROR","delaySeconds":5}""")]
    [InlineData("""{"kind":"SERVER_ERROR","remainingCalls":0}""")]
    [InlineData("""{"kind":"SERVER_ERROR","remainingCalls":-1}""")]
    [InlineData("""{"kind":"SERVER_ERROR","remainingCalls":99999999999}""")]
    public async Task Invalid_Fault_Gets_Its_Code(string body)
    {
        await AssertAdminErrorAsync(
            await Http.PutAsync($"{AdminUrl}/{UsdcYield}/fault", RawJson(body)), HttpStatusCode.BadRequest, "INVALID_FAULT");

        (await GetProductAsync(UsdcYield)).TryGetProperty("fault", out _).Should().BeFalse();
    }

    [Fact]
    public async Task New_Fault_Replaces_The_Previous_Fault()
    {
        await SetFaultAsync(UsdcYield, new { kind = "SLOW", delaySeconds = 60, remainingCalls = 5 });
        var fault = (await GetProductAsync(UsdcYield)).GetProperty("fault");
        fault.GetProperty("delaySeconds").GetInt32().Should().Be(60);
        fault.GetProperty("remainingCalls").GetInt32().Should().Be(5);

        await SetFaultAsync(UsdcYield, new { kind = "WRONG_CONTRACT" });
        fault = (await GetProductAsync(UsdcYield)).GetProperty("fault");
        fault.GetProperty("kind").GetString().Should().Be("WRONG_CONTRACT");
        fault.TryGetProperty("delaySeconds", out _).Should().BeFalse();
        fault.TryGetProperty("remainingCalls", out _).Should().BeFalse();
    }

    [Fact]
    public async Task Deleted_Contract_Closes_The_Product_Until_The_Contract_Is_Back()
    {
        var pool = await GetPoolAsync(UsdcShare);
        var contract = pool.GetProperty("contracts")[0];
        await ReadOkAsync(await Http.DeleteAsync($"/admin/smart-contracts/contracts/{ContractId(pool)}"));

        await AssertClosedAsync("no contract with address");
        await AssertAdminErrorAsync(
            await Http.PutAsJsonAsync($"{AdminUrl}/{UsdcYield}", await ProductBodyAsync(UsdcYield)),
            HttpStatusCode.NotFound,
            "CONTRACT_NOT_FOUND");
        (await ReadOkAsync(await Http.PostAsJsonAsync($"{YieldsUrl}/{UsdcYield}/balances", new { address = UnknownAddress })))
            .GetProperty("balances").GetArrayLength().Should().Be(0);

        await ReadOkAsync(await Http.PostAsJsonAsync("/admin/smart-contracts/contracts", new
        {
            poolId = pool.GetProperty("id").GetString(),
            name = "Again",
            address = UsdcVault,
            functions = contract.GetProperty("functions"),
        }));
        (await GetYieldAsync(UsdcYield)).GetProperty("status").GetProperty("enter").GetBoolean().Should().BeTrue();
        await CreateActionAsync(EnterUrl, UsdcYield, UnknownAddress, new { amount = "1", skipPrechecks = true });
    }

    [Fact]
    public async Task Changed_Function_Closes_Only_Its_Direction()
    {
        var contract = (await GetPoolAsync(UsdcShare)).GetProperty("contracts")[0];
        await ReadOkAsync(await Http.PutAsJsonAsync($"/admin/smart-contracts/contracts/{contract.GetProperty("id").GetString()}", new
        {
            name = "USDC Prime",
            isPaused = false,
            functions = contract.GetProperty("functions").EnumerateArray()
                .Where(function => function.GetProperty("selector").GetString() != Deposit),
        }));

        await AssertClosedAsync($"no function with selector {Deposit}");
        (await GetYieldAsync(UsdcYield)).GetProperty("status").GetProperty("exit").GetBoolean().Should().BeTrue();
        await CreateActionAsync(ExitUrl, UsdcYield, UnknownAddress, new { amount = "1", skipPrechecks = true });
    }

    private async Task AssertClosedAsync(string problem)
    {
        (await GetProductAsync(UsdcYield)).GetProperty("enter").GetProperty("problem").GetString().Should().Contain(problem);
        (await GetYieldAsync(UsdcYield)).GetProperty("status").GetProperty("enter").GetBoolean().Should().BeFalse();
        await AssertProviderErrorAsync(
            await PostActionAsync(EnterUrl, UsdcYield, UnknownAddress, new { amount = "1", skipPrechecks = true }),
            HttpStatusCode.PreconditionFailed,
            "closed for new deposits");
    }

    private static string? ContractId(JsonElement pool) => pool.GetProperty("contracts")[0].GetProperty("id").GetString();

    private static object Call(JsonElement contract, string? stepType, string? calldataTemplate)
    {
        return new { contractId = contract.GetProperty("id").GetString(), stepType, calldataTemplate };
    }

    private static Dictionary<string, object?> NewProduct(
        JsonElement pool,
        JsonElement contract,
        string enterTemplate = EnterTemplate,
        string exitTemplate = ExitTemplate)
    {
        return new Dictionary<string, object?>
        {
            ["yieldId"] = NewYield,
            ["poolId"] = pool.GetProperty("id").GetString(),
            ["network"] = "ethereum",
            ["chainId"] = "1",
            ["providerId"] = "test-provider",
            ["type"] = "lending",
            ["name"] = "New product",
            ["description"] = "A product of the test",
            ["rewardRate"] = "0.05",
            ["tvlUsd"] = "1200000.50",
            ["enter"] = Call(contract, "DEPOSIT", enterTemplate),
            ["exit"] = Call(contract, "UNSTAKE", exitTemplate),
        };
    }

    private async Task<JsonElement> CreatePoolAsync(string name, string underlyingAssetId, string shareAssetId, string sharePrice)
    {
        return (await ReadOkAsync(await Http.PostAsJsonAsync(
            "/admin/smart-contracts/pools", new { name, underlyingAssetId, shareAssetId, sharePrice }))).GetProperty("data");
    }

    private async Task<JsonElement> CreateContractAsync(JsonElement pool, string address)
    {
        object Function(string selector, string action, string unit, string? receiver = null) => new
        {
            selector,
            action,
            amountSource = "ARGUMENT",
            amountArgumentPath = "0",
            amountUnit = unit,
            receiverArgumentPath = receiver,
        };
        return (await ReadOkAsync(await Http.PostAsJsonAsync("/admin/smart-contracts/contracts", new
        {
            poolId = pool.GetProperty("id").GetString(),
            name = "New contract",
            address,
            functions = new[]
            {
                Function("0xb6b55f25", "DEPOSIT", "ASSET"),
                Function(Mint, "DEPOSIT", "SHARE", "1"),
                Function("0x2e1a7d4d", "REDEEM", "SHARE"),
            },
        }))).GetProperty("data");
    }
}
