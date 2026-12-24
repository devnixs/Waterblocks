import type { AdminVault, Asset, TokenAllowance } from '../../types/admin';
import { FrozenBalancesSection } from './FrozenBalancesSection';
import { TokenAllowancesSection } from './TokenAllowancesSection';
import { VaultInfoSection } from './VaultInfoSection';
import { VaultRawJson } from './VaultRawJson';
import { VaultWalletsSection } from './VaultWalletsSection';

type VaultDetailPanelProps = {
  vault: AdminVault;
  assets: Asset[];
  walletAssetId: string;
  setWalletAssetId: (value: string) => void;
  onCreateWallet: () => void;
  isCreatingWallet: boolean;
  onRename: () => void;
  onDelete: () => void;
  onUnarchive: () => void;
  isRenaming: boolean;
  isDeleting: boolean;
  isUnarchiving: boolean;
  onClose: () => void;
  frozenBalances?: { assetId: string; amount: string }[];
  frozenLoading: boolean;
  frozenError: unknown;
  allowances?: TokenAllowance[];
  allowancesLoading: boolean;
  allowancesError: Error | null;
};

export function VaultDetailPanel({
  vault,
  assets,
  walletAssetId,
  setWalletAssetId,
  onCreateWallet,
  isCreatingWallet,
  onRename,
  onDelete,
  onUnarchive,
  isRenaming,
  isDeleting,
  isUnarchiving,
  onClose,
  frozenBalances,
  frozenLoading,
  frozenError,
  allowances,
  allowancesLoading,
  allowancesError,
}: VaultDetailPanelProps) {
  return (
    <div className="detail-panel">
      <div className="detail-panel-header">
        <h2>Vault Details</h2>
        <button className="close-btn" onClick={onClose}>x</button>
      </div>

      <div className="flex gap-2 mb-6">
        {vault.isArchived ? (
          <button
            className="btn btn-primary"
            onClick={onUnarchive}
            disabled={isUnarchiving}
          >
            Unarchive
          </button>
        ) : (
          <>
            <button
              className="btn btn-secondary"
              onClick={onRename}
              disabled={isRenaming}
            >
              Rename
            </button>
            <button
              className="btn btn-danger"
              onClick={onDelete}
              disabled={isDeleting}
            >
              Archive
            </button>
          </>
        )}
      </div>

      <VaultInfoSection vault={vault} />
      <VaultWalletsSection
        vault={vault}
        assets={assets}
        walletAssetId={walletAssetId}
        setWalletAssetId={setWalletAssetId}
        onCreateWallet={onCreateWallet}
        isCreatingWallet={isCreatingWallet}
      />
      <FrozenBalancesSection
        balances={frozenBalances}
        isLoading={frozenLoading}
        error={frozenError}
      />
      <TokenAllowancesSection
        allowances={allowances}
        isLoading={allowancesLoading}
        error={allowancesError}
      />
      <VaultRawJson vault={vault} />
    </div>
  );
}
