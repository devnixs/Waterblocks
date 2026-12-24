import { useState } from 'react';
import type { FormEvent } from 'react';
import { useAssets, useSaveContractPool } from '../../api/queries';
import { useToast } from '../../components/ToastProvider';
import { ContractsDialog } from './ContractsDialog';

export function PoolDialog({ onClose }: { onClose: () => void }) {
  const { data: assets } = useAssets();
  const { showToast } = useToast();
  const save = useSaveContractPool();
  const [name, setName] = useState('');
  const [underlyingAssetId, setUnderlyingAssetId] = useState('');
  const [shareAssetId, setShareAssetId] = useState('');
  const [sharePrice, setSharePrice] = useState('1');
  const [error, setError] = useState('');

  const handleSubmit = async (event: FormEvent) => {
    event.preventDefault();
    setError('');
    try {
      const response = await save.mutateAsync({
        name: name.trim(),
        underlyingAssetId,
        shareAssetId,
        sharePrice: sharePrice.trim(),
      });
      if (response.error || !response.data) {
        setError(response.error?.message ?? 'The pool could not be saved');
        return;
      }

      showToast({ title: `${response.data.name} added`, type: 'success', duration: 3000 });
      onClose();
    } catch {
      setError('The Waterblocks API cannot be reached');
    }
  };

  const assetOptions = (assets ?? []).map((asset) => <option key={asset.id} value={asset.id}>{asset.id}</option>);

  return (
    <ContractsDialog
      title="Add pool"
      description="A pool is one investment product. Its two assets must be on the same chain, and they cannot change later."
      onClose={onClose}
    >
      <form onSubmit={handleSubmit} className="grid gap-4">
        <div>
          <label className="block text-sm text-muted mb-1" htmlFor="pool-name">Name</label>
          <input id="pool-name" type="text" value={name} onChange={(event) => setName(event.target.value)} required />
        </div>
        <div>
          <label className="block text-sm text-muted mb-1" htmlFor="pool-underlying-asset">Underlying asset</label>
          <select
            id="pool-underlying-asset"
            value={underlyingAssetId}
            onChange={(event) => setUnderlyingAssetId(event.target.value)}
            required
          >
            <option value="">Select an asset</option>
            {assetOptions}
          </select>
        </div>
        <div>
          <label className="block text-sm text-muted mb-1" htmlFor="pool-share-asset">Share asset</label>
          <select
            id="pool-share-asset"
            value={shareAssetId}
            onChange={(event) => setShareAssetId(event.target.value)}
            required
          >
            <option value="">Select an asset</option>
            {assetOptions}
          </select>
        </div>
        <div>
          <label className="block text-sm text-muted mb-1" htmlFor="pool-share-price">Share price</label>
          <input
            id="pool-share-price"
            type="text"
            value={sharePrice}
            onChange={(event) => setSharePrice(event.target.value)}
            required
          />
        </div>
        {error && <div className="form-error" role="alert">{error}</div>}
        <div className="flex gap-2 justify-end">
          <button type="button" className="btn btn-secondary" onClick={onClose}>Cancel</button>
          <button type="submit" className="btn btn-primary" disabled={save.isPending}>Save pool</button>
        </div>
      </form>
    </ContractsDialog>
  );
}
