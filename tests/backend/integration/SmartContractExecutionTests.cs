using System.Globalization;
using System.Net.Http.Json;
using System.Numerics;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Nethereum.Util;
using Waterblocks.IntegrationTests.Infrastructure;
using Xunit;

namespace Waterblocks.IntegrationTests;

/// <summary>
/// Runs contract calls through POST /transactions with calldata that the test builds (TEST-032 to TEST-035).
/// </summary>
public class SmartContractExecutionTests : SmartContractTestBase
{
    private const string OtherAddress = "0x1111111111111111111111111111111111111111";

    // ---------- TEST-032: complete sequences ----------

    [Fact]
    public async Task Token_Pool_Sequence_Works_With_The_Auto_Transition_Job()
    {
        var vault = await CreateVaultAsync(1m, ("USDC", 1500m));
        var recipient = await CreateVaultAsync(0m);
        await SetAutoTransitionsAsync(true);

        // The client submits both calls, and polls each one by its external id.
        var approve = await SubmitAndPollAsync(vault, UsdcToken, ApproveData(UsdcVault, 1_000_000_000));
        approve.GetProperty("status").GetString().Should().Be("COMPLETED", approve.ToString());
        approve.GetProperty("networkRecords").GetArrayLength().Should().Be(0);
        var deposit = await SubmitAndPollAsync(vault, UsdcVault, DepositData(1_000_000_000, vault));

        deposit.GetProperty("status").GetString().Should().Be("COMPLETED", deposit.ToString());
        deposit.GetProperty("networkRecords").GetArrayLength().Should().Be(2);
        AssertRecord(deposit, 0, isSent: true, vault, UsdcVault, "USDC", "1000");
        AssertRecord(deposit, 1, isSent: false, vault, UsdcVault, UsdcShare, "969.643374863159078722");
        (await ReadShareBalanceAsync(vault, UsdcShare)).Should().Be(969.643374863159078722m);
        (await BalanceAsync(vault, "USDC")).Should().Be(500m);
        (await BalanceAsync(vault, "ETH")).Should().Be(1m - 2 * EthFee);
        (await GetAllowancesAsync(vault)).Should().BeEmpty("the deposit used all of the allowance");

        var redeem = await SubmitAndPollAsync(
            vault,
            UsdcVault,
            RedeemData(BigInteger.Parse("969643374863159078722", CultureInfo.InvariantCulture), vault));

        redeem.GetProperty("status").GetString().Should().Be("COMPLETED", redeem.ToString());
        AssertRecord(redeem, 0, isSent: true, vault, UsdcVault, UsdcShare, "969.643374863159078722");
        AssertRecord(redeem, 1, isSent: false, vault, UsdcVault, "USDC", "999.999999");
        (await BalanceAsync(vault, UsdcShare)).Should().Be(0m);
        (await BalanceAsync(vault, "USDC")).Should().Be(1499.999999m);
        (await BalanceAsync(vault, "ETH")).Should().Be(1m - 3 * EthFee);

        var received = redeem.GetProperty("networkRecords")[1].GetProperty("netAmount").GetString()!;
        var payout = await SubmitTransferAsync(vault, "USDC", received, recipient.Address);
        var completed = await WaitForFinalStateAsync(() => GetTransactionAsync(payout));
        completed.GetProperty("status").GetString().Should().Be("COMPLETED");
        (await BalanceAsync(recipient, "USDC")).Should().Be(999.999999m);
        (await BalanceAsync(vault, "USDC")).Should().Be(500m);
        (await PendingAsync(vault, "ETH")).Should().Be(0m);
    }

    [Fact]
    public async Task Native_Pool_Sequence_Works_With_The_Admin_Complete_Action()
    {
        var vault = await CreateVaultAsync(2m);
        var recipient = await CreateVaultAsync(0m);
        var swapTo = Encode(SwapTo, Word(5000), Word(5000), Word(0), Word(0));

        var depositId = await SubmitCallAsync(vault, EthRouter, swapTo, "1");
        (await WalletAsync(vault, EthShare)).Should().BeNull("no wallet exists before the call runs");
        (await GetTransactionAsync(depositId)).GetProperty("networkRecords").GetArrayLength().Should().Be(0);
        await Fixture.AdminClient.CompleteTransactionFullCycleAsync(depositId);

        var deposit = await GetTransactionAsync(depositId);
        deposit.GetProperty("status").GetString().Should().Be("COMPLETED", deposit.ToString());
        deposit.GetProperty("amount").GetString().Should().Be("1");
        AssertRecord(deposit, 0, isSent: true, vault, EthRouter, "ETH", "1");
        AssertRecord(deposit, 1, isSent: false, vault, EthRouter, EthShare, "0.853703380469863385");
        (await BalanceAsync(vault, "ETH")).Should().Be(1m - EthFee, "the amount leaves the vault one time");
        (await PendingAsync(vault, "ETH")).Should().Be(0m);
        var shareWallet = await Fixture.FireblocksClient.GetAddressesPaginatedAsync(vault.Id, EthShare, 10);
        shareWallet!.Addresses.Should().ContainSingle().Which.Address.Should().Be(vault.Address);

        await RunCompletedCallAsync(vault, EthShareToken, ApproveData(EthAggregator, OneShare / 2));
        var redeem = await RunCompletedCallAsync(vault, EthAggregator, SwapToNativeData(OneShare / 2, vault.Address));

        AssertRecord(redeem, 0, isSent: true, vault, EthAggregator, EthShare, "0.5");
        AssertRecord(redeem, 1, isSent: false, vault, EthAggregator, "ETH", "0.58568351893465475");
        (await BalanceAsync(vault, EthShare)).Should().Be(0.353703380469863385m);
        (await BalanceAsync(vault, "ETH")).Should().Be(1m - 3 * EthFee + 0.58568351893465475m);

        var payout = await SubmitTransferAsync(vault, "ETH", "0.58568351893465475", recipient.Address);
        (await Fixture.AdminClient.CompleteTransactionFullCycleAsync(payout)).IsSuccess.Should().BeTrue();
        (await BalanceAsync(recipient, "ETH")).Should().Be(0.58568351893465475m);
        (await BalanceAsync(vault, "ETH")).Should().Be(1m - 4 * EthFee);
    }

    [Fact]
    public async Task Second_Token_Pool_And_The_Burn_Function_Work()
    {
        var vault = await CreateVaultAsync(1m, ("USDT_ERC20", 100m), (EthShare, 1m));

        await RunCompletedCallAsync(vault, UsdtToken, ApproveData(UsdtVault, 100_000_000));
        var deposit = await RunCompletedCallAsync(vault, UsdtVault, DepositData(100_000_000, vault));
        AssertRecord(deposit, 0, isSent: true, vault, UsdtVault, "USDT_ERC20", "100");
        AssertRecord(deposit, 1, isSent: false, vault, UsdtVault, UsdtShare, ToText(Floor(Pow10(20), 1_025_298, 6), 18));

        var burn = await RunCompletedCallAsync(vault, EthShareToken, Encode(Burn, Word(OneShare)));
        AssertRecord(burn, 0, isSent: true, vault, EthShareToken, EthShare, "1");
        AssertRecord(burn, 1, isSent: false, vault, EthShareToken, "ETH", "1.1713670378693095");
        (await BalanceAsync(vault, "ETH")).Should().Be(1m - 3 * EthFee + 1.1713670378693095m);
    }

    [Fact]
    public async Task Admin_Create_That_Completes_Immediately_Runs_The_Call()
    {
        var vault = await CreateVaultAsync();

        var reply = await ReadOkAsync(await Http.PostAsJsonAsync("/admin/transactions", new
        {
            operation = "CONTRACT_CALL",
            assetId = "ETH",
            sourceAddress = vault.Address,
            destinationAddress = EthRouter,
            amount = "0.5",
            contractCallData = Encode(SwapTo, Word(0), Word(0), Word(0), Word(0)),
            completeImmediately = true,
        }));

        var transaction = reply.GetProperty("data");
        transaction.GetProperty("state").GetString().Should().Be("COMPLETED");
        transaction.GetProperty("networkRecords").GetArrayLength().Should().Be(2);
        (await BalanceAsync(vault, "ETH")).Should().Be(0.5m - EthFee);
        (await BalanceAsync(vault, EthShare)).Should().Be(0.426851690234931692m);
    }

    // ---------- TEST-033: rounding ----------

    /// <summary>
    /// The four rows of the SC-011 table, with 6 decimals for the asset and 18 decimals for the share.
    /// </summary>
    [Theory]
    [InlineData(Deposit, "1", "0.000001", "0.000000969643374863")]
    [InlineData(Mint, "500000100000000000", "0.515654", "0.5000001")]
    [InlineData(Redeem, "500000100000000000", "0.515653", "0.5000001")]
    [InlineData(Withdraw, "100000000", "100", "96.964337486315907873")]
    public async Task Rounding_Favors_The_Pool_With_6_Decimals(string selector, string units, string assets, string shares)
    {
        var vault = await CreateVaultAsync(1m, ("USDC", 1000m), (UsdcShare, 1000m));
        await RunCompletedCallAsync(vault, UsdcToken, ApproveData(UsdcVault, MaxUint256));
        var amount = BigInteger.Parse(units, CultureInfo.InvariantCulture);
        var isDeposit = selector is Deposit or Mint;
        var callData = isDeposit
            ? Encode(selector, Word(amount), Word(vault.Address))
            : Encode(selector, Word(amount), Word(vault.Address), Word(vault.Address));

        var transaction = await RunCompletedCallAsync(vault, UsdcVault, callData);

        AssertRecord(transaction, 0, isSent: true, vault, UsdcVault, isDeposit ? "USDC" : UsdcShare, isDeposit ? assets : shares);
        AssertRecord(transaction, 1, isSent: false, vault, UsdcVault, isDeposit ? UsdcShare : "USDC", isDeposit ? shares : assets);
        var sign = isDeposit ? 1 : -1;
        (await BalanceAsync(vault, "USDC")).Should().Be(1000m - sign * Parse(assets));
        (await BalanceAsync(vault, UsdcShare)).Should().Be(1000m + sign * Parse(shares));
    }

    /// <summary>
    /// The same table with 18 decimals for both assets. The expected values come from integer arithmetic of the test.
    /// </summary>
    [Fact]
    public async Task Rounding_Favors_The_Pool_With_18_Decimals()
    {
        const long priceUnits = 1_000_000_007;
        var poolId = await AddTokenPoolWith18DecimalsAsync("1.000000007");
        var contract = await AddErc4626ContractAsync(poolId, OtherAddress);
        var vault = await CreateVaultAsync(1m, ("WETH_TEST", 1000m), ("WETHSHARE_TEST", 1000m));
        await RunCompletedCallAsync(vault, "0x2222222222222222222222222222222222222222", ApproveData(contract, MaxUint256));
        await RunCompletedCallAsync(vault, "0x3333333333333333333333333333333333333333", ApproveData(contract, MaxUint256));
        var amount = BigInteger.Parse("1234567890123456789", CultureInfo.InvariantCulture);
        var assetsToShares = Floor(amount, priceUnits, 9);
        var sharesToAssets = amount * priceUnits / Pow10(9);
        (amount * Pow10(9) % priceUnits).Should().NotBe(BigInteger.Zero, "each row must need rounding");
        (amount * priceUnits % Pow10(9)).Should().NotBe(BigInteger.Zero, "each row must need rounding");

        async Task AssertAmountsAsync(string callData, BigInteger sent, BigInteger received)
        {
            var transaction = await RunCompletedCallAsync(vault, contract, callData);
            var records = transaction.GetProperty("networkRecords");
            records[0].GetProperty("netAmount").GetString().Should().Be(ToText(sent, 18));
            records[1].GetProperty("netAmount").GetString().Should().Be(ToText(received, 18));
        }

        var owner = Word(vault.Address);
        await AssertAmountsAsync(Encode(Deposit, Word(amount), owner), amount, assetsToShares);
        await AssertAmountsAsync(Encode(Mint, Word(amount), owner), sharesToAssets + 1, amount);
        await AssertAmountsAsync(Encode(Redeem, Word(amount), owner, owner), amount, sharesToAssets);
        await AssertAmountsAsync(Encode(Withdraw, Word(amount), owner, owner), assetsToShares + 1, amount);
    }

    [Fact]
    public async Task Higher_Share_Price_Gives_More_Assets_And_Keeps_Old_Records()
    {
        var vault = await CreateVaultAsync(1m, (UsdcShare, 200m));
        var before = await RunCompletedCallAsync(vault, UsdcVault, RedeemData(100 * OneShare, vault));
        AssertRecord(before, 1, isSent: false, vault, UsdcVault, "USDC", "103.1307");

        await SetSharePriceAsync(UsdcShare, "1.2");

        (await BalanceAsync(vault, UsdcShare)).Should().Be(100m, "a price change does not change share balances");
        var after = await RunCompletedCallAsync(vault, UsdcVault, RedeemData(100 * OneShare, vault));
        AssertRecord(after, 1, isSent: false, vault, UsdcVault, "USDC", "120");
        (await GetTransactionAsync(before.GetProperty("id").GetString()!)).GetProperty("networkRecords").ToString()
            .Should().Be(before.GetProperty("networkRecords").ToString());
    }

    [Fact]
    public async Task The_Share_Price_At_Execution_Applies_To_A_Waiting_Call()
    {
        var vault = await CreateVaultAsync(1m, (UsdcShare, 100m));
        var id = await SubmitCallAsync(vault, UsdcVault, RedeemData(100 * OneShare, vault));

        await SetSharePriceAsync(UsdcShare, "2");
        await Fixture.AdminClient.CompleteTransactionFullCycleAsync(id);

        (await BalanceAsync(vault, "USDC")).Should().Be(200m);
    }

    // ---------- TEST-034: allowances ----------

    [Fact]
    public async Task Deposit_Needs_An_Allowance_And_Decreases_It()
    {
        var vault = await CreateVaultAsync(1m, ("USDC", 1000m));
        var early = await RunCallAsync(vault, UsdcVault, DepositData(100_000_000, vault));
        AssertFailed(early, ExecutionFailed, "allowance is too low", "100 USDC", "0 USDC", UsdcVault.ToLowerInvariant());

        await RunCompletedCallAsync(vault, UsdcToken, ApproveData(UsdcVault, 150_000_000));
        await RunCompletedCallAsync(vault, UsdcVault, DepositData(100_000_000, vault));

        var allowance = (await GetAllowancesAsync(vault)).Should().ContainSingle().Subject;
        allowance.GetProperty("assetId").GetString().Should().Be("USDC");
        allowance.GetProperty("spenderAddress").GetString().Should().Be(UsdcVault.ToLowerInvariant());
        allowance.GetProperty("contractName").GetString().Should().Be("USDC Prime");
        allowance.GetProperty("amount").GetString().Should().Be("50");
        allowance.GetProperty("isUnlimited").GetBoolean().Should().BeFalse();
        var tooMuch = await RunCallAsync(vault, UsdcVault, DepositData(50_000_001, vault));
        AssertFailed(tooMuch, ExecutionFailed, "allowance is too low", "50.000001 USDC", "50 USDC");
    }

    [Fact]
    public async Task Approve_Replaces_The_Allowance_And_Zero_Removes_It()
    {
        var vault = await CreateVaultAsync();
        await RunCompletedCallAsync(vault, UsdcToken, ApproveData(UsdcVault, 5_000_000));
        await RunCompletedCallAsync(vault, UsdcToken, ApproveData(UsdcVault, 2_000_000));
        (await GetAllowancesAsync(vault)).Single().GetProperty("amount").GetString().Should().Be("2");

        await RunCompletedCallAsync(vault, UsdcToken, ApproveData(UsdcVault, 0));

        (await GetAllowancesAsync(vault)).Should().BeEmpty();
        (await WalletAsync(vault, "USDC")).Should().BeNull("approve moves no asset and creates no wallet");
        (await BalanceAsync(vault, "ETH")).Should().Be(1m - 3 * EthFee);
    }

    [Fact]
    public async Task Maximum_Allowance_Does_Not_Decrease()
    {
        var vault = await CreateVaultAsync(1m, ("USDC", 1000m));
        await RunCompletedCallAsync(vault, UsdcToken, ApproveData(UsdcVault, MaxUint256));

        await RunCompletedCallAsync(vault, UsdcVault, DepositData(400_000_000, vault));
        await RunCompletedCallAsync(vault, UsdcVault, DepositData(400_000_000, vault));

        var allowance = (await GetAllowancesAsync(vault)).Single();
        allowance.GetProperty("isUnlimited").GetBoolean().Should().BeTrue();
        BigInteger.Parse(allowance.GetProperty("amount").GetString()!.Replace(".", string.Empty), CultureInfo.InvariantCulture)
            .Should().Be(MaxUint256);
    }

    [Fact]
    public async Task Redemption_Through_Another_Contract_Than_The_Share_Token_Needs_An_Allowance()
    {
        var vault = await CreateVaultAsync(1m, (EthShare, 2m));
        var swap = SwapToNativeData(OneShare, vault.Address);

        AssertFailed(
            await RunCallAsync(vault, EthAggregator, swap),
            ExecutionFailed, "allowance is too low", "1 RETH", "0 RETH", EthAggregator.ToLowerInvariant());
        (await BalanceAsync(vault, EthShare)).Should().Be(2m);

        await RunCompletedCallAsync(vault, EthShareToken, ApproveData(EthAggregator, 3 * OneShare / 2));
        await RunCompletedCallAsync(vault, EthAggregator, swap);

        (await GetAllowancesAsync(vault)).Single().GetProperty("amount").GetString().Should().Be("0.5");
        await RunCompletedCallAsync(vault, EthShareToken, Encode(Burn, Word(OneShare)));
        (await GetAllowancesAsync(vault)).Single().GetProperty("amount").GetString()
            .Should().Be("0.5", "the share token itself needs no allowance");
        (await BalanceAsync(vault, EthShare)).Should().Be(0m);
    }

    // ---------- TEST-035: failures ----------

    public static TheoryData<string, string, string[]> Failures => new()
    {
        { "unknown contract", ExecutionFailed, ["Unknown contract address", OtherAddress] },
        { "unknown selector", ExecutionFailed, ["Unknown function selector", "0x12345678"] },
        { "unknown token selector", ExecutionFailed, ["Unknown function selector", "0xa9059cbb"] },
        { "paused contract", ExecutionFailed, ["USDC Prime", "paused"] },
        { "low allowance", ExecutionFailed, ["allowance is too low", "10.000001 USDC", "10 USDC", "0xbeef088055857739c12cd3765f20b7679def0f51"] },
        { "low balance", ExecutionFailed, ["token balance is too low", "50 " + UsdcShare, "20 " + UsdcShare] },
        { "wrong receiver", ExecutionFailed, ["Wrong receiver", OtherAddress] },
        { "wrong owner", ExecutionFailed, ["Wrong owner", OtherAddress] },
        { "amount zero", ExecutionFailed, ["amount of redeem is 0"] },
        { "value zero", ExecutionFailed, ["amount of swapTo is 0"] },
        { "calculated amount zero", ExecutionFailed, ["calculated amount of USDC is 0"] },
        { "too large", ExecutionFailed, ["too large to store"] },
        { "native amount not used", ExecutionFailed, ["does not accept a native amount", "0.1 ETH"] },
        { "native amount for approve", ExecutionFailed, ["does not accept a native amount", "0.1 ETH"] },
        { "calldata too short", InvalidCallData, ["too short", "owner"] },
        { "amount missing", InvalidCallData, ["too short", "amount"] },
        { "approve too short", InvalidCallData, ["too short", "approve"] },
        { "tuple offset outside", InvalidCallData, ["too short", "5.4"] },
        { "tuple offset too large", InvalidCallData, ["too short", "5.4"] },
        { "bad address word", InvalidCallData, ["receiver", "not a valid address"] },
        { "bad spender word", InvalidCallData, ["spender", "not a valid address"] },
    };

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task Failed_Call_Changes_Nothing(string failure, string subStatus, string[] reasonParts)
    {
        var vault = await CreateVaultAsync(1m, ("USDC", 100m), (UsdcShare, 20m));
        await RunCompletedCallAsync(vault, UsdcToken, ApproveData(UsdcVault, 10_000_000));
        var self = Word(vault.Address);
        var badWord = "1" + self[1..];
        var amount = "0";
        string contract, callData;
        switch (failure)
        {
            case "unknown contract": (contract, callData) = (OtherAddress, DepositData(1_000_000, vault)); break;
            case "unknown selector": (contract, callData) = (UsdcVault, "0x12345678" + self); break;
            case "unknown token selector": (contract, callData) = (UsdcToken, Encode("0xa9059cbb", self, Word(1))); break;
            case "paused contract":
                await PauseAsync(UsdcShare);
                (contract, callData) = (UsdcVault, DepositData(1_000_000, vault));
                break;
            case "low allowance": (contract, callData) = (UsdcVault, DepositData(10_000_001, vault)); break;
            case "low balance": (contract, callData) = (UsdcVault, RedeemData(50 * OneShare, vault)); break;
            case "wrong receiver":
                (contract, callData) = (UsdcVault, Encode(Deposit, Word(1_000_000), Word(OtherAddress)));
                break;
            case "wrong owner":
                (contract, callData) = (UsdcVault, Encode(Redeem, Word(OneShare), self, Word(OtherAddress)));
                break;
            case "amount zero": (contract, callData) = (UsdcVault, RedeemData(0, vault)); break;
            case "value zero": (contract, callData) = (EthRouter, SwapTo); break;
            case "calculated amount zero": (contract, callData) = (UsdcVault, RedeemData(1, vault)); break;
            case "too large":
                await RunCompletedCallAsync(vault, UsdcToken, ApproveData(UsdcVault, 10_000_000));
                await SetSharePriceAsync(UsdcShare, "0.000000000000000001");
                (contract, callData) = (UsdcVault, DepositData(1_000_000, vault));
                break;
            case "native amount not used":
                (contract, callData, amount) = (UsdcVault, DepositData(1_000_000, vault), "0.1");
                break;
            case "native amount for approve":
                (contract, callData, amount) = (UsdcToken, ApproveData(UsdcVault, 7), "0.1");
                break;
            case "calldata too short": (contract, callData) = (UsdcVault, Encode(Redeem, Word(OneShare), self)); break;
            case "amount missing": (contract, callData) = (UsdcVault, Deposit); break;
            case "approve too short": (contract, callData) = (UsdcToken, Encode(Approve, Word(UsdcVault))); break;
            case "tuple offset outside":
                (contract, callData) = (EthAggregator, SwapToNativeData(OneShare, vault.Address)[..(10 + 64 * 9)]);
                break;
            case "tuple offset too large":
                (contract, callData) = (EthAggregator, Encode(SwapToNative, Word(0), Word(0), Word(0), self, Word(0), Word(MaxUint256)));
                break;
            case "bad address word": (contract, callData) = (UsdcVault, Encode(Deposit, Word(1_000_000), badWord)); break;
            case "bad spender word": (contract, callData) = (UsdcToken, Encode(Approve, badWord, Word(7))); break;
            default: throw new ArgumentOutOfRangeException(nameof(failure));
        }

        var balances = await SnapshotAsync(vault);

        var transaction = await RunCallAsync(vault, contract, callData, amount);

        AssertFailed(transaction, subStatus, reasonParts);
        (await SnapshotAsync(vault)).Should().Be(balances, "a failed call moves nothing, costs no fee and releases its funds");
    }

    [Fact]
    public async Task Failed_Call_Creates_No_Wallet()
    {
        var vault = await CreateVaultAsync(1m, ("USDC", 100m));

        var transaction = await RunCallAsync(vault, UsdcVault, DepositData(1_000_000, vault));

        transaction.GetProperty("status").GetString().Should().Be("FAILED");
        (await WalletAsync(vault, UsdcShare)).Should().BeNull();
    }

    [Fact]
    public async Task Admin_Read_Of_A_Failed_Call_Has_The_Reason()
    {
        var vault = await CreateVaultAsync();
        var transaction = await RunCallAsync(vault, UsdcVault, "0x12345678");

        var admin = (await ReadOkAsync(await Http.GetAsync($"/admin/transactions/{transaction.GetProperty("id").GetString()}")))
            .GetProperty("data");

        admin.GetProperty("state").GetString().Should().Be("FAILED");
        admin.GetProperty("failureReason").GetString().Should().Contain("0x12345678");
    }

    [Fact]
    public async Task Failed_Call_Does_Not_Stop_The_Other_Transactions_Of_An_Auto_Transition_Pass()
    {
        var vault = await CreateVaultAsync(2m);
        var recipient = await CreateVaultAsync(0m);
        var failing = await SubmitCallAsync(vault, OtherAddress, "0x12345678");
        var approve = await SubmitCallAsync(vault, UsdcToken, ApproveData(UsdcVault, 1_000_000));
        var deposit = await SubmitCallAsync(vault, EthRouter, SwapTo, "1");
        var transfer = await SubmitTransferAsync(vault, "ETH", "0.25", recipient.Address);

        await SetAutoTransitionsAsync(true);

        AssertFailed(await WaitForFinalStateAsync(() => GetTransactionAsync(failing)), ExecutionFailed, "Unknown contract address");
        foreach (var id in new[] { approve, deposit, transfer })
        {
            var transaction = await WaitForFinalStateAsync(() => GetTransactionAsync(id));
            transaction.GetProperty("status").GetString().Should().Be("COMPLETED", transaction.ToString());
        }

        (await WalletAsync(vault, "ETH")).Should().Be((0.75m - 3 * EthFee, 0m));
        (await BalanceAsync(vault, EthShare)).Should().Be(0.853703380469863385m);
        (await BalanceAsync(recipient, "ETH")).Should().Be(0.25m);
        (await GetAllowancesAsync(vault)).Should().ContainSingle();
    }

    [Fact]
    public async Task Parallel_Completions_Change_The_Balances_One_Time()
    {
        var vault = await CreateVaultAsync(2m);
        var id = await SubmitCallAsync(vault, EthRouter, SwapTo, "0.5");
        foreach (var step in new[] { "approve", "sign", "broadcast", "confirm" })
        {
            await ReadOkAsync(await Http.PostAsync($"/admin/transactions/{id}/{step}", null));
        }

        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Http.PostAsync($"/admin/transactions/{id}/complete", null)));

        (await GetTransactionAsync(id)).GetProperty("status").GetString().Should().Be("COMPLETED");
        (await WalletAsync(vault, "ETH")).Should().Be((1.5m - EthFee, 0m));
        (await BalanceAsync(vault, EthShare)).Should().Be(0.426851690234931692m);
    }

    [Fact]
    public async Task Parallel_Calls_Of_One_Vault_Keep_All_Balance_Changes()
    {
        var vault = await CreateVaultAsync(1m, (EthShare, 1m));
        var ids = new List<string>();
        for (var index = 0; index < 5; index++)
        {
            var id = await SubmitCallAsync(vault, EthShareToken, Encode(Burn, Word(OneShare / 10)));
            foreach (var step in new[] { "approve", "sign", "broadcast", "confirm" })
            {
                await ReadOkAsync(await Http.PostAsync($"/admin/transactions/{id}/{step}", null));
            }

            ids.Add(id);
        }

        await Task.WhenAll(ids.Select(async id =>
            await ReadOkAsync(await Http.PostAsync($"/admin/transactions/{id}/complete", null))));

        (await BalanceAsync(vault, EthShare)).Should().Be(0.5m);
        (await WalletAsync(vault, "ETH")).Should().Be((1m - 5 * EthFee + 5 * 0.11713670378693095m, 0m));
    }

    // ---------- Seed rows ----------

    [Fact]
    public async Task Seed_Has_The_Pools_Contracts_And_Selectors_Of_The_Spec()
    {
        var pools = await GetPoolsAsync();

        pools.Select(pool => string.Join('|', new[] { "name", "underlyingAssetId", "shareAssetId", "sharePrice" }
                .Select(field => pool.GetProperty(field).GetString())))
            .Should().Equal(
                "ETH liquid staking|ETH|RETH|1.1713670378693095",
                $"USDC Prime|USDC|{UsdcShare}|1.031307",
                $"USDT Prime|USDT_ERC20|{UsdtShare}|1.025298");
        var contracts = pools.SelectMany(pool => pool.GetProperty("contracts").EnumerateArray()).ToList();
        contracts.Select(contract => contract.GetProperty("address").GetString()).Should().BeEquivalentTo(
            new[] { UsdcVault, UsdtVault, EthRouter, EthShareToken, EthAggregator }.Select(address => address.ToLowerInvariant()));
        var functions = contracts.SelectMany(contract => contract.GetProperty("functions").EnumerateArray()).ToList();
        functions.Should().HaveCount(11);
        foreach (var function in functions)
        {
            var signature = function.GetProperty("signature").GetString()!;
            var hash = Sha3Keccack.Current.CalculateHash(Encoding.UTF8.GetBytes(signature));
            function.GetProperty("selector").GetString().Should().Be(
                "0x" + Convert.ToHexString(hash.AsSpan(0, 4)).ToLowerInvariant(), signature);
        }

        var assets = (await Fixture.AdminClient.GetAssetsAsync()).Data!;
        foreach (var (assetId, address) in new[] { (UsdcShare, UsdcVault), (UsdtShare, UsdtVault), (EthShare, EthShareToken) })
        {
            var asset = await Fixture.GetDbContext().Assets.FindAsync(assetId);
            asset.Should().NotBeNull();
            asset!.Type.Should().Be("ERC20");
            asset.Decimals.Should().Be(18);
            asset.NativeAsset.Should().Be("ETH");
            asset.FeeAssetId.Should().Be("ETH");
            asset.ContractAddress.Should().BeEquivalentTo(address);
        }

        assets.Should().NotBeEmpty();
    }

    // ---------- Helpers ----------

    private async Task<JsonElement> SubmitAndPollAsync(Vault vault, string contract, string callData)
    {
        var externalTxId = $"{Guid.NewGuid()}-0";
        await SubmitCallAsync(vault, contract, callData, externalTxId: externalTxId);
        return await WaitForFinalStateAsync(async () =>
            await ReadOkAsync(await Http.GetAsync($"/transactions/external_tx_id/{externalTxId}")));
    }

    private async Task<string> SubmitTransferAsync(Vault vault, string assetId, string amount, string address)
    {
        var reply = await ReadOkAsync(await Http.PostAsJsonAsync("/transactions", new
        {
            operation = "TRANSFER",
            assetId,
            source = new { type = "VAULT_ACCOUNT", id = vault.Id },
            destination = new { type = "ONE_TIME_ADDRESS", oneTimeAddress = new { address } },
            amount,
        }));
        return reply.GetProperty("id").GetString()!;
    }

    private async Task<decimal> ReadShareBalanceAsync(Vault vault, string assetId)
    {
        var wallet = await ReadOkAsync(await Http.GetAsync($"/vault/accounts/{vault.Id}/{assetId}"));
        return Parse(wallet.GetProperty("available").GetString()!);
    }

    private async Task<string> SnapshotAsync(Vault vault)
    {
        var wallets = (await Fixture.AdminClient.GetVaultAsync(vault.Id)).Data!.Wallets
            .OrderBy(wallet => wallet.AssetId, StringComparer.Ordinal)
            .Select(wallet => $"{wallet.AssetId}={wallet.Balance}/{wallet.Pending}");
        return string.Join(';', wallets) + "|" + string.Join(';', await GetAllowancesAsync(vault));
    }

    private async Task PauseAsync(string shareAssetId)
    {
        var contract = (await GetPoolAsync(shareAssetId)).GetProperty("contracts")[0];
        await ReadOkAsync(await Http.PutAsJsonAsync($"/admin/smart-contracts/contracts/{contract.GetProperty("id").GetString()}", new
        {
            name = contract.GetProperty("name").GetString(),
            isPaused = true,
            functions = contract.GetProperty("functions"),
        }));
    }

    private async Task<string> AddTokenPoolWith18DecimalsAsync(string sharePrice)
    {
        foreach (var (assetId, address) in new[]
        {
            ("WETH_TEST", "0x2222222222222222222222222222222222222222"),
            ("WETHSHARE_TEST", "0x3333333333333333333333333333333333333333"),
        })
        {
            var context = Fixture.GetDbContext();
            context.Assets.Add(new Waterblocks.Api.Models.Asset
            {
                AssetId = assetId,
                Name = assetId,
                Symbol = assetId,
                Decimals = 18,
                Type = "ERC20",
                BlockchainType = Waterblocks.Api.Models.BlockchainType.AccountBased,
                NativeAsset = "ETH",
                FeeAssetId = "ETH",
                ContractAddress = address,
                IsCaseSensitive = false,
                IsActive = true,
                CreatedAt = DateTimeOffset.UtcNow,
            });
            await context.SaveChangesAsync();
        }

        var reply = await ReadOkAsync(await Http.PostAsJsonAsync("/admin/smart-contracts/pools", new
        {
            name = "Rounding pool",
            underlyingAssetId = "WETH_TEST",
            shareAssetId = "WETHSHARE_TEST",
            sharePrice,
        }));
        return reply.GetProperty("data").GetProperty("id").GetString()!;
    }

    private async Task<string> AddErc4626ContractAsync(string poolId, string address)
    {
        var functions = (await GetPoolAsync(UsdcShare)).GetProperty("contracts")[0].GetProperty("functions");
        await ReadOkAsync(await Http.PostAsJsonAsync(
            "/admin/smart-contracts/contracts",
            new { poolId, name = "Rounding vault", address, functions }));
        return address;
    }

    private static void AssertFailed(JsonElement transaction, string subStatus, params string[] reasonParts)
    {
        transaction.GetProperty("status").GetString().Should().Be("FAILED", transaction.ToString());
        transaction.GetProperty("subStatus").GetString().Should().Be(subStatus);
        transaction.GetProperty("networkRecords").GetArrayLength().Should().Be(0);
        if (subStatus == ExecutionFailed)
        {
            transaction.GetProperty("errorDescription").GetString().Should().ContainAll(reasonParts);
        }
        else
        {
            transaction.TryGetProperty("errorDescription", out _).Should().BeFalse();
        }
    }

    private static BigInteger Pow10(int exponent) => BigInteger.Pow(10, exponent);

    private static BigInteger Floor(BigInteger assets, long priceUnits, int priceDecimals) =>
        assets * Pow10(priceDecimals) / priceUnits;

    private static decimal Parse(string text) => decimal.Parse(text, CultureInfo.InvariantCulture);

    private static string ToText(BigInteger units, int decimals)
    {
        var text = units.ToString(CultureInfo.InvariantCulture).PadLeft(decimals + 1, '0');
        return $"{text[..^decimals]}.{text[^decimals..]}".TrimEnd('0').TrimEnd('.');
    }
}
