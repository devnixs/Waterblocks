import { useQuery, useMutation, useQueryClient, type QueryClient } from '@tanstack/react-query';
import { adminApi } from './adminClient';
import type {
  CreateTransactionRequest,
  CreateVaultRequest,
  CreateWalletRequest,
  AdminAutoTransitionSettings,
  CreateWorkspaceRequest,
  UpdateVaultRequest,
  CreateAdminAssetRequest,
  UpdateAdminAssetRequest,
  CollateralDirection,
  CollateralTransferRequest,
  SaveExchangeRequest,
  CreateSmartContractRequest,
  CreateYieldProductRequest,
  RedeemSharesRequest,
  SaveSmartContractPoolRequest,
  SaveYieldProductRequest,
  UpdateSmartContractRequest,
  YieldProviderFault,
} from '../types/admin';

function getWorkspaceId() {
  try {
    return localStorage.getItem('workspaceId') || '';
  } catch {
    return '';
  }
}

// Transactions
export function useTransactions() {
  const workspaceId = getWorkspaceId();
  return useQuery({
    queryKey: ['transactions', workspaceId],
    queryFn: async () => {
      const response = await adminApi.getTransactions();
      if (response.error) throw new Error(response.error.message);
      return response.data || [];
    },
    enabled: !!workspaceId,
  });
}

export function useTransactionsPaged(params: {
  pageIndex: number;
  pageSize: number;
  assetId?: string;
  transactionId?: string;
  hash?: string;
}) {
  const workspaceId = getWorkspaceId();
  return useQuery({
    queryKey: [
      'transactionsPaged',
      workspaceId,
      params.pageIndex,
      params.pageSize,
      params.assetId || '',
      params.transactionId || '',
      params.hash || '',
    ],
    queryFn: async () => {
      const response = await adminApi.getTransactionsPaged(params);
      if (response.error) throw new Error(response.error.message);
      return response.data;
    },
    enabled: !!workspaceId,
  });
}

export function usePendingTransactionsSummary() {
  return useQuery({
    queryKey: ['pendingTransactionsSummary'],
    queryFn: async () => {
      const response = await adminApi.getPendingTransactionsSummary();
      if (response.error) throw new Error(response.error.message);
      return response.data || { count: 0, items: [] };
    },
  });
}

export function useTransaction(id: string) {
  const workspaceId = getWorkspaceId();
  return useQuery({
    queryKey: ['transaction', workspaceId, id],
    queryFn: async () => {
      const response = await adminApi.getTransaction(id);
      if (response.error) throw new Error(response.error.message);
      return response.data;
    },
    enabled: !!id && !!workspaceId,
  });
}

export function useCreateTransaction() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: CreateTransactionRequest) => adminApi.createTransaction(request),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['transactions'] });
      queryClient.invalidateQueries({ queryKey: ['transactionsPaged'] });
      queryClient.invalidateQueries({ queryKey: ['vaults'] });
    },
  });
}

// State transitions
export function useTransitionTransaction() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async ({ id, action, reason }: { id: string; action: string; reason?: string }) => {
      switch (action) {
        case 'approve': return adminApi.approveTransaction(id);
        case 'sign': return adminApi.signTransaction(id);
        case 'broadcast': return adminApi.broadcastTransaction(id);
        case 'confirm': return adminApi.confirmTransaction(id);
        case 'complete': return adminApi.completeTransaction(id);
        case 'fail': return adminApi.failTransaction(id, { reason: reason || 'NETWORK_ERROR' });
        case 'reject': return adminApi.rejectTransaction(id);
        case 'cancel': return adminApi.cancelTransaction(id);
        case 'timeout': return adminApi.timeoutTransaction(id);
        default: throw new Error(`Unknown action: ${action}`);
      }
    },
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['transactions'] });
      queryClient.invalidateQueries({ queryKey: ['transactionsPaged'] });
      queryClient.invalidateQueries({ queryKey: ['transaction'] });
    },
  });
}

// Vaults
export function useVaults(includeArchived = false) {
  const workspaceId = getWorkspaceId();
  return useQuery({
    queryKey: ['vaults', workspaceId, includeArchived],
    queryFn: async () => {
      const response = await adminApi.getVaults(includeArchived);
      if (response.error) throw new Error(response.error.message);
      return response.data || [];
    },
    enabled: !!workspaceId,
  });
}

export function useVault(id: string) {
  const workspaceId = getWorkspaceId();
  return useQuery({
    queryKey: ['vault', workspaceId, id],
    queryFn: async () => {
      const response = await adminApi.getVault(id);
      if (response.error) throw new Error(response.error.message);
      return response.data;
    },
    enabled: !!id && !!workspaceId,
  });
}

export function useCreateVault() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: CreateVaultRequest) => adminApi.createVault(request),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['vaults'] });
    },
  });
}

export function useUpdateVault() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id, request }: { id: string; request: UpdateVaultRequest }) => adminApi.updateVault(id, request),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['vaults'] });
    },
  });
}

export function useDeleteVault() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => adminApi.deleteVault(id),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['vaults'] });
    },
  });
}

export function useArchiveVault() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => adminApi.archiveVault(id),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['vaults'] });
    },
  });
}

export function useUnarchiveVault() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => adminApi.unarchiveVault(id),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['vaults'] });
    },
  });
}

export function useCreateWallet(vaultId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: CreateWalletRequest) => adminApi.createWallet(vaultId, request),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['vaults'] });
      queryClient.invalidateQueries({ queryKey: ['vault', vaultId] });
    },
  });
}

export function useAutoTransitions() {
  const workspaceId = getWorkspaceId();
  return useQuery({
    queryKey: ['settings', 'autoTransitions', workspaceId],
    queryFn: async () => {
      const response = await adminApi.getAutoTransitions();
      if (response.error) throw new Error(response.error.message);
      return response.data as AdminAutoTransitionSettings;
    },
    enabled: !!workspaceId,
  });
}

export function useSetAutoTransitions() {
  const workspaceId = getWorkspaceId();
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (enabled: boolean) => adminApi.setAutoTransitions(enabled),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['settings', 'autoTransitions', workspaceId] });
    },
  });
}

export function useFrozenBalances(vaultId: string) {
  const workspaceId = getWorkspaceId();
  return useQuery({
    queryKey: ['vault', workspaceId, vaultId, 'frozen'],
    queryFn: async () => {
      const response = await adminApi.getFrozenBalances(vaultId);
      if (response.error) throw new Error(response.error.message);
      return response.data || [];
    },
    enabled: !!vaultId && !!workspaceId,
  });
}

export function useTokenAllowances(vaultId: string) {
  const workspaceId = getWorkspaceId();
  return useQuery({
    queryKey: ['vault', workspaceId, vaultId, 'allowances'],
    queryFn: async () => {
      const response = await adminApi.getTokenAllowances(vaultId);
      if (response.error) throw new Error(response.error.message);
      return response.data || [];
    },
    enabled: !!vaultId && !!workspaceId,
  });
}

// Assets
export function useAssets() {
  return useQuery({
    queryKey: ['assets'],
    queryFn: async () => {
      const response = await adminApi.getAssets();
      if (response.error) throw new Error(response.error.message);
      response.data?.sort((i,j)=> i.symbol.localeCompare(j.symbol));
      return response.data || [];
    },
  });
}

// Fee estimation
export function useEstimateFee(assetId: string | undefined) {
  return useQuery({
    queryKey: ['estimateFee', assetId],
    queryFn: async () => {
      if (!assetId) return null;
      const response = await adminApi.estimateFee(assetId);
      if (response.error) throw new Error(response.error.message);
      return response.data;
    },
    enabled: !!assetId,
    staleTime: 30000, // Cache for 30 seconds
  });
}

export function useAdminAssets() {
  const workspaceId = getWorkspaceId();
  return useQuery({
    queryKey: ['adminAssets', workspaceId],
    queryFn: async () => {
      const response = await adminApi.getAdminAssets();
      if (response.error) throw new Error(response.error.message);
      return response.data || [];
    },
  });
}

export function useCreateAdminAsset() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: CreateAdminAssetRequest) => adminApi.createAdminAsset(request),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['adminAssets'] });
      queryClient.invalidateQueries({ queryKey: ['assets'] });
    },
  });
}

export function useUpdateAdminAsset() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id, request }: { id: string; request: UpdateAdminAssetRequest }) => (
      adminApi.updateAdminAsset(id, request)
    ),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['adminAssets'] });
      queryClient.invalidateQueries({ queryKey: ['assets'] });
    },
  });
}

export function useDeleteAdminAsset() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => adminApi.deleteAdminAsset(id),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['adminAssets'] });
      queryClient.invalidateQueries({ queryKey: ['assets'] });
    },
  });
}

// Exchange catalog
export function useExchanges() {
  return useQuery({
    queryKey: ['exchanges'],
    queryFn: async () => {
      const response = await adminApi.getExchanges();
      if (response.error) throw new Error(response.error.message);
      return response.data || [];
    },
    staleTime: 30000,
  });
}

export function useSaveExchange(exchangeType?: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: SaveExchangeRequest) => (
      exchangeType ? adminApi.updateExchange(exchangeType, request) : adminApi.createExchange(request)
    ),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['exchanges'] });
    },
  });
}

// Exchange accounts

export function useExchangeAccounts() {
  const workspaceId = getWorkspaceId();
  return useQuery({
    queryKey: ['exchangeAccounts', workspaceId],
    queryFn: async () => {
      const response = await adminApi.getExchangeAccounts();
      if (response.error) throw new Error(response.error.message);
      return response.data || [];
    },
    enabled: !!workspaceId,
  });
}

export function useExchangeAccount(id: string, refetchInterval?: number) {
  const workspaceId = getWorkspaceId();
  return useQuery({
    queryKey: ['exchangeAccount', workspaceId, id],
    queryFn: async () => {
      const response = await adminApi.getExchangeAccount(id);
      if (response.error) throw new Error(response.error.message);
      return response.data;
    },
    enabled: !!id && !!workspaceId,
    refetchInterval,
  });
}

export function useExchangeTransfers(id: string, refetchInterval?: number) {
  const workspaceId = getWorkspaceId();
  return useQuery({
    queryKey: ['exchangeTransfers', workspaceId, id],
    queryFn: async () => {
      const response = await adminApi.getExchangeTransfers(id);
      if (response.error) throw new Error(response.error.message);
      return response.data || [];
    },
    enabled: !!id && !!workspaceId,
    refetchInterval,
  });
}

export function useCollateralTransfer(exchangeAccountId: string, direction: CollateralDirection) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: CollateralTransferRequest) => (
      direction === 'ADD'
        ? adminApi.addCollateral(exchangeAccountId, request)
        : adminApi.removeCollateral(exchangeAccountId, request)
    ),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['exchangeAccounts'] });
      queryClient.invalidateQueries({ queryKey: ['exchangeAccount'] });
      queryClient.invalidateQueries({ queryKey: ['exchangeTransfers'] });
      queryClient.invalidateQueries({ queryKey: ['transactionsPaged'] });
      queryClient.invalidateQueries({ queryKey: ['vaults'] });
    },
  });
}

// Contract catalog
/** The yield products show the share price and the contracts of the pools. */
function invalidateCatalog(queryClient: QueryClient) {
  queryClient.invalidateQueries({ queryKey: ['contractPools'] });
  queryClient.invalidateQueries({ queryKey: ['yieldProducts'] });
}

export function useContractPools() {
  return useQuery({
    queryKey: ['contractPools'],
    queryFn: async () => {
      const response = await adminApi.getContractPools();
      if (response.error) throw new Error(response.error.message);
      return response.data || [];
    },
  });
}

export function useSaveContractPool(poolId?: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: SaveSmartContractPoolRequest) => (
      poolId ? adminApi.updateContractPool(poolId, request) : adminApi.createContractPool(request)
    ),
    onSuccess: () => invalidateCatalog(queryClient),
  });
}

export function useCreateContract() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: CreateSmartContractRequest) => adminApi.createContract(request),
    onSuccess: () => invalidateCatalog(queryClient),
  });
}

export function useUpdateContract() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id, request }: { id: string; request: UpdateSmartContractRequest }) => (
      adminApi.updateContract(id, request)
    ),
    onSuccess: () => invalidateCatalog(queryClient),
  });
}

export function useDeleteContract() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => adminApi.deleteContract(id),
    onSuccess: () => invalidateCatalog(queryClient),
  });
}

export function useRedeemShares(contractId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: RedeemSharesRequest) => adminApi.redeemShares(contractId, request),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['transactionsPaged'] });
      queryClient.invalidateQueries({ queryKey: ['vaults'] });
    },
  });
}

// Yield products
export function useYieldProducts() {
  const workspaceId = getWorkspaceId();
  return useQuery({
    queryKey: ['yieldProducts', workspaceId],
    queryFn: async () => {
      const response = await adminApi.getYieldProducts();
      if (response.error) throw new Error(response.error.message);
      return response.data || [];
    },
    // The calls of the client use a fault up, so its number of calls changes without an action on this page.
    refetchInterval: (query) => (query.state.data?.some((product) => product.fault?.remainingCalls) ? 5000 : false),
  });
}

export function useCreateYieldProduct() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: CreateYieldProductRequest) => adminApi.createYieldProduct(request),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['yieldProducts'] }),
  });
}

export function useUpdateYieldProduct() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ yieldId, request }: { yieldId: string; request: SaveYieldProductRequest }) => (
      adminApi.updateYieldProduct(yieldId, request)
    ),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['yieldProducts'] }),
  });
}

export function useSetYieldFault(yieldId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (fault: YieldProviderFault) => adminApi.setYieldFault(yieldId, fault),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['yieldProducts'] }),
  });
}

export function useRemoveYieldFault() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (yieldId: string) => adminApi.removeYieldFault(yieldId),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['yieldProducts'] }),
  });
}

// Workspaces
export function useWorkspaces() {
  return useQuery({
    queryKey: ['workspaces'],
    queryFn: async () => {
      const response = await adminApi.getWorkspaces();
      if (response.error) throw new Error(response.error.message);
      return response.data || [];
    },
  });
}

export function useCreateWorkspace() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: CreateWorkspaceRequest) => adminApi.createWorkspace(request),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['workspaces'] });
    },
  });
}

export function useDeleteWorkspace() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => adminApi.deleteWorkspace(id),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['workspaces'] });
    },
  });
}

export function useArchiveAllWorkspaces() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: () => adminApi.archiveAllWorkspaces(),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['workspaces'] });
    },
  });
}
