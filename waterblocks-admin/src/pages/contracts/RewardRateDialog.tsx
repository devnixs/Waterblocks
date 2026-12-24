import { useState } from 'react';
import type { FormEvent } from 'react';
import { useUpdateYieldProduct } from '../../api/queries';
import { useToast } from '../../components/ToastProvider';
import type { YieldProduct } from '../../types/admin';
import { ContractsDialog } from './ContractsDialog';

export function RewardRateDialog({ product, onClose }: { product: YieldProduct; onClose: () => void }) {
  const { showToast } = useToast();
  const update = useUpdateYieldProduct();
  const [rewardRate, setRewardRate] = useState(product.rewardRate);
  const [error, setError] = useState('');

  const handleSubmit = async (event: FormEvent) => {
    event.preventDefault();
    setError('');
    try {
      const response = await update.mutateAsync({
        yieldId: product.yieldId,
        request: { ...product, rewardRate: rewardRate.trim() },
      });
      if (response.error) {
        setError(response.error.message);
        return;
      }

      showToast({ title: `Reward rate of ${product.name} saved`, type: 'success', duration: 3000 });
      onClose();
    } catch {
      setError('The Waterblocks API cannot be reached');
    }
  };

  return (
    <ContractsDialog
      title={`Edit reward rate of ${product.name}`}
      description="The rate is only information for the client. It does not change the share price."
      onClose={onClose}
    >
      <form onSubmit={handleSubmit} className="grid gap-4">
        <div>
          <label className="block text-sm text-muted mb-1" htmlFor="reward-rate">
            APY as a decimal fraction, for example 0.043 for 4.3%
          </label>
          <input
            id="reward-rate"
            aria-label="Reward rate"
            type="text"
            value={rewardRate}
            onChange={(event) => setRewardRate(event.target.value)}
            required
          />
        </div>
        {error && <div className="form-error" role="alert">{error}</div>}
        <div className="flex gap-2 justify-end">
          <button type="button" className="btn btn-secondary" onClick={onClose}>Cancel</button>
          <button type="submit" className="btn btn-primary" disabled={update.isPending}>Save reward rate</button>
        </div>
      </form>
    </ContractsDialog>
  );
}
