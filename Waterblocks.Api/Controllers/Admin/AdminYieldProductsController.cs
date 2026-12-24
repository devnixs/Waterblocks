using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Waterblocks.Api.Dtos.Admin;
using Waterblocks.Api.Infrastructure;
using Waterblocks.Api.Models;
using Waterblocks.Api.Services.YieldProvider;
using Waterblocks.Api.Utils;

namespace Waterblocks.Api.Controllers.Admin;

/// <summary>
/// Manages the products of the yield provider simulator, which all workspaces share, and the fault of the caller's
/// workspace for each product.
/// </summary>
[ApiController]
[Route("admin/yield-products")]
public class AdminYieldProductsController : AdminCatalogControllerBase
{
    private readonly IYieldProductCatalog _products;
    private readonly IYieldProviderFaultService _faults;

    public AdminYieldProductsController(
        IYieldProductCatalog products,
        IYieldProviderFaultService faults,
        WorkspaceContext workspace)
        : base(workspace)
    {
        _products = products;
        _faults = faults;
    }

    [HttpGet]
    public Task<ActionResult<AdminResponse<List<AdminYieldProductDto>>>> GetProducts()
    {
        return ExecuteForWorkspaceAsync(async workspaceId =>
        {
            var faults = await _faults.ListAsync(workspaceId);
            return (await _products.ListAsync())
                .Select(product => ToDto(product, faults.GetValueOrDefault(product.YieldId)))
                .ToList();
        });
    }

    [HttpPost]
    public Task<ActionResult<AdminResponse<AdminYieldProductDto>>> CreateProduct(
        [FromBody] CreateAdminYieldProductRequestDto request)
    {
        return ExecuteAsync(async () => ToDto(await _products.CreateAsync(request), fault: null));
    }

    [HttpPut("{yieldId}")]
    public Task<ActionResult<AdminResponse<AdminYieldProductDto>>> UpdateProduct(
        string yieldId,
        [FromBody] UpdateAdminYieldProductRequestDto request)
    {
        return ExecuteForWorkspaceAsync(async workspaceId =>
        {
            await _products.UpdateAsync(yieldId, request);
            return await ReadAsync(workspaceId, yieldId);
        });
    }

    [HttpDelete("{yieldId}")]
    public Task<ActionResult<AdminResponse<bool>>> DeleteProduct(string yieldId)
    {
        return ExecuteAsync(async () =>
        {
            await _products.DeleteAsync(yieldId);
            return true;
        });
    }

    [HttpPut("{yieldId}/fault")]
    public Task<ActionResult<AdminResponse<AdminYieldProductDto>>> SetFault(
        string yieldId,
        [FromBody] SetAdminYieldProviderFaultRequestDto request)
    {
        return ExecuteForWorkspaceAsync(async workspaceId =>
        {
            await _faults.SetAsync(workspaceId, yieldId, request);
            return await ReadAsync(workspaceId, yieldId);
        });
    }

    [HttpDelete("{yieldId}/fault")]
    public Task<ActionResult<AdminResponse<AdminYieldProductDto>>> RemoveFault(string yieldId)
    {
        return ExecuteForWorkspaceAsync(async workspaceId =>
        {
            await _faults.RemoveAsync(workspaceId, yieldId);
            return await ReadAsync(workspaceId, yieldId);
        });
    }

    private async Task<AdminYieldProductDto> ReadAsync(string workspaceId, string yieldId)
    {
        var faults = await _faults.ListAsync(workspaceId);
        return ToDto(await _products.RequireAsync(yieldId), faults.GetValueOrDefault(yieldId));
    }

    private static AdminYieldProductDto ToDto(YieldProduct product, YieldProviderFault? fault)
    {
        return new AdminYieldProductDto
        {
            YieldId = product.YieldId,
            PoolId = product.PoolId,
            PoolName = product.Pool.Name,
            SharePrice = AmountText.Format(product.Pool.SharePrice),
            Network = product.Network,
            ChainId = product.ChainId.ToString(CultureInfo.InvariantCulture),
            ProviderId = product.ProviderId,
            Type = product.Type,
            Name = product.Name,
            Description = product.Description,
            LogoUrl = product.LogoUrl,
            RewardRate = AmountText.Format(product.RewardRate),
            TvlUsd = product.TvlUsd == null ? null : AmountText.Format(product.TvlUsd.Value),
            EnterEnabled = product.EnterEnabled,
            ExitEnabled = product.ExitEnabled,
            IsListed = product.IsListed,
            Enter = ToDto(product, YieldIntent.Enter),
            Exit = ToDto(product, YieldIntent.Exit),
            Fault = fault == null
                ? null
                : new AdminYieldProviderFaultDto
                {
                    Kind = fault.Kind.ToString(),
                    DelaySeconds = fault.DelaySeconds,
                    RemainingCalls = fault.RemainingCalls,
                    UpdatedAt = fault.UpdatedAt,
                },
        };
    }

    private static AdminYieldProductCallDto ToDto(YieldProduct product, YieldIntent intent)
    {
        var call = YieldProviderMapper.GetCall(product, intent);
        var contract = product.Pool.Contracts.SingleOrDefault(item => item.Address == call.ContractAddress);
        YieldProductCallBinding.TryCreate(
            product.Pool, call.ContractAddress, call.CalldataTemplate, intent, out _, out var problem);
        return new AdminYieldProductCallDto
        {
            ContractId = contract?.Id,
            ContractName = contract?.Name,
            ContractAddress = call.ContractAddress,
            StepType = call.StepType,
            CalldataTemplate = call.CalldataTemplate,
            ExecutionContracts = call.ExecutionContracts,
            Problem = problem?.Message,
        };
    }
}
