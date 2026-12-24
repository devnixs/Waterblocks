import { useState } from 'react';
import type { FormEvent } from 'react';
import { useSetYieldFault } from '../../api/queries';
import { useToast } from '../../components/ToastProvider';
import type { YieldProduct, YieldProviderFaultKind } from '../../types/admin';
import { ContractsDialog } from './ContractsDialog';
import { faultKinds } from './yieldProducts';

export function YieldFaultDialog({ product, onClose }: { product: YieldProduct; onClose: () => void }) {
  const { showToast } = useToast();
  const setFault = useSetYieldFault(product.yieldId);
  const [kind, setKind] = useState<YieldProviderFaultKind>(product.fault?.kind ?? 'RATE_LIMITED');
  const [delaySeconds, setDelaySeconds] = useState(String(product.fault?.delaySeconds ?? 5));
  const [remainingCalls, setRemainingCalls] = useState(String(product.fault?.remainingCalls ?? ''));
  const [error, setError] = useState('');

  const handleSubmit = async (event: FormEvent) => {
    event.preventDefault();
    setError('');
    try {
      const response = await setFault.mutateAsync({
        kind,
        delaySeconds: kind === 'SLOW' ? Number(delaySeconds) : undefined,
        remainingCalls: remainingCalls === '' ? undefined : Number(remainingCalls),
      });
      if (response.error) {
        setError(response.error.message);
        return;
      }

      showToast({ title: `Fault of ${product.name} set`, type: 'success', duration: 3000 });
      onClose();
    } catch {
      setError('The Waterblocks API cannot be reached');
    }
  };

  return (
    <ContractsDialog
      title={`Set fault of ${product.name}`}
      description="The fault applies to the enter and exit calls of this workspace."
      onClose={onClose}
    >
      <form onSubmit={handleSubmit} className="grid gap-4">
        <div>
          <label className="block text-sm text-muted mb-1" htmlFor="fault-kind">Kind</label>
          <select id="fault-kind" value={kind} onChange={(event) => setKind(event.target.value as YieldProviderFaultKind)}>
            {faultKinds.map((item) => <option key={item.kind} value={item.kind}>{item.label}</option>)}
          </select>
          <p className="text-xs text-muted mt-1">{faultKinds.find((item) => item.kind === kind)?.effect}</p>
        </div>
        {kind === 'SLOW' && (
          <div>
            <label className="block text-sm text-muted mb-1" htmlFor="fault-delay">Delay in seconds (1 to 60)</label>
            <input
              id="fault-delay"
              type="number"
              min={1}
              max={60}
              value={delaySeconds}
              onChange={(event) => setDelaySeconds(event.target.value)}
              required
            />
          </div>
        )}
        <div>
          <label className="block text-sm text-muted mb-1" htmlFor="fault-calls">Number of calls</label>
          <input
            id="fault-calls"
            type="number"
            min={1}
            placeholder="No limit"
            value={remainingCalls}
            onChange={(event) => setRemainingCalls(event.target.value)}
          />
          <p className="text-xs text-muted mt-1">Without a number, the fault stays until you remove it.</p>
        </div>
        {error && <div className="form-error" role="alert">{error}</div>}
        <div className="flex gap-2 justify-end">
          <button type="button" className="btn btn-secondary" onClick={onClose}>Cancel</button>
          <button type="submit" className="btn btn-primary" disabled={setFault.isPending}>Save fault</button>
        </div>
      </form>
    </ContractsDialog>
  );
}
