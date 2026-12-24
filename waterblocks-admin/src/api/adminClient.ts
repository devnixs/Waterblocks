import { getApiBaseUrl } from '../config/runtimeConfig';
import type {
  AdminResponse,
  AdminTransaction,
  AdminTransactionsPage,
  PendingTransactionsSummary,
  AdminVault,
  CreateTransactionRequest,
  FailTransactionRequest,
  CreateVaultRequest,
  UpdateVaultRequest,
  FrozenBalance,
  TokenAllowance,
  CreateWalletRequest,
  AdminWallet,
  AdminAutoTransitionSettings,
  Asset,
  AdminAsset,
  CreateAdminAssetRequest,
  UpdateAdminAssetRequest,
  AdminWorkspace,
  CreateWorkspaceRequest,
  AdminGeneratedAddress,
  EstimateFeeResponse,
  AdminExchange,
  AdminExchangeAccount,
  AdminCollateralTransfer,
  ExchangeCredentialsPublicKey,
  SaveExchangeRequest,
  CollateralTransferRequest,
  ConnectExchangeAccountRequest,
  CreateExchangeAccountRequest,
  CreateSmartContractRequest,
  CreateYieldProductRequest,
  RedeemSharesRequest,
  SaveSmartContractPoolRequest,
  SaveYieldProductRequest,
  SmartContract,
  SmartContractPool,
  UpdateSmartContractRequest,
  YieldProduct,
  YieldProviderFault,
} from '../types/admin';

const API_BASE_URL = getApiBaseUrl();

function getWorkspaceId() {
  try {
    return localStorage.getItem('workspaceId') || '';
  } catch {
    return '';
  }
}

async function fetchApi<T>(
  endpoint: string,
  options?: RequestInit,
  includeWorkspaceHeader = endpoint.startsWith('/admin'),
): Promise<AdminResponse<T>> {
  const workspaceId = includeWorkspaceHeader ? getWorkspaceId() : '';
  const response = await fetch(`${API_BASE_URL}${endpoint}`, {
    ...options,
    headers: {
      'Content-Type': 'application/json',
      ...(workspaceId ? { 'X-Workspace-Id': workspaceId } : {}),
      ...options?.headers,
    },
  });

  if (!response.ok) {
    const error = await response.json().catch(() => ({
      data: null,
      error: { message: `HTTP ${response.status}`, code: 'HTTP_ERROR' },
    }));
    return error;
  }

  return response.json();
}

export const adminApi = {
  // Transactions
  async getTransactions(): Promise<AdminResponse<AdminTransaction[]>> {
    return fetchApi('/admin/transactions');
  },

  async getTransactionsPaged(params: {
    pageIndex: number;
    pageSize: number;
    assetId?: string;
    transactionId?: string;
    hash?: string;
  }): Promise<AdminResponse<AdminTransactionsPage>> {
    const search = new URLSearchParams({
      pageIndex: String(params.pageIndex),
      pageSize: String(params.pageSize),
    });
    if (params.assetId) search.set('assetId', params.assetId);
    if (params.transactionId) search.set('transactionId', params.transactionId);
    if (params.hash) search.set('hash', params.hash);

    return fetchApi(`/admin/transactions/paged?${search.toString()}`);
  },

  async getPendingTransactionsSummary(): Promise<AdminResponse<PendingTransactionsSummary>> {
    return fetchApi('/admin/transactions/pending-summary', undefined, false);
  },

  async getTransaction(id: string): Promise<AdminResponse<AdminTransaction>> {
    return fetchApi(`/admin/transactions/${id}`);
  },

  async createTransaction(request: CreateTransactionRequest): Promise<AdminResponse<AdminTransaction>> {
    return fetchApi('/admin/transactions', {
      method: 'POST',
      body: JSON.stringify(request),
    });
  },

  // State transitions
  async approveTransaction(id: string): Promise<AdminResponse<{ id: string; state: string }>> {
    return fetchApi(`/admin/transactions/${id}/approve`, { method: 'POST' });
  },

  async signTransaction(id: string): Promise<AdminResponse<{ id: string; state: string }>> {
    return fetchApi(`/admin/transactions/${id}/sign`, { method: 'POST' });
  },

  async broadcastTransaction(id: string): Promise<AdminResponse<{ id: string; state: string }>> {
    return fetchApi(`/admin/transactions/${id}/broadcast`, { method: 'POST' });
  },

  async confirmTransaction(id: string): Promise<AdminResponse<{ id: string; state: string }>> {
    return fetchApi(`/admin/transactions/${id}/confirm`, { method: 'POST' });
  },

  async completeTransaction(id: string): Promise<AdminResponse<{ id: string; state: string }>> {
    return fetchApi(`/admin/transactions/${id}/complete`, { method: 'POST' });
  },

  async failTransaction(id: string, request: FailTransactionRequest): Promise<AdminResponse<{ id: string; state: string }>> {
    return fetchApi(`/admin/transactions/${id}/fail`, {
      method: 'POST',
      body: JSON.stringify(request),
    });
  },

  async rejectTransaction(id: string): Promise<AdminResponse<{ id: string; state: string }>> {
    return fetchApi(`/admin/transactions/${id}/reject`, { method: 'POST' });
  },

  async cancelTransaction(id: string): Promise<AdminResponse<{ id: string; state: string }>> {
    return fetchApi(`/admin/transactions/${id}/cancel`, { method: 'POST' });
  },

  async timeoutTransaction(id: string): Promise<AdminResponse<{ id: string; state: string }>> {
    return fetchApi(`/admin/transactions/${id}/timeout`, { method: 'POST' });
  },

  // Vaults
  async getVaults(includeArchived = false): Promise<AdminResponse<AdminVault[]>> {
    const search = new URLSearchParams();
    if (includeArchived) {
      search.set('includeArchived', 'true');
    }

    const suffix = search.toString();
    const endpoint = suffix ? `/admin/vaults?${suffix}` : '/admin/vaults';
    return fetchApi(endpoint);
  },

  async getVault(id: string): Promise<AdminResponse<AdminVault>> {
    return fetchApi(`/admin/vaults/${id}`);
  },

  async createVault(request: CreateVaultRequest): Promise<AdminResponse<AdminVault>> {
    return fetchApi('/admin/vaults', {
      method: 'POST',
      body: JSON.stringify(request),
    });
  },

  async updateVault(id: string, request: UpdateVaultRequest): Promise<AdminResponse<AdminVault>> {
    return fetchApi(`/admin/vaults/${id}`, {
      method: 'PATCH',
      body: JSON.stringify(request),
    });
  },

  async deleteVault(id: string): Promise<AdminResponse<boolean>> {
    return fetchApi(`/admin/vaults/${id}`, { method: 'DELETE' });
  },

  async archiveVault(id: string): Promise<AdminResponse<boolean>> {
    return fetchApi(`/admin/vaults/${id}/archive`, { method: 'POST' });
  },

  async unarchiveVault(id: string): Promise<AdminResponse<boolean>> {
    return fetchApi(`/admin/vaults/${id}/unarchive`, { method: 'POST' });
  },

  async getFrozenBalances(id: string): Promise<AdminResponse<FrozenBalance[]>> {
    return fetchApi(`/admin/vaults/${id}/frozen`);
  },

  async getTokenAllowances(vaultId: string): Promise<AdminResponse<TokenAllowance[]>> {
    return fetchApi(`/admin/smart-contracts/allowances?vaultAccountId=${encodeURIComponent(vaultId)}`);
  },

  async createWallet(vaultId: string, request: CreateWalletRequest): Promise<AdminResponse<AdminWallet>> {
    return fetchApi(`/admin/vaults/${vaultId}/wallets`, {
      method: 'POST',
      body: JSON.stringify(request),
    });
  },

  async getAutoTransitions(): Promise<AdminResponse<AdminAutoTransitionSettings>> {
    return fetchApi('/admin/settings/auto-transitions');
  },

  async setAutoTransitions(enabled: boolean): Promise<AdminResponse<AdminAutoTransitionSettings>> {
    return fetchApi('/admin/settings/auto-transitions', {
      method: 'POST',
      body: JSON.stringify({ enabled }),
    });
  },

  // Assets
  async getAssets(): Promise<AdminResponse<Asset[]>> {
    const response = await fetch(`${API_BASE_URL}/supported_assets`, {
      headers: { 'Content-Type': 'application/json' },
    });

    if (!response.ok) {
      const error = await response.json().catch(() => ({
        data: null,
        error: { message: `HTTP ${response.status}`, code: 'HTTP_ERROR' },
      }));
      return error;
    }

    const data = await response.json();
    return { data, error: null };
  },

  async getAdminAssets(): Promise<AdminResponse<AdminAsset[]>> {
    return fetchApi('/admin/assets');
  },

  async createAdminAsset(request: CreateAdminAssetRequest): Promise<AdminResponse<AdminAsset>> {
    return fetchApi('/admin/assets', {
      method: 'POST',
      body: JSON.stringify(request),
    });
  },

  async updateAdminAsset(id: string, request: UpdateAdminAssetRequest): Promise<AdminResponse<AdminAsset>> {
    return fetchApi(`/admin/assets/${id}`, {
      method: 'PATCH',
      body: JSON.stringify(request),
    });
  },

  async deleteAdminAsset(id: string): Promise<AdminResponse<boolean>> {
    return fetchApi(`/admin/assets/${id}`, { method: 'DELETE' });
  },

  async generateAddress(assetId: string): Promise<AdminResponse<AdminGeneratedAddress>> {
    const search = new URLSearchParams({ assetId });
    return fetchApi(`/admin/addresses/generate?${search.toString()}`);
  },

  // Workspaces
  async getWorkspaces(): Promise<AdminResponse<AdminWorkspace[]>> {
    return fetchApi('/admin/workspaces');
  },

  async createWorkspace(request: CreateWorkspaceRequest): Promise<AdminResponse<AdminWorkspace>> {
    return fetchApi('/admin/workspaces', {
      method: 'POST',
      body: JSON.stringify(request),
    });
  },

  async deleteWorkspace(id: string): Promise<AdminResponse<boolean>> {
    return fetchApi(`/admin/workspaces/${id}`, { method: 'DELETE' });
  },

  async archiveAllWorkspaces(): Promise<AdminResponse<boolean>> {
    return fetchApi('/admin/workspaces/archive-all', { method: 'POST' });
  },

  // Exchange catalog
  async getExchanges(): Promise<AdminResponse<AdminExchange[]>> {
    return fetchApi('/admin/exchanges');
  },

  async createExchange(request: SaveExchangeRequest): Promise<AdminResponse<AdminExchange>> {
    return fetchApi('/admin/exchanges', {
      method: 'POST',
      body: JSON.stringify(request),
    });
  },

  async updateExchange(exchangeType: string, request: SaveExchangeRequest): Promise<AdminResponse<AdminExchange>> {
    return fetchApi(`/admin/exchanges/${encodeURIComponent(exchangeType)}`, {
      method: 'PUT',
      body: JSON.stringify(request),
    });
  },

  // Exchange accounts
  async getCredentialsPublicKey(): Promise<AdminResponse<ExchangeCredentialsPublicKey>> {
    return fetchApi('/admin/exchange-accounts/credentials-public-key');
  },

  async getExchangeAccounts(): Promise<AdminResponse<AdminExchangeAccount[]>> {
    return fetchApi('/admin/exchange-accounts');
  },

  async getExchangeAccount(id: string): Promise<AdminResponse<AdminExchangeAccount>> {
    return fetchApi(`/admin/exchange-accounts/${id}`);
  },

  async createExchangeAccount(request: CreateExchangeAccountRequest): Promise<AdminResponse<AdminExchangeAccount>> {
    return fetchApi('/admin/exchange-accounts', {
      method: 'POST',
      body: JSON.stringify(request),
    });
  },

  async connectExchangeAccount(
    id: string,
    request: ConnectExchangeAccountRequest,
  ): Promise<AdminResponse<AdminExchangeAccount>> {
    return fetchApi(`/admin/exchange-accounts/${id}/connect`, {
      method: 'POST',
      body: JSON.stringify(request),
    });
  },

  async addCollateral(
    id: string,
    request: CollateralTransferRequest,
  ): Promise<AdminResponse<AdminCollateralTransfer>> {
    return fetchApi(`/admin/exchange-accounts/${id}/add-collateral`, {
      method: 'POST',
      body: JSON.stringify(request),
    });
  },

  async removeCollateral(
    id: string,
    request: CollateralTransferRequest,
  ): Promise<AdminResponse<AdminCollateralTransfer>> {
    return fetchApi(`/admin/exchange-accounts/${id}/remove-collateral`, {
      method: 'POST',
      body: JSON.stringify(request),
    });
  },

  async getExchangeTransfers(id: string): Promise<AdminResponse<AdminCollateralTransfer[]>> {
    return fetchApi(`/admin/exchange-accounts/${id}/transfers`);
  },

  // Contract catalog
  async getContractPools(): Promise<AdminResponse<SmartContractPool[]>> {
    return fetchApi('/admin/smart-contracts/pools');
  },

  async createContractPool(request: SaveSmartContractPoolRequest): Promise<AdminResponse<SmartContractPool>> {
    return fetchApi('/admin/smart-contracts/pools', {
      method: 'POST',
      body: JSON.stringify(request),
    });
  },

  async updateContractPool(id: string, request: SaveSmartContractPoolRequest): Promise<AdminResponse<SmartContractPool>> {
    return fetchApi(`/admin/smart-contracts/pools/${id}`, {
      method: 'PUT',
      body: JSON.stringify(request),
    });
  },

  async createContract(request: CreateSmartContractRequest): Promise<AdminResponse<SmartContract>> {
    return fetchApi('/admin/smart-contracts/contracts', {
      method: 'POST',
      body: JSON.stringify(request),
    });
  },

  async updateContract(id: string, request: UpdateSmartContractRequest): Promise<AdminResponse<SmartContract>> {
    return fetchApi(`/admin/smart-contracts/contracts/${id}`, {
      method: 'PUT',
      body: JSON.stringify(request),
    });
  },

  async deleteContract(id: string): Promise<AdminResponse<boolean>> {
    return fetchApi(`/admin/smart-contracts/contracts/${id}`, { method: 'DELETE' });
  },

  async redeemShares(contractId: string, request: RedeemSharesRequest): Promise<AdminResponse<AdminTransaction>> {
    return fetchApi(`/admin/smart-contracts/contracts/${contractId}/redeem`, {
      method: 'POST',
      body: JSON.stringify(request),
    });
  },

  // Yield products
  async getYieldProducts(): Promise<AdminResponse<YieldProduct[]>> {
    return fetchApi('/admin/yield-products');
  },

  async createYieldProduct(request: CreateYieldProductRequest): Promise<AdminResponse<YieldProduct>> {
    return fetchApi('/admin/yield-products', {
      method: 'POST',
      body: JSON.stringify(request),
    });
  },

  async updateYieldProduct(yieldId: string, request: SaveYieldProductRequest): Promise<AdminResponse<YieldProduct>> {
    return fetchApi(`/admin/yield-products/${encodeURIComponent(yieldId)}`, {
      method: 'PUT',
      body: JSON.stringify(request),
    });
  },

  async setYieldFault(yieldId: string, fault: YieldProviderFault): Promise<AdminResponse<YieldProduct>> {
    return fetchApi(`/admin/yield-products/${encodeURIComponent(yieldId)}/fault`, {
      method: 'PUT',
      body: JSON.stringify(fault),
    });
  },

  async removeYieldFault(yieldId: string): Promise<AdminResponse<YieldProduct>> {
    return fetchApi(`/admin/yield-products/${encodeURIComponent(yieldId)}/fault`, { method: 'DELETE' });
  },

  // Fee estimation (uses Fireblocks-compatible endpoint)
  async estimateFee(assetId: string): Promise<AdminResponse<EstimateFeeResponse>> {
    const response = await fetch(`${API_BASE_URL}/transactions/estimate_fee`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({
        assetId,
        amount: '0',
        source: { type: 'VAULT_ACCOUNT' },
        destination: { type: 'ONE_TIME_ADDRESS' },
      }),
    });

    if (!response.ok) {
      const error = await response.json().catch(() => ({
        data: null,
        error: { message: `HTTP ${response.status}`, code: 'HTTP_ERROR' },
      }));
      return error;
    }

    const data = await response.json();
    return { data, error: null };
  },
};
