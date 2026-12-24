namespace Waterblocks.Api.Dtos.Admin;

/// <summary>
/// One pool of the contract catalog with its contracts.
/// </summary>
public class AdminSmartContractPoolDto
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string UnderlyingAssetId { get; set; } = string.Empty;
    public string ShareAssetId { get; set; } = string.Empty;
    public string NativeAssetId { get; set; } = string.Empty;
    public string SharePrice { get; set; } = "1";
    public List<AdminSmartContractDto> Contracts { get; set; } = new();
}

public class AdminSmartContractDto
{
    public string Id { get; set; } = string.Empty;
    public string PoolId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string NativeAssetId { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public bool IsPaused { get; set; }
    public List<AdminSmartContractFunctionDto> Functions { get; set; } = new();
}

/// <summary>
/// One function of a contract, in replies and in requests.
/// </summary>
public class AdminSmartContractFunctionDto
{
    public string? Selector { get; set; }
    public string? Signature { get; set; }

    /// <summary>
    /// DEPOSIT or REDEEM.
    /// </summary>
    public string? Action { get; set; }

    /// <summary>
    /// VALUE or ARGUMENT.
    /// </summary>
    public string? AmountSource { get; set; }

    /// <summary>
    /// One index, for example 0, or two indexes with a dot, for example 5.4.
    /// </summary>
    public string? AmountArgumentPath { get; set; }

    /// <summary>
    /// ASSET or SHARE.
    /// </summary>
    public string? AmountUnit { get; set; }

    public string? ReceiverArgumentPath { get; set; }
    public string? OwnerArgumentPath { get; set; }
}

public class CreateAdminSmartContractPoolRequestDto
{
    public string? Name { get; set; }
    public string? UnderlyingAssetId { get; set; }
    public string? ShareAssetId { get; set; }
    public string? SharePrice { get; set; }
}

/// <summary>
/// The body of PUT /admin/smart-contracts/pools/{id}. The assets are optional, and they must be the assets of the pool.
/// </summary>
public class UpdateAdminSmartContractPoolRequestDto : CreateAdminSmartContractPoolRequestDto
{
}

public class CreateAdminSmartContractRequestDto : UpdateAdminSmartContractRequestDto
{
    public string? PoolId { get; set; }
    public string? Address { get; set; }
}

/// <summary>
/// The body of PUT /admin/smart-contracts/contracts/{id}. It replaces all fields.
/// </summary>
public class UpdateAdminSmartContractRequestDto
{
    public string? Name { get; set; }
    public bool IsPaused { get; set; }
    public List<AdminSmartContractFunctionDto>? Functions { get; set; }
}

public class AdminSmartContractRedeemRequestDto
{
    public string? VaultAccountId { get; set; }
    public string? FunctionSelector { get; set; }

    /// <summary>
    /// The amount in the amount unit of the function: shares or the underlying asset.
    /// </summary>
    public string? Amount { get; set; }

    public string? ExternalTxId { get; set; }
    public string? InitiatedBy { get; set; }
}

public class AdminTokenAllowanceDto
{
    public string AssetId { get; set; } = string.Empty;
    public string SpenderAddress { get; set; } = string.Empty;
    public string? ContractName { get; set; }

    /// <summary>
    /// The amount in the unit of the asset.
    /// </summary>
    public string Amount { get; set; } = "0";

    public bool IsUnlimited { get; set; }
}
