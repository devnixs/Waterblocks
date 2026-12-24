using Microsoft.AspNetCore.Mvc;
using Waterblocks.Api.Dtos.Admin;
using Waterblocks.Api.Infrastructure;
using Waterblocks.Api.Services.SmartContracts;
using Waterblocks.Api.Utils;

namespace Waterblocks.Api.Controllers.Admin;

/// <summary>
/// The base of the controllers for the contract catalog and the yield products. Their services refuse a request with an
/// AdminOperationException.
/// </summary>
public abstract class AdminCatalogControllerBase : AdminControllerBase
{
    protected AdminCatalogControllerBase(WorkspaceContext workspace)
        : base(workspace)
    {
    }

    protected async Task<ActionResult<AdminResponse<T>>> ExecuteForWorkspaceAsync<T>(Func<string, Task<T>> operation)
    {
        return TryGetWorkspaceId<T>(out var workspaceId, out var failure)
            ? await ExecuteAsync(() => operation(workspaceId))
            : failure;
    }

    /// <summary>
    /// Runs an operation and writes its result, or its refusal with the Admin API code.
    /// </summary>
    protected async Task<ActionResult<AdminResponse<T>>> ExecuteAsync<T>(Func<Task<T>> operation)
    {
        try
        {
            return Ok(AdminResponse<T>.Success(await operation()));
        }
        catch (AdminOperationException exception)
        {
            return Failure<T>((int)exception.StatusCode, exception.Message, exception.Code);
        }
        catch (DuplicateExternalTxIdException exception)
        {
            return Failure<T>(StatusCodes.Status409Conflict, exception.Message, "DUPLICATE_EXTERNAL_TX_ID");
        }
        catch (ContractCallReservationException exception)
        {
            return Failure<T>(StatusCodes.Status400BadRequest, exception.Message, exception.Code);
        }
        catch (UnsafeNumericValueException exception)
        {
            return Failure<T>(StatusCodes.Status400BadRequest, exception.Message, "UNSAFE_DECIMAL_VALUE");
        }
        catch (ArgumentException exception)
        {
            return Failure<T>(StatusCodes.Status400BadRequest, exception.Message, "INVALID_REQUEST");
        }
    }

    private ActionResult<AdminResponse<T>> Failure<T>(int statusCode, string message, string code)
    {
        return StatusCode(statusCode, AdminResponse<T>.Failure(message, code));
    }
}
