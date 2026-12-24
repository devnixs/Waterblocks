export interface AdminResponse<T> {
  data: T | null;
  error: AdminError | null;
}

export interface AdminError {
  message: string;
  code: string;
}

export interface AdminTransaction {
  id: string;
  vaultAccountId: string;
  assetId: string;
  sourceType: 'EXTERNAL' | 'INTERNAL';
  sourceAddress?: string;
  isSourceAddressUnavailable: boolean;
  sourceVaultAccountName?: string;
  destinationType: 'EXTERNAL' | 'INTERNAL';
  destinationVaultAccountName?: string;
  amount: string;
  destinationAddress: string;
  destinationTag?: string;
  state: TransactionState;
  hash?: string;
  transactionIndex?: number;
  blockHeight?: string;
  blockHash?: string;
  fee: string;
  networkFee: string;
  feeCurrency?: string;
  treatAsGrossAmount: boolean;
  isFrozen: boolean;
  failureReason?: string;
  replacedByTxId?: string;
  confirmations: number;
  createdAt: string;
  updatedAt: string;
  initiatedBy?: string;
  exchangeAccountId?: string;
  exchangeAccountName?: string;
  collateralDirection?: CollateralDirection;
  operation: string;
  contractCallData?: string;
  networkRecords: AdminNetworkRecord[];
}

/** One asset movement of a completed contract call. */
export interface AdminNetworkRecord {
  source: { type: string; id: string; name: string };
  destination: { type: string; id: string; name: string };
  assetId: string;
  netAmount: string;
  index: number;
}

export interface AdminTransactionsPage {
  items: AdminTransaction[];
  totalCount: number;
  pageIndex: number;
  pageSize: number;
}

export interface PendingTransactionSummaryItem {
  id: string;
  amount: string;
  assetId: string;
  state: TransactionState;
  sourceWorkspaceId?: string;
  sourceWorkspaceName?: string;
  sourceAddressName?: string;
  sourceAddress?: string;
  destinationWorkspaceId?: string;
  destinationWorkspaceName?: string;
  destinationAddressName?: string;
  destinationAddress: string;
  createdAt: string;
}

export interface PendingTransactionsSummary {
  count: number;
  items: PendingTransactionSummaryItem[];
}

export type TransactionState =
  | 'SUBMITTED'
  | 'PENDING_SIGNATURE'
  | 'PENDING_AUTHORIZATION'
  | 'QUEUED'
  | 'BROADCASTING'
  | 'CONFIRMING'
  | 'COMPLETED'
  | 'FAILED'
  | 'REJECTED'
  | 'CANCELLED'
  | 'TIMEOUT';

export interface CreateTransactionRequest {
  assetId: string;
  sourceAddress?: string;
  destinationAddress?: string;
  amount: string;
  destinationTag?: string;
  initialState?: string;
  hash?: string;
  isSourceAddressUnavailable?: boolean;
  transactionIndex?: number;
  blockHeight?: string;
  blockHash?: string;
  networkFee?: string;
  feeLevel?: 'LOW' | 'MEDIUM' | 'HIGH';
  treatAsGrossAmount?: boolean;
  initiatedBy?: string;
}

export interface EstimateFeeRequest {
  assetId: string;
  amount?: string;
  source?: { type: string };
  destination?: { type: string };
}

export interface FeeEstimate {
  feePerByte?: string;
  gasPrice?: string;
  gasLimit?: string;
  networkFee?: string;
  baseFee?: string;
  priorityFee?: string;
}

export interface EstimateFeeResponse {
  low: FeeEstimate;
  medium: FeeEstimate;
  high: FeeEstimate;
}

export interface FailTransactionRequest {
  reason: string;
}

export interface AdminVault {
  id: string;
  name: string;
  hiddenOnUI: boolean;
  customerRefId?: string;
  autoFuel: boolean;
  isArchived: boolean;
  archivedAt?: string;
  wallets: AdminWallet[];
  createdAt: string;
  updatedAt: string;
}

export interface AdminWallet {
  assetId: string;
  balance: string;
  lockedAmount: string;
  available: string;
  addressCount: number;
  depositAddress?: string;
  addresses: AdminAddress[];
}

export interface AdminAddress {
  id: number;
  addressValue: string;
  tag?: string;
  type: string;
  description?: string;
  addressFormat?: string;
  legacyAddress?: string;
  createdAt: string;
}

export interface FrozenBalance {
  assetId: string;
  amount: string;
}

export interface CreateVaultRequest {
  name: string;
  customerRefId?: string;
  autoFuel?: boolean;
}

export interface UpdateVaultRequest {
  name: string;
}

export interface CreateWalletRequest {
  assetId: string;
}

export interface AdminAutoTransitionSettings {
  enabled: boolean;
}

export interface Asset {
  id: string;
  name: string;
  symbol: string;
  decimals: number;
  type?: string;
  contractAddress?: string;
  nativeAsset?: string;
}

export type BlockchainType = 'AccountBased' | 'AddressBased' | 'MemoBased';

export interface AdminAsset {
  id: string;
  name: string;
  symbol: string;
  decimals: number;
  type?: string;
  blockchainType: BlockchainType;
  contractAddress?: string;
  nativeAsset?: string;
  baseFee: number;
  feeAssetId?: string;
  isCaseSensitive: boolean;
  isActive: boolean;
  createdAt: string;
}

export interface CreateAdminAssetRequest {
  assetId: string;
  name: string;
  symbol: string;
  decimals?: number;
  type?: string;
  blockchainType?: BlockchainType;
  contractAddress?: string;
  nativeAsset?: string;
  baseFee?: number;
  feeAssetId?: string;
  isCaseSensitive?: boolean;
  isActive?: boolean;
}

export interface UpdateAdminAssetRequest {
  name?: string;
  symbol?: string;
  decimals?: number;
  type?: string;
  blockchainType?: BlockchainType;
  contractAddress?: string;
  nativeAsset?: string;
  baseFee?: number;
  feeAssetId?: string;
  isCaseSensitive?: boolean;
  isActive?: boolean;
}

export interface AdminApiKey {
  id: string;
  name: string;
  key: string;
  createdAt: string;
}

export interface AdminWorkspace {
  id: string;
  name: string;
  autoTransitionEnabled: boolean;
  apiKeys: AdminApiKey[];
  createdAt: string;
  updatedAt: string;
}

export interface CreateWorkspaceRequest {
  name: string;
  autoTransitionEnabled: boolean;
}

export interface AdminGeneratedAddress {
  address: string;
}

export type ContractAction = 'DEPOSIT' | 'REDEEM';
export type ContractAmountSource = 'VALUE' | 'ARGUMENT';
export type ContractAmountUnit = 'ASSET' | 'SHARE';

export interface SmartContractFunction {
  selector: string;
  signature?: string;
  action: ContractAction;
  amountSource: ContractAmountSource;
  amountArgumentPath?: string;
  amountUnit: ContractAmountUnit;
  receiverArgumentPath?: string;
  ownerArgumentPath?: string;
}

export interface SmartContract {
  id: string;
  poolId: string;
  name: string;
  nativeAssetId: string;
  address: string;
  isPaused: boolean;
  functions: SmartContractFunction[];
}

/** One pool of the contract catalog that all workspaces share. */
export interface TokenAllowance {
  assetId: string;
  spenderAddress: string;
  contractName?: string;
  amount: string;
  isUnlimited: boolean;
}

export interface SmartContractPool {
  id: string;
  name: string;
  underlyingAssetId: string;
  shareAssetId: string;
  nativeAssetId: string;
  sharePrice: string;
  contracts: SmartContract[];
}

export interface SaveSmartContractPoolRequest {
  name: string;
  sharePrice: string;
  underlyingAssetId?: string;
  shareAssetId?: string;
}

export interface UpdateSmartContractRequest {
  name: string;
  isPaused: boolean;
  functions: SmartContractFunction[];
}

export interface CreateSmartContractRequest extends UpdateSmartContractRequest {
  poolId: string;
  address: string;
}

export interface RedeemSharesRequest {
  vaultAccountId: string;
  functionSelector: string;
  amount: string;
  initiatedBy?: string;
}

export type YieldProviderFaultKind = 'RATE_LIMITED' | 'SERVER_ERROR' | 'SLOW' | 'EMPTY_ACTION' | 'WRONG_CONTRACT';

export interface YieldProviderFault {
  kind: YieldProviderFaultKind;
  delaySeconds?: number;
  /** A fault with no number stays until the tester removes it. */
  remainingCalls?: number;
}

export interface YieldProductCallRequest {
  contractId?: string;
  stepType: string;
  calldataTemplate: string;
  executionContracts?: string[];
}

export interface YieldProductCall extends YieldProductCallRequest {
  contractName?: string;
  contractAddress: string;
  /** Why the contract catalog cannot run this call. */
  problem?: string;
}

export interface SaveYieldProductRequest {
  network: string;
  chainId: string;
  providerId: string;
  type: string;
  name: string;
  description: string;
  logoUrl?: string;
  rewardRate: string;
  tvlUsd?: string;
  enterEnabled: boolean;
  exitEnabled: boolean;
  isListed: boolean;
  enter: YieldProductCallRequest;
  exit: YieldProductCallRequest;
}

export interface CreateYieldProductRequest extends SaveYieldProductRequest {
  yieldId: string;
  poolId: string;
}

/** One product of the yield provider simulator, with the fault of the current workspace. */
export interface YieldProduct extends CreateYieldProductRequest {
  poolName: string;
  sharePrice: string;
  enter: YieldProductCall;
  exit: YieldProductCall;
  fault?: YieldProviderFault;
}

export type CollateralDirection = 'ADD' | 'REMOVE';

export type ExchangeMirrorState = 'PENDING' | 'APPLIED' | 'REJECTED' | 'FAILED' | 'CANCELLED';

export interface AdminExchangeConnection {
  simulatorAccountId: string;
  simulatorAccountName: string;
  maskedApiKey: string;
  connectedAt?: string;
}

export interface AdminExchangeCurrency {
  assetId: string;
  currency: string;
}

/** One exchange of the exchange catalog. */
export interface AdminExchange {
  exchangeType: string;
  name: string;
  simulatorBaseUrl?: string;
  isConnectable: boolean;
  oneAccountPerWorkspace: boolean;
  currencies: AdminExchangeCurrency[];
}

export interface SaveExchangeRequest {
  exchangeType?: string;
  name: string;
  simulatorBaseUrl?: string;
  oneAccountPerWorkspace: boolean;
  currencies: AdminExchangeCurrency[];
}

export interface ExchangeCredentialsPublicKey {
  publicKey: string;
  tenantId: string;
}

export interface AdminExchangeAsset {
  assetId: string;
  total: string;
  available: string;
  credit: string;
  lockedAmount: string;
  locked: string;
  exchangeHold: string;
  collateralAddress?: string;
}

export interface AdminExchangeAccount {
  id: string;
  collateralAccountId: string;
  name: string;
  exchangeType: string;
  status: string;
  isSubaccount: boolean;
  mainAccountId?: string;
  success: boolean;
  connection?: AdminExchangeConnection;
  assets: AdminExchangeAsset[];
  createdAt: string;
  updatedAt: string;
}

/** creds is {"apiKey","secret","tenantId"} encrypted with the credentials public key, as in Fireblocks. */
export interface ConnectExchangeAccountRequest {
  apiKey: string;
  creds: string;
}

export interface CreateExchangeAccountRequest extends ConnectExchangeAccountRequest {
  exchangeType: string;
  name: string;
}

export interface CollateralTransferRequest {
  assetId: string;
  vaultAccountId: string;
  amount: string;
  treatAsGrossAmount: boolean;
  note?: string;
  initiatedBy?: string;
}

export interface AdminCollateralTransfer {
  id: string;
  direction: CollateralDirection;
  assetId: string;
  amount: string;
  requestedAmount: string;
  networkFee: string;
  treatAsGrossAmount: boolean;
  vaultAccountId: string;
  fromName: string;
  toName: string;
  note?: string;
  state: TransactionState;
  subStatus?: string;
  failureReason?: string;
  mirrorState?: ExchangeMirrorState;
  mirrorError?: string;
  initiatedBy?: string;
  createdAt: string;
  updatedAt: string;
}
