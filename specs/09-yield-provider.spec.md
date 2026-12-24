---
area: yield-provider
owners:
  - backend
  - frontend
status: active
depends_on:
  - specs/02-auth-and-identity.spec.md
  - specs/03-core-workflows.spec.md
  - specs/04-data-and-persistence.spec.md
  - specs/08-smart-contracts.spec.md
---

## Purpose

Waterblocks simulates the part of the Yield.xyz Earn API that a yield investment needs. A yield service gets its products, share prices and unsigned transactions from Waterblocks, and then sends these transactions to the Fireblocks-compatible API of the same Waterblocks. Thus a complete investment runs with no real chain and no real money.

The simulator is a module of the Waterblocks API. It uses the pools, contracts, share prices, allowances and balances of `specs/08-smart-contracts.spec.md`. It has no copy of this data, so the two simulators always use the same share price.

Terms:

- **Product**: one yield of the provider, with a yield id. It uses one pool.
- **Action**: the reply to an enter call or an exit call. It has one or more steps.
- **Step**: one unsigned transaction that the client must send, in the order of `stepIndex`.

Out of scope: the manage, simulate, submit and transaction status calls, validators, KYC, cooldown periods, chains that are not EVM chains, and the Shield validation service.

## API Contract

- [X] YP-001: The simulator serves its calls below `/yield-provider`. The path after this prefix is the path of the Yield.xyz API, for example `/yield-provider/v1/yields`. A client changes only its base URL and its API key. The Fireblocks-compatible routes do not change. Source: `Waterblocks.Api/Controllers/YieldProvider/YieldProviderYieldsController.cs`, `Waterblocks.Api/Controllers/YieldProvider/YieldProviderActionsController.cs`. Confidence: high.
- [X] YP-002: The names, the JSON types and the HTTP status codes are those of the Yield.xyz API documentation. A field that the simulator returns has a real value or null. The simulator does not invent a value for data that it does not have. Source: `Waterblocks.Api/Dtos/YieldProvider/YieldProviderResponses.cs`, `Waterblocks.Api/Services/YieldProvider/YieldProviderMapper.cs`. Confidence: high.
- [X] YP-003: Each error reply has `statusCode`, `message`, `timestamp` and `path`. It does not use the Fireblocks error format. An HTTP 500 reply has a general message, with no exception text and no stack trace. The simulator ignores unknown request fields. Source: `Waterblocks.Api/Middleware/YieldProviderErrorMapperMiddleware.cs`. Confidence: high.

## Products

- [X] YP-004: GET /yield-provider/v1/yields returns `{items, total, offset, limit}` with the listed products, ordered by yield id. `limit` is 1 to 100 with default 20, and `offset` is 0 or more with default 0. The filters `yieldId`, `yieldIds`, `network` and `chainId` work together. `yieldIds` accepts repeated parameters and a comma-separated value. An incorrect `limit` or `offset` gets HTTP 400. Source: `Waterblocks.Api/Controllers/YieldProvider/YieldProviderYieldsController.cs`, `Waterblocks.Api/Services/YieldProvider/YieldProviderService.cs`. Confidence: high.
- [X] YP-005: GET /yield-provider/v1/yields/{yieldId} returns one product in the same format. An unknown or unlisted product gets HTTP 404. Source: `Waterblocks.Api/Services/YieldProvider/YieldProviderService.cs`. Confidence: high.
- [X] YP-006: A product has `id`, `network`, `chainId` (a string), `providerId`, `token`, `tokens`, `inputTokens` with one token, `outputToken`, `rewardRate`, `statistics.tvlUsd`, `status.enter`, `status.exit`, `metadata`, `mechanics.type`, `mechanics.gasFeeToken`, `state.pricePerShareState` and `executionContracts` with `enter` and `exit`. The tokens come from the assets of the pool. The symbol is the common token symbol, for example `USDT` for the asset `USDT_ERC20`. Source: `Waterblocks.Api/Services/YieldProvider/YieldProviderMapper.cs`. Confidence: high.
- [X] YP-007: `state.pricePerShareState.price` is the current share price of the pool, as a JSON number with all its digits. After a share price change (`ADM-SC-002`), the next call returns the new price. Source: `Waterblocks.Api/Services/YieldProvider/YieldProviderMapper.cs`. Confidence: high.
- [X] YP-008: `rewardRate` has `total`, `rateType` `APY` and one component with the same rate. The rate is a decimal fraction, for example 0.043 for 4.3%. The reward rate is only information. It does not change the share price. Source: `Waterblocks.Api/Services/YieldProvider/YieldProviderMapper.cs`. Confidence: high.

## Enter and Exit

- [X] YP-009: POST /yield-provider/v1/actions/enter and POST /yield-provider/v1/actions/exit take `yieldId`, `address` and `arguments`. `arguments.amount` is a decimal string above 0 in the unit of the underlying asset, for enter and for exit. It has no more decimals than the asset. The simulator also accepts `arguments.skipPrechecks`, `arguments.useMaxAmount` (exit only, replaces the amount and the share amount), `arguments.shareAmount` (exit only, a decimal string above 0 in the unit of the share asset, in place of `arguments.amount`; the two together get HTTP 400) and `arguments.inputToken` (enter only, must be the underlying asset, and `0x` is the native asset). Source: `Waterblocks.Api/Dtos/YieldProvider/YieldProviderRequests.cs`, `Waterblocks.Api/Services/YieldProvider/YieldActionService.cs`. Confidence: high.
- [X] YP-010: The reply has HTTP status 201 and an action with `id`, `intent` (`enter` or `exit`), `type`, `yieldId`, `address`, `amount`, `amountRaw`, `amountUsd` null, `transactions`, `executionPattern` `synchronous`, `rawArguments`, `createdAt`, `completedAt` null and `status` `CREATED`. The action id and the step ids are new UUIDs for each call. The call does not change a balance or an allowance, and Waterblocks does not store the action. Source: `Waterblocks.Api/Services/YieldProvider/YieldActionService.cs`. Confidence: high.
- [X] YP-011: Each step has `id`, `title`, `network`, `status` `WAITING_FOR_SIGNATURE` (or `SKIPPED`, see `YP-014`), `type`, `hash` null, `createdAt`, `broadcastedAt` null, `signedTransaction` null, `unsignedTransaction`, `stepIndex` from 0, and `gasEstimate`. `unsignedTransaction` and `gasEstimate` are JSON objects that are encoded as strings. Source: `Waterblocks.Api/Services/YieldProvider/YieldActionService.cs`. Confidence: high.
- [X] YP-012: `unsignedTransaction` has `from` (the address of the request), `to`, `data`, `nonce`, `gasLimit`, `maxFeePerGas`, `maxPriorityFeePerGas`, `chainId` and `type` 2, and `value` only when the step sends the native asset. `nonce`, `chainId` and `type` are numbers. The other fields are strings. `value` is the number of wei as a hexadecimal string with the prefix `0x`. A step that sends no native asset has no `value` field. Source: `Waterblocks.Api/Services/YieldProvider/YieldActionService.cs`. Confidence: high.
- [X] YP-013: The main step calls the contract of the product with its calldata template. The simulator replaces each placeholder with a 32-byte word: `{account}` is the address of the request, `{assets}` is the amount in base units of the underlying asset, `{shares}` is the related quantity of shares in base units (`SC-011`), and `{minAssets}` and `{minShares}` are 99.5% of the related quantity, rounded down, with a minimum of 1. When the underlying asset is the native asset, the main step of an enter action sends the amount as `value`. Source: `Waterblocks.Api/Services/YieldProvider/CallDataTemplate.cs`, `Waterblocks.Api/Services/YieldProvider/YieldActionService.cs`. Confidence: high.
- [X] YP-014: An approval step with type `APPROVAL` comes before the main step when the main step needs an allowance (`SC-012`). It approves the exact amount that the main step uses. When the current allowance of the vault is sufficient, the approval step has `status` `SKIPPED`: the client does not send it, and the prechecks do not count its network fee. Source: `Waterblocks.Api/Services/YieldProvider/YieldActionService.cs`. Confidence: high.
- [X] YP-015: For an exit, `{shares}` is never more than the share balance of the vault. With `useMaxAmount`, the action uses the full share balance. With `shareAmount`, the action uses that quantity of shares, and the `amount` of the action is the related quantity of the underlying asset, rounded down. Source: `Waterblocks.Api/Services/YieldProvider/YieldActionService.cs`. Confidence: high.
- [X] YP-016: Before it makes the action, the simulator finds the vault of the caller's workspace that has the address. When the address has no such vault, or when the vault balance is too low, the call gets HTTP 400 with a clear message. With `skipPrechecks` true, the simulator does not do these checks. An exit with `useMaxAmount` and no shares always gets HTTP 400. Source: `Waterblocks.Api/Services/YieldProvider/YieldActionService.cs`, `Waterblocks.Api/Services/YieldProvider/YieldVaultFinder.cs`. Confidence: high.
- [X] YP-017: An unknown or unlisted yield id gets HTTP 400. A product that is closed for the direction gets HTTP 412. An incorrect address, amount or argument gets HTTP 400 with the field name in `validation.message`. Source: `Waterblocks.Api/Services/YieldProvider/YieldActionService.cs`. Confidence: high.
- [X] YP-018: When the client sends all the steps of an action that are not `SKIPPED` in order to `POST /transactions`, the calls complete with no change to the calldata, if the share price, the balances and the allowances did not change. Source: `Waterblocks.Api/Services/YieldProvider/YieldActionService.cs`, `tests/backend/integration/YieldProviderTests.cs`. Confidence: high.

## Balances

- [X] YP-019: POST /yield-provider/v1/yields/{yieldId}/balances takes `address` and returns `{yieldId, balances}`. POST /yield-provider/v1/yields/balances takes 1 to 25 `queries` with `address`, `network` and an optional `yieldId`, and returns `{items, errors}`. A vault with shares has one balance with type `active`, `amount` and `amountRaw` in the underlying asset (rounded down), `shareAmount`, `shareAmountRaw`, `token`, `shareToken` and `isEarning` true. An address with no shares, or an address that is not in the caller's workspace, has an empty list. Source: `Waterblocks.Api/Services/YieldProvider/YieldProviderService.cs`. Confidence: high.

## Simulated Faults

- [X] YP-020: A tester can set one fault for a product in one workspace. The fault applies to enter and exit calls of that workspace only:

  | Kind | Effect |
  | --- | --- |
  | `RATE_LIMITED` | HTTP 429 with a `retry-after` header |
  | `SERVER_ERROR` | HTTP 500 |
  | `SLOW` | a correct reply after 1 to 60 seconds |
  | `EMPTY_ACTION` | HTTP 201 with no steps |
  | `WRONG_CONTRACT` | HTTP 201, but `to` of the main step is another address, so that Shield must refuse the step |

- [X] YP-021: A fault can have a number of calls. It stops after that number of calls. A fault with no number stays until the tester removes it. Source: `Waterblocks.Api/Services/YieldProvider/YieldProviderFaultService.cs`. Confidence: high.

## Admin API

- [X] ADM-YP-001: GET /admin/yield-products lists all the products with their pool, status, reward rate, calls and the fault of the caller's workspace. POST /admin/yield-products adds a product. PUT /admin/yield-products/{yieldId} replaces all its data except the yield id and the pool. DELETE /admin/yield-products/{yieldId} removes it. Source: `Waterblocks.Api/Controllers/Admin/AdminYieldProductsController.cs`, `Waterblocks.Api/Services/YieldProvider/YieldProductCatalog.cs`. Confidence: high.
- [X] ADM-YP-002: Invalid data gets HTTP 400 with one of these codes: `INVALID_YIELD_ID`, `DUPLICATE_YIELD_ID`, `INVALID_REWARD_RATE`, `INVALID_CALLDATA_TEMPLATE`, `INVALID_STEP_TYPE`, `INVALID_CONTRACT_FUNCTION`. A yield id has 1 to 200 letters, digits, `-`, `_` or `+`. A template has a selector that its contract has in the catalog, whole 32-byte words and known placeholders only. The contract must use the pool of the product, and the action of its function must agree with the direction. An unknown pool, contract or product gets `POOL_NOT_FOUND`, `CONTRACT_NOT_FOUND` or `YIELD_PRODUCT_NOT_FOUND`. Source: `Waterblocks.Api/Services/YieldProvider/YieldProductRules.cs`, `Waterblocks.Api/Services/YieldProvider/YieldProductCallBinding.cs`. Confidence: high.
- [X] ADM-YP-003: PUT /admin/yield-products/{yieldId}/fault sets the fault of the caller's workspace, and DELETE /admin/yield-products/{yieldId}/fault removes it. An incorrect kind, delay or number of calls gets `INVALID_FAULT`. Source: `Waterblocks.Api/Controllers/Admin/AdminYieldProductsController.cs`, `Waterblocks.Api/Services/YieldProvider/YieldProviderFaultService.cs`. Confidence: high.

## Admin UI

- [X] UI-YP-001: The Contracts page has a `Yield products` section with yield id, name, pool, share price, reward rate, `Enter`, `Exit`, `Listed` and the fault. A tester can open or close each direction, list or remove a product from the list, and change the reward rate. Source: `waterblocks-admin/src/pages/contracts/YieldProductsSection.tsx`, `waterblocks-admin/src/pages/contracts/RewardRateDialog.tsx`. Confidence: high.
- [X] UI-YP-002: `Set fault` opens a dialog with the kind, the delay for `SLOW` and the number of calls. The page shows a clear label on a product that has a fault, and a `Remove fault` button. Source: `waterblocks-admin/src/pages/contracts/YieldFaultDialog.tsx`, `waterblocks-admin/src/pages/contracts/YieldProductsSection.tsx`. Confidence: high.
- [X] UI-YP-003: `Add product` opens a dialog with the pool, the yield id, the texts, and the contract, step type and calldata template for each direction. For a contract that has the ERC-4626 functions, a button fills the two templates. Source: `waterblocks-admin/src/pages/contracts/YieldProductDialog.tsx`. Confidence: high.
