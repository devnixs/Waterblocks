using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.WebUtilities;
using Waterblocks.Api.Dtos.YieldProvider;
using Waterblocks.Api.Infrastructure;
using Waterblocks.Api.Services.YieldProvider;

namespace Waterblocks.Api.Middleware;

/// <summary>
/// Writes each error of the yield provider simulator in the format of that API. It is inside the Fireblocks error mapper,
/// so no error of this prefix gets the Fireblocks format.
/// </summary>
public class YieldProviderErrorMapperMiddleware
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly RequestDelegate _next;
    private readonly ILogger<YieldProviderErrorMapperMiddleware> _logger;

    public YieldProviderErrorMapperMiddleware(RequestDelegate next, ILogger<YieldProviderErrorMapperMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            // The client left before a slow reply was ready.
            return;
        }
        catch (YieldProviderException exception) when (!context.Response.HasStarted)
        {
            await WriteAsync(context, exception);
            return;
        }
        catch (Exception exception) when (!context.Response.HasStarted)
        {
            _logger.LogError(exception, "Unhandled exception in the yield provider simulator");
            await WriteAsync(
                context,
                new YieldProviderException(HttpStatusCode.InternalServerError, "Internal server error"));
            return;
        }

        // The framework gives an empty reply for an unknown path, an unknown method or an unknown content type.
        if (context.Response.StatusCode >= StatusCodes.Status400BadRequest &&
            !context.Response.HasStarted &&
            context.Response.ContentType == null)
        {
            var statusCode = context.Response.StatusCode;
            await WriteAsync(
                context,
                new YieldProviderException((HttpStatusCode)statusCode, ReasonPhrases.GetReasonPhrase(statusCode)));
        }
    }

    private static Task WriteAsync(HttpContext context, YieldProviderException exception)
    {
        context.Response.StatusCode = (int)exception.StatusCode;
        if (exception.RetryAfterSeconds is { } seconds)
        {
            context.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
        }

        return context.Response.WriteAsJsonAsync(
            new YieldProviderErrorDto
            {
                StatusCode = (int)exception.StatusCode,
                Timestamp = YieldProviderMapper.FormatTime(DateTimeOffset.UtcNow),
                Path = context.Request.Path.Value ?? string.Empty,
                Message = exception.Message,
                Validation = exception.ValidationMessages == null
                    ? null
                    : new YieldProviderValidationDto { Message = exception.ValidationMessages },
            },
            Json);
    }
}
