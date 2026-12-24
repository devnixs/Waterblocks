---
id: STORY-027
title: Manage pools, share prices and contracts in the Admin UI
target_specs:
  - specs/01-routing-and-navigation.spec.md
  - specs/03-core-workflows.spec.md
  - specs/06-testing-and-qa.spec.md
  - specs/08-smart-contracts.spec.md
status: TODO
---

## Goal

- [ ] Let a tester simulate yield: change the share price and see a higher redemption amount.
- [ ] Let a tester simulate problems: pause a contract or fail a call.
- [ ] Let an operator simulate a manual withdrawal without making calldata.

## Scope

- [ ] Do STORY-026 first.
- [ ] Add the Admin API for pools, contracts, allowances and the redeem action.
- [ ] Add the Contracts page, its route, its nav link and its keyboard shortcut.
- [ ] Show contract calls and network records in the Transactions table and detail panel.
- [ ] Add a short README section: how to run yield investments against Waterblocks.

## Relevant Specs

- [ ] `specs/01-routing-and-navigation.spec.md` (`RTE-002`, `UI-SHELL-011`)
- [ ] `specs/03-core-workflows.spec.md` (`UI-TXN-012`)
- [ ] `specs/06-testing-and-qa.spec.md` (`TEST-036`, `TEST-037`)
- [ ] `specs/08-smart-contracts.spec.md` (`ADM-SC-001`, `ADM-SC-002`, `ADM-SC-003`, `ADM-SC-004`, `ADM-SC-005`, `UI-SC-001`, `UI-SC-002`, `UI-SC-003`, `UI-SC-004`, `UI-SC-005`)

## Acceptance Notes

- [ ] The new routes use the same protection as the other `/admin` routes. The calls that use a vault check that the vault belongs to the caller's workspace.
- [ ] All workspaces use the same catalog. Thus a share price change applies to the tests of all users of the environment. The Contracts page tells the user this.

## Playwright Test

- [ ] Add `e2e/tests/smart-contracts.spec.ts` for `TEST-037`.
- [ ] Run the targeted Playwright test and confirm that it passes.

## Back-End Integration Test

- [ ] Add `SmartContractAdminTests` for `TEST-036`.
- [ ] Run the full integration test project and confirm that it passes.

## E2E Regression

- [ ] Run the full end-to-end suite with `cd e2e && npm test` and confirm that it passes with no regressions.

## Workflow Validation

- [ ] Run `npm run generate:story-map`.
- [ ] Run `npm run validate:workflow`.

## Completion Rule

- [ ] This story is complete only when the referenced spec IDs have been checked `- [X]`, the Playwright coverage has been added and passes, the back-end integration coverage has been added and passes, the full end-to-end suite passes with no regressions, and workflow validation succeeds.
