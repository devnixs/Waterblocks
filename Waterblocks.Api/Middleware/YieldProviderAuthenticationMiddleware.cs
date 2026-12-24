using System.Net;
using Microsoft.EntityFrameworkCore;
using Waterblocks.Api.Infrastructure;
using Waterblocks.Api.Infrastructure.Db;

namespace Waterblocks.Api.Middleware;

/// <summary>
/// Needs an API key of a workspace for each path of the yield provider simulator. The key selects the workspace.
/// </summary>
public class YieldProviderAuthenticationMiddleware
{
    private readonly RequestDelegate _next;

    public YieldProviderAuthenticationMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context, FireblocksDbContext database, WorkspaceContext workspace)
    {
        var apiKey = context.Request.Headers["X-API-Key"].FirstOrDefault();
        if (string.IsNullOrEmpty(apiKey))
        {
            throw new YieldProviderException(HttpStatusCode.Unauthorized, "API key is required");
        }

        workspace.WorkspaceId = await database.ApiKeys
            .AsNoTracking()
            .Where(key => key.Key == apiKey && !key.Workspace.IsDeleted)
            .Select(key => key.WorkspaceId)
            .FirstOrDefaultAsync()
            ?? throw new YieldProviderException(HttpStatusCode.Unauthorized, "Invalid API key");
        workspace.ApiKey = apiKey;
        await _next(context);
    }
}
