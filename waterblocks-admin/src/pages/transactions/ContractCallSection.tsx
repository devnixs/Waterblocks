import { useContractPools } from '../../api/queries';
import { useToast } from '../../components/ToastProvider';
import type { AdminTransaction } from '../../types/admin';

export function ContractCallSection({ transaction }: { transaction: AdminTransaction }) {
  const { data: pools } = useContractPools();
  const { showToast } = useToast();
  const contract = (pools ?? [])
    .flatMap((pool) => pool.contracts)
    .find((item) => (
      item.nativeAssetId === transaction.assetId &&
      item.address.toLowerCase() === transaction.destinationAddress.toLowerCase()
    ));

  const copyCallData = async () => {
    try {
      await navigator.clipboard.writeText(transaction.contractCallData ?? '');
      showToast({ title: 'Calldata copied', type: 'success', duration: 2000 });
    } catch {
      showToast({ title: 'The calldata could not be copied', type: 'error', duration: 4000 });
    }
  };

  return (
    <div className="mb-8" data-testid="contract-call">
      <h3 className="text-sm uppercase tracking-wider text-muted font-bold mb-4">Contract call</h3>
      <div className="grid gap-3 p-4 bg-tertiary/20 rounded-lg border border-tertiary">
        {contract && (
          <div className="flex justify-between">
            <span className="text-muted">Contract</span>
            <span className="font-medium">{contract.name}</span>
          </div>
        )}
        <div>
          <div className="text-xs text-muted uppercase mb-1">Contract address</div>
          <div className="text-mono text-sm break-all">{transaction.destinationAddress}</div>
        </div>
        <div>
          <div className="flex justify-between items-center mb-1">
            <span className="text-xs text-muted uppercase">Calldata</span>
            <button type="button" className="btn btn-secondary text-sm py-1 px-3" onClick={copyCallData}>
              Copy calldata
            </button>
          </div>
          <div className="text-mono text-xs break-all">{transaction.contractCallData}</div>
        </div>
        {transaction.failureReason && (
          <div>
            <div className="text-xs text-muted uppercase mb-1">Failure reason</div>
            <div className="form-error break-all">{transaction.failureReason}</div>
          </div>
        )}
        {transaction.networkRecords.map((record) => (
          <div key={record.index} className="flex justify-between" data-network-record={record.index}>
            <span className="text-muted">{record.source.type === 'VAULT_ACCOUNT' ? 'Sent' : 'Received'}</span>
            <span className="text-mono">{record.netAmount} {record.assetId}</span>
          </div>
        ))}
      </div>
    </div>
  );
}
