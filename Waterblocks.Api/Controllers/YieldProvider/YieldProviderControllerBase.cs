using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Waterblocks.Api.Infrastructure;

namespace Waterblocks.Api.Controllers.YieldProvider;

/// <summary>
/// The base of the yield provider controllers. They have no ApiController attribute, because its replies for invalid
/// requests do not have the error format of this API.
/// </summary>
public abstract class YieldProviderControllerBase : ControllerBase
{
    private readonly WorkspaceContext _workspace;

    protected YieldProviderControllerBase(WorkspaceContext workspace)
    {
        _workspace = workspace;
    }

    /// <summary>
    /// The workspace of the API key. The authentication of this API always sets it.
    /// </summary>
    protected string WorkspaceId => _workspace.WorkspaceId
        ?? throw new InvalidOperationException("The yield provider call has no workspace");

    protected void RequireValidQuery()
    {
        if (!ModelState.IsValid)
        {
            throw YieldProviderException.Validation(ModelState.SelectMany(ToMessages).ToArray());
        }
    }

    protected T RequireValidBody<T>(T? body)
        where T : class
    {
        RequireValidQuery();
        return body ?? throw YieldProviderException.Validation("The request needs a JSON body");
    }

    private static IEnumerable<string> ToMessages(KeyValuePair<string, ModelStateEntry?> entry)
    {
        var path = string.Join('.', entry.Key.Split('.').Select(JsonNamingPolicy.CamelCase.ConvertName));
        return (entry.Value?.Errors ?? []).Select(error =>
        {
            // The JSON reader gives keys such as $.arguments.amount.
            if (path.StartsWith('$'))
            {
                return path.Length > 2
                    ? $"{path[2..]} has an incorrect JSON type"
                    : "The request body must be a correct JSON object";
            }

            return path.Contains('[') ? $"{path}: {error.ErrorMessage}" : error.ErrorMessage;
        });
    }
}
