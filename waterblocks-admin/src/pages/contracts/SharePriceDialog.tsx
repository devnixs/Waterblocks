import { useState } from 'react';
import type { FormEvent } from 'react';
import { useSaveContractPool } from '../../api/queries';
import { useToast } from '../../components/ToastProvider';
import type { SmartContractPool } from '../../types/admin';
import { ContractsDialog } from './ContractsDialog';

export function SharePriceDialog({ pool, onClose }: { pool: SmartContractPool; onClose: () => void }) {
  const { showToast } = useToast();
  const save = useSaveContractPool(pool.id);
  const [sharePrice, setSharePrice] = useState(pool.sharePrice);
  const [error, setError] = useState('');

  const handleSubmit = async (event: FormEvent) => {
    event.preventDefault();
    setError('');
    try {
      const response = await save.mutateAsync({ name: pool.name, sharePrice: sharePrice.trim() });
      if (response.error) {
        setError(response.error.message);
        return;
      }

      showToast({ title: `Share price of ${pool.name} saved`, type: 'success', duration: 3000 });
      onClose();
    } catch {
      setError('The Waterblocks API cannot be reached');
    }
  };

  return (
    <ContractsDialog
      title={`Edit share price of ${pool.name}`}
      description="The new price applies to later calls. A higher price gives more of the underlying asset for the same shares."
      onClose={onClose}
    >
      <form onSubmit={handleSubmit} className="grid gap-4">
        <div>
          <label className="block text-sm text-muted mb-1" htmlFor="share-price">
            {pool.underlyingAssetId} for 1 {pool.shareAssetId}
          </label>
          <input
            id="share-price"
            aria-label="Share price"
            type="text"
            value={sharePrice}
            onChange={(event) => setSharePrice(event.target.value)}
            required
          />
        </div>
        {error && <div className="form-error" role="alert">{error}</div>}
        <div className="flex gap-2 justify-end">
          <button type="button" className="btn btn-secondary" onClick={onClose}>Cancel</button>
          <button type="submit" className="btn btn-primary" disabled={save.isPending}>Save share price</button>
        </div>
      </form>
    </ContractsDialog>
  );
}
