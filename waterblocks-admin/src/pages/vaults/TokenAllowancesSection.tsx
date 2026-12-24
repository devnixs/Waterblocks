import type { TokenAllowance } from '../../types/admin';

type TokenAllowancesSectionProps = {
  allowances?: TokenAllowance[];
  isLoading: boolean;
  error: Error | null;
};

export function TokenAllowancesSection({ allowances, isLoading, error }: TokenAllowancesSectionProps) {
  return (
    <section className="mb-8" aria-label="Token allowances">
      <h3 className="text-sm uppercase tracking-wider text-muted font-bold mb-4">Token Allowances</h3>
      {isLoading && <p className="text-muted">Loading token allowances...</p>}
      {error && <p className="text-danger">Error: {error.message}</p>}
      {!isLoading && !error && (
        allowances && allowances.length > 0 ? (
          <div className="overflow-x-auto rounded-lg border border-tertiary">
            <table className="w-full text-sm">
              <thead>
                <tr>
                  <th>Asset</th>
                  <th>Amount</th>
                  <th>Spender</th>
                </tr>
              </thead>
              <tbody>
                {allowances.map((allowance) => (
                  <tr key={`${allowance.assetId}-${allowance.spenderAddress}`}>
                    <td className="font-bold">{allowance.assetId}</td>
                    <td className="text-mono">{allowance.isUnlimited ? 'Unlimited' : allowance.amount}</td>
                    <td>
                      <div>{allowance.contractName ?? <span className="text-muted">Unknown contract</span>}</div>
                      <div className="text-mono text-xs text-muted">{allowance.spenderAddress}</div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        ) : (
          <div className="p-4 text-center text-muted border border-dashed border-tertiary rounded-lg">
            No token allowances
          </div>
        )
      )}
    </section>
  );
}
