import { expect, test, type APIRequestContext, type Page } from '@playwright/test';

const apiUrl = process.env.E2E_API_URL ?? 'http://127.0.0.1:5671';
const userEmail = 'e2e@example.com';
const vaultName = 'Yield vault';
const usdcPool = 'STEAKUSDC_ETH_9L5X';
const usdtYield = 'ethereum-usdt-steakusdt-0xbeef003c68896c7d2c3c60d363e8d71a49ab2bf9-4626-vault';
const usdcToken = '0xA0b86991c6218b36c1d19D4a2e9Eb0cE3606eB48';
const anyAddress = '0x5aAeb6053F3E94C9b9A09f33669435E7Ef1BeAed';

type Contract = { id: string; name: string; address: string };
type Pool = { id: string; name: string; shareAssetId: string; sharePrice: string; contracts: Contract[] };

function uniqueName(prefix: string) {
  return `${prefix}-${Date.now()}-${Math.floor(Math.random() * 100000)}`;
}

function uniqueAddress() {
  return `0x${Array.from({ length: 40 }, () => Math.floor(Math.random() * 16).toString(16)).join('')}`;
}

async function sendAdmin<T>(
  request: APIRequestContext,
  method: 'GET' | 'POST' | 'PUT' | 'DELETE',
  path: string,
  data?: unknown,
  workspaceId?: string,
): Promise<T> {
  const response = await request.fetch(`${apiUrl}${path}`, {
    method,
    data,
    headers: workspaceId ? { 'X-Workspace-Id': workspaceId } : undefined,
  });
  expect(response.ok(), await response.text()).toBeTruthy();
  return (await response.json() as { data: T }).data;
}

async function getPool(request: APIRequestContext, shareAssetId: string) {
  const pools = await sendAdmin<Pool[]>(request, 'GET', '/admin/smart-contracts/pools');
  return pools.find((pool) => pool.shareAssetId === shareAssetId)!;
}

async function createVaultWithShares(request: APIRequestContext) {
  const workspace = await sendAdmin<{ id: string }>(request, 'POST', '/admin/workspaces', { name: uniqueName('Contracts') });
  const vault = await sendAdmin<{ id: string }>(request, 'POST', '/admin/vaults', { name: vaultName }, workspace.id);
  const wallet = await sendAdmin<{ depositAddress: string }>(
    request, 'POST', `/admin/vaults/${vault.id}/wallets`, { assetId: 'ETH' }, workspace.id,
  );
  for (const [assetId, amount] of [['ETH', '1'], [usdcPool, '100']]) {
    await sendAdmin(
      request, 'POST', '/admin/transactions', { assetId, destinationAddress: wallet.depositAddress, amount }, workspace.id,
    );
  }
  return { workspaceId: workspace.id, vaultId: vault.id, address: wallet.depositAddress };
}

async function completeTransaction(request: APIRequestContext, transactionId: string, workspaceId: string) {
  for (const step of ['approve', 'sign', 'broadcast', 'confirm', 'complete']) {
    await sendAdmin(request, 'POST', `/admin/transactions/${transactionId}/${step}`, {}, workspaceId);
  }
}

async function openContracts(page: Page, workspaceId: string) {
  await page.addInitScript(([currentWorkspaceId, email]) => {
    localStorage.setItem('currentUserEmail', email);
    localStorage.setItem('workspaceId', currentWorkspaceId);
  }, [workspaceId, userEmail]);
  await page.goto('/contracts');
  await expect(page.getByRole('heading', { name: /^Contracts/ })).toBeVisible();
}

test('opens the Contracts page from the nav link and the keyboard shortcut', async ({ page, request }) => {
  const { workspaceId } = await createVaultWithShares(request);
  await openContracts(page, workspaceId);
  await expect(page.getByText('All workspaces use the same catalog.')).toBeVisible();

  await page.getByRole('link', { name: 'Assets', exact: true }).click();
  await expect(page).toHaveURL(/\/assets$/);
  await page.getByRole('link', { name: 'Contracts', exact: true }).click();
  await expect(page).toHaveURL(/\/contracts$/);
  await expect(page.getByRole('link', { name: 'Contracts', exact: true })).toHaveClass(/active/);

  await page.goto('/vaults');
  await page.getByTitle('Keyboard shortcuts (?)').click();
  await expect(page.getByText('Navigate to Contracts')).toBeVisible();
  await page.getByRole('button', { name: 'Close', exact: true }).first().click();
  await page.keyboard.press('6');
  await expect(page).toHaveURL(/\/contracts$/);
});

test('shows a short text and the Add pool button for an empty catalog', async ({ page, request }) => {
  const { workspaceId } = await createVaultWithShares(request);
  // Only the browser sees an empty catalog, because all tests use the same database.
  await page.route('**/admin/smart-contracts/pools', (route) => route.fulfill({ json: { data: [], error: null } }));
  await openContracts(page, workspaceId);

  await expect(page.getByText('The catalog has no pools.')).toBeVisible();
  await page.getByRole('button', { name: 'Add pool' }).click();
  await expect(page.getByRole('dialog').getByRole('heading', { name: 'Add pool' })).toBeVisible();
});

test('changes a share price, redeems shares and shows the network records', async ({ page, request }) => {
  const pool = await getPool(request, usdcPool);
  const contract = pool.contracts[0];
  const { workspaceId } = await createVaultWithShares(request);
  await page.context().grantPermissions(['clipboard-read', 'clipboard-write']);

  try {
    await openContracts(page, workspaceId);
    const section = page.locator(`[data-pool="${pool.name}"]`);

    await section.getByRole('button', { name: 'Edit share price' }).click();
    const priceDialog = page.getByRole('dialog');
    await priceDialog.getByLabel('Share price').fill('0');
    await priceDialog.getByRole('button', { name: 'Save share price' }).click();
    await expect(priceDialog.getByRole('alert')).toContainText('above 0');
    await priceDialog.getByLabel('Share price').fill('1.25');
    await priceDialog.getByRole('button', { name: 'Save share price' }).click();
    await expect(priceDialog).toBeHidden();
    await expect(section.getByTestId('share-price')).toHaveText('1.25');

    await section.locator(`tr[data-contract="${contract.name}"]`).getByRole('button', { name: 'Redeem' }).click();
    const redeemDialog = page.getByRole('dialog');
    await redeemDialog.getByPlaceholder('Search by name, ID, or address...').click();
    await redeemDialog.locator('.searchable-select-option', { hasText: vaultName }).click();
    await expect(redeemDialog.getByText(`Available: 100 ${usdcPool}`)).toBeVisible();
    await redeemDialog.getByLabel('Function').selectOption({ label: 'redeem(uint256,address,address)' });
    await redeemDialog.getByLabel('Amount', { exact: true }).fill('40');
    await redeemDialog.getByRole('button', { name: 'Redeem shares' }).click();
    await redeemDialog.getByRole('link', { name: 'Open the transaction' }).click();
    await expect(page).toHaveURL(/\/transactions\/.+/);

    const transactionId = decodeURIComponent(page.url().split('/').pop()!);
    const panel = page.locator('.detail-panel');
    const call = panel.getByTestId('contract-call');
    await expect(call.getByRole('heading', { name: 'Contract call' })).toBeVisible();
    await expect(call).toContainText(contract.name);
    await expect(call).toContainText(contract.address);
    await expect(call).toContainText('0xba087652');
    await expect(panel).toContainText(userEmail);
    await expect(call.locator('[data-network-record]')).toHaveCount(0);
    await call.getByRole('button', { name: 'Copy calldata' }).click();
    await expect.poll(() => page.evaluate(() => navigator.clipboard.readText())).toMatch(/^0xba087652[0-9a-f]{192}$/);

    await completeTransaction(request, transactionId, workspaceId);
    await expect(call.locator('[data-network-record="0"]')).toHaveText(`Sent40 ${usdcPool}`);
    await expect(call.locator('[data-network-record="1"]')).toHaveText('Received50 USDC');
    await expect(page.locator('tbody tr', { hasText: 'Contract call' })).toHaveCount(1);
  } finally {
    await sendAdmin(request, 'PUT', `/admin/smart-contracts/pools/${pool.id}`, { name: pool.name, sharePrice: pool.sharePrice });
  }
});

test('shows the reason of a failed call, and a transfer without the contract section', async ({ page, request }) => {
  const { workspaceId, vaultId } = await createVaultWithShares(request);
  const contract = (await getPool(request, usdcPool)).contracts[0];
  const created = await sendAdmin<{ id: string }>(
    request,
    'POST',
    `/admin/smart-contracts/contracts/${contract.id}/redeem`,
    { vaultAccountId: vaultId, functionSelector: '0xba087652', amount: '500' },
    workspaceId,
  );
  await completeTransaction(request, created.id, workspaceId);
  await openContracts(page, workspaceId);

  await page.goto(`/transactions/${encodeURIComponent(created.id)}`);
  const call = page.locator('.detail-panel').getByTestId('contract-call');
  await expect(call).toContainText('The token balance is too low');
  await expect(call.locator('[data-network-record]')).toHaveCount(0);

  await page.goto('/transactions');
  await page.locator('tbody tr').filter({ hasNotText: 'Contract call' }).first().getByRole('button', { name: 'View' }).click();
  await expect(page.locator('.detail-panel').getByText('Transaction Details')).toBeVisible();
  await expect(page.getByTestId('contract-call')).toHaveCount(0);
});

test('adds a pool and a contract, then pauses, edits and deletes the contract', async ({ page, request }) => {
  const { workspaceId } = await createVaultWithShares(request);
  const poolName = uniqueName('Pool');
  const contractName = uniqueName('Vault contract');
  await openContracts(page, workspaceId);

  await page.getByRole('button', { name: 'Add pool' }).click();
  const poolDialog = page.getByRole('dialog');
  await poolDialog.getByLabel('Name').fill(poolName);
  await poolDialog.getByLabel('Underlying asset').selectOption('USDC');
  await poolDialog.getByLabel('Share asset').selectOption('BTC');
  await poolDialog.getByRole('button', { name: 'Save pool' }).click();
  await expect(poolDialog.getByRole('alert')).toContainText('same native asset');
  await poolDialog.getByLabel('Share asset').selectOption('USDT_ERC20');
  await poolDialog.getByLabel('Share price').fill('1.5');
  await poolDialog.getByRole('button', { name: 'Save pool' }).click();
  await expect(poolDialog).toBeHidden();
  const section = page.locator(`[data-pool="${poolName}"]`);
  await expect(section).toContainText('USDC');
  await expect(section).toContainText('USDT_ERC20');
  await expect(section.getByTestId('share-price')).toHaveText('1.5');

  await section.getByRole('button', { name: 'Add contract' }).click();
  const contractDialog = page.getByRole('dialog');
  const address = uniqueAddress();
  await contractDialog.getByLabel('Name', { exact: true }).fill(contractName);
  await contractDialog.getByLabel('Address', { exact: true }).fill(address);
  await contractDialog.getByRole('button', { name: 'Save contract' }).click();
  await expect(contractDialog.getByRole('alert')).toContainText('one or more functions');
  await contractDialog.getByRole('button', { name: 'Add ERC-4626 functions' }).click();
  await expect(contractDialog.locator('tr[data-function-row]')).toHaveCount(4);
  await contractDialog.getByRole('button', { name: 'Save contract' }).click();
  await expect(contractDialog).toBeHidden();
  const row = section.locator(`tr[data-contract="${contractName}"]`);
  await expect(row).toContainText(address);
  await expect(row).toContainText('Active');

  await row.getByRole('button', { name: 'Pause' }).click();
  await expect(row).toContainText('Paused');
  await row.getByRole('button', { name: 'Resume' }).click();
  await expect(row).toContainText('Active');

  await row.getByRole('button', { name: 'Edit contract' }).click();
  await contractDialog.locator('tr[data-function-row="0"]').getByRole('button', { name: 'Remove' }).click();
  await contractDialog.getByRole('button', { name: 'Save contract' }).click();
  await expect(contractDialog).toBeHidden();
  const saved = await getPoolByName(request, poolName);
  expect(saved.contracts[0].functions).toHaveLength(3);

  page.once('dialog', (dialog) => dialog.dismiss());
  await row.getByRole('button', { name: 'Delete' }).click();
  await expect(row).toBeVisible();
  page.once('dialog', (dialog) => dialog.accept());
  await row.getByRole('button', { name: 'Delete' }).click();
  await expect(row).toHaveCount(0);
  await expect(section).toContainText('This pool has no contracts');
});

test('closes a yield product, changes its reward rate and sets a fault', async ({ page, request }) => {
  const { workspaceId } = await createVaultWithShares(request);
  const apiKey = await getApiKey(request, workspaceId);
  const products = await sendAdmin<Array<{ yieldId: string; rewardRate: string }>>(request, 'GET', '/admin/yield-products');
  const seeded = products.find((product) => product.yieldId === usdtYield)!;
  const enter = () => callProvider(request, apiKey, 'enter', usdtYield);

  try {
    await openContracts(page, workspaceId);
    const row = page.getByRole('region', { name: 'Yield products' }).locator(`tr[data-yield="${usdtYield}"]`);
    await expect(row).toContainText('USDT Prime');
    expect((await enter()).status()).toBe(201);

    await row.getByRole('switch', { name: 'Enter' }).click();
    await expect(row.getByRole('switch', { name: 'Enter' })).toHaveText('Closed');
    await expect(row.getByRole('switch', { name: 'Exit' })).toHaveText('Open');
    expect((await enter()).status()).toBe(412);
    await row.getByRole('switch', { name: 'Enter' }).click();
    await expect(row.getByRole('switch', { name: 'Enter' })).toHaveText('Open');

    await row.getByRole('switch', { name: 'Listed' }).click();
    await expect(row.getByRole('switch', { name: 'Listed' })).toHaveText('No');
    expect((await enter()).status()).toBe(400);
    await row.getByRole('switch', { name: 'Listed' }).click();
    await expect(row.getByRole('switch', { name: 'Listed' })).toHaveText('Yes');

    await row.getByRole('button', { name: 'Edit reward rate' }).click();
    const dialog = page.getByRole('dialog');
    await dialog.getByLabel('Reward rate').fill('5%');
    await dialog.getByRole('button', { name: 'Save reward rate' }).click();
    await expect(dialog.getByRole('alert')).toBeVisible();
    await dialog.getByLabel('Reward rate').fill('0.0777');
    await dialog.getByRole('button', { name: 'Save reward rate' }).click();
    await expect(dialog).toBeHidden();
    await expect(row.getByTestId('yield-reward-rate')).toHaveText('0.0777');

    await expect(row.getByRole('button', { name: 'Remove fault' })).toHaveCount(0);
    await row.getByRole('button', { name: 'Set fault' }).click();
    await dialog.getByLabel('Kind').selectOption('SLOW');
    await dialog.getByLabel('Delay in seconds').fill('7');
    await dialog.getByRole('button', { name: 'Save fault' }).click();
    await expect(dialog).toBeHidden();
    await expect(row.getByTestId('yield-fault')).toHaveText('Slow 7 s');

    await row.getByRole('button', { name: 'Set fault' }).click();
    await dialog.getByLabel('Kind').selectOption('RATE_LIMITED');
    await expect(dialog.getByLabel('Delay in seconds')).toHaveCount(0);
    await dialog.getByLabel('Number of calls').fill('3');
    await dialog.getByRole('button', { name: 'Save fault' }).click();
    await expect(row.getByTestId('yield-fault')).toHaveText('Rate limited, 3 calls left');
    expect((await enter()).status()).toBe(429);
    await expect(row.getByTestId('yield-fault')).toHaveText('Rate limited, 2 calls left', { timeout: 10_000 });

    await row.getByRole('button', { name: 'Remove fault' }).click();
    await expect(row.getByTestId('yield-fault')).toHaveCount(0);
    expect((await enter()).status()).toBe(201);
  } finally {
    // All workspaces use the same products, so the other tests need the seeded data.
    await sendAdmin(request, 'PUT', `/admin/yield-products/${encodeURIComponent(usdtYield)}`, seeded);
  }
});

test('adds a yield product with the ERC-4626 templates', async ({ page, request }) => {
  const { workspaceId } = await createVaultWithShares(request);
  const apiKey = await getApiKey(request, workspaceId);
  const pool = await getPool(request, usdcPool);
  const yieldId = uniqueName('ethereum-usdc-new');
  await openContracts(page, workspaceId);

  try {
    await page.getByRole('button', { name: 'Add product' }).click();
    const dialog = page.getByRole('dialog');
    await dialog.getByLabel('Pool', { exact: true }).selectOption({ label: pool.name });
    await dialog.getByLabel('Yield id').fill('not a yield id');
    await dialog.getByLabel('Name', { exact: true }).fill('New product');
    await dialog.getByLabel('Description').fill('A product of the browser test');
    await dialog.getByLabel('Provider id').fill('test-provider');
    const enter = dialog.getByRole('group', { name: 'Enter' });
    const exit = dialog.getByRole('group', { name: 'Exit' });
    await expect(dialog.getByRole('button', { name: 'Fill ERC-4626 templates' })).toHaveCount(0);
    await enter.getByLabel('Contract').selectOption({ label: pool.contracts[0].name });
    await dialog.getByRole('button', { name: 'Fill ERC-4626 templates' }).click();
    await expect(enter.getByLabel('Calldata template')).toHaveValue('0x6e553f65{assets}{account}');
    await expect(exit.getByLabel('Calldata template')).toHaveValue('0xb460af94{assets}{account}{account}');
    await expect(exit.getByLabel('Step type')).toHaveValue('WITHDRAW');
    await dialog.getByRole('button', { name: 'Save product' }).click();
    await expect(dialog.getByRole('alert')).toBeVisible();
    await dialog.getByLabel('Yield id').fill(yieldId);
    await dialog.getByRole('button', { name: 'Save product' }).click();
    await expect(dialog).toBeHidden();

    const row = page.locator(`tr[data-yield="${yieldId}"]`);
    await expect(row).toContainText('New product');
    await expect(row.getByTestId('yield-share-price')).toHaveText(pool.sharePrice);
    expect((await callProvider(request, apiKey, 'enter', yieldId)).status()).toBe(201);
    expect((await callProvider(request, apiKey, 'exit', yieldId)).status()).toBe(201);
  } finally {
    await request.delete(`${apiUrl}/admin/yield-products/${encodeURIComponent(yieldId)}`);
  }
});

test('shows the token allowances of a vault', async ({ page, request }) => {
  const { workspaceId, vaultId, address } = await createVaultWithShares(request);
  const contract = (await getPool(request, usdcPool)).contracts[0];
  const unknownSpender = uniqueAddress();
  const approve = (spender: string, amount: string) => sendAdmin(
    request,
    'POST',
    '/admin/transactions',
    {
      assetId: 'ETH',
      operation: 'CONTRACT_CALL',
      sourceAddress: address,
      destinationAddress: usdcToken,
      amount: '0',
      contractCallData: `0x095ea7b3${spender.slice(2).toLowerCase().padStart(64, '0')}${amount.padStart(64, '0')}`,
      initialState: 'COMPLETED',
    },
    workspaceId,
  );

  await openContracts(page, workspaceId);
  await page.goto(`/vaults?vaultId=${vaultId}`);
  const section = page.getByRole('region', { name: 'Token allowances' });
  await expect(section.getByText('No token allowances')).toBeVisible();

  // The panel stays open: the list must refresh without a reload.
  await approve(contract.address, (25_500_001).toString(16));
  const known = section.locator('tbody tr', { hasText: contract.name });
  await expect(known).toContainText('USDC');
  await expect(known).toContainText('25.500001');
  await expect(known).toContainText(new RegExp(contract.address, 'i'));

  await approve(unknownSpender, 'f'.repeat(64));
  const unknown = section.locator('tbody tr', { hasText: 'Unknown contract' });
  await expect(unknown).toContainText('Unlimited');
  await expect(unknown).toContainText(new RegExp(unknownSpender, 'i'));
  await expect(section.locator('tbody tr')).toHaveCount(2);
});

async function getApiKey(request: APIRequestContext, workspaceId: string) {
  const workspaces = await sendAdmin<Array<{ id: string; apiKeys: Array<{ key: string }> }>>(request, 'GET', '/admin/workspaces');
  return workspaces.find((workspace) => workspace.id === workspaceId)!.apiKeys[0].key;
}

function callProvider(request: APIRequestContext, apiKey: string, direction: 'enter' | 'exit', yieldId: string) {
  return request.post(`${apiUrl}/yield-provider/v1/actions/${direction}`, {
    headers: { 'X-API-Key': apiKey },
    data: { yieldId, address: anyAddress, arguments: { amount: '1', skipPrechecks: true } },
  });
}

async function getPoolByName(request: APIRequestContext, name: string) {
  const pools = await sendAdmin<Array<Pool & { contracts: Array<Contract & { functions: unknown[] }> }>>(
    request, 'GET', '/admin/smart-contracts/pools',
  );
  return pools.find((pool) => pool.name === name)!;
}
