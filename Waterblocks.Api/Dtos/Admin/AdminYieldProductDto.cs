namespace Waterblocks.Api.Dtos.Admin;

/// <summary>
/// One product of the yield provider simulator, with the fault of the caller's workspace.
/// </summary>
public class AdminYieldProductDto
{
    public string YieldId { get; set; } = string.Empty;
    public string PoolId { get; set; } = string.Empty;
    public string PoolName { get; set; } = string.Empty;

    /// <summary>
    /// The current share price of the pool.
    /// </summary>
    public string SharePrice { get; set; } = "1";

    public string Network { get; set; } = string.Empty;
    public string ChainId { get; set; } = string.Empty;
    public string ProviderId { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string? LogoUrl { get; set; }
    public string RewardRate { get; set; } = "0";
    public string? TvlUsd { get; set; }
    public bool EnterEnabled { get; set; }
    public bool ExitEnabled { get; set; }
    public bool IsListed { get; set; }
    public AdminYieldProductCallDto Enter { get; set; } = new();
    public AdminYieldProductCallDto Exit { get; set; } = new();
    public AdminYieldProviderFaultDto? Fault { get; set; }
}

public class AdminYieldProductCallDto
{
    /// <summary>
    /// Null when the catalog does not have the contract, for example after its deletion.
    /// </summary>
    public string? ContractId { get; set; }

    public string? ContractName { get; set; }
    public string ContractAddress { get; set; } = string.Empty;
    public string StepType { get; set; } = string.Empty;
    public string CalldataTemplate { get; set; } = string.Empty;
    public List<string> ExecutionContracts { get; set; } = new();

    /// <summary>
    /// Why the contract catalog cannot run this call. The direction is closed until a tester corrects it.
    /// </summary>
    public string? Problem { get; set; }
}

public class AdminYieldProviderFaultDto
{
    public string Kind { get; set; } = string.Empty;
    public int? DelaySeconds { get; set; }
    public int? RemainingCalls { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public class CreateAdminYieldProductRequestDto : UpdateAdminYieldProductRequestDto
{
    public string? YieldId { get; set; }
    public string? PoolId { get; set; }
}

/// <summary>
/// The body of PUT /admin/yield-products/{yieldId}. It replaces all fields.
/// </summary>
public class UpdateAdminYieldProductRequestDto
{
    public string? Network { get; set; }

    /// <summary>
    /// The EVM chain id as a string, as in the provider API.
    /// </summary>
    public string? ChainId { get; set; }

    public string? ProviderId { get; set; }
    public string? Type { get; set; }
    public string? Name { get; set; }
    public string? Description { get; set; }
    public string? LogoUrl { get; set; }

    /// <summary>
    /// A decimal fraction as a string, so that it keeps all the digits.
    /// </summary>
    public string? RewardRate { get; set; }

    public string? TvlUsd { get; set; }
    public bool EnterEnabled { get; set; } = true;
    public bool ExitEnabled { get; set; } = true;
    public bool IsListed { get; set; } = true;
    public AdminYieldProductCallRequestDto? Enter { get; set; }
    public AdminYieldProductCallRequestDto? Exit { get; set; }
}

public class AdminYieldProductCallRequestDto
{
    public string? ContractId { get; set; }
    public string? StepType { get; set; }
    public string? CalldataTemplate { get; set; }

    /// <summary>
    /// Optional. The default is the address of the contract.
    /// </summary>
    public List<string?>? ExecutionContracts { get; set; }
}

public class SetAdminYieldProviderFaultRequestDto
{
    /// <summary>
    /// RATE_LIMITED, SERVER_ERROR, SLOW, EMPTY_ACTION or WRONG_CONTRACT.
    /// </summary>
    public string? Kind { get; set; }

    /// <summary>
    /// 1 to 60, only for SLOW. A decimal type, so that 1.5 gets INVALID_FAULT.
    /// </summary>
    public decimal? DelaySeconds { get; set; }

    /// <summary>
    /// 1 or more. Null has no limit.
    /// </summary>
    public decimal? RemainingCalls { get; set; }
}
