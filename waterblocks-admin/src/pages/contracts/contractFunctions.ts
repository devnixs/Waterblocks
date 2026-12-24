import type { SmartContractFunction, SmartContractPool } from '../../types/admin';

/** The four standard functions of an ERC-4626 vault. */
export const erc4626Functions: SmartContractFunction[] = [
  {
    selector: '0x6e553f65',
    signature: 'deposit(uint256,address)',
    action: 'DEPOSIT',
    amountSource: 'ARGUMENT',
    amountArgumentPath: '0',
    amountUnit: 'ASSET',
    receiverArgumentPath: '1',
  },
  {
    selector: '0x94bf804d',
    signature: 'mint(uint256,address)',
    action: 'DEPOSIT',
    amountSource: 'ARGUMENT',
    amountArgumentPath: '0',
    amountUnit: 'SHARE',
    receiverArgumentPath: '1',
  },
  {
    selector: '0xb460af94',
    signature: 'withdraw(uint256,address,address)',
    action: 'REDEEM',
    amountSource: 'ARGUMENT',
    amountArgumentPath: '0',
    amountUnit: 'ASSET',
    receiverArgumentPath: '1',
    ownerArgumentPath: '2',
  },
  {
    selector: '0xba087652',
    signature: 'redeem(uint256,address,address)',
    action: 'REDEEM',
    amountSource: 'ARGUMENT',
    amountArgumentPath: '0',
    amountUnit: 'SHARE',
    receiverArgumentPath: '1',
    ownerArgumentPath: '2',
  },
];

export const emptyFunction: SmartContractFunction = {
  selector: '',
  action: 'DEPOSIT',
  amountSource: 'ARGUMENT',
  amountArgumentPath: '0',
  amountUnit: 'ASSET',
};

export function functionLabel(item: SmartContractFunction): string {
  return item.signature || item.selector;
}

export function amountAssetId(pool: SmartContractPool, item: SmartContractFunction): string {
  return item.amountUnit === 'SHARE' ? pool.shareAssetId : pool.underlyingAssetId;
}

/** The server cannot make calldata for a function that reads a value from a tuple, for example path 5.4. */
export function canRedeemWith(item: SmartContractFunction): boolean {
  return item.action === 'REDEEM' &&
    ![item.amountArgumentPath, item.receiverArgumentPath, item.ownerArgumentPath].some((path) => path?.includes('.'));
}
