---
id: STORY-025
title: Accept contract call transactions with the Fireblocks contract
target_specs:
  - specs/03-core-workflows.spec.md
  - specs/04-data-and-persistence.spec.md
  - specs/05-integrations.spec.md
  - specs/06-testing-and-qa.spec.md
  - specs/08-smart-contracts.spec.md
status: COMPLETE
---

## Goal

- [X] Let a client send the same `CONTRACT_CALL` request to Waterblocks and to Fireblocks.
- [X] Give each contract call a correct life cycle: reserve, read, complete, fail and cancel.

## Scope

- [X] Accept an `amount` of 0 for a `CONTRACT_CALL`. Today `TransactionFactory.ParseRequestedAmount` refuses it.
- [X] Validate and store `extraParameters.contractCallData`, and return it in all reads.
- [X] Add one shared service that runs a contract call at completion. The auto-transition job, the admin complete action and an admin create that completes immediately use it. Today `AutoTransitionService` completes a transaction with its own code.
- [X] Lock the transaction row at completion, as `CollateralTransactionRunner` does, so that a call runs one time.
- [X] In this story the catalog does not exist. Each call that completes goes to `FAILED` with the reason for an unknown contract. STORY-026 adds the execution.
- [X] Isolate the errors of each transaction in the auto-transition job.
- [X] Return Fireblocks code `1439` when an external id is not found.
- [X] Refuse a drop of a contract call.
- [X] Update `Fireblocks.swagger.yml`.

## Relevant Specs

- [X] `specs/03-core-workflows.spec.md` (`TXN-008`, `TXN-016`, `TXN-023`, `TXN-028`, `TXN-029`, `TXN-030`, `TXN-031`, `TXN-032`, `TXN-033`, `TXN-034`, `ADM-TXN-016`, `ADM-TXN-017`)
- [X] `specs/04-data-and-persistence.spec.md` (`DATA-025`, and the first migration of `DATA-MIG-002`)
- [X] `specs/05-integrations.spec.md` (`INT-009`)
- [X] `specs/06-testing-and-qa.spec.md` (`TEST-031`)
- [X] `specs/08-smart-contracts.spec.md` (`SC-005`, `SC-006`, `SC-017`, `SC-020`)

## Acceptance Notes

- [X] The behavior and the replies of a `TRANSFER` do not change, except for the code `1439` of `TXN-016`.
- [X] The Fireblocks documentation is the reference for names: [Contract calls](https://developers.fireblocks.com/transactions/contract-calls), [Interact with smart contracts](https://developers.fireblocks.com/docs/interact-with-smart-contracts) and [Sub-statuses](https://developers.fireblocks.com/reference/sub-statuses).
- [X] A client can send a random external id with a suffix, for example `<guid>-0`. Do not require a GUID.

## Playwright Test

- [X] No screen changes in this story. STORY-027 adds the browser coverage.

## Back-End Integration Test

- [X] Add `ContractCallTransactionTests` for `TEST-031`.
- [X] Add a test for the code `1439`, and update an existing test that expects the code `404` for an unknown external id.
- [X] Run the full integration test project and confirm that it passes.

## E2E Regression

- [X] Run the full end-to-end suite with `cd e2e && npm test` and confirm that it passes with no regressions.

## Workflow Validation

- [X] Run `npm run generate:story-map`.
- [X] Run `npm run validate:workflow`.

## Completion Rule

- [X] This story is complete only when the referenced spec IDs have been checked `- [X]`, the back-end integration coverage has been added and passes, the full end-to-end suite passes with no regressions, and workflow validation succeeds. `DATA-MIG-002` gets its check in STORY-026.
