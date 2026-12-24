import type { SmartContract, YieldProviderFault, YieldProviderFaultKind } from '../../types/admin';

export const faultKinds: Array<{ kind: YieldProviderFaultKind; label: string; effect: string }> = [
  { kind: 'RATE_LIMITED', label: 'Rate limited', effect: 'HTTP 429 with a retry-after header' },
  { kind: 'SERVER_ERROR', label: 'Server error', effect: 'HTTP 500' },
  { kind: 'SLOW', label: 'Slow', effect: 'A correct reply after a delay' },
  { kind: 'EMPTY_ACTION', label: 'Empty action', effect: 'HTTP 201 with no steps' },
  { kind: 'WRONG_CONTRACT', label: 'Wrong contract', effect: 'HTTP 201, but the main step calls another address' },
];

export function faultLabel(fault: YieldProviderFault): string {
  const label = faultKinds.find((item) => item.kind === fault.kind)?.label ?? fault.kind;
  const delay = fault.delaySeconds ? ` ${fault.delaySeconds} s` : '';
  const calls = fault.remainingCalls ? `, ${fault.remainingCalls} ${fault.remainingCalls === 1 ? 'call' : 'calls'} left` : '';
  return `${label}${delay}${calls}`;
}

export const yieldTypes = [
  'vault',
  'lending',
  'staking',
  'liquid_staking',
  'restaking',
  'fixed_yield',
  'real_world_asset',
  'liquidity_pool',
  'concentrated_liquidity_pool',
];

/** The calls of an ERC-4626 vault: deposit(assets, receiver) and withdraw(assets, receiver, owner). */
export const erc4626Calls = {
  enter: { selector: '0x6e553f65', stepType: 'SUPPLY', calldataTemplate: '0x6e553f65{assets}{account}' },
  exit: { selector: '0xb460af94', stepType: 'WITHDRAW', calldataTemplate: '0xb460af94{assets}{account}{account}' },
};

export function hasErc4626Functions(contract?: SmartContract): boolean {
  return [erc4626Calls.enter, erc4626Calls.exit].every(({ selector }) => (
    contract?.functions.some((item) => item.selector === selector)
  ));
}
