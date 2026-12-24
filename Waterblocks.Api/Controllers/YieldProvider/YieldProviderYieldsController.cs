using Microsoft.AspNetCore.Mvc;
using Waterblocks.Api.Dtos.YieldProvider;
using Waterblocks.Api.Infrastructure;
using Waterblocks.Api.Services.YieldProvider;

namespace Waterblocks.Api.Controllers.YieldProvider;

/// <summary>
/// The products and the balances of the yield provider simulator.
/// </summary>
[Route("yield-provider/v1/yields")]
public class YieldProviderYieldsController : YieldProviderControllerBase
{
    private readonly IYieldProviderService _yields;

    public YieldProviderYieldsController(IYieldProviderService yields, WorkspaceContext workspace)
        : base(workspace)
    {
        _yields = yields;
    }

    [HttpGet]
    public async Task<ActionResult<YieldProviderPageDto>> GetYields([FromQuery] YieldProviderListQueryDto query)
    {
        RequireValidQuery();
        return Ok(await _yields.ListYieldsAsync(query));
    }

    [HttpGet("{yieldId}")]
    public async Task<ActionResult<YieldProviderYieldDto>> GetYield(string yieldId)
    {
        return Ok(await _yields.GetYieldAsync(yieldId));
    }

    [HttpPost("{yieldId}/balances")]
    public async Task<ActionResult<YieldProviderBalancesDto>> GetYieldBalances(
        string yieldId,
        [FromBody] YieldProviderBalancesRequestDto? request)
    {
        return Ok(await _yields.GetBalancesAsync(WorkspaceId, yieldId, RequireValidBody(request).Address!));
    }

    [HttpPost("balances")]
    public async Task<ActionResult<YieldProviderBalanceResultsDto>> GetBalances(
        [FromBody] YieldProviderBalanceQueriesDto? request)
    {
        var queries = RequireValidBody(request).Queries!;
        return queries.Contains(null)
            ? throw YieldProviderException.Validation("queries must not have a null item")
            : Ok(await _yields.GetBalancesAsync(WorkspaceId, queries!));
    }
}
