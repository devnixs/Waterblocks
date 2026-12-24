using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Numerics;
using System.Text;
using System.Text.Json;
using FluentAssertions;

namespace Waterblocks.IntegrationTests.Infrastructure;

/// <summary>
/// Base for the yield provider tests: provider calls, admin calls, and steps that go to POST /transactions without a change.
/// </summary>
public abstract class YieldProviderTestBase : SmartContractTestBase
{
    protected const string UsdcYield = "ethereum-usdc-steakusdc-0xbeef088055857739c12cd3765f20b7679def0f51-4626-vault";
    protected const string UsdtYield = "ethereum-usdt-steakusdt-0xbeef003c68896c7d2c3c60d363e8d71a49ab2bf9-4626-vault";
    protected const string EthYield = "ethereum-eth-reth-staking";
    protected const string UnknownAddress = "0x5aAeb6053F3E94C9b9A09f33669435E7Ef1BeAed";

    protected const string YieldsUrl = "/yield-provider/v1/yields";
    protected const string EnterUrl = "/yield-provider/v1/actions/enter";
    protected const string ExitUrl = "/yield-provider/v1/actions/exit";
    protected const string AdminUrl = "/admin/yield-products";

    protected static object ActionBody(string yieldId, string address, object? arguments) => new { yieldId, address, arguments };

    protected static object Amount(string amount) => new { amount };

    protected Task<HttpResponseMessage> PostActionAsync(string url, string yieldId, string address, object? arguments)
    {
        return Http.PostAsJsonAsync(url, ActionBody(yieldId, address, arguments));
    }

    /// <summary>
    /// Calls enter or exit, and returns the action of the HTTP 201 reply.
    /// </summary>
    protected async Task<JsonElement> CreateActionAsync(string url, string yieldId, string address, object arguments)
    {
        var response = await PostActionAsync(url, yieldId, address, arguments);
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return await ReadOkAsync(response);
    }

    protected static List<JsonElement> Steps(JsonElement action) => action.GetProperty("transactions").EnumerateArray().ToList();

    protected static List<string?> StepTypes(JsonElement action)
    {
        return Steps(action).Select(step => step.GetProperty("type").GetString()).ToList();
    }

    protected static JsonElement Unsigned(JsonElement step)
    {
        using var document = JsonDocument.Parse(step.GetProperty("unsignedTransaction").GetString()!);
        return document.RootElement.Clone();
    }

    protected static string? Value(JsonElement unsigned)
    {
        return unsigned.TryGetProperty("value", out var value) ? value.GetString() : null;
    }

    protected static List<string?> StepStatuses(JsonElement action)
    {
        return Steps(action).Select(step => step.GetProperty("status").GetString()).ToList();
    }

    /// <summary>
    /// Sends each step that is not SKIPPED in order to POST /transactions and completes it. Only the value changes, from
    /// hexadecimal wei to ETH.
    /// </summary>
    protected async Task<List<JsonElement>> RunStepsAsync(Vault vault, JsonElement action)
    {
        var results = new List<JsonElement>();
        foreach (var step in Steps(action).Where(step => step.GetProperty("status").GetString() != "SKIPPED"))
        {
            var unsigned = Unsigned(step);
            var wei = BigInteger.Parse(
                "0" + (Value(unsigned) ?? "0x0")[2..], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
            var callData = unsigned.GetProperty("data").GetString()!;
            var result = await RunCompletedCallAsync(
                vault,
                unsigned.GetProperty("to").GetString()!,
                callData,
                ((decimal)wei / 1_000_000_000_000_000_000m).ToString(CultureInfo.InvariantCulture));
            result.GetProperty("extraParameters").GetProperty("contractCallData").GetString().Should().Be(callData);
            results.Add(result);
        }

        return results;
    }

    protected async Task<JsonElement> GetYieldAsync(string yieldId) => await ReadOkAsync(await Http.GetAsync($"{YieldsUrl}/{yieldId}"));

    protected async Task<List<JsonElement>> GetProductsAsync(HttpClient? client = null)
    {
        return (await ReadOkAsync(await (client ?? Http).GetAsync(AdminUrl))).GetProperty("data").EnumerateArray().ToList();
    }

    protected async Task<JsonElement> GetProductAsync(string yieldId, HttpClient? client = null)
    {
        return (await GetProductsAsync(client)).Single(product => product.GetProperty("yieldId").GetString() == yieldId);
    }

    /// <summary>
    /// The current data of a product as the body of a PUT, with some changed fields.
    /// </summary>
    protected async Task<Dictionary<string, object?>> ProductBodyAsync(string yieldId, params (string Name, object? Value)[] changes)
    {
        var body = (await GetProductAsync(yieldId)).EnumerateObject().ToDictionary(item => item.Name, item => (object?)item.Value);
        foreach (var (name, value) in changes)
        {
            body[name] = value;
        }

        return body;
    }

    protected async Task ChangeProductAsync(string yieldId, params (string Name, object? Value)[] changes)
    {
        await ReadOkAsync(await Http.PutAsJsonAsync($"{AdminUrl}/{yieldId}", await ProductBodyAsync(yieldId, changes)));
    }

    protected async Task SetFaultAsync(string yieldId, object fault)
    {
        await ReadOkAsync(await Http.PutAsJsonAsync($"{AdminUrl}/{yieldId}/fault", fault));
    }

    /// <summary>
    /// Creates a second workspace with its own client, which sends its API key and its workspace header.
    /// </summary>
    protected async Task<HttpClient> CreateOtherWorkspaceClientAsync()
    {
        var (workspaceId, apiKey) = await Fixture.CreateWorkspaceAsync($"Other {Guid.NewGuid():N}");
        var client = Fixture.CreateAnonymousHttpClient();
        client.DefaultRequestHeaders.Add("X-API-Key", apiKey);
        client.DefaultRequestHeaders.Add("X-Workspace-Id", workspaceId);
        return client;
    }

    protected static StringContent RawJson(string json) => new(json, Encoding.UTF8, "application/json");

    /// <summary>
    /// Checks the four fields of an error reply, and that it has no field of the Fireblocks format.
    /// </summary>
    protected static async Task<JsonElement> AssertProviderErrorAsync(
        HttpResponseMessage response,
        HttpStatusCode statusCode,
        string? messagePart = null,
        string? validationPart = null)
    {
        var text = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(statusCode, text);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/json");
        using var document = JsonDocument.Parse(text);
        var error = document.RootElement.Clone();
        error.GetProperty("statusCode").GetInt32().Should().Be((int)statusCode);
        error.GetProperty("path").GetString().Should().Be(response.RequestMessage!.RequestUri!.AbsolutePath);
        DateTimeOffset.Parse(error.GetProperty("timestamp").GetString()!, CultureInfo.InvariantCulture)
            .Should().BeCloseTo(DateTimeOffset.UtcNow, TimeSpan.FromMinutes(1));
        error.GetProperty("message").GetString().Should().NotBeNullOrWhiteSpace();
        error.TryGetProperty("code", out _).Should().BeFalse(text);
        if (messagePart != null)
        {
            error.GetProperty("message").GetString().Should().Contain(messagePart);
        }

        if (validationPart != null)
        {
            error.GetProperty("validation").GetProperty("message").EnumerateArray()
                .Should().Contain(item => item.GetString()!.Contains(validationPart), text);
        }

        return error;
    }
}
