using System.Net;

namespace Waterblocks.Api.Infrastructure;

/// <summary>
/// A refused Admin API request with its HTTP status and its Admin API error code.
/// </summary>
public sealed class AdminOperationException : Exception
{
    public AdminOperationException(HttpStatusCode statusCode, string code, string message)
        : base(message)
    {
        StatusCode = statusCode;
        Code = code;
    }

    public HttpStatusCode StatusCode { get; }
    public string Code { get; }

    public static AdminOperationException BadRequest(string code, string message)
    {
        return new AdminOperationException(HttpStatusCode.BadRequest, code, message);
    }

    public static AdminOperationException NotFound(string code, string message)
    {
        return new AdminOperationException(HttpStatusCode.NotFound, code, message);
    }
}
