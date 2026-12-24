using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Waterblocks.IntegrationTests.Infrastructure;
using Xunit;

namespace Waterblocks.IntegrationTests;

/// <summary>
/// Tests the calls of the yield provider simulator (TEST-038 to TEST-041).
/// </summary>
public class YieldProviderTests : YieldProviderTestBase
{
    public sealed record ExpectedStep(string To, string? Value, string Data);

    // TEST-038: the contract of the provider API

    [Theory]
    [InlineData("GET", YieldsUrl)]
    [InlineData("GET", YieldsUrl + "/" + UsdcYield)]
    [InlineData("GET", YieldsUrl + "/health")]
    [InlineData("GET", YieldsUrl + "/swagger")]
    [InlineData("GET", "/Yield-Provider/v1/yields")]
    [InlineData("GET", "/yield-provider/v1/unknown")]
    [InlineData("POST", YieldsUrl + "/balances")]
    [InlineData("POST", EnterUrl)]
    [InlineData("OPTIONS", ExitUrl)]
    public async Task Each_Path_Needs_The_Api_Key_Of_A_Workspace(string method, string url)
    {
        using var client = Fixture.CreateAnonymousHttpClient();
        Task<HttpResponseMessage> SendAsync(string? header, string? value)
        {
            var request = new HttpRequestMessage(new HttpMethod(method), url);
            if (header != null)
            {
                request.Headers.TryAddWithoutValidation(header, value);
            }

            return client.SendAsync(request);
        }

        await AssertProviderErrorAsync(await SendAsync(null, null), HttpStatusCode.Unauthorized, "API key is required");
        await AssertProviderErrorAsync(await SendAsync("Authorization", "Bearer token"), HttpStatusCode.Unauthorized);
        await AssertProviderErrorAsync(await SendAsync("X-API-Key", "unknown"), HttpStatusCode.Unauthorized, "Invalid API key");
    }

    [Fact]
    public async Task Api_Key_Of_A_Deleted_Workspace_Is_Refused()
    {
        var (workspaceId, apiKey) = await Fixture.CreateWorkspaceAsync("Deleted workspace");
        using var client = Fixture.CreateAnonymousHttpClient();
        client.DefaultRequestHeaders.Add("X-API-Key", apiKey);
        (await client.GetAsync(YieldsUrl)).StatusCode.Should().Be(HttpStatusCode.OK);

        await ReadOkAsync(await Http.DeleteAsync($"/admin/workspaces/{workspaceId}"));

        await AssertProviderErrorAsync(await client.GetAsync(YieldsUrl), HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Product_Has_The_Provider_Fields_And_All_The_Digits_Of_The_Share_Price()
    {
        var text = await (await Http.GetAsync($"{YieldsUrl}/{EthYield}")).Content.ReadAsStringAsync();
        text.Should().Contain("\"price\":1.1713670378693095,");
        var product = await GetYieldAsync(EthYield);

        product.GetProperty("id").GetString().Should().Be(EthYield);
        product.GetProperty("network").GetString().Should().Be("ethereum");
        product.GetProperty("chainId").GetString().Should().Be("1");
        product.GetProperty("providerId").GetString().Should().Be("rocket-pool");
        product.GetProperty("token").GetProperty("symbol").GetString().Should().Be("ETH");
        product.GetProperty("token").TryGetProperty("address", out _).Should().BeFalse();
        product.GetProperty("outputToken").GetProperty("address").GetString().Should().Be(EthShareToken);
        product.GetProperty("mechanics").GetProperty("type").GetString().Should().Be("liquid_staking");
        product.GetProperty("mechanics").GetProperty("gasFeeToken").GetProperty("symbol").GetString().Should().Be("ETH");
        product.GetProperty("statistics").GetProperty("tvlUsd").ValueKind.Should().Be(JsonValueKind.Null);
        product.GetProperty("metadata").GetProperty("name").GetString().Should().NotBeNullOrEmpty();
        product.GetProperty("metadata").GetProperty("logoURI").ValueKind.Should().Be(JsonValueKind.Null);
        Addresses(product, "enter").Should().Equal(EthRouter);
        Addresses(product, "exit").Should().Equal(EthShareToken, EthAggregator, "0x89c6340B1a1f4b25D36cd8B063D49045caF3f818");

        var usdt = await GetYieldAsync(UsdtYield);
        var token = usdt.GetProperty("token");
        token.GetProperty("symbol").GetString().Should().Be("USDT");
        token.GetProperty("decimals").GetInt32().Should().Be(6);
        token.GetProperty("network").GetString().Should().Be("ethereum");
        token.GetProperty("address").GetString().Should().BeEquivalentTo(UsdtToken);
        usdt.GetProperty("inputTokens").GetArrayLength().Should().Be(1);
        usdt.GetProperty("inputTokens")[0].ToString().Should().Be(token.ToString());
        usdt.GetProperty("tokens")[0].ToString().Should().Be(token.ToString());
        var rate = usdt.GetProperty("rewardRate");
        rate.GetProperty("total").GetRawText().Should().Be("0.02502308601726791");
        rate.GetProperty("rateType").GetString().Should().Be("APY");
        rate.GetProperty("components").GetArrayLength().Should().Be(1);
        rate.GetProperty("components")[0].GetProperty("rate").GetRawText().Should().Be("0.02502308601726791");
        rate.GetProperty("components")[0].GetProperty("yieldSource").GetString().Should().Be("vault");
        usdt.GetProperty("status").GetProperty("enter").GetBoolean().Should().BeTrue();
        usdt.GetProperty("status").GetProperty("exit").GetBoolean().Should().BeTrue();

        await SetSharePriceAsync(UsdtShare, "1.123456789012345678");
        (await GetYieldAsync(UsdtYield)).GetProperty("state").GetProperty("pricePerShareState").GetProperty("price").GetRawText()
            .Should().Be("1.123456789012345678");
    }

    [Theory]
    [InlineData("", 3, new[] { EthYield, UsdcYield, UsdtYield })]
    [InlineData("?limit=1&offset=1", 3, new[] { UsdcYield })]
    [InlineData("?offset=9", 3, new string[0])]
    [InlineData("?yieldId=" + UsdtYield, 1, new[] { UsdtYield })]
    [InlineData("?yieldIds=" + UsdtYield + "," + EthYield, 2, new[] { EthYield, UsdtYield })]
    [InlineData("?yieldIds=" + UsdtYield + "&yieldIds=" + EthYield, 2, new[] { EthYield, UsdtYield })]
    [InlineData("?yieldIds=" + UsdtYield + "&yieldId=" + EthYield, 0, new string[0])]
    [InlineData("?network=ethereum&chainId=1&limit=100&unknown=x", 3, new[] { EthYield, UsdcYield, UsdtYield })]
    [InlineData("?network=base", 0, new string[0])]
    [InlineData("?network=ethereum&chainId=8453", 0, new string[0])]
    public async Task List_Has_Filters_And_Pages(string query, int total, string[] yieldIds)
    {
        var page = await ReadOkAsync(await Http.GetAsync(YieldsUrl + query));

        page.GetProperty("total").GetInt32().Should().Be(total);
        page.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetString()).Should().Equal(yieldIds);
        page.GetProperty("offset").GetInt32().Should().Be(query.Contains("offset=1") ? 1 : query.Contains("offset=9") ? 9 : 0);
        page.GetProperty("limit").GetInt32().Should().Be(query.Contains("limit=100") ? 100 : query.Contains("limit=1") ? 1 : 20);
    }

    [Theory]
    [InlineData("limit=0", "limit")]
    [InlineData("limit=101", "limit")]
    [InlineData("limit=abc", "limit")]
    [InlineData("limit=1.5", "limit")]
    [InlineData("offset=-1", "offset")]
    [InlineData("offset=x", "offset")]
    public async Task Incorrect_Page_Gets_400(string query, string field)
    {
        await AssertProviderErrorAsync(await Http.GetAsync($"{YieldsUrl}?{query}"), HttpStatusCode.BadRequest, null, field);
    }

    [Fact]
    public async Task Balances_Give_The_Position_In_The_Underlying_Asset()
    {
        var vault = await CreateVaultAsync(1m, (UsdcShare, 10m));
        await SetSharePriceAsync(UsdcShare, "1.0313079");

        var reply = await ReadOkAsync(await Http.PostAsJsonAsync($"{YieldsUrl}/{UsdcYield}/balances", new { address = vault.Address, other = 1 }));

        reply.GetProperty("yieldId").GetString().Should().Be(UsdcYield);
        reply.GetProperty("balances").GetArrayLength().Should().Be(1);
        var balance = reply.GetProperty("balances")[0];
        balance.GetProperty("address").GetString().Should().Be(vault.Address);
        balance.GetProperty("type").GetString().Should().Be("active");
        balance.GetProperty("amount").GetString().Should().Be("10.313079");
        balance.GetProperty("amountRaw").GetString().Should().Be("10313079");
        balance.GetProperty("shareAmount").GetString().Should().Be("10");
        balance.GetProperty("shareAmountRaw").GetString().Should().Be("10000000000000000000");
        balance.GetProperty("token").GetProperty("symbol").GetString().Should().Be("USDC");
        balance.GetProperty("shareToken").GetProperty("address").GetString().Should().Be(UsdcVault);
        balance.GetProperty("isEarning").GetBoolean().Should().BeTrue();
        balance.GetProperty("pendingActions").GetArrayLength().Should().Be(0);

        await SetSharePriceAsync(UsdcShare, "1.03130799");
        reply = await ReadOkAsync(await Http.PostAsJsonAsync($"{YieldsUrl}/{UsdcYield}/balances", new { address = vault.Address }));
        reply.GetProperty("balances")[0].GetProperty("amount").GetString().Should().Be("10.313079", "the amount is rounded down");
    }

    [Fact]
    public async Task Balances_Are_Empty_For_No_Shares_And_For_Another_Workspace()
    {
        var empty = await CreateVaultAsync();
        var funded = await CreateVaultAsync(1m, (UsdcShare, 10m));
        using var other = await CreateOtherWorkspaceClientAsync();

        foreach (var (client, address) in new[] { (Http, empty.Address), (Http, UnknownAddress), (other, funded.Address) })
        {
            var reply = await ReadOkAsync(await client.PostAsJsonAsync($"{YieldsUrl}/{UsdcYield}/balances", new { address }));
            reply.GetProperty("balances").GetArrayLength().Should().Be(0);
        }

        var scan = await ReadOkAsync(await other.PostAsJsonAsync(
            $"{YieldsUrl}/balances", new { queries = new[] { new { address = funded.Address, network = "ethereum" } } }));
        scan.GetProperty("items").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Balance_Queries_Give_Items_And_Errors()
    {
        var first = await CreateVaultAsync(1m, (UsdcShare, 10m), (EthShare, 2m));
        var second = await CreateVaultAsync(1m, (UsdcShare, 5m));

        var reply = await ReadOkAsync(await Http.PostAsJsonAsync($"{YieldsUrl}/balances", new
        {
            queries = new object[]
            {
                new { address = first.Address, network = "ethereum" },
                new { address = first.Address.ToUpperInvariant().Replace("0X", "0x"), network = "ethereum", yieldId = UsdcYield },
                new { address = second.Address, network = "ethereum", yieldId = UsdcYield },
                new { address = second.Address, network = "ethereum", yieldId = UsdtYield },
                new { address = second.Address, network = "ethereum", yieldId = "unknown" },
                new { address = first.Address, network = "base" },
            },
        }));

        var items = reply.GetProperty("items").EnumerateArray()
            .ToDictionary(item => item.GetProperty("yieldId").GetString()!, item => item.GetProperty("balances"));
        items.Keys.Should().BeEquivalentTo(UsdcYield, UsdtYield, EthYield);
        items[UsdcYield].EnumerateArray().Select(balance => balance.GetProperty("shareAmount").GetString()).Should().Equal("10", "5");
        items[UsdtYield].GetArrayLength().Should().Be(0);
        items[EthYield][0].GetProperty("shareAmount").GetString().Should().Be("2");
        reply.GetProperty("errors").GetArrayLength().Should().Be(1);
        reply.GetProperty("errors")[0].GetProperty("yieldId").GetString().Should().Be("unknown");
        reply.GetProperty("errors")[0].GetProperty("error").GetString().Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task Incorrect_Balance_Requests_Get_400()
    {
        var query = new { address = UnknownAddress, network = "ethereum" };
        async Task AssertAsync(object body, string validationPart) => await AssertProviderErrorAsync(
            await Http.PostAsJsonAsync($"{YieldsUrl}/balances", body), HttpStatusCode.BadRequest, null, validationPart);

        await AssertAsync(new { }, "queries");
        await AssertAsync(new { queries = Array.Empty<object>() }, "queries");
        await AssertAsync(new { queries = Enumerable.Repeat(query, 26) }, "queries");
        await AssertAsync(new { queries = new object?[] { null } }, "queries");
        await AssertAsync(new { queries = new[] { new { address = "0x1", network = "ethereum" } } }, "queries[0].address");
        await AssertAsync(new { queries = new[] { new { address = UnknownAddress } } }, "queries[0].network");
        (await Http.PostAsJsonAsync($"{YieldsUrl}/balances", new { queries = Enumerable.Repeat(query, 25) })).StatusCode
            .Should().Be(HttpStatusCode.OK);

        await AssertProviderErrorAsync(
            await Http.PostAsJsonAsync($"{YieldsUrl}/{UsdcYield}/balances", new { }), HttpStatusCode.BadRequest, null, "address");
        await AssertProviderErrorAsync(
            await Http.PostAsJsonAsync($"{YieldsUrl}/unknown/balances", new { address = UnknownAddress }), HttpStatusCode.BadRequest, "unknown");
    }

    [Fact]
    public async Task Framework_Errors_Have_The_Provider_Format()
    {
        await AssertProviderErrorAsync(await Http.GetAsync("/yield-provider/v1/unknown"), HttpStatusCode.NotFound);
        await AssertProviderErrorAsync(await Http.GetAsync("/yield-provider"), HttpStatusCode.NotFound);
        await AssertProviderErrorAsync(await Http.GetAsync(EnterUrl), HttpStatusCode.MethodNotAllowed);
        await AssertProviderErrorAsync(
            await Http.PostAsync(EnterUrl, new StringContent("text")), HttpStatusCode.UnsupportedMediaType);
        await AssertProviderErrorAsync(await Http.PostAsync(EnterUrl, RawJson("{")), HttpStatusCode.BadRequest, null, "JSON");
        await AssertProviderErrorAsync(await Http.PostAsync(EnterUrl, RawJson("")), HttpStatusCode.BadRequest);
        await AssertProviderErrorAsync(await Http.PostAsync(EnterUrl, RawJson("null")), HttpStatusCode.BadRequest);
        await AssertProviderErrorAsync(await Http.GetAsync($"{YieldsUrl}/unknown"), HttpStatusCode.NotFound, "unknown");

        // The Fireblocks-compatible routes keep their format.
        using var anonymous = Fixture.CreateAnonymousHttpClient();
        (await (await anonymous.GetAsync("/transactions")).Content.ReadAsStringAsync())
            .Should().Be("{\"message\":\"Unauthorized\",\"code\":401}");
    }

    [Fact]
    public async Task Internal_Error_Has_No_Exception_Text()
    {
        // The table does not exist, so the database gives an unexpected error.
        await using (var database = Fixture.GetDbContext())
        {
            await Microsoft.EntityFrameworkCore.RelationalDatabaseFacadeExtensions.ExecuteSqlRawAsync(
                database.Database, "ALTER TABLE \"YieldProducts\" RENAME TO \"YieldProductsAway\"");
        }

        var error = await AssertProviderErrorAsync(await Http.GetAsync(YieldsUrl), HttpStatusCode.InternalServerError);

        error.GetProperty("message").GetString().Should().Be("Internal server error");
        error.EnumerateObject().Select(item => item.Name).Should().BeEquivalentTo("statusCode", "timestamp", "path", "message");
    }

    // TEST-039: complete investments

    [Fact]
    public async Task Action_And_Steps_Have_The_Provider_Fields()
    {
        var vault = await CreateVaultAsync(1m, ("USDC", 100m));
        var body = new
        {
            yieldId = UsdcYield,
            address = vault.Address,
            arguments = new { amount = "25.50", inputToken = UsdcToken, other = new { nested = true } },
            unknown = 1,
        };

        var action = await ReadOkAsync(await Http.PostAsJsonAsync(EnterUrl, body));
        var again = await ReadOkAsync(await Http.PostAsJsonAsync(EnterUrl, body));

        action.GetProperty("intent").GetString().Should().Be("enter");
        action.GetProperty("type").GetString().Should().Be("STAKE");
        action.GetProperty("yieldId").GetString().Should().Be(UsdcYield);
        action.GetProperty("address").GetString().Should().Be(vault.Address);
        action.GetProperty("amount").GetString().Should().Be("25.5");
        action.GetProperty("amountRaw").GetString().Should().Be("25500000");
        action.GetProperty("amountUsd").ValueKind.Should().Be(JsonValueKind.Null);
        action.GetProperty("executionPattern").GetString().Should().Be("synchronous");
        action.GetProperty("rawArguments").GetProperty("amount").GetString().Should().Be("25.5");
        action.GetProperty("completedAt").ValueKind.Should().Be(JsonValueKind.Null);
        action.GetProperty("status").GetString().Should().Be("CREATED");
        action.GetProperty("createdAt").GetString().Should().EndWith("Z");

        var steps = Steps(action);
        StepTypes(action).Should().Equal("APPROVAL", "SUPPLY");
        steps.Select(step => step.GetProperty("stepIndex").GetInt32()).Should().Equal(0, 1);
        foreach (var step in steps)
        {
            step.GetProperty("title").GetString().Should().EndWith(" USDC");
            step.GetProperty("network").GetString().Should().Be("ethereum");
            step.GetProperty("status").GetString().Should().Be("WAITING_FOR_SIGNATURE");
            foreach (var name in new[] { "hash", "broadcastedAt", "signedTransaction" })
            {
                step.GetProperty(name).ValueKind.Should().Be(JsonValueKind.Null);
            }

            step.GetProperty("createdAt").GetString().Should().NotBeNullOrEmpty();
            using var gas = JsonDocument.Parse(step.GetProperty("gasEstimate").GetString()!);
            gas.RootElement.GetProperty("amount").GetString().Should().Be("0.002", "Waterblocks charges this fee");
            var unsigned = Unsigned(step);
            unsigned.EnumerateObject().Select(item => item.Name).Should().BeEquivalentTo(
                "from", "to", "data", "nonce", "gasLimit", "maxFeePerGas", "maxPriorityFeePerGas", "chainId", "type");
            unsigned.GetProperty("from").GetString().Should().Be(vault.Address);
            unsigned.GetProperty("nonce").GetInt32().Should().Be(0);
            unsigned.GetProperty("chainId").GetInt32().Should().Be(1);
            unsigned.GetProperty("type").GetInt32().Should().Be(2);
            foreach (var name in new[] { "gasLimit", "maxFeePerGas", "maxPriorityFeePerGas" })
            {
                unsigned.GetProperty(name).GetString().Should().MatchRegex("^0x[1-9a-f][0-9a-f]*$");
            }
        }

        var ids = new[] { action, again }
            .SelectMany(item => Steps(item).Append(item))
            .Select(item => Guid.Parse(item.GetProperty("id").GetString()!))
            .ToList();
        ids.Should().OnlyHaveUniqueItems().And.HaveCount(6);
        (await BalanceAsync(vault, "USDC")).Should().Be(100m);
        (await GetAllowancesAsync(vault)).Should().BeEmpty();
    }

    [Theory]
    [InlineData(UsdcYield, "USDC", UsdcShare, "SUPPLY", "WITHDRAW", "1.031307", 6)]
    [InlineData(UsdtYield, "USDT_ERC20", UsdtShare, "SUPPLY", "WITHDRAW", "1.025298", 6)]
    public async Task Token_Product_Runs_A_Complete_Subscription_And_Redemption(
        string yieldId,
        string assetId,
        string shareAssetId,
        string enterType,
        string exitType,
        string sharePrice,
        int decimals)
    {
        var vault = await CreateVaultAsync(1m, (assetId, 2000m));
        var price = decimal.Parse(sharePrice, CultureInfo.InvariantCulture);

        var enter = await CreateActionAsync(EnterUrl, yieldId, vault.Address, Amount("1000.123456"));
        StepTypes(enter).Should().Equal("APPROVAL", enterType);
        await RunStepsAsync(vault, enter);

        var shares = await BalanceAsync(vault, shareAssetId);
        shares.Should().Be(decimal.Round(1000.123456m / price - 0.0000000000000000005m, 18));
        (await BalanceAsync(vault, assetId)).Should().Be(999.876544m);
        (await GetAllowancesAsync(vault)).Should().BeEmpty("the approval has the exact amount");

        var exit = await CreateActionAsync(ExitUrl, yieldId, vault.Address, Amount("400"));
        StepTypes(exit).Should().Equal(exitType);
        Unsigned(Steps(exit)[0]).GetProperty("nonce").GetInt32().Should().Be(2);
        await RunStepsAsync(vault, exit);
        (await BalanceAsync(vault, assetId)).Should().Be(1399.876544m);

        await SetSharePriceAsync(shareAssetId, "1.2");
        var expected = decimal.Floor(await BalanceAsync(vault, shareAssetId) * 1.2m * 1_000_000m) / 1_000_000m;
        var full = await CreateActionAsync(ExitUrl, yieldId, vault.Address, new { useMaxAmount = true });
        full.GetProperty("amount").GetString().Should().Be(expected.ToString("0.######", CultureInfo.InvariantCulture));
        full.GetProperty("rawArguments").GetProperty("useMaxAmount").GetBoolean().Should().BeTrue();
        await RunStepsAsync(vault, full);

        (await BalanceAsync(vault, assetId)).Should().Be(1399.876544m + expected);
        (await BalanceAsync(vault, shareAssetId)).Should().BeLessThan(
            1m / (decimal)Math.Pow(10, decimals), "only a part of one base unit of the asset can stay");
    }

    [Fact]
    public async Task Native_Asset_Product_Runs_A_Complete_Subscription_And_Redemption()
    {
        var vault = await CreateVaultAsync(3m);

        var enter = await CreateActionAsync(EnterUrl, EthYield, vault.Address, new { amount = "1.5", inputToken = "0x" });
        StepTypes(enter).Should().Equal("STAKE");
        Value(Unsigned(Steps(enter)[0])).Should().Be("0x14d1120d7b160000");
        await RunStepsAsync(vault, enter);
        (await BalanceAsync(vault, "ETH")).Should().Be(1.5m - EthFee);
        (await BalanceAsync(vault, EthShare)).Should().Be(1.280555070704795077m);

        var exit = await CreateActionAsync(ExitUrl, EthYield, vault.Address, Amount("0.75"));
        StepTypes(exit).Should().Equal("APPROVAL", "SWAP");
        await RunStepsAsync(vault, exit);
        (await BalanceAsync(vault, EthShare)).Should().Be(1.280555070704795077m - 0.640277535352397539m);
        (await BalanceAsync(vault, "ETH")).Should().Be(2.25m - 3 * EthFee);

        var full = await CreateActionAsync(ExitUrl, EthYield, vault.Address, new { useMaxAmount = true });
        await RunStepsAsync(vault, full);
        (await BalanceAsync(vault, EthShare)).Should().Be(0m);
        (await GetAllowancesAsync(vault)).Should().BeEmpty();
        var balances = await ReadOkAsync(await Http.PostAsJsonAsync($"{YieldsUrl}/{EthYield}/balances", new { address = vault.Address }));
        balances.GetProperty("balances").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Sufficient_Allowance_Gives_A_Skipped_Approval_Step()
    {
        var vault = await CreateVaultAsync(1m, ("USDC", 1000m));
        await RunCompletedCallAsync(vault, UsdcToken, ApproveData(UsdcVault, 100_000_000));

        var enter = await CreateActionAsync(EnterUrl, UsdcYield, vault.Address, Amount("100"));
        var larger = await CreateActionAsync(EnterUrl, UsdcYield, vault.Address, Amount("100.000001"));

        StepTypes(enter).Should().Equal("APPROVAL", "SUPPLY");
        StepStatuses(enter).Should().Equal("SKIPPED", "WAITING_FOR_SIGNATURE");
        Steps(enter).Select(step => step.GetProperty("stepIndex").GetInt32()).Should().Equal(0, 1);
        Unsigned(Steps(enter)[0]).GetProperty("data").GetString().Should().Be(ApproveData(UsdcVault, 100_000_000));
        StepTypes(larger).Should().Equal("APPROVAL", "SUPPLY");
        StepStatuses(larger).Should().Equal("WAITING_FOR_SIGNATURE", "WAITING_FOR_SIGNATURE");
        Unsigned(Steps(larger)[0]).GetProperty("data").GetString().Should().Be(ApproveData(UsdcVault, 100_000_001));
        await RunStepsAsync(vault, enter);
        (await BalanceAsync(vault, "USDC")).Should().Be(900m);
    }

    [Fact]
    public async Task Skipped_Approval_Needs_No_Network_Fee()
    {
        // The vault can pay the fee of the approval below and of one more step, but not of two more steps.
        var vault = await CreateVaultAsync(2 * EthFee, ("USDC", 100m));
        await RunCompletedCallAsync(vault, UsdcToken, ApproveData(UsdcVault, 50_000_000));

        await RunStepsAsync(vault, await CreateActionAsync(EnterUrl, UsdcYield, vault.Address, Amount("50")));

        (await BalanceAsync(vault, "USDC")).Should().Be(50m);
        (await BalanceAsync(vault, "ETH")).Should().Be(0m);
    }

    [Fact]
    public async Task Exit_By_Share_Amount_Takes_These_Shares()
    {
        var vault = await CreateVaultAsync(1m, (UsdcShare, 10m), (EthShare, 1m));

        // 4 shares at 1.031307 are 4.125228 USDC.
        var exit = await CreateActionAsync(ExitUrl, UsdcYield, vault.Address, new { shareAmount = "4.0" });
        exit.GetProperty("amount").GetString().Should().Be("4.125228");
        exit.GetProperty("rawArguments").GetProperty("shareAmount").GetString().Should().Be("4");
        exit.GetProperty("rawArguments").TryGetProperty("amount", out _).Should().BeFalse();
        await RunStepsAsync(vault, exit);
        (await BalanceAsync(vault, "USDC")).Should().Be(4.125228m);
        (await BalanceAsync(vault, UsdcShare)).Should().Be(6m);

        var swap = await CreateActionAsync(ExitUrl, EthYield, vault.Address, new { shareAmount = "0.5" });
        Unsigned(Steps(swap)[0]).GetProperty("data").GetString().Should().Be(ApproveData(EthAggregator, OneShare / 2));
        await RunStepsAsync(vault, swap);
        (await BalanceAsync(vault, EthShare)).Should().Be(0.5m);

        await AssertProviderErrorAsync(
            await PostActionAsync(ExitUrl, UsdcYield, vault.Address, new { shareAmount = "6.000000000000000001" }),
            HttpStatusCode.BadRequest,
            "Insufficient balance");
        var limited = await CreateActionAsync(
            ExitUrl, EthYield, vault.Address, new { shareAmount = "50", skipPrechecks = true });
        Unsigned(Steps(limited)[0]).GetProperty("data").GetString().Should().Be(ApproveData(EthAggregator, OneShare / 2));
        var full = await CreateActionAsync(
            ExitUrl, EthYield, vault.Address, new { useMaxAmount = true, shareAmount = "0.1" });
        Unsigned(Steps(full)[0]).GetProperty("data").GetString().Should().Be(ApproveData(EthAggregator, OneShare / 2));
    }

    [Fact]
    public async Task Exit_Of_The_Balance_Amount_Is_Possible()
    {
        // The amount of the balance call is rounded down, so its shares are never above the share balance.
        var vault = await CreateVaultAsync(1m, (UsdcShare, 7.123456789012345678m), (EthShare, 0.333333333333333333m));
        foreach (var yieldId in new[] { UsdcYield, EthYield })
        {
            var balances = await ReadOkAsync(await Http.PostAsJsonAsync($"{YieldsUrl}/{yieldId}/balances", new { address = vault.Address }));
            var amount = balances.GetProperty("balances")[0].GetProperty("amount").GetString()!;
            await RunStepsAsync(vault, await CreateActionAsync(ExitUrl, yieldId, vault.Address, Amount(amount)));
        }
    }

    // TEST-040: the calldata, byte by byte. @yieldxyz/shield 1.2.5 accepted each of these steps.

    public static TheoryData<string, string, string, ExpectedStep[]> ExpectedCalldata => new()
    {
        {
            UsdcYield, "enter", "1000.5",
            [
                new ExpectedStep("0xA0b86991c6218b36c1d19D4a2e9Eb0cE3606eB48", null,
                    "0x095ea7b3" +
                    "000000000000000000000000beef088055857739c12cd3765f20b7679def0f51" +
                    "000000000000000000000000000000000000000000000000000000003ba26b20"),
                new ExpectedStep("0xbeef088055857739C12CD3765F20b7679Def0f51", null,
                    "0x6e553f65" +
                    "000000000000000000000000000000000000000000000000000000003ba26b20" +
                    "0000000000000000000000005aaeb6053f3e94c9b9a09f33669435e7ef1beaed")
            ]
        },
        {
            UsdcYield, "exit", "250.25",
            [
                new ExpectedStep("0xbeef088055857739C12CD3765F20b7679Def0f51", null,
                    "0xb460af94" +
                    "000000000000000000000000000000000000000000000000000000000eea8310" +
                    "0000000000000000000000005aaeb6053f3e94c9b9a09f33669435e7ef1beaed" +
                    "0000000000000000000000005aaeb6053f3e94c9b9a09f33669435e7ef1beaed")
            ]
        },
        {
            UsdtYield, "enter", "1000.5",
            [
                new ExpectedStep("0xdAC17F958D2ee523a2206206994597C13D831ec7", null,
                    "0x095ea7b3" +
                    "000000000000000000000000beef003c68896c7d2c3c60d363e8d71a49ab2bf9" +
                    "000000000000000000000000000000000000000000000000000000003ba26b20"),
                new ExpectedStep("0xbeef003C68896c7D2c3c60d363e8d71a49Ab2bf9", null,
                    "0x6e553f65" +
                    "000000000000000000000000000000000000000000000000000000003ba26b20" +
                    "0000000000000000000000005aaeb6053f3e94c9b9a09f33669435e7ef1beaed")
            ]
        },
        {
            UsdtYield, "exit", "250.25",
            [
                new ExpectedStep("0xbeef003C68896c7D2c3c60d363e8d71a49Ab2bf9", null,
                    "0xb460af94" +
                    "000000000000000000000000000000000000000000000000000000000eea8310" +
                    "0000000000000000000000005aaeb6053f3e94c9b9a09f33669435e7ef1beaed" +
                    "0000000000000000000000005aaeb6053f3e94c9b9a09f33669435e7ef1beaed")
            ]
        },
        {
            EthYield, "enter", "1.5",
            [
                new ExpectedStep("0x16D5A408e807db8eF7c578279BEeEe6b228f1c1C", "0x14d1120d7b160000",
                    "0x55362f4d" +
                    "0000000000000000000000000000000000000000000000000000000000000000" +
                    "0000000000000000000000000000000000000000000000000000000000002710" +
                    "00000000000000000000000000000000000000000000000011aeb2c30a293ebd" +
                    "00000000000000000000000000000000000000000000000011c5720d58af3dc5")
            ]
        },
        {
            EthYield, "exit", "0.75",
            [
                new ExpectedStep("0xae78736Cd615f374D3085123A210448E74Fc6393", null,
                    "0x095ea7b3" +
                    "0000000000000000000000001231deb6f5749ef6ce6943a275a1d3e7486f4eae" +
                    "00000000000000000000000000000000000000000000000008e2b906ac579ee3"),
                new ExpectedStep("0x1231DEB6f5749EF6cE6943a275A1D3E7486F4EaE", null,
                    "0x733214a3" +
                    "0000000000000000000000000000000000000000000000000000000000000000" +
                    "00000000000000000000000000000000000000000000000000000000000000c0" +
                    "00000000000000000000000000000000000000000000000000000000000000e0" +
                    "0000000000000000000000005aaeb6053f3e94c9b9a09f33669435e7ef1beaed" +
                    "0000000000000000000000000000000000000000000000000a5b366bd3a2a000" +
                    "0000000000000000000000000000000000000000000000000000000000000100" +
                    "0000000000000000000000000000000000000000000000000000000000000000" +
                    "0000000000000000000000000000000000000000000000000000000000000000" +
                    "00000000000000000000000016d5a408e807db8ef7c578279beeee6b228f1c1c" +
                    "00000000000000000000000016d5a408e807db8ef7c578279beeee6b228f1c1c" +
                    "000000000000000000000000ae78736cd615f374d3085123a210448e74fc6393" +
                    "0000000000000000000000000000000000000000000000000000000000000000" +
                    "00000000000000000000000000000000000000000000000008e2b906ac579ee3" +
                    "00000000000000000000000000000000000000000000000000000000000000e0" +
                    "0000000000000000000000000000000000000000000000000000000000000001" +
                    "0000000000000000000000000000000000000000000000000000000000000000")
            ]
        },
    };

    [Theory]
    [MemberData(nameof(ExpectedCalldata))]
    public async Task Calldata_Is_The_Stored_Value(string yieldId, string direction, string amount, ExpectedStep[] expected)
    {
        var url = direction == "enter" ? EnterUrl : ExitUrl;

        var action = await CreateActionAsync(url, yieldId, UnknownAddress, new { amount, skipPrechecks = true });

        action.GetProperty("intent").GetString().Should().Be(direction);
        Steps(action).Select(Unsigned)
            .Select(step => new ExpectedStep(
                step.GetProperty("to").GetString()!,
                Value(step),
                step.GetProperty("data").GetString()!))
            .Should().Equal(expected);
    }

    // TEST-041: prechecks, closed products and faults

    [Fact]
    public async Task Prechecks_Need_A_Vault_With_A_Sufficient_Balance()
    {
        var vault = await CreateVaultAsync(1m, ("USDC", 10m), (UsdcShare, 5m));
        using var other = await CreateOtherWorkspaceClientAsync();

        await AssertProviderErrorAsync(
            await PostActionAsync(EnterUrl, UsdcYield, UnknownAddress, Amount("1")), HttpStatusCode.BadRequest, "not the address of a vault");
        await AssertProviderErrorAsync(
            await other.PostAsJsonAsync(EnterUrl, ActionBody(UsdcYield, vault.Address, Amount("1"))),
            HttpStatusCode.BadRequest,
            "not the address of a vault");
        await AssertProviderErrorAsync(
            await PostActionAsync(EnterUrl, UsdcYield, vault.Address, Amount("10.000001")),
            HttpStatusCode.BadRequest,
            "needs 10.000001 USDC, but the address has 10 USDC");
        await AssertProviderErrorAsync(
            await PostActionAsync(ExitUrl, UsdcYield, vault.Address, Amount("5.156536")), HttpStatusCode.BadRequest, "Insufficient balance");
        await AssertProviderErrorAsync(
            await PostActionAsync(EnterUrl, EthYield, vault.Address, Amount("1")), HttpStatusCode.BadRequest, "needs 1.002 ETH with the network fees");
        await CreateActionAsync(EnterUrl, EthYield, vault.Address, Amount("0.998"));
        await CreateActionAsync(EnterUrl, UsdcYield, vault.Address, Amount("10"));
        await CreateActionAsync(ExitUrl, UsdcYield, vault.Address, Amount("5.156535"));

        var noGas = await CreateVaultAsync(0m, ("USDC", 10m));
        await AssertProviderErrorAsync(
            await PostActionAsync(EnterUrl, UsdcYield, noGas.Address, Amount("1")), HttpStatusCode.BadRequest, "needs 0.004 ETH");
        await CreateActionAsync(EnterUrl, UsdcYield, vault.Address.ToLowerInvariant(), Amount("1"));
    }

    [Fact]
    public async Task Skip_Prechecks_Makes_The_Action_Without_A_Vault_Or_A_Balance()
    {
        var vault = await CreateVaultAsync(1m, (EthShare, 0.5m));

        StepTypes(await CreateActionAsync(EnterUrl, UsdcYield, UnknownAddress, new { amount = "5", skipPrechecks = true }))
            .Should().Equal("APPROVAL", "SUPPLY");
        StepTypes(await CreateActionAsync(EnterUrl, UsdcYield, vault.Address, new { amount = "5", skipPrechecks = true }))
            .Should().Equal("APPROVAL", "SUPPLY");

        // The shares are never more than the share balance: 0.5 shares are word 12.
        var exit = await CreateActionAsync(ExitUrl, EthYield, vault.Address, new { amount = "50", skipPrechecks = true });
        Unsigned(Steps(exit)[^1]).GetProperty("data").GetString()!.Substring(10 + 12 * 64, 64).Should().Be(Word(OneShare / 2));
        Unsigned(Steps(exit)[0]).GetProperty("data").GetString().Should().Be(ApproveData(EthAggregator, OneShare / 2));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Use_Max_Amount_Needs_Shares(bool skipPrechecks)
    {
        var vault = await CreateVaultAsync(1m);
        var arguments = new { useMaxAmount = true, skipPrechecks };

        await AssertProviderErrorAsync(
            await PostActionAsync(ExitUrl, UsdcYield, vault.Address, arguments), HttpStatusCode.BadRequest, "no shares");
        await AssertProviderErrorAsync(
            await PostActionAsync(ExitUrl, UsdcYield, UnknownAddress, arguments), HttpStatusCode.BadRequest, "no shares");

        await FundAsync(vault, EthShare, 0.5m);
        var exit = await CreateActionAsync(
            ExitUrl, EthYield, vault.Address, new { useMaxAmount = true, amount = "replaced", skipPrechecks });
        exit.GetProperty("amountRaw").GetString().Should().Be("585683518934654750");
        Unsigned(Steps(exit)[^1]).GetProperty("data").GetString()!.Substring(10 + 12 * 64, 64).Should().Be(Word(OneShare / 2));
    }

    public static TheoryData<string, string, string> InvalidActions => new()
    {
        { EnterUrl, $$$"""{"address":"{{{UnknownAddress}}}","arguments":{"amount":"1"}}""", "yieldId" },
        { EnterUrl, $$$"""{"yieldId":5,"address":"{{{UnknownAddress}}}","arguments":{"amount":"1"}}""", "yieldId" },
        { EnterUrl, $$$"""{"yieldId":"{{{UsdcYield}}}","arguments":{"amount":"1"}}""", "address" },
        { EnterUrl, $$$"""{"yieldId":"{{{UsdcYield}}}","address":"0x12","arguments":{"amount":"1"}}""", "address" },
        { EnterUrl, Body(UsdcYield, "null"), "arguments.amount" },
        { EnterUrl, Body(UsdcYield, "{}"), "arguments.amount" },
        { ExitUrl, Body(UsdcYield, "{}"), "arguments.amount" },
        { ExitUrl, Body(UsdcYield, """{"useMaxAmount":false}"""), "arguments.amount" },
        { EnterUrl, Body(UsdcYield, """{"amount":5}"""), "arguments.amount" },
        { EnterUrl, Body(UsdcYield, """{"amount":"0"}"""), "arguments.amount" },
        { EnterUrl, Body(UsdcYield, """{"amount":"-1"}"""), "arguments.amount" },
        { EnterUrl, Body(UsdcYield, """{"amount":"1e3"}"""), "arguments.amount" },
        { EnterUrl, Body(UsdcYield, """{"amount":"1,5"}"""), "arguments.amount" },
        { EnterUrl, Body(UsdcYield, """{"amount":"99999999999999999999999999999999"}"""), "arguments.amount" },
        { EnterUrl, Body(UsdcYield, """{"amount":"1.0000001"}"""), "arguments.amount" },
        { ExitUrl, Body(UsdtYield, """{"amount":"1.0000001"}"""), "arguments.amount" },
        { EnterUrl, Body(EthYield, """{"amount":"0.000000000000000001"}"""), "arguments.amount" },
        { EnterUrl, Body(UsdcYield, """{"amount":"1","useMaxAmount":true}"""), "arguments.useMaxAmount" },
        { EnterUrl, Body(UsdcYield, """{"shareAmount":"1"}"""), "arguments.shareAmount" },
        { ExitUrl, Body(UsdcYield, """{"amount":"1","shareAmount":"1"}"""), "arguments.shareAmount" },
        { ExitUrl, Body(UsdcYield, """{"shareAmount":"0"}"""), "arguments.shareAmount" },
        { ExitUrl, Body(UsdcYield, """{"shareAmount":"1.0000000000000000001"}"""), "arguments.shareAmount" },
        { ExitUrl, Body(UsdcYield, """{"shareAmount":"0.000000000000000001"}"""), "arguments.shareAmount" },
        { EnterUrl, Body(UsdcYield, """{"amount":"1","skipPrechecks":"yes"}"""), "arguments.skipPrechecks" },
        { EnterUrl, Body(UsdcYield, """{"amount":"1","inputToken":"0x"}"""), "arguments.inputToken" },
        { EnterUrl, Body(EthYield, $$"""{"amount":"1","inputToken":"{{UsdcToken}}"}"""), "arguments.inputToken" },
        { ExitUrl, Body(EthYield, """{"amount":"1","inputToken":"0x"}"""), "arguments.inputToken" },
    };

    [Theory]
    [MemberData(nameof(InvalidActions))]
    public async Task Incorrect_Action_Gets_400_With_The_Field(string url, string body, string field)
    {
        await AssertProviderErrorAsync(await Http.PostAsync(url, RawJson(body)), HttpStatusCode.BadRequest, null, field);
    }

    [Fact]
    public async Task Closed_Direction_Gets_412_And_Unlisted_Product_Is_Hidden()
    {
        var skip = new { amount = "1", skipPrechecks = true };
        await ChangeProductAsync(UsdcYield, ("enterEnabled", false));
        await AssertProviderErrorAsync(
            await PostActionAsync(EnterUrl, UsdcYield, UnknownAddress, skip),
            HttpStatusCode.PreconditionFailed,
            $"{UsdcYield} is currently closed for new deposits");
        await CreateActionAsync(ExitUrl, UsdcYield, UnknownAddress, skip);
        var status = (await GetYieldAsync(UsdcYield)).GetProperty("status");
        status.GetProperty("enter").GetBoolean().Should().BeFalse();
        status.GetProperty("exit").GetBoolean().Should().BeTrue();

        await ChangeProductAsync(UsdcYield, ("enterEnabled", true), ("exitEnabled", false));
        await CreateActionAsync(EnterUrl, UsdcYield, UnknownAddress, skip);
        await AssertProviderErrorAsync(
            await PostActionAsync(ExitUrl, UsdcYield, UnknownAddress, skip), HttpStatusCode.PreconditionFailed, "closed for withdrawals");

        await ChangeProductAsync(UsdcYield, ("exitEnabled", true), ("isListed", false));
        await AssertProviderErrorAsync(await Http.GetAsync($"{YieldsUrl}/{UsdcYield}"), HttpStatusCode.NotFound);
        (await ReadOkAsync(await Http.GetAsync(YieldsUrl))).GetProperty("total").GetInt32().Should().Be(2);
        foreach (var yieldId in new[] { UsdcYield, "unknown" })
        {
            await AssertProviderErrorAsync(
                await PostActionAsync(EnterUrl, yieldId, UnknownAddress, skip), HttpStatusCode.BadRequest, yieldId);
            await AssertProviderErrorAsync(
                await PostActionAsync(ExitUrl, yieldId, UnknownAddress, skip), HttpStatusCode.BadRequest, yieldId);
        }
    }

    [Fact]
    public async Task Rate_Limit_Stops_After_Its_Number_Of_Calls()
    {
        var arguments = new { amount = "1", skipPrechecks = true };
        await SetFaultAsync(UsdcYield, new { kind = "RATE_LIMITED", remainingCalls = 2 });

        (await GetYieldAsync(UsdcYield)).GetProperty("id").GetString().Should().Be(UsdcYield, "only enter and exit have the fault");
        await CreateActionAsync(EnterUrl, UsdtYield, UnknownAddress, arguments);
        var limited = await PostActionAsync(EnterUrl, UsdcYield, UnknownAddress, arguments);
        await AssertProviderErrorAsync(limited, HttpStatusCode.TooManyRequests);
        int.Parse(limited.Headers.GetValues("retry-after").Single(), CultureInfo.InvariantCulture).Should().BePositive();
        (await GetProductAsync(UsdcYield)).GetProperty("fault").GetProperty("remainingCalls").GetInt32().Should().Be(1);
        await AssertProviderErrorAsync(
            await PostActionAsync(ExitUrl, UsdcYield, UnknownAddress, arguments), HttpStatusCode.TooManyRequests);

        await CreateActionAsync(EnterUrl, UsdcYield, UnknownAddress, arguments);
        (await GetProductAsync(UsdcYield)).TryGetProperty("fault", out _).Should().BeFalse();
    }

    [Fact]
    public async Task Parallel_Calls_Use_A_Fault_The_Correct_Number_Of_Times()
    {
        await SetFaultAsync(UsdcYield, new { kind = "SERVER_ERROR", remainingCalls = 3 });

        var replies = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ =>
            PostActionAsync(EnterUrl, UsdcYield, UnknownAddress, new { amount = "1", skipPrechecks = true })));

        replies.Count(reply => reply.StatusCode == HttpStatusCode.InternalServerError).Should().Be(3);
        replies.Count(reply => reply.StatusCode == HttpStatusCode.Created).Should().Be(7);
    }

    [Fact]
    public async Task Fault_Applies_To_Its_Workspace_And_Stays_Until_It_Is_Removed()
    {
        var arguments = new { amount = "1", skipPrechecks = true };
        using var other = await CreateOtherWorkspaceClientAsync();
        await SetFaultAsync(UsdcYield, new { kind = "SERVER_ERROR" });

        for (var call = 0; call < 3; call++)
        {
            var error = await AssertProviderErrorAsync(
                await PostActionAsync(EnterUrl, UsdcYield, UnknownAddress, arguments), HttpStatusCode.InternalServerError);
            error.GetProperty("message").GetString().Should().Be("Internal server error");
        }

        (await other.PostAsJsonAsync(EnterUrl, ActionBody(UsdcYield, UnknownAddress, arguments))).StatusCode
            .Should().Be(HttpStatusCode.Created);
        (await GetProductAsync(UsdcYield, other)).TryGetProperty("fault", out _).Should().BeFalse();
        (await GetProductAsync(UsdcYield)).GetProperty("fault").GetProperty("kind").GetString().Should().Be("SERVER_ERROR");

        await ReadOkAsync(await other.DeleteAsync($"{AdminUrl}/{UsdcYield}/fault"));
        await AssertProviderErrorAsync(
            await PostActionAsync(EnterUrl, UsdcYield, UnknownAddress, arguments), HttpStatusCode.InternalServerError);
        await ReadOkAsync(await Http.DeleteAsync($"{AdminUrl}/{UsdcYield}/fault"));
        await CreateActionAsync(EnterUrl, UsdcYield, UnknownAddress, arguments);
    }

    [Fact]
    public async Task Slow_Empty_And_Wrong_Contract_Faults_Give_201()
    {
        var arguments = new { amount = "1", skipPrechecks = true };
        var correct = await CreateActionAsync(EnterUrl, UsdcYield, UnknownAddress, arguments);

        await SetFaultAsync(UsdcYield, new { kind = "SLOW", delaySeconds = 1, remainingCalls = 1 });
        var stopwatch = Stopwatch.StartNew();
        var slow = await CreateActionAsync(EnterUrl, UsdcYield, UnknownAddress, arguments);
        stopwatch.Elapsed.Should().BeGreaterThan(TimeSpan.FromSeconds(0.95));
        Steps(slow).Select(step => step.GetProperty("unsignedTransaction").GetString())
            .Should().Equal(Steps(correct).Select(step => step.GetProperty("unsignedTransaction").GetString()));

        await SetFaultAsync(UsdcYield, new { kind = "EMPTY_ACTION", remainingCalls = 1 });
        var empty = await CreateActionAsync(EnterUrl, UsdcYield, UnknownAddress, arguments);
        Steps(empty).Should().BeEmpty();
        empty.GetProperty("status").GetString().Should().Be("CREATED");

        await SetFaultAsync(UsdcYield, new { kind = "WRONG_CONTRACT", remainingCalls = 1 });
        var wrong = await CreateActionAsync(EnterUrl, UsdcYield, UnknownAddress, arguments);
        var steps = Steps(wrong).Select(Unsigned).ToList();
        steps[0].ToString().Should().Be(Unsigned(Steps(correct)[0]).ToString(), "only the main step is incorrect");
        steps[1].GetProperty("to").GetString().Should().MatchRegex("^0x[0-9a-fA-F]{40}$").And.NotBeEquivalentTo(UsdcVault);
        steps[1].GetProperty("data").GetString().Should().Be(Unsigned(Steps(correct)[1]).GetProperty("data").GetString());
    }

    private static string Body(string yieldId, string arguments)
    {
        return $$$"""{"yieldId":"{{{yieldId}}}","address":"{{{UnknownAddress}}}","arguments":{{{arguments}}}}""";
    }

    private static IEnumerable<string?> Addresses(JsonElement product, string direction)
    {
        return product.GetProperty("executionContracts").GetProperty(direction).EnumerateArray().Select(item => item.GetString());
    }
}
