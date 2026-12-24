---
id: STORY-026
title: Run yield contract calls against a contract catalog
target_specs:
  - specs/04-data-and-persistence.spec.md
  - specs/05-integrations.spec.md
  - specs/06-testing-and-qa.spec.md
  - specs/08-smart-contracts.spec.md
status: COMPLETE
---

## Goal

- [X] Run a complete yield subscription and a complete yield redemption on Waterblocks, with no on-chain money.
- [X] Add a new yield product with data only: no code change and no PR.

## Scope

- [X] Do STORY-025 first.
- [X] Add the catalog tables, the allowance table and the seed file `Waterblocks.Api/all_smart_contracts.json`.
- [X] Add the share tokens `STEAKUSDC_ETH_9L5X`, `STEAKUSDT_ETH_R95O` and `RETH` to `all_assets.json`.
- [X] Decode the calldata with the function rows of the catalog. Use `BigInteger` for base units. Do not add an Ethereum library.
- [X] Run `approve`, `DEPOSIT` and `REDEEM`, and store the network records.
- [X] Reuse `BalanceService` for the wallets, the fee and the reservations.

## Relevant Specs

- [X] `specs/04-data-and-persistence.spec.md` (`DATA-021`, `DATA-022`, `DATA-023`, `DATA-024`, `DATA-026`, `DATA-027`, `DATA-MIG-002`)
- [X] `specs/05-integrations.spec.md` (`INT-010`)
- [X] `specs/06-testing-and-qa.spec.md` (`TEST-032`, `TEST-033`, `TEST-034`, `TEST-035`)
- [X] `specs/08-smart-contracts.spec.md` (`SC-001`, `SC-002`, `SC-003`, `SC-004`, `SC-007`, `SC-008`, `SC-009`, `SC-010`, `SC-011`, `SC-012`, `SC-013`, `SC-014`, `SC-015`, `SC-016`, `SC-018`, `SC-019`, `SC-021`, `SC-022`, `SC-023`)

## Acceptance Notes

- [X] No table, column, code file or class name contains a protocol name or a product name.
- [ ] The validation library `@yieldxyz/shield` 1.2.5 accepts the functions of the seed, except `burn`. The yield provider does not use `burn`. The seed keeps it for a manual redemption by an operator. Compare the seed also with one real response of the yield provider for each product and each direction. Confirm the share token decimals and contract addresses in the Fireblocks asset list.
- [X] The ETH exit is a swap through an aggregator, and its calldata has a dynamic tuple. Thus `SC-007` needs argument paths with two indexes. The yield service also permits the exit contract `0x89c6340B1a1f4b25D36cd8B063D49045caF3f818`. It puts the swap call in a permit call. The seed does not have it, and a call to it fails with the reason for an unknown contract.
- [ ] A real yield provider reads the real chain. A Waterblocks address has no balance there. The provider can refuse to make the calldata, or it can calculate an amount with the real share price. The client can use a simulated provider, or can send `skipPrechecks` when the [Yield.xyz](https://docs.yield.xyz/skills/enter-position/SKILL) product accepts it. STORY-028 adds a provider simulator.

## Playwright Test

- [X] No screen changes in this story. STORY-027 adds the browser coverage.

## Back-End Integration Test

- [X] Add `SmartContractExecutionTests` for `TEST-032` to `TEST-035`. Send all calls through `POST /transactions` with calldata that the test builds.
- [X] Verify the seed rows of `DATA-026` and `DATA-027` through the calls of the tests.
- [X] Run the full integration test project and confirm that it passes.

## E2E Regression

- [X] Run the full end-to-end suite with `cd e2e && npm test` and confirm that it passes with no regressions.

## Workflow Validation

- [X] Run `npm run generate:story-map`.
- [X] Run `npm run validate:workflow`.

## Completion Rule

- [X] This story is complete only when the referenced spec IDs have been checked `- [X]`, the back-end integration coverage has been added and passes, the full end-to-end suite passes with no regressions, and workflow validation succeeds.
