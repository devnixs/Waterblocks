import { useState } from 'react';
import type { FormEvent } from 'react';
import { useCreateYieldProduct } from '../../api/queries';
import { useToast } from '../../components/ToastProvider';
import type { SmartContractPool, YieldProductCallRequest } from '../../types/admin';
import { ContractsDialog } from './ContractsDialog';
import { erc4626Calls, hasErc4626Functions, yieldTypes } from './yieldProducts';

type Direction = 'enter' | 'exit';

const emptyCall: YieldProductCallRequest = { contractId: '', stepType: '', calldataTemplate: '' };

const textFields = [
  { name: 'yieldId', label: 'Yield id', isRequired: true },
  { name: 'name', label: 'Name', isRequired: true },
  { name: 'description', label: 'Description', isRequired: true },
  { name: 'providerId', label: 'Provider id', isRequired: true },
  { name: 'network', label: 'Network', isRequired: true },
  { name: 'chainId', label: 'Chain id', isRequired: true },
  { name: 'rewardRate', label: 'Reward rate (APY as a decimal fraction)', isRequired: true },
  { name: 'tvlUsd', label: 'TVL in USD (optional)', isRequired: false },
  { name: 'logoUrl', label: 'Logo URL (optional)', isRequired: false },
] as const;

type TextField = typeof textFields[number]['name'];

const initialTexts: Record<TextField, string> = {
  yieldId: '',
  name: '',
  description: '',
  providerId: '',
  network: 'ethereum',
  chainId: '1',
  rewardRate: '0.05',
  tvlUsd: '',
  logoUrl: '',
};

export function YieldProductDialog({ pools, onClose }: { pools: SmartContractPool[]; onClose: () => void }) {
  const { showToast } = useToast();
  const create = useCreateYieldProduct();
  const [poolId, setPoolId] = useState('');
  const [type, setType] = useState('vault');
  const [texts, setTexts] = useState(initialTexts);
  const [calls, setCalls] = useState<Record<Direction, YieldProductCallRequest>>({ enter: emptyCall, exit: emptyCall });
  const [error, setError] = useState('');

  const contracts = pools.find((pool) => pool.id === poolId)?.contracts ?? [];
  const selectedContracts = [calls.enter, calls.exit]
    .map((call) => contracts.find((contract) => contract.id === call.contractId));
  const erc4626Contract = selectedContracts.find(hasErc4626Functions);

  const updateCall = (direction: Direction, change: Partial<YieldProductCallRequest>) => {
    setCalls((current) => ({ ...current, [direction]: { ...current[direction], ...change } }));
  };

  const selectPool = (id: string) => {
    setPoolId(id);
    setCalls({ enter: emptyCall, exit: emptyCall });
  };

  const fillErc4626Templates = () => {
    const { enter, exit } = erc4626Calls;
    const contractId = erc4626Contract?.id;
    setCalls({
      enter: { contractId, stepType: enter.stepType, calldataTemplate: enter.calldataTemplate },
      exit: { contractId, stepType: exit.stepType, calldataTemplate: exit.calldataTemplate },
    });
  };

  const handleSubmit = async (event: FormEvent) => {
    event.preventDefault();
    setError('');
    const trimmed = Object.fromEntries(
      Object.entries(texts).map(([name, value]) => [name, value.trim()]),
    ) as Record<TextField, string>;
    try {
      const response = await create.mutateAsync({
        ...trimmed,
        tvlUsd: trimmed.tvlUsd || undefined,
        logoUrl: trimmed.logoUrl || undefined,
        poolId,
        type,
        enterEnabled: true,
        exitEnabled: true,
        isListed: true,
        ...calls,
      });
      if (response.error || !response.data) {
        setError(response.error?.message ?? 'The product could not be saved');
        return;
      }

      showToast({ title: `${response.data.name} added`, type: 'success', duration: 3000 });
      onClose();
    } catch {
      setError('The Waterblocks API cannot be reached');
    }
  };

  return (
    <ContractsDialog
      title="Add product"
      description="A template is a selector and 32-byte words. The placeholders are {account}, {assets}, {shares}, {minAssets} and {minShares}."
      isWide
      onClose={onClose}
    >
      <form onSubmit={handleSubmit} className="grid gap-4">
        <div className="grid grid-cols-2 gap-4">
          <div>
            <label className="block text-sm text-muted mb-1" htmlFor="yield-pool">Pool</label>
            <select id="yield-pool" value={poolId} onChange={(event) => selectPool(event.target.value)} required>
              <option value="">Select a pool</option>
              {pools.map((pool) => <option key={pool.id} value={pool.id}>{pool.name}</option>)}
            </select>
          </div>
          <div>
            <label className="block text-sm text-muted mb-1" htmlFor="yield-type">Type</label>
            <select id="yield-type" value={type} onChange={(event) => setType(event.target.value)}>
              {yieldTypes.map((item) => <option key={item} value={item}>{item}</option>)}
            </select>
          </div>
          {textFields.map(({ name, label, isRequired }) => (
            <div key={name}>
              <label className="block text-sm text-muted mb-1" htmlFor={`yield-${name}`}>{label}</label>
              <input
                id={`yield-${name}`}
                type="text"
                value={texts[name]}
                onChange={(event) => setTexts((current) => ({ ...current, [name]: event.target.value }))}
                required={isRequired}
              />
            </div>
          ))}
        </div>
        {(['enter', 'exit'] as const).map((direction) => (
          <fieldset key={direction} className="card grid gap-4" aria-label={direction === 'enter' ? 'Enter' : 'Exit'}>
            <h4>{direction === 'enter' ? 'Enter' : 'Exit'}</h4>
            <div className="grid grid-cols-2 gap-4">
              <div>
                <label className="block text-sm text-muted mb-1" htmlFor={`yield-${direction}-contract`}>Contract</label>
                <select
                  id={`yield-${direction}-contract`}
                  value={calls[direction].contractId}
                  onChange={(event) => updateCall(direction, { contractId: event.target.value })}
                  required
                >
                  <option value="">Select a contract</option>
                  {contracts.map((contract) => <option key={contract.id} value={contract.id}>{contract.name}</option>)}
                </select>
              </div>
              <div>
                <label className="block text-sm text-muted mb-1" htmlFor={`yield-${direction}-step`}>Step type</label>
                <input
                  id={`yield-${direction}-step`}
                  type="text"
                  placeholder={erc4626Calls[direction].stepType}
                  value={calls[direction].stepType}
                  onChange={(event) => updateCall(direction, { stepType: event.target.value })}
                  required
                />
              </div>
            </div>
            <div>
              <label className="block text-sm text-muted mb-1" htmlFor={`yield-${direction}-template`}>Calldata template</label>
              <textarea
                id={`yield-${direction}-template`}
                className="text-mono"
                rows={2}
                placeholder={erc4626Calls[direction].calldataTemplate}
                value={calls[direction].calldataTemplate}
                onChange={(event) => updateCall(direction, { calldataTemplate: event.target.value })}
                required
              />
            </div>
          </fieldset>
        ))}
        {erc4626Contract && (
          <div>
            <button type="button" className="btn btn-secondary" onClick={fillErc4626Templates}>
              Fill ERC-4626 templates
            </button>
          </div>
        )}
        {error && <div className="form-error" role="alert">{error}</div>}
        <div className="flex gap-2 justify-end">
          <button type="button" className="btn btn-secondary" onClick={onClose}>Cancel</button>
          <button type="submit" className="btn btn-primary" disabled={create.isPending}>Save product</button>
        </div>
      </form>
    </ContractsDialog>
  );
}
