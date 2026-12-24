import { useState } from 'react';
import { useContractPools, useDeleteContract, useUpdateContract } from '../api/queries';
import { useToast } from '../components/ToastProvider';
import type { AdminResponse, SmartContract, SmartContractPool } from '../types/admin';
import { ContractDialog } from './contracts/ContractDialog';
import { PoolDialog } from './contracts/PoolDialog';
import { RedeemDialog } from './contracts/RedeemDialog';
import { SharePriceDialog } from './contracts/SharePriceDialog';
import { YieldProductsSection } from './contracts/YieldProductsSection';
import { canRedeemWith, functionLabel } from './contracts/contractFunctions';

type OpenDialog =
  | { kind: 'pool' }
  | { kind: 'sharePrice'; pool: SmartContractPool }
  | { kind: 'contract'; pool: SmartContractPool; contract?: SmartContract }
  | { kind: 'redeem'; pool: SmartContractPool; contract: SmartContract };

export default function ContractsPage() {
  const { data: pools, isLoading, error } = useContractPools();
  const updateContract = useUpdateContract();
  const deleteContract = useDeleteContract();
  const { showToast } = useToast();
  const [dialog, setDialog] = useState<OpenDialog | null>(null);
  const closeDialog = () => setDialog(null);

  if (isLoading) return <div className="p-6 text-center text-muted">Loading contracts...</div>;
  if (error) return <div className="p-6 text-center form-error">Error: {error.message}</div>;

  const runAction = async (action: Promise<AdminResponse<unknown>>, successTitle: string) => {
    try {
      const response = await action;
      showToast(response.error
        ? { title: 'The change failed', description: response.error.message, type: 'error', duration: 6000 }
        : { title: successTitle, type: 'success', duration: 3000 });
    } catch {
      showToast({ title: 'The Waterblocks API cannot be reached', type: 'error', duration: 6000 });
    }
  };

  const togglePaused = (contract: SmartContract) => runAction(
    updateContract.mutateAsync({
      id: contract.id,
      request: { name: contract.name, isPaused: !contract.isPaused, functions: contract.functions },
    }),
    `${contract.name} ${contract.isPaused ? 'resumed' : 'paused'}`,
  );

  const removeContract = (contract: SmartContract) => {
    if (confirm(`Delete ${contract.name}? All workspaces use this contract.`)) {
      runAction(deleteContract.mutateAsync(contract.id), `${contract.name} deleted`);
    }
  };

  const catalog = pools ?? [];
  const addPoolButton = <button className="btn btn-primary" onClick={() => setDialog({ kind: 'pool' })}>Add pool</button>;

  return (
    <div>
      <div className="flex-between mb-2">
        <h2>Contracts <span className="text-muted text-sm">({catalog.length} pools)</span></h2>
        {catalog.length > 0 && addPoolButton}
      </div>
      <p className="text-sm text-muted mb-4">
        All workspaces use the same catalog. A change here applies to the tests of all users of this environment.
      </p>

      {catalog.length === 0 && (
        <div className="card p-6 text-center">
          <p className="text-muted mb-4">The catalog has no pools.</p>
          {addPoolButton}
        </div>
      )}

      {catalog.map((pool) => (
        <section key={pool.id} className="card mb-6" data-pool={pool.name}>
          <div className="flex-between mb-4">
            <div>
              <h3>{pool.name}</h3>
              <div className="text-sm text-muted">
                Underlying asset <span className="text-mono">{pool.underlyingAssetId}</span>, share asset{' '}
                <span className="text-mono">{pool.shareAssetId}</span>
              </div>
              <div className="text-sm">
                Share price <span className="text-mono" data-testid="share-price">{pool.sharePrice}</span>
              </div>
            </div>
            <div className="flex gap-2">
              <button className="btn btn-secondary" onClick={() => setDialog({ kind: 'sharePrice', pool })}>
                Edit share price
              </button>
              <button className="btn btn-secondary" onClick={() => setDialog({ kind: 'contract', pool })}>
                Add contract
              </button>
            </div>
          </div>
          <div className="overflow-x-auto rounded-lg border border-tertiary">
            <table className="w-full">
              <thead>
                <tr>
                  <th>Contract</th>
                  <th>Address</th>
                  <th>Functions</th>
                  <th>Status</th>
                  <th className="text-right">Actions</th>
                </tr>
              </thead>
              <tbody>
                {pool.contracts.map((contract) => (
                  <tr key={contract.id} data-contract={contract.name}>
                    <td className="font-medium">{contract.name}</td>
                    <td className="text-mono text-sm break-all">{contract.address}</td>
                    <td className="text-mono text-sm">
                      {contract.functions.map((item) => (
                        <div key={item.selector} title={functionLabel(item)}>
                          {functionLabel(item).split('(')[0]}
                        </div>
                      ))}
                    </td>
                    <td>{contract.isPaused ? 'Paused' : 'Active'}</td>
                    <td>
                      <div className="exchange-actions">
                        {contract.functions.some(canRedeemWith) && (
                          <button
                            className="btn btn-primary text-sm py-1 px-3"
                            onClick={() => setDialog({ kind: 'redeem', pool, contract })}
                          >
                            Redeem
                          </button>
                        )}
                        <button
                          className="btn btn-secondary text-sm py-1 px-3"
                          onClick={() => setDialog({ kind: 'contract', pool, contract })}
                        >
                          Edit contract
                        </button>
                        <button
                          className="btn btn-secondary text-sm py-1 px-3"
                          onClick={() => togglePaused(contract)}
                          disabled={updateContract.isPending}
                        >
                          {contract.isPaused ? 'Resume' : 'Pause'}
                        </button>
                        <button className="btn btn-danger text-sm py-1 px-3" onClick={() => removeContract(contract)}>
                          Delete
                        </button>
                      </div>
                    </td>
                  </tr>
                ))}
                {pool.contracts.length === 0 && (
                  <tr>
                    <td colSpan={5} className="text-center text-muted">This pool has no contracts</td>
                  </tr>
                )}
              </tbody>
            </table>
          </div>
        </section>
      ))}

      <YieldProductsSection pools={catalog} />

      {dialog?.kind === 'pool' && <PoolDialog onClose={closeDialog} />}
      {dialog?.kind === 'sharePrice' && <SharePriceDialog pool={dialog.pool} onClose={closeDialog} />}
      {dialog?.kind === 'contract' && (
        <ContractDialog pool={dialog.pool} contract={dialog.contract} onClose={closeDialog} />
      )}
      {dialog?.kind === 'redeem' && (
        <RedeemDialog pool={dialog.pool} contract={dialog.contract} onClose={closeDialog} />
      )}
    </div>
  );
}
