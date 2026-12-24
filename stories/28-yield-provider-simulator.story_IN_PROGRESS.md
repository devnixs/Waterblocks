---
id: STORY-028
title: Simulate the Yield.xyz API on the contract catalog
target_specs:
  - specs/02-auth-and-identity.spec.md
  - specs/04-data-and-persistence.spec.md
  - specs/06-testing-and-qa.spec.md
  - specs/09-yield-provider.spec.md
status: IN_PROGRESS
---

## Goal

- [X] Run a complete yield investment with no call to Yield.xyz and no call to Fireblocks.
- [X] Let a tester simulate problems of the yield provider: a closed product, an error, a slow reply and an incorrect transaction.

## Scope

- [X] Do STORY-026 and STORY-027 first.
- [X] Add the product table, the fault table, the migration and the seed file `Waterblocks.Api/all_yield_products.json`.
- [X] Add the product, enter, exit and balance calls below `/yield-provider/v1`, in their own controllers and services.
- [X] Add authentication and an error mapper for this prefix. Do not change the Fireblocks error format.
- [X] Make the calldata from the templates. Do not add an Ethereum library.
- [X] Add the Admin API, and the `Yield products` section on the Contracts page.
- [X] Extend the README section of STORY-027: how to set the base URL (`<Waterblocks URL>/yield-provider/`) and the API key (the API key of the workspace) in the yield service.

## Relevant Specs

- [X] `specs/02-auth-and-identity.spec.md` (`AUTH-003`)
- [X] `specs/04-data-and-persistence.spec.md` (`DATA-028`, `DATA-029`, `DATA-030`, `DATA-MIG-003`)
- [X] `specs/06-testing-and-qa.spec.md` (`TEST-038`, `TEST-039`, `TEST-040`, `TEST-041`, `TEST-042`)
- [X] `specs/09-yield-provider.spec.md` (`YP-001`, `YP-002`, `YP-003`, `YP-004`, `YP-005`, `YP-006`, `YP-007`, `YP-008`, `YP-009`, `YP-010`, `YP-011`, `YP-012`, `YP-013`, `YP-014`, `YP-015`, `YP-016`, `YP-017`, `YP-018`, `YP-019`, `YP-020`, `YP-021`, `ADM-YP-001`, `ADM-YP-002`, `ADM-YP-003`, `UI-YP-001`, `UI-YP-002`, `UI-YP-003`)

## Acceptance Notes

- [X] The reference for names and types is the Yield.xyz documentation: [Get yields](https://docs.yield.xyz/api-reference/YieldsController_getYields), [Enter a yield](https://docs.yield.xyz/api-reference/ActionsController_enterYield), [Exit a yield](https://docs.yield.xyz/api-reference/ActionsController_exitYield), [Get balances](https://docs.yield.xyz/api-reference/YieldsController_getYieldBalances) and [Errors](https://docs.yield.xyz/api-reference/errors-retries).
- [X] The code, table and class names do not contain `Yield.xyz` or a product name. They use `YieldProvider` and `YieldProduct`.
- [ ] Record one real enter response and one real exit response for each product before you complete the story. Confirm these points, because the documentation does not state them:
  - the unit of `amount` for an exit of the ETH product
  - the function of a vault exit (`withdraw` or `redeem`)
  - the action `type`
  - the format of `value` and of the gas fields
  - the message of a call with a balance that is too low
- [X] The public documentation settles two of these points: `value` is hexadecimal and only in a step that sends the native asset, and the gas fields are hexadecimal ([EVM signing](https://docs.yield.xyz/guides/transaction-signing/evm)). The action types are `STAKE` and `UNSTAKE`. It suggests `redeem` for a vault exit, but does not prove it. A real response must still confirm all the points.
- [ ] When a real response is different, change the seed or the spec item first, and then the code.
- [X] `@yieldxyz/shield` 1.2.5 accepted the calldata of the four templates of `DATA-030` and the approvals, and refused a wrong receiver. Do this check again when the yield service uses a new version of Shield. A new product must also be in the Shield registry, otherwise the yield service refuses it.
- [X] A client must use a base URL that ends with `/`, and relative paths. A path that starts with `/` removes the prefix in some HTTP clients, for example the .NET `HttpClient`.

## Playwright Test

- [X] Extend `e2e/tests/smart-contracts.spec.ts` for `TEST-042`.
- [X] Run the targeted Playwright test and confirm that it passes.

## Back-End Integration Test

- [X] Add `YieldProviderTests` for `TEST-038` to `TEST-041`, and `YieldProductAdminTests` for `TEST-042`.
- [X] Run the full integration test project and confirm that it passes.

## E2E Regression

- [X] Run the full end-to-end suite with `cd e2e && npm test` and confirm that it passes with no regressions.

## Workflow Validation

- [X] Run `npm run generate:story-map`.
- [X] Run `npm run validate:workflow`.

## Completion Rule

- [ ] This story is complete only when the referenced spec IDs have been checked `- [X]`, the Playwright coverage has been added and passes, the back-end integration coverage has been added and passes, the full end-to-end suite passes with no regressions, and workflow validation succeeds.
