using System.ComponentModel.DataAnnotations;

namespace Waterblocks.Api.Dtos.YieldProvider;

public static class YieldProviderFormats
{
    public const string EvmAddress = "0x[0-9a-fA-F]{40}";
    public const string EvmAddressMessage = "address must be 0x and 40 hexadecimal characters";
}

/// <summary>
/// The query of GET /yield-provider/v1/yields.
/// </summary>
public class YieldProviderListQueryDto
{
    [Range(0, int.MaxValue, ErrorMessage = "offset must be 0 or more")]
    [Display(Name = "offset")]
    public int Offset { get; set; }

    [Range(1, 100, ErrorMessage = "limit must be from 1 to 100")]
    [Display(Name = "limit")]
    public int Limit { get; set; } = 20;

    public string? YieldId { get; set; }

    /// <summary>
    /// Repeated parameters, comma-separated values, or both.
    /// </summary>
    public List<string?>? YieldIds { get; set; }

    public string? Network { get; set; }
    public string? ChainId { get; set; }
}

/// <summary>
/// The body of an enter call and of an exit call.
/// </summary>
public class CreateYieldProviderActionDto
{
    [Required(ErrorMessage = "yieldId is required")]
    public string? YieldId { get; set; }

    [Required(ErrorMessage = "address is required")]
    [RegularExpression(YieldProviderFormats.EvmAddress, ErrorMessage = YieldProviderFormats.EvmAddressMessage)]
    public string? Address { get; set; }

    public YieldProviderActionArgumentsDto? Arguments { get; set; }
}

/// <summary>
/// The arguments that the simulator uses, in requests and in rawArguments.
/// </summary>
public class YieldProviderActionArgumentsDto
{
    public string? Amount { get; set; }
    public string? ShareAmount { get; set; }
    public string? InputToken { get; set; }
    public bool? UseMaxAmount { get; set; }
    public bool? SkipPrechecks { get; set; }
}

public class YieldProviderBalancesRequestDto
{
    [Required(ErrorMessage = "address is required")]
    [RegularExpression(YieldProviderFormats.EvmAddress, ErrorMessage = YieldProviderFormats.EvmAddressMessage)]
    public string? Address { get; set; }
}

public class YieldProviderBalanceQueriesDto
{
    [Required(ErrorMessage = "queries is required")]
    [MinLength(1, ErrorMessage = "queries must have 1 to 25 items")]
    [MaxLength(25, ErrorMessage = "queries must have 1 to 25 items")]
    public List<YieldProviderBalanceQueryDto?>? Queries { get; set; }
}

public class YieldProviderBalanceQueryDto : YieldProviderBalancesRequestDto
{
    [Required(ErrorMessage = "network is required")]
    public string? Network { get; set; }

    public string? YieldId { get; set; }
}
