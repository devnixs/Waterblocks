using Microsoft.AspNetCore.Mvc;
using Waterblocks.Api.Dtos.YieldProvider;
using Waterblocks.Api.Infrastructure;
using Waterblocks.Api.Services.YieldProvider;

namespace Waterblocks.Api.Controllers.YieldProvider;

/// <summary>
/// The enter and exit calls of the yield provider simulator.
/// </summary>
[Route("yield-provider/v1/actions")]
public class YieldProviderActionsController : YieldProviderControllerBase
{
    private readonly IYieldActionService _actions;

    public YieldProviderActionsController(IYieldActionService actions, WorkspaceContext workspace)
        : base(workspace)
    {
        _actions = actions;
    }

    [HttpPost("enter")]
    public Task<ActionResult<YieldProviderActionDto>> Enter([FromBody] CreateYieldProviderActionDto? request)
    {
        return CreateAsync(YieldIntent.Enter, request);
    }

    [HttpPost("exit")]
    public Task<ActionResult<YieldProviderActionDto>> Exit([FromBody] CreateYieldProviderActionDto? request)
    {
        return CreateAsync(YieldIntent.Exit, request);
    }

    private async Task<ActionResult<YieldProviderActionDto>> CreateAsync(YieldIntent intent, CreateYieldProviderActionDto? request)
    {
        var action = await _actions.CreateAsync(WorkspaceId, intent, RequireValidBody(request), HttpContext.RequestAborted);
        return StatusCode(StatusCodes.Status201Created, action);
    }
}
