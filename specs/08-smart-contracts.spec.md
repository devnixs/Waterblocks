---
area: smart-contracts
owners:
  - backend
  - frontend
status: active
depends_on:
  - specs/00-foundations.spec.md
  - specs/03-core-workflows.spec.md
  - specs/04-data-and-persistence.spec.md
  - specs/05-integrations.spec.md
---

## Purpose

Waterblocks simulates the EVM contract calls that a yield investment needs: approve a token, deposit an asset for a share token, and redeem a share token for an asset. A client sends the same `CONTRACT_CALL` transaction to Waterblocks and to Fireblocks. Waterblocks has no EVM. It reads the function and the amount from the calldata, then moves balances in the database.

Terms:

- **Pool**: one investment product. It has an underlying asset, a share asset and a share price.
- **Contract**: one address on one chain that accepts calls for a pool.
- **Contract function**: one function of a contract, and the rule that gives its action and its amount.
- **Share price**: the quantity of the underlying asset that one share gives.
- **Base unit**: the smallest unit of an asset, for example 0.000001 `USDC`.

Out of scope: a real EVM, Solana `PROGRAM_CALL`, native staking and its delays, swaps between assets that are not in the same pool, protocol fees, slippage limits, and pool liquidity limits.

## Contract Catalog

- [X] SC-001: A pool has an id, a name, an underlying asset, a share asset and a share price. The share price is a decimal above 0 with a maximum of 18 decimal places. The two assets are different and have the same native asset. All workspaces use the same catalog. Source: `Waterblocks.Api/Services/SmartContracts/SmartContractCatalog.cs`. Confidence: high.
- [X] SC-002: A contract has an id, a name, a native asset, an address, a pool, a paused flag and one or more functions. The native asset and the address together are unique. The address comparison ignores case. More than one contract can use the same pool, and then they use the same share price. Source: `Waterblocks.Api/Services/SmartContracts/SmartContractCatalog.cs`. Confidence: high.
- [X] SC-003: A contract function has a selector (`0x` and 8 hexadecimal characters), a signature that is only a label, an action (`DEPOSIT` or `REDEEM`), an amount source (`VALUE` or `ARGUMENT`), an amount argument path, an amount unit (`ASSET` or `SHARE`), an optional receiver argument path and an optional owner argument path (`SC-007`). The selector is unique in its contract. `VALUE` is the `amount` of the transaction. It is valid only for a `DEPOSIT` in `ASSET` units into a pool with a native underlying asset. Source: `Waterblocks.Api/Services/SmartContracts/SmartContractFunctionRules.cs`. Confidence: high.
- [X] SC-004: Pools, contracts and functions are data. A tester can add a new product with the Admin API or the Admin UI, and no code change is necessary. Protocol names and product names occur only in catalog data, seed files and tests. Source: `Waterblocks.Api/Services/SmartContracts/SmartContractCatalog.cs`. Confidence: high.

## Execution

- [X] SC-005: A contract call runs when its transaction goes to `COMPLETED`. The auto-transition job, the admin complete action and an admin create that completes immediately all use the same code. The balance changes, the allowance changes, the network records and the state change are in one database transaction. Source: `Waterblocks.Api/Services/TransactionStateService.cs`, `Waterblocks.Api/Services/DatabaseTransactionRunner.cs`. Confidence: high.
- [X] SC-006: A contract call runs one time only. When two requests complete the same transaction at the same time, the balances change one time. Source: `Waterblocks.Api/Services/TransactionStateService.cs`, `Waterblocks.Api/Services/DatabaseTransactionRunner.cs`. Confidence: high.
- [X] SC-007: Waterblocks reads the selector from the first 4 bytes of the calldata. Argument `n` is the 32-byte word that starts at byte `4 + 32 * n`, and `n` starts at 0. An argument path is one index, for example `0`, or two indexes with a dot, for example `5.4`. With two indexes, the first word is the ABI offset of a dynamic tuple, and the second index is the word in that tuple. Thus path `5.4` reads word 4 of the tuple at the offset in argument 5. An offset outside the calldata is an argument that is missing (`SC-018`). Waterblocks ignores all the other bytes. Source: `Waterblocks.Api/Services/SmartContracts/CallData.cs`. Confidence: high.
- [X] SC-008: `approve(address,uint256)` (`0x095ea7b3`) works on the contract address of every active asset that has one, on the chain of the transaction. No catalog entry is necessary. It sets the allowance of the source vault for that asset and that spender. It replaces the previous allowance, and an amount of 0 removes it. It moves no asset. Source: `Waterblocks.Api/Services/SmartContracts/ContractCallExecutor.cs`. Confidence: high.
- [X] SC-009: A `DEPOSIT` debits the underlying asset of the source vault and credits the share asset to the same vault. Source: `Waterblocks.Api/Services/SmartContracts/ContractCallExecutor.cs`. Confidence: high.
- [X] SC-010: A `REDEEM` debits the share asset of the source vault and credits the underlying asset to the same vault. The pool always has sufficient liquidity. Source: `Waterblocks.Api/Services/SmartContracts/ContractCallExecutor.cs`. Confidence: high.
- [X] SC-011: Conversions use the share price at the time of execution, the decimals of the two assets, and integer base units. No conversion uses floating-point numbers. Rounding is always in favor of the pool, as in ERC-4626:

  | Action | Amount unit | Calculated amount | Rounding |
  | --- | --- | --- | --- |
  | `DEPOSIT` | `ASSET` | shares to credit | down |
  | `DEPOSIT` | `SHARE` | assets to debit | up |
  | `REDEEM` | `SHARE` | assets to credit | down |
  | `REDEEM` | `ASSET` | shares to debit | up |

- [X] SC-012: A contract that takes a token from the vault needs an allowance for its address. This applies to the underlying token of a `DEPOSIT`, and to the share token of a `REDEEM`. Two cases need no allowance: a native asset that the transaction sends as `amount`, and a share token whose contract address is the called contract. The call decreases the allowance by the debited amount. An allowance of the maximum `uint256` value does not decrease. Source: `Waterblocks.Api/Services/SmartContracts/ContractCallRules.cs`, `Waterblocks.Api/Services/SmartContracts/TokenAllowanceService.cs`. Confidence: high.
- [X] SC-013: When a function has a receiver argument or an owner argument, its address must be the address of the source vault on that chain. If it is not, the call fails. Source: `Waterblocks.Api/Services/SmartContracts/ContractCallExecutor.cs`. Confidence: high.
- [X] SC-014: When the vault has no wallet for the asset to credit, Waterblocks creates the wallet. The new wallet uses the address that the vault already has on that chain. Source: `Waterblocks.Api/Services/BalanceService.cs`. Confidence: high.
- [X] SC-015: A successful call debits the network fee from the native asset of the source vault. It debits the `amount` of the transaction one time only. Source: `Waterblocks.Api/Services/BalanceService.cs`. Confidence: high.
- [X] SC-016: A change of the share price applies to later calls. It does not change share balances or completed transactions. When the share price increases, the same quantity of shares gives more of the underlying asset. This simulates yield. Source: `Waterblocks.Api/Services/SmartContracts/SharePriceConverter.cs`. Confidence: high.

## Failed Calls

- [X] SC-017: When a call cannot run, the transaction goes to `FAILED` instead of `COMPLETED`. It moves no asset, changes no allowance, creates no wallet, and releases the reserved amount and the reserved fee. Its network records stay empty. Waterblocks does not charge the fee of a failed call. Source: `Waterblocks.Api/Services/TransactionStateService.cs`, `Waterblocks.Api/Services/SmartContracts/ContractCallExecutor.cs`. Confidence: high.
- [X] SC-018: The sub-status is `INVALID_CONTRACT_CALL_DATA` when the calldata is too short for an argument that Waterblocks must read, or when an address argument is not a valid address word. In all other cases of `SC-019` it is `SMART_CONTRACT_EXECUTION_FAILED`. Source: `Waterblocks.Api/Services/SmartContracts/ContractCallExecutor.cs`. Confidence: high.
- [X] SC-019: The failure reason tells the tester what to correct. There is one clear reason for each case: unknown contract address, unknown function selector (the reason contains the selector), paused contract, allowance too low (the reason contains the necessary amount, the allowance and the spender), token balance too low, wrong receiver, wrong owner, an amount of 0, a calculated amount of 0, a result that is too large to store, and an `amount` above 0 for a function that does not use `VALUE`. Source: `Waterblocks.Api/Services/SmartContracts/ContractCallExecutor.cs`. Confidence: high.
- [X] SC-020: A failed call affects only its own transaction. The auto-transition job continues with the other transactions in the same pass. Source: `Waterblocks.Api/Services/AutoTransitionService.cs`. Confidence: high.

## Network Records

- [X] SC-021: A completed `DEPOSIT` or `REDEEM` has two network records. The first record is the asset that left the vault: `source` is the vault account (type `VAULT_ACCOUNT`, its id and its name), and `destination` has type `CONTRACT` and an empty id. The second record is the asset that the vault received: `source` has type `CONTRACT` and an empty id, and `destination` is the vault account. Source: `Waterblocks.Api/Services/SmartContracts/ContractCallExecutor.cs`. Confidence: high.
- [X] SC-022: Each network record has the `assetId`, the `netAmount` as a decimal string in the unit of the asset, the `txHash` of the transaction, `sourceAddress`, `destinationAddress`, `isDropped` `false`, and its `index`. The network fee is only on the transaction. The `networkFee` of each record is `0`. Source: `Waterblocks.Api/Services/TransactionViewService.cs`, `Waterblocks.Api/Models/TransactionNetworkRecord.cs`. Confidence: high.
- [X] SC-023: Network records are empty before `COMPLETED`, for a completed `approve` call, and for each `TRANSFER`. After completion, a share price change does not change the stored records. Source: `Waterblocks.Api/Services/TransactionViewService.cs`, `Waterblocks.Api/Models/TransactionNetworkRecord.cs`. Confidence: high.

## Admin API

- [X] ADM-SC-001: GET /admin/smart-contracts/pools lists the pools, ordered by name. Each pool has its assets, its share price and its contracts with their functions. The call needs no `X-Workspace-Id` header. Source: `Waterblocks.Api/Controllers/Admin/AdminSmartContractsController.cs`, `Waterblocks.Api/Services/SmartContracts/SmartContractCatalog.cs`. Confidence: high.
- [X] ADM-SC-002: POST /admin/smart-contracts/pools adds a pool. PUT /admin/smart-contracts/pools/{id} replaces its name and its share price. The assets of a pool cannot change after creation (`POOL_ASSETS_READ_ONLY`). Invalid data gets HTTP 400 with one of these codes: `INVALID_POOL_NAME`, `INVALID_SHARE_PRICE`, `INVALID_POOL_ASSETS`. An unknown asset gets `ASSET_NOT_FOUND`, and an unknown pool gets `POOL_NOT_FOUND`. Source: `Waterblocks.Api/Controllers/Admin/AdminSmartContractsController.cs`, `Waterblocks.Api/Services/SmartContracts/SmartContractCatalog.cs`. Confidence: high.
- [X] ADM-SC-003: POST /admin/smart-contracts/contracts adds a contract with its functions. PUT /admin/smart-contracts/contracts/{id} replaces its name, its paused flag and its functions. DELETE /admin/smart-contracts/contracts/{id} removes it, and completed transactions do not change. The native asset of the contract is the native asset of its pool. The codes for invalid data are `INVALID_CONTRACT_NAME`, `INVALID_CONTRACT_ADDRESS`, `DUPLICATE_CONTRACT_ADDRESS`, `INVALID_CONTRACT_FUNCTION` and `CONTRACT_NOT_FOUND`. Source: `Waterblocks.Api/Controllers/Admin/AdminSmartContractsController.cs`, `Waterblocks.Api/Services/SmartContracts/SmartContractCatalog.cs`. Confidence: high.
- [X] ADM-SC-004: POST /admin/smart-contracts/contracts/{id}/redeem takes `{vaultAccountId, functionSelector, amount, externalTxId, initiatedBy}` and creates a `CONTRACT_CALL` transaction for a vault of the caller's workspace. The server makes the calldata: the amount, the receiver and the owner go in their argument positions, and each other argument is 0. The transaction then follows the same rules as a call from `POST /transactions`. This lets an operator simulate a manual withdrawal. A function with another action, or with an argument path of two indexes, gets `INVALID_CONTRACT_FUNCTION`. Source: `Waterblocks.Api/Services/SmartContracts/SmartContractVaultService.cs`. Confidence: high.
- [X] ADM-SC-005: GET /admin/smart-contracts/allowances?vaultAccountId={id} lists the allowances of one vault of the caller's workspace: asset, spender address, contract name when the catalog has it, amount in the unit of the asset, and an unlimited flag. A vault of another workspace gets `VAULT_NOT_FOUND`. Source: `Waterblocks.Api/Services/SmartContracts/SmartContractVaultService.cs`. Confidence: high.

## Admin UI

- [X] UI-SC-001: The Contracts page lists the pools with name, underlying asset, share asset, share price and contracts. A short text tells the user that all workspaces use the same catalog. An empty catalog shows a short text and an `Add pool` button. Source: `waterblocks-admin/src/pages/ContractsPage.tsx`. Confidence: high.
- [X] UI-SC-002: `Edit share price` changes the share price of a pool from the list. The page shows the new price after the save, and shows the error of the Admin API when the save fails. Source: `waterblocks-admin/src/pages/contracts/SharePriceDialog.tsx`. Confidence: high.
- [X] UI-SC-003: `Add pool`, `Add contract` and `Edit contract` open dialogs that save through `ADM-SC-002` and `ADM-SC-003`. The contract dialog has a table of functions and a button `Add ERC-4626 functions` that fills the four functions of `DATA-026`. `Pause` and `Resume` change the paused flag. `Delete` asks for confirmation. Source: `waterblocks-admin/src/pages/contracts/PoolDialog.tsx`, `waterblocks-admin/src/pages/contracts/ContractDialog.tsx`. Confidence: high.
- [X] UI-SC-004: `Redeem` on a contract opens a dialog with a vault select, a function select, the available share balance and an amount. It creates the transaction through `ADM-SC-004`, sends the current user email as `initiatedBy`, and links to `/transactions/<id>`. Source: `waterblocks-admin/src/pages/contracts/RedeemDialog.tsx`. Confidence: high.
- [X] UI-SC-005: The Contracts page uses the existing theme variables and component classes. It adds no UI library, font or color value. Source: `waterblocks-admin/src/pages/ContractsPage.tsx`. Confidence: high.
