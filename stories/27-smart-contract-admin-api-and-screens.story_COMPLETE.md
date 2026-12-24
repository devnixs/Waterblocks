---
id: STORY-027
title: Manage pools, share prices and contracts in the Admin UI
target_specs:
  - specs/01-routing-and-navigation.spec.md
  - specs/03-core-workflows.spec.md
  - specs/06-testing-and-qa.spec.md
  - specs/08-smart-contracts.spec.md
status: COMPLETE
---

## Goal

- [X] Let a tester simulate yield: change the share price and see a higher redemption amount.
- [X] Let a tester simulate problems: pause a contract or fail a call.
- [X] Let an operator simulate a manual withdrawal without making calldata.

## Scope

- [X] Do STORY-026 first.
- [X] Add the Admin API for pools, contracts, allowances and the redeem action.
- [X] Add the Contracts page, its route, its nav link and its keyboard shortcut.
- [X] Show contract calls and network records in the Transactions table and detail panel.
- [X] Add a short README section: how to run yield investments against Waterblocks.

## Relevant Specs

- [X] `specs/01-routing-and-navigation.spec.md` (`RTE-002`, `UI-SHELL-011`)
- [X] `specs/03-core-workflows.spec.md` (`UI-TXN-012`)
- [X] `specs/06-testing-and-qa.spec.md` (`TEST-036`, `TEST-037`)
- [X] `specs/08-smart-contracts.spec.md` (`ADM-SC-001`, `ADM-SC-002`, `ADM-SC-003`, `ADM-SC-004`, `ADM-SC-005`, `UI-SC-001`, `UI-SC-002`, `UI-SC-003`, `UI-SC-004`, `UI-SC-005`)

## Acceptance Notes

- [X] The new routes use the same protection as the other `/admin` routes. The calls that use a vault check that the vault belongs to the caller's workspace.
- [X] All workspaces use the same catalog. Thus a share price change applies to the tests of all users of the environment. The Contracts page tells the user this.

## Playwright Test

- [X] Add `e2e/tests/smart-contracts.spec.ts` for `TEST-037`.
- [X] Run the targeted Playwright test and confirm that it passes.

## Back-End Integration Test

- [X] Add `SmartContractAdminTests` for `TEST-036`.
- [X] Run the full integration test project and confirm that it passes.

## E2E Regression

- [X] Run the full end-to-end suite with `cd e2e && npm test` and confirm that it passes with no regressions.

## Workflow Validation

- [X] Run `npm run generate:story-map`.
- [X] Run `npm run validate:workflow`.

## Completion Rule

- [X] This story is complete only when the referenced spec IDs have been checked `- [X]`, the Playwright coverage has been added and passes, the back-end integration coverage has been added and passes, the full end-to-end suite passes with no regressions, and workflow validation succeeds.
