# AGENTS_UI.md

Date: 2026-01-11

Work summary:
- Implemented admin UI transaction filters (asset, transaction ID, hash) and default sort by created date descending.
- Added frozen balances fetching and display to the admin UI vault detail panel.
- Fixed React type-only import for TypeScript verbatimModuleSyntax.
- Added wallet creation form per vault with deposit address display.
- Added blockchain transaction creation form with internal/external source/destination selection.
- Enabled Enter-to-submit behavior on admin forms.
- Replaced alert() usage with toast notifications to avoid blocking UI automation.
- Synced selected vault detail panel with latest vault list to avoid stale wallet counts/addresses.
- Added SignalR client hook to invalidate queries on realtime updates.
- Added realtime connection status badge and cache upserts on websocket payloads.
- Added client-side paging controls for the transactions list.
- Added auto-transition toggle in the header.

Files touched:
- `waterblocks-admin/src/api/adminClient.ts`
- `waterblocks-admin/src/api/queries.ts`
- `waterblocks-admin/src/pages/TransactionsPage.tsx`
- `waterblocks-admin/src/pages/VaultsPage.tsx`
- `waterblocks-admin/src/types/admin.ts`
- `waterblocks-admin/src/App.css`
- `waterblocks-admin/src/components/ToastProvider.tsx`
- `waterblocks-admin/src/hooks/useRealtimeUpdates.ts`
- `waterblocks-admin/src/App.tsx`
- `waterblocks-admin/package.json`
- `waterblocks-admin/package-lock.json`

Date: 2026-11-19

Work summary (STORY-021):
- Added the Exchanges page, the connect dialog, the collateral vault account screen, the collateral transfer dialog and the transfers list.
- Added the `Exchanges` nav link and keyboard shortcut `5`.
- The connect dialog calls `adminApi` directly, so that credentials stay out of React Query. Its state ends when the dialog closes.
- The Transactions table and detail panel show the exchange account name on the exchange side of a collateral transfer.
- Moved the amount summary of the transaction form to `TransactionAmountSummary`, so that the transfer dialog uses the same summary.

Files touched:
- `waterblocks-admin/src/App.tsx`, `waterblocks-admin/src/App.css`
- `waterblocks-admin/src/api/adminClient.ts`, `waterblocks-admin/src/api/queries.ts`
- `waterblocks-admin/src/hooks/useRealtimeUpdates.ts`, `waterblocks-admin/src/types/admin.ts`
- `waterblocks-admin/src/components/KeyboardShortcutsDialog.tsx`
- `waterblocks-admin/src/pages/ExchangesPage.tsx`, `waterblocks-admin/src/pages/ExchangeAccountPage.tsx`
- `waterblocks-admin/src/pages/exchanges/`
- `waterblocks-admin/src/pages/transactions/` (form, table, detail panel, amount summary)

Work summary (STORY-022):
- The Exchanges page shows `A workspace can have only one Gate.io account.` in place of `Connect account` when the workspace has its Gate.io account.

Files touched:
- `waterblocks-admin/src/pages/ExchangesPage.tsx`

Work summary (STORY-023):
- Added the Supported exchanges page (`/exchanges/supported`) and its add and edit dialog. An admin onboards an exchange there: the exchange type, the name, the simulator URL, the one-account rule and the currencies.
- `useExchanges` reads `GET /admin/exchanges`. The connect dialog lists the exchanges with a simulator URL. The exchange names, the one-account text and the asset rows of the CVA screen come from the catalog. No screen names an exchange in its code.
- The connect dialog encrypts the API key and secret in the browser with the credentials public key (WebCrypto RSA-OAEP SHA-256, as in the Fireblocks SDK) and sends `apiKey` and `creds`. The secret is never sent in clear text.
- The Exchanges table has the columns Name, Exchange, Simulator account, Connection, Collateral and Created. The connection card, the warning and the mirror labels use the exchange name from the catalog, for example `Applied at Gate.io`.

Files touched:
- `waterblocks-admin/src/App.tsx`, `waterblocks-admin/src/App.css`
- `waterblocks-admin/src/api/adminClient.ts`, `waterblocks-admin/src/api/queries.ts`, `waterblocks-admin/src/types/admin.ts`
- `waterblocks-admin/src/pages/ExchangesPage.tsx`, `ExchangeAccountPage.tsx`, `SupportedExchangesPage.tsx`
- `waterblocks-admin/src/pages/exchanges/` (connect dialog, credentials, exchange edit dialog, connection card, table, transfers list, format helpers)

Date: 2026-12-24

Work summary (STORY-027):
- Added the Contracts page (`/contracts`), its nav link and keyboard shortcut `6`. It lists the pools with their contracts, and has dialogs for a pool, a share price, a contract with its functions, and a redemption.
- The Transactions table and detail panel show `Contract call`. `ContractCallSection` shows the contract name, the address, the calldata with a copy button, the failure reason and the network records.
- The nav links have less padding, so that the header has almost the same width with the new link.

Files touched:
- `waterblocks-admin/src/App.tsx`, `waterblocks-admin/src/App.css`
- `waterblocks-admin/src/api/adminClient.ts`, `waterblocks-admin/src/api/queries.ts`, `waterblocks-admin/src/types/admin.ts`
- `waterblocks-admin/src/components/KeyboardShortcutsDialog.tsx`
- `waterblocks-admin/src/pages/ContractsPage.tsx`, `waterblocks-admin/src/pages/contracts/`
- `waterblocks-admin/src/pages/transactions/ContractCallSection.tsx`, `TransactionDetailPanel.tsx`, `TransactionsTable.tsx`

Work summary (STORY-028):
- The Contracts page has a `Yield products` section. A tester opens or closes each direction, lists or removes a product from the list, changes the reward rate, sets or removes a fault, and adds a product.
- A change of a pool or a contract also refreshes the yield products. The section refreshes every 5 seconds while a fault has a number of calls.

Files touched:
- `waterblocks-admin/src/pages/ContractsPage.tsx`
- `waterblocks-admin/src/pages/contracts/YieldProductsSection.tsx`, `YieldProductDialog.tsx`, `YieldFaultDialog.tsx`, `RewardRateDialog.tsx`, `yieldProducts.ts`
- `waterblocks-admin/src/api/adminClient.ts`, `waterblocks-admin/src/api/queries.ts`, `waterblocks-admin/src/types/admin.ts`

Work summary (token allowances):
- The vault detail panel lists the token allowances of the vault, read-only. The list refreshes with the `vaultsUpdated` realtime event.

Files touched:
- `waterblocks-admin/src/pages/vaults/TokenAllowancesSection.tsx`, `VaultDetailPanel.tsx`, `waterblocks-admin/src/pages/VaultsPage.tsx`
- `waterblocks-admin/src/api/adminClient.ts`, `waterblocks-admin/src/api/queries.ts`, `waterblocks-admin/src/types/admin.ts`
