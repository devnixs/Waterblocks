import { useState } from 'react';
import type { FormEvent } from 'react';
import { Link } from 'react-router-dom';
import { useRedeemShares, useVaults } from '../../api/queries';
import { SearchableVaultSelect } from '../../components/SearchableVaultSelect';
import { useCurrentUser } from '../../hooks/useCurrentUser';
import type { SmartContract, SmartContractPool } from '../../types/admin';
import { trimAmount } from '../exchanges/exchangeFormat';
import { ContractsDialog } from './ContractsDialog';
import { amountAssetId, canRedeemWith, functionLabel } from './contractFunctions';

type RedeemDialogProps = {
  pool: SmartContractPool;
  contract: SmartContract;
  onClose: () => void;
};

export function RedeemDialog({ pool, contract, onClose }: RedeemDialogProps) {
  const { data: vaults } = useVaults();
  const { email } = useCurrentUser();
  const redeem = useRedeemShares(contract.id);
  const redeemFunctions = contract.functions.filter(canRedeemWith);
  const [vaultAccountId, setVaultAccountId] = useState('');
  const [selector, setSelector] = useState(
    (redeemFunctions.find((item) => item.amountUnit === 'SHARE') ?? redeemFunctions[0])?.selector ?? '',
  );
  const [amount, setAmount] = useState('');
  const [error, setError] = useState('');
  const [transactionId, setTransactionId] = useState('');

  const selectedFunction = redeemFunctions.find((item) => item.selector === selector);
  const selectedVault = (vaults ?? []).find((vault) => vault.id === vaultAccountId);
  const shareWallet = selectedVault?.wallets.find((wallet) => wallet.assetId === pool.shareAssetId);
  const availableShares = trimAmount(shareWallet?.available) || '0';

  const handleSubmit = async (event: FormEvent) => {
    event.preventDefault();
    setError('');
    if (!vaultAccountId) {
      setError('Select a vault');
      return;
    }

    try {
      const response = await redeem.mutateAsync({
        vaultAccountId,
        functionSelector: selector,
        amount: amount.trim(),
        initiatedBy: email || undefined,
      });
      if (response.error || !response.data) {
        setError(response.error?.message ?? 'The redemption could not be created');
        return;
      }

      setTransactionId(response.data.id);
    } catch {
      setError('The Waterblocks API cannot be reached');
    }
  };

  return (
    <ContractsDialog
      title={`Redeem through ${contract.name}`}
      description={`Waterblocks makes the calldata and creates a contract call. The vault sends ${pool.shareAssetId} and receives ${pool.underlyingAssetId}.`}
      onClose={onClose}
    >
      {transactionId ? (
        <div className="grid gap-4">
          <p>
            The contract call was created.{' '}
            <Link to={`/transactions/${encodeURIComponent(transactionId)}`}>Open the transaction</Link>
          </p>
          <div className="flex justify-end">
            <button type="button" className="btn btn-secondary" onClick={onClose}>Done</button>
          </div>
        </div>
      ) : (
        <form onSubmit={handleSubmit} className="grid gap-4">
          <div>
            <label className="block text-sm text-muted mb-1">Vault</label>
            <SearchableVaultSelect
              vaults={vaults ?? []}
              selectedVaultId={vaultAccountId}
              onSelect={setVaultAccountId}
              assetId={pool.shareAssetId}
            />
            {selectedVault && (
              <p className="text-xs text-muted mt-1">Available: {availableShares} {pool.shareAssetId}</p>
            )}
          </div>
          <div>
            <label className="block text-sm text-muted mb-1" htmlFor="redeem-function">Function</label>
            <select
              id="redeem-function"
              value={selector}
              onChange={(event) => setSelector(event.target.value)}
              required
            >
              {redeemFunctions.map((item) => (
                <option key={item.selector} value={item.selector}>{functionLabel(item)}</option>
              ))}
            </select>
          </div>
          <div>
            <label className="block text-sm text-muted mb-1" htmlFor="redeem-amount">
              Amount{selectedFunction ? ` in ${amountAssetId(pool, selectedFunction)}` : ''}
            </label>
            <div className="input-with-action">
              <input
                id="redeem-amount"
                aria-label="Amount"
                type="text"
                placeholder="0.00"
                value={amount}
                onChange={(event) => setAmount(event.target.value)}
                required
              />
              {selectedFunction?.amountUnit === 'SHARE' && (
                <button type="button" className="btn btn-secondary" onClick={() => setAmount(availableShares)}>
                  Max
                </button>
              )}
            </div>
          </div>
          {error && <div className="form-error" role="alert">{error}</div>}
          <div className="flex gap-2 justify-end">
            <button type="button" className="btn btn-secondary" onClick={onClose}>Cancel</button>
            <button type="submit" className="btn btn-primary" disabled={redeem.isPending}>Redeem shares</button>
          </div>
        </form>
      )}
    </ContractsDialog>
  );
}
