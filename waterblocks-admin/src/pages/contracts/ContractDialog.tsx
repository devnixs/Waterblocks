import { useState } from 'react';
import type { FormEvent } from 'react';
import { useCreateContract, useUpdateContract } from '../../api/queries';
import { useToast } from '../../components/ToastProvider';
import type {
  ContractAction,
  ContractAmountSource,
  ContractAmountUnit,
  SmartContract,
  SmartContractFunction,
  SmartContractPool,
} from '../../types/admin';
import { ContractsDialog } from './ContractsDialog';
import { emptyFunction, erc4626Functions } from './contractFunctions';

type ContractDialogProps = {
  pool: SmartContractPool;
  contract?: SmartContract;
  onClose: () => void;
};

function cleanFunction(item: SmartContractFunction): SmartContractFunction {
  return {
    ...item,
    selector: item.selector.trim(),
    signature: item.signature?.trim() || undefined,
    amountArgumentPath: item.amountSource === 'ARGUMENT' ? item.amountArgumentPath?.trim() || undefined : undefined,
    receiverArgumentPath: item.receiverArgumentPath?.trim() || undefined,
    ownerArgumentPath: item.ownerArgumentPath?.trim() || undefined,
  };
}

export function ContractDialog({ pool, contract, onClose }: ContractDialogProps) {
  const { showToast } = useToast();
  const create = useCreateContract();
  const update = useUpdateContract();
  const [name, setName] = useState(contract?.name ?? '');
  const [address, setAddress] = useState(contract?.address ?? '');
  const [functions, setFunctions] = useState<SmartContractFunction[]>(contract?.functions ?? []);
  const [error, setError] = useState('');

  const updateFunction = (index: number, change: Partial<SmartContractFunction>) => {
    setFunctions((rows) => rows.map((row, rowIndex) => (rowIndex === index ? { ...row, ...change } : row)));
  };

  const addErc4626Functions = () => {
    setFunctions((rows) => {
      const selectors = rows.map((row) => row.selector.trim().toLowerCase());
      return [...rows, ...erc4626Functions.filter((item) => !selectors.includes(item.selector))];
    });
  };

  const handleSubmit = async (event: FormEvent) => {
    event.preventDefault();
    setError('');
    const request = { name: name.trim(), isPaused: contract?.isPaused ?? false, functions: functions.map(cleanFunction) };
    try {
      const response = contract
        ? await update.mutateAsync({ id: contract.id, request })
        : await create.mutateAsync({ ...request, poolId: pool.id, address: address.trim() });
      if (response.error || !response.data) {
        setError(response.error?.message ?? 'The contract could not be saved');
        return;
      }

      showToast({ title: `${response.data.name} saved`, type: 'success', duration: 3000 });
      onClose();
    } catch {
      setError('The Waterblocks API cannot be reached');
    }
  };

  return (
    <ContractsDialog
      title={contract ? `Edit ${contract.name}` : `Add contract to ${pool.name}`}
      description="Each function tells Waterblocks which argument has the amount. Argument 0 is the first one, and 5.4 is word 4 of the tuple in argument 5."
      isWide
      onClose={onClose}
    >
      <form onSubmit={handleSubmit} className="grid gap-4">
        <div>
          <label className="block text-sm text-muted mb-1" htmlFor="contract-name">Name</label>
          <input id="contract-name" type="text" value={name} onChange={(event) => setName(event.target.value)} required />
        </div>
        <div>
          <label className="block text-sm text-muted mb-1" htmlFor="contract-address">
            Address on {pool.nativeAssetId}
          </label>
          <input
            id="contract-address"
            aria-label="Address"
            type="text"
            className="text-mono"
            placeholder="0x..."
            value={address}
            onChange={(event) => setAddress(event.target.value)}
            readOnly={!!contract}
            required
          />
        </div>
        <div className="overflow-x-auto rounded-lg border border-tertiary">
          <table className="w-full contract-functions">
            <thead>
              <tr>
                <th>Selector</th>
                <th>Signature</th>
                <th>Action</th>
                <th>Amount</th>
                <th>Argument</th>
                <th>Unit</th>
                <th>Receiver</th>
                <th>Owner</th>
                <th />
              </tr>
            </thead>
            <tbody>
              {functions.map((row, index) => (
                <tr key={index} data-function-row={index}>
                  <td>
                    <input
                      type="text"
                      className="contract-function-text text-mono"
                      aria-label={`Selector ${index + 1}`}
                      placeholder="0x6e553f65"
                      value={row.selector}
                      onChange={(event) => updateFunction(index, { selector: event.target.value })}
                      required
                    />
                  </td>
                  <td>
                    <input
                      type="text"
                      className="contract-function-text text-mono"
                      aria-label={`Signature ${index + 1}`}
                      placeholder="Label"
                      value={row.signature ?? ''}
                      onChange={(event) => updateFunction(index, { signature: event.target.value })}
                    />
                  </td>
                  <td>
                    <select
                      aria-label={`Action ${index + 1}`}
                      value={row.action}
                      onChange={(event) => updateFunction(index, { action: event.target.value as ContractAction })}
                    >
                      <option value="DEPOSIT">DEPOSIT</option>
                      <option value="REDEEM">REDEEM</option>
                    </select>
                  </td>
                  <td>
                    <select
                      aria-label={`Amount source ${index + 1}`}
                      value={row.amountSource}
                      onChange={(event) => (
                        updateFunction(index, { amountSource: event.target.value as ContractAmountSource })
                      )}
                    >
                      <option value="ARGUMENT">ARGUMENT</option>
                      <option value="VALUE">VALUE</option>
                    </select>
                  </td>
                  <td>
                    <input
                      type="text"
                      aria-label={`Amount argument ${index + 1}`}
                      value={row.amountSource === 'VALUE' ? '' : row.amountArgumentPath ?? ''}
                      onChange={(event) => updateFunction(index, { amountArgumentPath: event.target.value })}
                      disabled={row.amountSource === 'VALUE'}
                    />
                  </td>
                  <td>
                    <select
                      aria-label={`Amount unit ${index + 1}`}
                      value={row.amountUnit}
                      onChange={(event) => updateFunction(index, { amountUnit: event.target.value as ContractAmountUnit })}
                    >
                      <option value="ASSET">ASSET</option>
                      <option value="SHARE">SHARE</option>
                    </select>
                  </td>
                  <td>
                    <input
                      type="text"
                      aria-label={`Receiver argument ${index + 1}`}
                      value={row.receiverArgumentPath ?? ''}
                      onChange={(event) => updateFunction(index, { receiverArgumentPath: event.target.value })}
                    />
                  </td>
                  <td>
                    <input
                      type="text"
                      aria-label={`Owner argument ${index + 1}`}
                      value={row.ownerArgumentPath ?? ''}
                      onChange={(event) => updateFunction(index, { ownerArgumentPath: event.target.value })}
                    />
                  </td>
                  <td>
                    <button
                      type="button"
                      className="btn btn-secondary text-sm py-1 px-3"
                      onClick={() => setFunctions((rows) => rows.filter((_, rowIndex) => rowIndex !== index))}
                    >
                      Remove
                    </button>
                  </td>
                </tr>
              ))}
              {functions.length === 0 && (
                <tr>
                  <td colSpan={9} className="text-center text-muted">No functions</td>
                </tr>
              )}
            </tbody>
          </table>
        </div>
        <div className="flex gap-2">
          <button type="button" className="btn btn-secondary" onClick={addErc4626Functions}>
            Add ERC-4626 functions
          </button>
          <button
            type="button"
            className="btn btn-secondary"
            onClick={() => setFunctions((rows) => [...rows, emptyFunction])}
          >
            Add function
          </button>
        </div>
        {error && <div className="form-error" role="alert">{error}</div>}
        <div className="flex gap-2 justify-end">
          <button type="button" className="btn btn-secondary" onClick={onClose}>Cancel</button>
          <button type="submit" className="btn btn-primary" disabled={create.isPending || update.isPending}>
            Save contract
          </button>
        </div>
      </form>
    </ContractsDialog>
  );
}
