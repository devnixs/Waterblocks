# Waterblocks

Drop-in replacement for the Fireblocks API designed for testing crypto-trading platforms. It simulates blockchain operations against an in-database ledger and ships with an admin UI + admin API for deterministic testing.

## What’s inside
- **Fireblocks-compatible API**: endpoints matching `Fireblocks.swagger.yml`
- **Admin/Test API**: `{ data, error }` responses for UI + scripted tests
- **Admin UI**: real-time transaction visualization and control (SignalR)

## Stack
- **Backend**: ASP.NET Core (.NET 10) + EF Core + PostgreSQL
- **Frontend**: React + TypeScript (Vite)
- **Realtime**: SignalR WebSockets
- **Deployment**: Docker Compose

## Docker Images (GitHub Container Registry)

Pre-built Docker images are automatically published to GitHub Container Registry on every push to `main`:

- **API**: `ghcr.io/[owner]/[repo]/api:latest`
- **Admin UI**: `ghcr.io/[owner]/[repo]/admin:latest`

These images are publicly available and can be pulled without authentication. Tagged versions are also available using the commit SHA (e.g., `main-abc1234`).

### Using Published Images

You can use the published images directly in your `docker-compose.yml`:

```yaml
version: '3.8'

services:
  postgres:
    image: postgres:16-alpine
    environment:
      POSTGRES_USER: postgres
      POSTGRES_PASSWORD: postgres
      POSTGRES_DB: waterblocks
    ports:
      - "5432:5432"

  api:
    image: ghcr.io/[owner]/[repo]/api:latest
    environment:
      ConnectionStrings__DefaultConnection: "Host=postgres;Database=waterblocks;Username=postgres;Password=postgres"
    ports:
      - "5671:8080"
    depends_on:
      - postgres

  admin:
    image: ghcr.io/[owner]/[repo]/admin:latest
    environment:
      API_BASE_URL: "http://localhost:5671"
    ports:
      - "5173:80"
    depends_on:
      - api
```

### CI/CD Workflow

The `.github/workflows/ci.yml` workflow automatically:
1. Runs .NET and frontend builds
2. Executes integration tests
3. Builds Docker images for both API and Admin UI
4. Pushes images to GitHub Container Registry (only on `main` branch pushes)

Images are tagged with:
- `latest` (for the main branch)
- `main-<commit-sha>` (for specific commits)
- Branch names for feature branches (build-only, not pushed)

## AWS (CloudFormation)
The template `cloudformation/waterblocks-ecs.yml` provisions:
- VPC + ALB (HTTPS)
- ECS (Fargate)
- RDS PostgreSQL
- Basic auth in front of the Admin UI

Notes:
- Build and push `waterblocks-api:latest` and `waterblocks-admin:latest` images to your registry.
- The Admin UI image reads `API_BASE_URL` at runtime (generated into `/config.js`).
- Create DNS CNAMEs for `ApiDomain` and `FrontendDomain` pointing to the ALB DNS output.
- Task sizing is configurable via `FargateCpu`/`FargateMemory` (defaults to 0.25 vCPU / 0.5 GB).

### GitHub Actions deploy (ECR + ECS)
Workflow: `.github/workflows/deploy.yml` (runs on every push to `main`).

Set these in GitHub:
- **Secrets**: `AWS_ROLE_ARN`
- **Variables**: `AWS_REGION`, `CLOUDFORMATION_STACK`, `ECR_REPOSITORY_API`, `ECR_REPOSITORY_ADMIN`

## Quick start (Docker)
Use the helper scripts to run the correct compose file.

Full stack (API + UI + DB):
```bash
./run-compose.sh full up --build
```

Backend-only DB (useful for local API dev):
```bash
./run-compose.sh backend up
```

Frontend + API + DB:
```bash
./run-compose.sh frontend up --build
```

Windows PowerShell equivalents:
```powershell
./run-compose.ps1 -Stack full -Action up -- --build
```

### Ports
- **API**: `http://localhost:5671`
- **Admin UI**: `http://localhost:5173`
- **Postgres**: `localhost:5432`

## Key behaviors
- **Workspaces**: API keys, vaults, and transactions are workspace-scoped. Admin UI provides a workspace switcher and a workspaces page.
- **Idempotency**: `ExternalTxId` is unique (idempotency key). Duplicates return error code `1438`.
- **Assets**: seeds from `all_assets.json` at startup.
- **Realtime**: UI updates via SignalR; status indicator shows connection state.
- **Off Exchange**: exchange accounts, Add collateral and Remove collateral work through the API and the Exchanges screens.

- **Contract calls**: `CONTRACT_CALL` transactions run against a contract catalog, so that a client can test yield investments. See below.

## Yield investments and contract calls
Waterblocks runs the EVM contract calls of a yield investment with no real chain and no on-chain money. A client sends the same `POST /transactions` request to Waterblocks and to Fireblocks:

```json
{
  "operation": "CONTRACT_CALL",
  "assetId": "ETH",
  "source": { "type": "VAULT_ACCOUNT", "id": "<vault id>" },
  "destination": { "type": "ONE_TIME_ADDRESS", "oneTimeAddress": { "address": "<contract address>" } },
  "amount": "0",
  "extraParameters": { "contractCallData": "0x..." }
}
```

`amount` is the native value that the call sends, in `ETH` and not in wei. The call runs when the transaction goes to `COMPLETED`, by the auto-transition job or by the admin `complete` action.

1. **Subscribe with a token**: send `approve(address,uint256)` to the token contract, then the deposit call to the pool contract. For a native asset pool, send only the deposit call with the `amount`.
2. **Read the shares**: `GET /vault/accounts/{vaultAccountId}/{shareAssetId}`.
3. **Simulate yield**: increase the share price of the pool on the **Contracts** page, or with `PUT /admin/smart-contracts/pools/{id}`. The same shares then give more of the underlying asset.
4. **Redeem**: send the redeem call. `networkRecords` of the completed transaction has the sent shares and the received amount.
5. **Simulate problems**: pause a contract on the **Contracts** page, or use the admin `fail` action. A call that cannot run goes to `FAILED` with sub-status `SMART_CONTRACT_EXECUTION_FAILED` and the reason in `errorDescription`, or with `INVALID_CONTRACT_CALL_DATA`. A failed call moves no asset and has no fee.

Pools, contracts and functions are data. At startup, Waterblocks adds the rows of `Waterblocks.Api/all_smart_contracts.json` that the catalog does not have, and it never changes an existing row. To add a product, use **Add pool** and **Add contract** on the Contracts page, or `POST /admin/smart-contracts/pools` and `POST /admin/smart-contracts/contracts`. No code change is necessary. All workspaces use the same catalog, so a share price change applies to all users of the environment.

`Redeem` on the Contracts page makes the calldata and creates the transaction for an operator. `GET /admin/smart-contracts/allowances?vaultAccountId={id}` lists the token allowances of a vault. The vault details on the Vaults page show the same list.

### Yield provider simulator
Waterblocks also simulates the part of the Yield.xyz API that a yield service needs: the products, the balances, and the enter and exit actions with their unsigned transactions. In the yield service, set:

- **Base URL**: `<Waterblocks URL>/yield-provider/`. It must end with `/`, and the service must use relative paths such as `v1/yields`. A path that starts with `/` removes the prefix in some HTTP clients, for example the .NET `HttpClient`.
- **API key**: the API key of the workspace, in the `X-API-Key` header.

`POST /yield-provider/v1/actions/enter` and `/exit` return the steps. Send each step in order to `POST /transactions`: `to` is the contract address, `data` is `contractCallData`, and `value` is in wei as a hexadecimal string, so convert it to ETH for `amount`. A step with no `value` sends no ETH, so `amount` is `0`. Do not send a step with `status` `SKIPPED`: it is an approval that the current allowance already covers.

The **Yield products** section of the Contracts page, or `/admin/yield-products`, manages the products. A tester can close a direction, hide a product, change the reward rate and add a product. `Set fault`, or `PUT /admin/yield-products/{yieldId}/fault`, simulates a provider problem for the enter and exit calls of one workspace: `RATE_LIMITED`, `SERVER_ERROR`, `SLOW`, `EMPTY_ACTION` or `WRONG_CONTRACT`, for a number of calls or until you remove it. At startup, Waterblocks adds the missing products of `Waterblocks.Api/all_yield_products.json`.

## Off Exchange and exchange simulators
Waterblocks serves these Fireblocks-compatible calls, without `/v1`:

- `POST`, `GET /exchange_accounts`, `GET /exchange_accounts/paged`, `GET /exchange_accounts/credentials_public_key`
- `GET /exchange_accounts/{exchangeAccountId}`, `GET /exchange_accounts/{exchangeAccountId}/{assetId}`
- `POST /off_exchange/add`, `POST /off_exchange/remove`, `GET /off_exchange/collateral_accounts/{mainExchangeAccountId}`

`POST /exchange_accounts`, `POST /off_exchange/add` and `POST /off_exchange/remove` accept the `Idempotency-Key` header. A key has at most 40 characters. For 24 hours, a repeated key returns the first reply.

### Exchange catalog

Every exchange is data, as in the provider list of Fireblocks. The `Exchanges` table holds the exchange type (for example `GATEIO`), the name, the simulator URL and the one-account rule. `ExchangeCurrencies` holds the currency name of each Waterblocks asset at the exchange, for example `USDT_ERC20` is `USDT` at Gate.io. The code names no exchange.

At startup, Waterblocks adds the exchanges of `Waterblocks.Api/all_exchanges.json` that the catalog does not have (the exchange types of the Fireblocks "Add an exchange account" call). It never changes a row. Manage the catalog on **Exchanges > Supported exchanges**, or with `GET /admin/exchanges`, `POST /admin/exchanges` and `PUT /admin/exchanges/{exchangeType}`.

To onboard an exchange, for example Bybit or Deribit, set its simulator URL and currencies on the Supported exchanges page, or add a new exchange type there. No code change and no PR are necessary. The simulator of the exchange must serve the simulator admin API below.

### Simulator admin API

Waterblocks talks to every exchange simulator through the same three calls:

| Call | Use |
| --- | --- |
| `POST /_api/keys/verify` | Finds the account of an API key. The body is `{"key","timestamp","signature"}`. `signature` is the lowercase hex HMAC-SHA256 of `KEY_VERIFY\n<key>\n<timestamp>`, keyed with the secret. The reply is `{"name","user_id"}`. A wrong key or signature gets 422 |
| `GET /_api/accounts/{name}` | Reads the balances, keyed by exchange currency: `{"balances":{"BTC":{"spot_available","spot_locked"}}}` |
| `POST /_api/collateral/events` | Applies one collateral change: `{"event_id","account","type","asset","amount","source"}` with the exchange currency in `asset` |

### Credentials

Waterblocks handles exchange credentials as Fireblocks does. The client reads the RSA public key of `GET /exchange_accounts/credentials_public_key`, encrypts `{"apiKey","secret","tenantId"}` with RSA-OAEP SHA-256, and sends the Base64 result as `creds`, with the API key in `key`. `POST /exchange_accounts` with `key` and `creds` connects the account. The Admin UI encrypts in the browser in the same way.

Waterblocks decrypts `creds`, checks that `tenantId` is the workspace, and proves the key to the simulator with the HMAC signature above. The secret never travels in clear text, and Waterblocks does not store or log it. The key pair is new at each start of the API.

### Settings

| Setting | Meaning |
| --- | --- |
| `EXCHANGE_SIMULATORS__<EXCHANGE_TYPE>__BASE_URL` | Optional. Fills an empty simulator URL of that exchange at startup, for example `EXCHANGE_SIMULATORS__GATEIO__BASE_URL=http://host.docker.internal:8083`. The Supported exchanges page changes it after that |
| `EXCHANGE_SIMULATORS__<EXCHANGE_TYPE>__ADMIN_TOKEN` | Optional. Sent as `X-Admin-Token` on the calls to that simulator. It stays out of the database |

The Docker Compose files set these settings for Gate.io. The Helm chart sets them from the `api.exchangeSimulators` values (see `helm/waterblocks/README.md`).

### Rules and mirror

A simulator account can be connected in only one workspace. An exchange can allow only one account in each workspace. Gate.io uses this rule. A connected account accepts only the currencies of its exchange.

For a connected account, one background worker sends collateral events to the simulator of the account:

- An add sends its net amount when the transaction reaches `COMPLETED`.
- A removal sends the amount that leaves the collateral vault when it is created, and waits for the simulator to approve it.
- A removal that fails after approval sends a reversal.

## Configuration
- Backend uses `appsettings*.json` and environment variables.
- Set `DATADOG_API_KEY` to enable Datadog log shipping from the API. Optional overrides: `Datadog__Url`, `Datadog__Service`, `Datadog__Source`, and `Datadog__Tags__0`.
- Optional runtime workspace seeding is supported via environment variables:
  - `SEED_WORKSPACE_1_NAME=Hot`
  - `SEED_WORKSPACE_1_APIKEY=XXXX`
  - Add more workspaces by incrementing the index (`SEED_WORKSPACE_2_*`, `SEED_WORKSPACE_3_*`, ...).
- Admin UI reads `VITE_API_BASE_URL` from `waterblocks-admin/.env` (defaults to `http://localhost:5671`).

## Development (local)
Backend:
```bash
dotnet build

dotnet run --project Waterblocks.Api
```

Frontend:
```bash
cd waterblocks-admin
npm install
npm run dev
```

## Useful files
- `Fireblocks.swagger.yml`: Fireblocks API contract source of truth
- `SPECS.md` / `CLAUDE.md`: project rules and guidance
- `docker-compose.*.yml`: stack definitions

## Admin UI
- Transactions page: create + manage transactions and state transitions
- Vaults page: create vaults, create wallets, view balances + deposit addresses
- Exchanges page: connect an exchange simulator account, view collateral balances, add and remove collateral, and manage the supported exchanges
- Contracts page: manage pools, share prices, contracts and yield products, pause a contract, redeem shares, and simulate yield provider faults
- Workspaces page: create/delete/view workspaces and API keys

---

If you need anything specific added to the README (auth details, API examples, or CI usage), tell me what you want included.
