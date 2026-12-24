using Microsoft.AspNetCore.Mvc;
using Waterblocks.Api.Dtos.Admin;
using Waterblocks.Api.Infrastructure;
using Waterblocks.Api.Models;
using Waterblocks.Api.Services.SmartContracts;
using Waterblocks.Api.Utils;

namespace Waterblocks.Api.Controllers.Admin;

/// <summary>
/// Manages the contract catalog that all workspaces share, and the contract actions of a vault. A new product is new rows
/// here, with no code change.
/// </summary>
[ApiController]
[Route("admin/smart-contracts")]
public class AdminSmartContractsController : AdminCatalogControllerBase
{
    private readonly ISmartContractCatalog _catalog;
    private readonly ISmartContractVaultService _vaults;

    public AdminSmartContractsController(
        ISmartContractCatalog catalog,
        ISmartContractVaultService vaults,
        WorkspaceContext workspace)
        : base(workspace)
    {
        _catalog = catalog;
        _vaults = vaults;
    }

    [HttpGet("pools")]
    public Task<ActionResult<AdminResponse<List<AdminSmartContractPoolDto>>>> GetPools()
    {
        return ExecuteAsync(async () => (await _catalog.ListPoolsAsync()).Select(ToDto).ToList());
    }

    [HttpPost("pools")]
    public Task<ActionResult<AdminResponse<AdminSmartContractPoolDto>>> CreatePool(
        [FromBody] CreateAdminSmartContractPoolRequestDto request)
    {
        return ExecuteAsync(async () => ToDto(await _catalog.CreatePoolAsync(request)));
    }

    [HttpPut("pools/{id}")]
    public Task<ActionResult<AdminResponse<AdminSmartContractPoolDto>>> UpdatePool(
        string id,
        [FromBody] UpdateAdminSmartContractPoolRequestDto request)
    {
        return ExecuteAsync(async () => ToDto(await _catalog.UpdatePoolAsync(id, request)));
    }

    [HttpPost("contracts")]
    public Task<ActionResult<AdminResponse<AdminSmartContractDto>>> CreateContract(
        [FromBody] CreateAdminSmartContractRequestDto request)
    {
        return ExecuteAsync(async () => ToDto(await _catalog.CreateContractAsync(request)));
    }

    [HttpPut("contracts/{id}")]
    public Task<ActionResult<AdminResponse<AdminSmartContractDto>>> UpdateContract(
        string id,
        [FromBody] UpdateAdminSmartContractRequestDto request)
    {
        return ExecuteAsync(async () => ToDto(await _catalog.UpdateContractAsync(id, request)));
    }

    [HttpDelete("contracts/{id}")]
    public Task<ActionResult<AdminResponse<bool>>> DeleteContract(string id)
    {
        return ExecuteAsync(async () =>
        {
            await _catalog.DeleteContractAsync(id);
            return true;
        });
    }

    [HttpPost("contracts/{id}/redeem")]
    public Task<ActionResult<AdminResponse<AdminTransactionDto>>> Redeem(
        string id,
        [FromBody] AdminSmartContractRedeemRequestDto request)
    {
        return ExecuteForWorkspaceAsync(workspaceId => _vaults.RedeemAsync(workspaceId, id, request));
    }

    [HttpGet("allowances")]
    public Task<ActionResult<AdminResponse<List<AdminTokenAllowanceDto>>>> GetAllowances([FromQuery] string? vaultAccountId = null)
    {
        return ExecuteForWorkspaceAsync(workspaceId => _vaults.ListAllowancesAsync(workspaceId, vaultAccountId));
    }

    private static AdminSmartContractPoolDto ToDto(SmartContractPool pool)
    {
        return new AdminSmartContractPoolDto
        {
            Id = pool.Id,
            Name = pool.Name,
            UnderlyingAssetId = pool.UnderlyingAssetId,
            ShareAssetId = pool.ShareAssetId,
            NativeAssetId = pool.UnderlyingAsset.GetNativeAssetId(),
            SharePrice = AmountText.Format(pool.SharePrice),
            Contracts = pool.Contracts
                .OrderBy(contract => contract.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(contract => contract.Address, StringComparer.Ordinal)
                .Select(ToDto)
                .ToList(),
        };
    }

    private static AdminSmartContractDto ToDto(SmartContract contract)
    {
        return new AdminSmartContractDto
        {
            Id = contract.Id,
            PoolId = contract.PoolId,
            Name = contract.Name,
            NativeAssetId = contract.NativeAssetId,
            Address = contract.Address,
            IsPaused = contract.IsPaused,
            Functions = contract.Functions
                .OrderBy(function => function.Action)
                .ThenBy(function => function.Signature, StringComparer.Ordinal)
                .ThenBy(function => function.Selector, StringComparer.Ordinal)
                .Select(function => new AdminSmartContractFunctionDto
                {
                    Selector = function.Selector,
                    Signature = function.Signature,
                    Action = function.Action.ToString(),
                    AmountSource = function.AmountSource.ToString(),
                    AmountArgumentPath = function.AmountArgumentPath,
                    AmountUnit = function.AmountUnit.ToString(),
                    ReceiverArgumentPath = function.ReceiverArgumentPath,
                    OwnerArgumentPath = function.OwnerArgumentPath,
                })
                .ToList(),
        };
    }
}
