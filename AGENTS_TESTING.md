# AGENTS_TESTING.md

Date: 2026-01-11

Work summary:
- Added tests directory scaffolding under `tests/` with placeholder files.

Files touched:
- `tests/backend/unit/.gitkeep`
- `tests/backend/integration/.gitkeep`
- `tests/frontend/unit/.gitkeep`
- `tests/frontend/e2e/.gitkeep`

Date: 2026-11-19

Work summary (STORY-021):
- Added integration tests for exchange accounts, collateral transfers, the collateral mirror and `Idempotency-Key`.
- `FakeExchangeSimulator` is the test double of an exchange simulator. `FakeSimulatorNetwork` routes each simulator URL to its fake, and `OffExchangeTestBase` installs it as the primary handler of the typed HTTP client of `ExchangeSimulatorClient`.
- `CapturingLogSink` lets tests search the API logs for credentials.
- Added `e2e/fake-exchange-simulator.mjs` as a Playwright web server, so that browser tests need no real simulator. The API server entry receives its URL.
- Added `e2e/tests/off-exchange.spec.ts`.

Files touched:
- `tests/backend/integration/OffExchangeAccountTests.cs`
- `tests/backend/integration/OffExchangeCollateralTests.cs`
- `tests/backend/integration/OffExchangeMirrorTests.cs`
- `tests/backend/integration/OffExchangeIdempotencyTests.cs`
- `tests/backend/integration/Infrastructure/`
- `e2e/fake-exchange-simulator.mjs`, `e2e/playwright.config.ts`, `e2e/tests/off-exchange.spec.ts`

Work summary (STORY-022):
- Added integration tests for the one-account rule with Gate.io, one connection for each simulator account in all workspaces, and parallel creates in one workspace.
- The paging test now uses other exchange types for its extra accounts.
- The e2e connect test checks the one-account text on the Exchanges page.

Files touched:
- `tests/backend/integration/OffExchangeAccountTests.cs`
- `e2e/tests/off-exchange.spec.ts`

Work summary (STORY-023):
- Added `ExchangeCatalogTests`. They onboard exchanges through the admin API only: a new `DERIBIT` exchange and the seeded `BYBIT_V2` connect, get their own mirror events, use their own currencies and rules, and need no code. They also check the catalog validation and the seeded Gate.io facts.
- Added credentials tests: a real RSA public key, `POST /exchange_accounts` with `key` and `creds`, refused creds (not decryptable, other tenant, other key, wrong secret) and no plain secret on the admin calls.
- `FakeExchangeSimulator` checks the HMAC key proof and refuses a body that holds a secret. `OffExchangeTestBase.EncryptCredsAsync` encrypts creds in the Fireblocks way.
- Added tests for the Gate.io currencies: a `USDT_ERC20` add reaches the fake simulator as `USDT`, and its `USDT` balance shows on `USDT_ERC20`.
- The e2e tests use `e2e/fake-exchange-simulator.mjs`. A new e2e test adds an exchange on the Supported exchanges page, connects an account to it and moves collateral. `E2E_SIMULATOR_URL_FOR_API` gives the fake simulator address as the API sees it.

Files touched:
- `tests/backend/integration/ExchangeCatalogTests.cs`
- `tests/backend/integration/Infrastructure/FakeExchangeSimulator.cs`, `OffExchangeTestBase.cs`
- `tests/backend/integration/OffExchangeAccountTests.cs`, `OffExchangeCollateralTests.cs`, `OffExchangeMirrorTests.cs`
- `e2e/fake-exchange-simulator.mjs`, `e2e/playwright.config.ts`, `e2e/tests/off-exchange.spec.ts`

Work summary (STORY-024):
- Added `Remove_Pays_The_First_Address_Of_The_Vault_Address_List`. The vault wallet has a permanent address with no index and two deposit addresses that are saved out of index order. The removal must pay the first address of `addresses_paginated`.

Files touched:
- `tests/backend/integration/OffExchangeCollateralTests.cs`

Date: 2026-12-24

Work summary (STORY-025):
- Added `ContractCallTransactionTests` for the request, the reads, the reservations, the refused drop and code `1439`. No earlier test expected code `404` for an unknown external id.

Files touched:
- `tests/backend/integration/ContractCallTransactionTests.cs`
- `tests/backend/integration/Infrastructure/SmartContractTestBase.cs`

Work summary (STORY-026):
- Added `SmartContractExecutionTests`. The tests build the calldata word by word and send it to `POST /transactions`. They cover the two complete sequences, rounding with 6 and 18 decimals, allowances, each failure reason, parallel completions, and the seed selectors against the hash of their signatures.

Files touched:
- `tests/backend/integration/SmartContractExecutionTests.cs`

Work summary (STORY-027):
- Added `SmartContractAdminTests` for the seed after a restart and for the Admin API.
- Added `e2e/tests/smart-contracts.spec.ts`. It restores the share price that it changes, because all workspaces use the same catalog.

Files touched:
- `tests/backend/integration/SmartContractAdminTests.cs`
- `e2e/tests/smart-contracts.spec.ts`

Work summary (STORY-028):
- Added `YieldProviderTests` and `YieldProductAdminTests`. The tests send the returned steps to `POST /transactions` and change only `value`, from hexadecimal wei to ETH. They do not send a `SKIPPED` step.
- The expected calldata in `YieldProviderTests` was made separately from the application code, and `@yieldxyz/shield` 1.2.5 accepted it. It also accepted the live steps, and refused a wrong receiver and the `WRONG_CONTRACT` fault. The repository does not install this package.
- `e2e/tests/smart-contracts.spec.ts` closes a product, sets a fault and adds a product. It restores the seeded product.

Files touched:
- `tests/backend/integration/YieldProviderTests.cs`, `YieldProductAdminTests.cs`
- `tests/backend/integration/Infrastructure/YieldProviderTestBase.cs`
- `e2e/tests/smart-contracts.spec.ts`
