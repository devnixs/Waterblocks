import { useState } from 'react';
import { useRemoveYieldFault, useUpdateYieldProduct, useYieldProducts } from '../../api/queries';
import { useToast } from '../../components/ToastProvider';
import type { AdminResponse, SmartContractPool, YieldProduct, YieldProductCall } from '../../types/admin';
import { RewardRateDialog } from './RewardRateDialog';
import { YieldFaultDialog } from './YieldFaultDialog';
import { YieldProductDialog } from './YieldProductDialog';
import { faultLabel } from './yieldProducts';

type OpenDialog =
  | { kind: 'product' }
  | { kind: 'rewardRate'; product: YieldProduct }
  | { kind: 'fault'; product: YieldProduct };

type SwitchField = 'enterEnabled' | 'exitEnabled' | 'isListed';

export function YieldProductsSection({ pools }: { pools: SmartContractPool[] }) {
  const { data: products, isLoading, error } = useYieldProducts();
  const update = useUpdateYieldProduct();
  const removeFault = useRemoveYieldFault();
  const { showToast } = useToast();
  const [dialog, setDialog] = useState<OpenDialog | null>(null);
  const closeDialog = () => setDialog(null);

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

  const renderSwitch = (product: YieldProduct, field: SwitchField, label: string, onText: string, offText: string) => {
    const isOn = product[field];
    return (
      <button
        className={`btn ${isOn ? 'btn-secondary' : 'btn-danger'} text-sm py-1 px-3`}
        role="switch"
        aria-checked={isOn}
        aria-label={label}
        disabled={update.isPending}
        onClick={() => runAction(
          update.mutateAsync({ yieldId: product.yieldId, request: { ...product, [field]: !isOn } }),
          `${product.name}: ${label} is ${isOn ? offText.toLowerCase() : onText.toLowerCase()}`,
        )}
      >
        {isOn ? onText : offText}
      </button>
    );
  };

  const renderProblem = (call: YieldProductCall) => (
    call.problem && <div className="form-error text-xs mt-1">Not available: {call.problem}</div>
  );

  const catalog = products ?? [];

  return (
    <section className="card mb-6" aria-label="Yield products">
      <div className="flex-between mb-4">
        <div>
          <h3>Yield products</h3>
          <p className="text-sm text-muted">
            The products of the yield provider simulator. All workspaces use the same products, but a fault applies to this
            workspace only.
          </p>
        </div>
        <button className="btn btn-primary" onClick={() => setDialog({ kind: 'product' })} disabled={pools.length === 0}>
          Add product
        </button>
      </div>
      {isLoading && <p className="text-muted">Loading yield products...</p>}
      {error && <p className="form-error">Error: {error.message}</p>}
      {products && (
        <div className="overflow-x-auto rounded-lg border border-tertiary">
          <table className="w-full">
            <thead>
              <tr>
                <th>Product</th>
                <th>Pool</th>
                <th>Share price</th>
                <th>Reward rate</th>
                <th>Enter</th>
                <th>Exit</th>
                <th>Listed</th>
                <th>Fault</th>
                <th className="text-right">Actions</th>
              </tr>
            </thead>
            <tbody>
              {catalog.map((product) => (
                <tr key={product.yieldId} data-yield={product.yieldId}>
                  <td>
                    <div className="font-medium">{product.name}</div>
                    <div className="text-mono text-xs text-muted break-all">{product.yieldId}</div>
                  </td>
                  <td>{product.poolName}</td>
                  <td className="text-mono text-sm" data-testid="yield-share-price">{product.sharePrice}</td>
                  <td className="text-mono text-sm" data-testid="yield-reward-rate">{product.rewardRate}</td>
                  <td>
                    {renderSwitch(product, 'enterEnabled', 'Enter', 'Open', 'Closed')}
                    {renderProblem(product.enter)}
                  </td>
                  <td>
                    {renderSwitch(product, 'exitEnabled', 'Exit', 'Open', 'Closed')}
                    {renderProblem(product.exit)}
                  </td>
                  <td>{renderSwitch(product, 'isListed', 'Listed', 'Yes', 'No')}</td>
                  <td>
                    {product.fault
                      ? <span className="state-badge state-FAILED" data-testid="yield-fault">{faultLabel(product.fault)}</span>
                      : <span className="text-muted">None</span>}
                  </td>
                  <td>
                    <div className="exchange-actions">
                      <button
                        className="btn btn-secondary text-sm py-1 px-3"
                        onClick={() => setDialog({ kind: 'rewardRate', product })}
                      >
                        Edit reward rate
                      </button>
                      <button
                        className="btn btn-secondary text-sm py-1 px-3"
                        onClick={() => setDialog({ kind: 'fault', product })}
                      >
                        Set fault
                      </button>
                      {product.fault && (
                        <button
                          className="btn btn-danger text-sm py-1 px-3"
                          disabled={removeFault.isPending}
                          onClick={() => runAction(removeFault.mutateAsync(product.yieldId), `Fault of ${product.name} removed`)}
                        >
                          Remove fault
                        </button>
                      )}
                    </div>
                  </td>
                </tr>
              ))}
              {catalog.length === 0 && (
                <tr>
                  <td colSpan={9} className="text-center text-muted">There are no yield products</td>
                </tr>
              )}
            </tbody>
          </table>
        </div>
      )}

      {dialog?.kind === 'product' && <YieldProductDialog pools={pools} onClose={closeDialog} />}
      {dialog?.kind === 'rewardRate' && <RewardRateDialog product={dialog.product} onClose={closeDialog} />}
      {dialog?.kind === 'fault' && <YieldFaultDialog product={dialog.product} onClose={closeDialog} />}
    </section>
  );
}
