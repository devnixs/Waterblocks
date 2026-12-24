using System.Text.Json.Serialization;

namespace Waterblocks.Api.Dtos.YieldProvider;

// The API leaves out null values. A field that must be in the reply as null has JsonIgnoreCondition.Never.

public class YieldProviderErrorDto
{
    public int StatusCode { get; set; }
    public string Timestamp { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public YieldProviderValidationDto? Validation { get; set; }
}

public class YieldProviderValidationDto
{
    public IReadOnlyList<string> Message { get; set; } = [];
}

public class YieldProviderPageDto
{
    public List<YieldProviderYieldDto> Items { get; set; } = new();
    public int Total { get; set; }
    public int Offset { get; set; }
    public int Limit { get; set; }
}

public class YieldProviderYieldDto
{
    public string Id { get; set; } = string.Empty;
    public string Network { get; set; } = string.Empty;
    public string ChainId { get; set; } = string.Empty;
    public string ProviderId { get; set; } = string.Empty;
    public YieldProviderTokenDto Token { get; set; } = new();
    public List<YieldProviderTokenDto> Tokens { get; set; } = new();
    public List<YieldProviderTokenDto> InputTokens { get; set; } = new();
    public YieldProviderTokenDto OutputToken { get; set; } = new();
    public YieldProviderRewardRateDto RewardRate { get; set; } = new();
    public YieldProviderStatisticsDto Statistics { get; set; } = new();
    public YieldProviderStatusDto Status { get; set; } = new();
    public YieldProviderMetadataDto Metadata { get; set; } = new();
    public YieldProviderMechanicsDto Mechanics { get; set; } = new();
    public YieldProviderStateDto State { get; set; } = new();
    public YieldProviderExecutionContractsDto ExecutionContracts { get; set; } = new();
}

public class YieldProviderTokenDto
{
    public string Symbol { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int Decimals { get; set; }
    public string Network { get; set; } = string.Empty;

    /// <summary>
    /// Null for a native asset.
    /// </summary>
    public string? Address { get; set; }
}

public class YieldProviderRewardRateDto
{
    public decimal Total { get; set; }
    public string RateType { get; set; } = "APY";
    public List<YieldProviderRewardDto> Components { get; set; } = new();
}

public class YieldProviderRewardDto
{
    public decimal Rate { get; set; }
    public string RateType { get; set; } = "APY";
    public YieldProviderTokenDto Token { get; set; } = new();

    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public string? YieldSource { get; set; }
}

public class YieldProviderStatisticsDto
{
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public string? TvlUsd { get; set; }
}

public class YieldProviderStatusDto
{
    public bool Enter { get; set; }
    public bool Exit { get; set; }
}

public class YieldProviderMetadataDto
{
    public string Name { get; set; } = string.Empty;

    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public string? LogoURI { get; set; }

    public string Description { get; set; } = string.Empty;

    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public string? Documentation { get; set; }

    public bool UnderMaintenance { get; set; }
    public bool Deprecated { get; set; }
}

public class YieldProviderMechanicsDto
{
    public string Type { get; set; } = string.Empty;
    public bool RequiresValidatorSelection { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public YieldProviderTokenDto? GasFeeToken { get; set; }
}

public class YieldProviderStateDto
{
    public YieldProviderPricePerShareDto PricePerShareState { get; set; } = new();
}

public class YieldProviderPricePerShareDto
{
    /// <summary>
    /// The quantity of the quote token that one share gives.
    /// </summary>
    public decimal Price { get; set; }

    public YieldProviderTokenDto ShareToken { get; set; } = new();
    public YieldProviderTokenDto QuoteToken { get; set; } = new();
}

public class YieldProviderExecutionContractsDto
{
    public List<string> Enter { get; set; } = new();
    public List<string> Exit { get; set; } = new();
}

public class YieldProviderActionDto
{
    public string Id { get; set; } = string.Empty;
    public string Intent { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public string YieldId { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public string Amount { get; set; } = string.Empty;
    public string AmountRaw { get; set; } = string.Empty;

    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public string? AmountUsd { get; set; }

    public List<YieldProviderTransactionDto> Transactions { get; set; } = new();
    public string ExecutionPattern { get; set; } = "synchronous";
    public YieldProviderActionArgumentsDto RawArguments { get; set; } = new();
    public string CreatedAt { get; set; } = string.Empty;

    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public string? CompletedAt { get; set; }

    public string Status { get; set; } = "CREATED";
}

/// <summary>
/// One step of an action.
/// </summary>
public class YieldProviderTransactionDto
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Network { get; set; } = string.Empty;
    public string Status { get; set; } = "WAITING_FOR_SIGNATURE";
    public string Type { get; set; } = string.Empty;

    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public string? Hash { get; set; }

    public string CreatedAt { get; set; } = string.Empty;

    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public string? BroadcastedAt { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public string? SignedTransaction { get; set; }

    /// <summary>
    /// A YieldProviderUnsignedTransactionDto as JSON text.
    /// </summary>
    public string UnsignedTransaction { get; set; } = string.Empty;

    public int StepIndex { get; set; }

    /// <summary>
    /// A YieldProviderGasEstimateDto as JSON text.
    /// </summary>
    public string GasEstimate { get; set; } = string.Empty;
}

public class YieldProviderUnsignedTransactionDto
{
    public string From { get; set; } = string.Empty;
    public string To { get; set; } = string.Empty;
    public string Data { get; set; } = string.Empty;

    /// <summary>
    /// The wei as a hexadecimal string. It is null, and thus not in the JSON, when the step sends no native asset.
    /// </summary>
    public string? Value { get; set; }

    public int Nonce { get; set; }

    /// <summary>
    /// A hexadecimal number, as the two gas prices.
    /// </summary>
    public string GasLimit { get; set; } = string.Empty;

    public string MaxFeePerGas { get; set; } = string.Empty;
    public string MaxPriorityFeePerGas { get; set; } = string.Empty;
    public long ChainId { get; set; }
    public int Type { get; set; } = 2;
}

public class YieldProviderGasEstimateDto
{
    public YieldProviderTokenDto Token { get; set; } = new();
    public string Amount { get; set; } = string.Empty;
    public string GasLimit { get; set; } = string.Empty;
}

public class YieldProviderBalancesDto
{
    public string YieldId { get; set; } = string.Empty;
    public List<YieldProviderBalanceDto> Balances { get; set; } = new();
}

public class YieldProviderBalanceDto
{
    public string Address { get; set; } = string.Empty;
    public string Type { get; set; } = "active";
    public string Amount { get; set; } = string.Empty;
    public string AmountRaw { get; set; } = string.Empty;

    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public string? AmountUsd { get; set; }

    public string ShareAmount { get; set; } = string.Empty;
    public string ShareAmountRaw { get; set; } = string.Empty;

    /// <summary>
    /// Always empty, because the simulator has no manage call.
    /// </summary>
    public List<object> PendingActions { get; set; } = new();

    public YieldProviderTokenDto Token { get; set; } = new();
    public YieldProviderTokenDto ShareToken { get; set; } = new();
    public bool IsEarning { get; set; } = true;
}

public class YieldProviderBalanceResultsDto
{
    public List<YieldProviderBalancesDto> Items { get; set; } = new();
    public List<YieldProviderBalanceErrorDto> Errors { get; set; } = new();
}

public class YieldProviderBalanceErrorDto
{
    public string YieldId { get; set; } = string.Empty;
    public string Error { get; set; } = string.Empty;
}
