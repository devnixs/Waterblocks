# AGENTS_API.md

Date: 2026-01-11

Work summary:
- Fixed Fireblocks-compatible routes for `/vault/accounts_paged` and `/vault/accounts/{vaultAccountId}/{assetId}/addresses_paginated`.
- Added missing `/vault/accounts/{vaultAccountId}/{assetId}/unspent_inputs` endpoint and DTOs.
- Enabled CORS for the admin UI origin (localhost:5173).
- Applied EF Core migrations on startup to ensure schema exists in containers.
- Added admin wallet creation endpoint with deposit address generation and exposed deposit address on vault responses.
- Extended admin transaction creation to support internal/external source/destination and ensured hashes are only generated on broadcast.
- Ensured wallet creation also generates a deposit address in the Fireblocks-compatible endpoint.
- Added SignalR hub and broadcast events for realtime admin updates.
- Broadcasts now include payloads for transaction/vault upserts to avoid refetches.
- Moved AdminHub definition into Program.cs to ensure it is tracked and compiled in CI.
- Added asset metadata columns and startup seeding from all_fireblocks_assets.json.
- Added admin settings storage and background auto-transition service.

Files touched:
- `Waterblocks.Api/Controllers/VaultAccountsController.cs`
- `Waterblocks.Api/Controllers/VaultAddressesController.cs`
- `Waterblocks.Api/Controllers/UnspentInputsController.cs`
- `Waterblocks.Api/Controllers/VaultWalletsController.cs`
- `Waterblocks.Api/Controllers/Admin/AdminVaultsController.cs`
- `Waterblocks.Api/Controllers/Admin/AdminTransactionsController.cs`
- `Waterblocks.Api/Dtos/Fireblocks/UnspentInputsDto.cs`
- `Waterblocks.Api/Dtos/Admin/AdminVaultDto.cs`
- `Waterblocks.Api/Dtos/Admin/AdminTransactionDto.cs`
- `Waterblocks.Api/Models/Transaction.cs`
- `Waterblocks.Api/Migrations/20260111094500_AddTransactionSources.cs`
- `Waterblocks.Api/Migrations/20260111094500_AddTransactionSources.Designer.cs`
- `Waterblocks.Api/Migrations/FireblocksDbContextModelSnapshot.cs`
- `Waterblocks.Api/Program.cs`
- `Waterblocks.Api/Waterblocks.Api.csproj`
- `Waterblocks.Api/Models/Asset.cs`
- `Waterblocks.Api/Infrastructure/Db/FireblocksDbContext.cs`
- `Waterblocks.Api/Migrations/20260111102500_AddAssetMetadata.cs`
- `Waterblocks.Api/Migrations/20260111102500_AddAssetMetadata.Designer.cs`
- `Waterblocks.Api/Models/AdminSetting.cs`
- `Waterblocks.Api/Dtos/Admin/AdminSettingsDto.cs`
- `Waterblocks.Api/Controllers/Admin/AdminSettingsController.cs`
- `Waterblocks.Api/Services/AutoTransitionService.cs`
- `Waterblocks.Api/Migrations/20260111110500_AddAdminSettings.cs`
- `Waterblocks.Api/Migrations/20260111110500_AddAdminSettings.Designer.cs`

Date: 2026-11-19

Work summary (STORY-021):
- Added Fireblocks-compatible `/exchange_accounts` and `/off_exchange` endpoints, and admin `/admin/exchange-accounts` endpoints.
- Added exchange accounts, collateral balance rows, mirror events and idempotency records.
- `TransactionFactory` now holds the rules that `POST /transactions` and the collateral calls share.
- `TransactionStateService` is the shared path for a state change and its balance effects. A collateral transfer changes state in one database transaction that locks the transaction row.
- `ExchangeCollateralLedger` holds the exchange side of `ReserveFundsAsync`, `CompleteTransactionAsync` and `RollbackTransactionAsync`.
- `ExchangeMirrorWorker` sends pending events to the exchange simulators, oldest first, about once each second.
- `IdempotencyMiddleware` keeps the first reply of the three supported routes for 24 hours.
- `POST /transactions/{txId}/cancel` now releases reserved funds.
- `HttpTrafficLoggingMiddleware` now logs request bodies as `FND-005` says, and removes credentials on the exchange account routes.

Files touched:
- `Waterblocks.Api/Controllers/FireblocksCompatible/ExchangeAccountsController.cs`
- `Waterblocks.Api/Controllers/FireblocksCompatible/OffExchangeController.cs`
- `Waterblocks.Api/Controllers/FireblocksCompatible/TransactionsController.cs`
- `Waterblocks.Api/Controllers/Admin/AdminExchangeAccountsController.cs`
- `Waterblocks.Api/Services/` (exchange, collateral, mirror, state and transaction factory services)
- `Waterblocks.Api/Middleware/` (authentication, error mapper, idempotency, traffic logging)
- `Waterblocks.Api/Models/`, `Waterblocks.Api/Dtos/`, `Waterblocks.Api/Infrastructure/`
- `Waterblocks.Api/Migrations/20261120070757_AddOffExchangeCollateral.cs`
- `Fireblocks.swagger.yml`, `.env.example`, `docker-compose.yml`, `docker-compose.frontend.yml`, `docker-compose.full.yml`

Work summary (STORY-022):
- An exchange can allow one account in each workspace. Gate.io uses this rule. A second account gets 409 with `EXCHANGE_ACCOUNT_LIMIT_REACHED`.
- A simulator account of an exchange type can be connected in only one workspace. A second connection gets 409 with `EXCHANGE_ACCOUNT_ALREADY_CONNECTED`.
- A database lock on the workspace and the exchange type, and a filtered unique index on the exchange type and the simulator account id, make parallel calls safe.

Files touched:
- `Waterblocks.Api/Services/ExchangeAccountService.cs`
- `Waterblocks.Api/Models/ExchangeAccount.cs`
- `Waterblocks.Api/Infrastructure/Db/FireblocksDbContext.cs`
- `Fireblocks.swagger.yml`

Work summary (STORY-023):
- Every exchange is data in the exchange catalog (`Exchanges`, `ExchangeCurrencies`): the name, the simulator URL, the one-account rule and the currency names. `all_exchanges.json` seeds the Fireblocks exchange types at startup. `GET`, `POST` and `PUT /admin/exchanges` manage the catalog. No code file names an exchange.
- One generic `ExchangeSimulatorClient` talks to every simulator through `POST /_api/keys/verify`, `GET /_api/accounts/{name}` and `POST /_api/collateral/events`. It maps assets to exchange currencies with the catalog (Gate.io: `USDT_ERC20` = `USDT`).
- The key check sends an HMAC-SHA256 proof, not the secret. `ExchangeCredentialsCipher` decrypts Fireblocks `creds` (RSA-OAEP SHA-256 of `{"apiKey","secret","tenantId"}`) with a key pair that is new at each start. `POST /exchange_accounts` with `key` and `creds` connects the account. The admin calls accept only `creds`.
- Renamed the connection columns to `SimulatorAccountId` and `SimulatorAccountName`, and added `ExchangeType` to the mirror events. The catalog tables are in the one migration of this branch, `AddOffExchangeCollateral` (see STORY-024).
- Generic error codes: `EXCHANGE_SIMULATOR_NOT_CONFIGURED`, `EXCHANGE_SIMULATOR_UNREACHABLE`, `EXCHANGE_SIMULATOR_UNAUTHORIZED`, `EXCHANGE_SIMULATOR_UNSUPPORTED`, `EXCHANGE_ACCOUNT_LIMIT_REACHED`, `INVALID_CREDENTIALS_BLOB`. `EXCHANGE_SIMULATORS__<EXCHANGE_TYPE>__BASE_URL` fills an empty catalog URL at startup, and `__ADMIN_TOKEN` stays in the configuration.

Files touched:
- `Waterblocks.Api/Models/Exchange.cs`, `ExchangeCurrency.cs`, `ExchangeAccount.cs`, `ExchangeMirrorEvent.cs`, `Transaction.cs`
- `Waterblocks.Api/Services/ExchangeCatalog.cs`, `Waterblocks.Api/Services/ExchangeSimulators/`
- `Waterblocks.Api/Services/ExchangeAccountService.cs`, `CollateralTransferService.cs`, `ExchangeCollateralLedger.cs`, `ExchangeMirrorProcessor.cs`, `ExchangeMirrorWorker.cs`
- `Waterblocks.Api/Infrastructure/ExchangeCredentialsCipher.cs`, `ExchangeSeed.cs`, `SeedData.cs`, `Db/FireblocksDbContext.cs`
- `Waterblocks.Api/Controllers/Admin/AdminExchangesController.cs`, `AdminExchangeAccountsController.cs`
- `Waterblocks.Api/Dtos/Admin/AdminExchangeDto.cs`, `AdminExchangeAccountDto.cs`, `Waterblocks.Api/Dtos/Fireblocks/ExchangeAccountDto.cs`
- `Waterblocks.Api/Migrations/20261120070757_AddOffExchangeCollateral.cs`, `FireblocksDbContextModelSnapshot.cs`
- `Waterblocks.Api/all_exchanges.json`, `Waterblocks.Api/Waterblocks.Api.csproj`, `Waterblocks.Api/Program.cs`
- `README.md`, `Fireblocks.swagger.yml`, `.env.example`, `docker-compose.yml`, `docker-compose.frontend.yml`, `docker-compose.full.yml`

Work summary (STORY-024):
- Merged `AddOffExchangeCollateral` and `AddExchangeCatalog` into one migration, `20261120070757_AddOffExchangeCollateral`. It has the same schema steps as the two migrations, and the model snapshot did not change.
- The Helm chart sets `EXCHANGE_SIMULATORS__<EXCHANGE_TYPE>__BASE_URL` and `__ADMIN_TOKEN` on the API from `api.exchangeSimulators.<EXCHANGE_TYPE>`. The token comes from `existingSecret` or a chart Secret. Chart version 0.1.2.
- A removal pays the first address of the vault wallet in the order of `VaultAddressesController` (BIP44 index, no index last, then id).
- The exchange account and vault lookups of `CollateralTransferService` use `SingleOrDefaultAsync`.

Files touched:
- `Waterblocks.Api/Migrations/20261120070757_AddOffExchangeCollateral.cs`, `.Designer.cs`, `FireblocksDbContextModelSnapshot.cs`
- `Waterblocks.Api/Services/CollateralTransferService.cs`
- `helm/waterblocks/Chart.yaml`, `values.yaml`, `README.md`, `templates/_helpers.tpl`, `templates/api-deployment.yaml`, `templates/exchange-simulators-secret.yaml`
- `README.md`

Date: 2026-12-24

Work summary (STORY-025):
- `POST /transactions` accepts `CONTRACT_CALL` with `extraParameters.contractCallData` and an `amount` of 0 or more. `ContractCallTransactionService` validates, reserves and stores a call for all API surfaces.
- `TransactionStateService` runs a contract call when it goes to `COMPLETED`, in one database transaction that holds the transaction row and the wallet rows. `DatabaseTransactionRunner` has the scope, the retry and the row locks, and `CollateralTransactionRunner` uses it too.
- `AutoTransitionService` moves each transaction in its own scope through `TransactionStateService`. An error of one transaction does not stop the others.
- An unknown external id gets HTTP 404 with code `1439`. A drop of a contract call gets HTTP 400.

Files touched:
- `Waterblocks.Api/Services/TransactionService.cs`, `AdminTransactionService.cs`, `TransactionStateService.cs`, `TransactionViewService.cs`, `AutoTransitionService.cs`, `BalanceService.cs`, `WalletAddressService.cs`, `CollateralTransactionRunner.cs`, `DatabaseTransactionRunner.cs`
- `Waterblocks.Api/Services/SmartContracts/ContractCallTransactionService.cs`, `CallData.cs`, `EvmAddress.cs`
- `Waterblocks.Api/Controllers/FireblocksCompatible/TransactionsController.cs`, `Waterblocks.Api/Infrastructure/FireblocksApiException.cs`
- `Waterblocks.Api/Models/Transaction.cs`, `TransactionNetworkRecord.cs`, `Asset.cs`, `Waterblocks.Api/Dtos/`
- `Waterblocks.Api/Migrations/20261224163821_AddContractCallTransactions.cs`
- `Fireblocks.swagger.yml`

Work summary (STORY-026):
- The contract catalog (`SmartContractPools`, `SmartContracts`, `SmartContractFunctions`) and `TokenAllowances` are data. `all_smart_contracts.json` seeds the catalog at startup and never changes an existing row. No code file names a protocol or a product.
- `ContractCallExecutor` reads the calldata with the function rows and does all checks before the first change. `SharePriceConverter` converts with `BigInteger` base units and rounds in favor of the pool. `TokenAllowanceService` owns the allowances.

Files touched:
- `Waterblocks.Api/Services/SmartContracts/`, `Waterblocks.Api/Utils/BaseUnits.cs`
- `Waterblocks.Api/Models/SmartContractPool.cs`, `SmartContract.cs`, `SmartContractFunction.cs`, `TokenAllowance.cs`
- `Waterblocks.Api/Infrastructure/SeedData.cs`, `SmartContractSeed.cs`, `Db/FireblocksDbContext.cs`
- `Waterblocks.Api/Migrations/20261224163853_AddSmartContractCatalog.cs`
- `Waterblocks.Api/all_smart_contracts.json`, `all_assets.json`, `Waterblocks.Api/Waterblocks.Api.csproj`, `Waterblocks.Api/Program.cs`

Work summary (STORY-027):
- `admin/smart-contracts` manages pools and contracts for all workspaces, and creates a redemption and lists allowances for a vault of the caller's workspace.

Files touched:
- `Waterblocks.Api/Controllers/Admin/AdminSmartContractsController.cs`, `Waterblocks.Api/Dtos/Admin/AdminSmartContractDto.cs`
- `Waterblocks.Api/Services/SmartContracts/SmartContractCatalog.cs`, `SmartContractFunctionRules.cs`, `SmartContractVaultService.cs`
- `Waterblocks.Api/Infrastructure/AdminOperationException.cs`, `README.md`

Work summary (STORY-028):
- `/yield-provider/v1` simulates the yield, enter, exit and balance calls of a yield provider. It has no copy of the pools, contracts, prices or balances. `YieldProviderAuthenticationMiddleware` accepts the API key of a workspace, and `YieldProviderErrorMapperMiddleware` gives the errors of this prefix. The Fireblocks error format did not change.
- `CallDataTemplate` fills the calldata of a product. `YieldActionService` makes the approval and main steps, and stores nothing.
- A product stores the address of its contracts and not a foreign key. When a contract or function is missing, the direction is closed (HTTP 412), and `admin/yield-products` gives the reason in `problem`.
- `admin/yield-products` manages the products of all workspaces, and one fault per product for the caller's workspace. It shares its error handling with `AdminSmartContractsController` through `AdminCatalogControllerBase`.
- Not verified with a real provider response, because there was no API key: the unit of `amount` for an exit of the ETH product, the vault exit function, the action `type`, the format of `value` and the gas fields, and the message for a low balance.

Files touched:
- `Waterblocks.Api/Controllers/YieldProvider/`, `Waterblocks.Api/Controllers/Admin/AdminYieldProductsController.cs`, `AdminCatalogControllerBase.cs`, `AdminSmartContractsController.cs`
- `Waterblocks.Api/Services/YieldProvider/`, `Waterblocks.Api/Dtos/YieldProvider/`, `Waterblocks.Api/Dtos/Admin/AdminYieldProductDto.cs`
- `Waterblocks.Api/Middleware/YieldProviderAuthenticationMiddleware.cs`, `YieldProviderErrorMapperMiddleware.cs`
- `Waterblocks.Api/Models/YieldProduct.cs`, `YieldProviderFault.cs`
- `Waterblocks.Api/Infrastructure/YieldProductSeed.cs`, `YieldProviderException.cs`, `SeedData.cs`, `Db/FireblocksDbContext.cs`
- `Waterblocks.Api/Migrations/20261224172129_AddYieldProvider.cs`
- `Waterblocks.Api/all_yield_products.json`, `Waterblocks.Api/Waterblocks.Api.csproj`, `Waterblocks.Api/Program.cs`, `README.md`
