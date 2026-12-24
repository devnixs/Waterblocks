using System.Net;

namespace Waterblocks.Api.Infrastructure;

/// <summary>
/// A refused call of the yield provider simulator. The error mapper of that API writes it.
/// </summary>
public sealed class YieldProviderException : Exception
{
    public YieldProviderException(HttpStatusCode statusCode, string message)
        : base(message)
    {
        StatusCode = statusCode;
    }

    public HttpStatusCode StatusCode { get; }

    /// <summary>
    /// The messages of the request fields that are not correct.
    /// </summary>
    public IReadOnlyList<string>? ValidationMessages { get; private init; }

    public int? RetryAfterSeconds { get; init; }

    public static YieldProviderException BadRequest(string message)
    {
        return new YieldProviderException(HttpStatusCode.BadRequest, message);
    }

    public static YieldProviderException Validation(params string[] messages)
    {
        return new YieldProviderException(HttpStatusCode.BadRequest, "Bad Request Exception")
        {
            ValidationMessages = messages,
        };
    }
}
