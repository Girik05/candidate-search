import { expect, test, type Page, type Request } from '@playwright/test';
import { startApi, stopApi } from './support/api.ts';
import { API_URL, USER } from './support/env.ts';

// One logged-in browser session walks through the app in order, the way a
// user would; later tests build on the state earlier ones leave behind.
test.describe.configure({ mode: 'serial' });

let page: Page;
const pageErrors: string[] = [];
const searchRequests: Request[] = [];
const protectedRequests: Request[] = [];
const abortedSearches: string[] = [];

const isSearch = (url: string) => url.startsWith(`${API_URL}/api/candidates/search`);
const isProtected = (url: string) => url.startsWith(`${API_URL}/api/candidates/`);
const isFilterOptions = (url: string) => url.startsWith(`${API_URL}/api/candidates/filter-options`);
const tableRows = () => page.locator('table.results tbody tr');
const locationInput = () => page.getByLabel('Location');
const searchButton = () => page.getByRole('button', { name: 'Search', exact: true });
const resetButton = () => page.getByRole('button', { name: 'Reset', exact: true });

/** Waits until no search request is in flight and the table is settled. */
async function settled(): Promise<void> {
  await expect(page.locator('.table-wrap')).toHaveAttribute('aria-busy', 'false');
}

/** Text of the first cell (name) of every data row. */
function names(): Promise<string[]> {
  return tableRows().evaluateAll((trs: HTMLTableRowElement[]) =>
    trs.filter((tr) => tr.querySelector('.state-row') === null).map((tr) => tr.cells[0]?.textContent ?? ''),
  );
}

function column(index: number): Promise<string[]> {
  return tableRows().evaluateAll((trs: HTMLTableRowElement[], i: number) => trs.map((tr) => tr.cells[i]?.textContent ?? ''), index);
}

async function login(password: string = USER.password): Promise<void> {
  await page.getByLabel('Email').fill(USER.email);
  await page.getByLabel('Password').fill(password);
  await page.getByRole('button', { name: 'Login' }).click();
}

test.beforeAll(async ({ browser }) => {
  await startApi();
  page = await browser.newPage();
  page.on('pageerror', (e) => pageErrors.push(e.message));
  page.on('console', (m) => {
    // Network failures we cause on purpose (401s, stopped API) are logged by the
    // browser itself as "Failed to load resource"; anything else is an app error.
    if (m.type() === 'error' && !m.text().startsWith('Failed to load resource')) pageErrors.push(m.text());
  });
  page.on('request', (r) => {
    if (isSearch(r.url())) searchRequests.push(r);
    if (isProtected(r.url())) protectedRequests.push(r);
  });
  page.on('requestfailed', (r) => {
    if (isSearch(r.url())) abortedSearches.push(r.url());
  });
});

test.afterAll(async () => {
  await page.close();
  await stopApi();
});

test('login with a wrong password shows the API message, no crash', async () => {
  await page.goto('/login');
  await login('WrongPass@1');
  await expect(page.getByRole('alert')).toHaveText('Email or password is incorrect.');
  await expect(page).toHaveURL(/\/login$/);
});

interface FilterOptionsBody {
  educations: string[];
  genders: string[];
}
let filterOptions: FilterOptionsBody | null = null;

function isFilterOptionsBody(v: unknown): v is FilterOptionsBody {
  if (typeof v !== 'object' || v === null || !('educations' in v) || !('genders' in v)) return false;
  const { educations, genders } = v;
  return (
    Array.isArray(educations) &&
    educations.every((e) => typeof e === 'string') &&
    Array.isArray(genders) &&
    genders.every((g) => typeof g === 'string')
  );
}

test('login success routes to search and stores the token', async () => {
  const optionsResponse = page.waitForResponse((r) => isFilterOptions(r.url()) && r.status() === 200);
  await login();
  await expect(page).toHaveURL(/\/search/);
  const body: unknown = await (await optionsResponse).json();
  filterOptions = isFilterOptionsBody(body) ? body : null;
  const token = await page.evaluate(() => localStorage.getItem('candidateSearch.token'));
  expect(token?.split('.')).toHaveLength(3); // a JWT
  await settled();
});

test('search with no filters loads and shows rows, excluding the caller', async () => {
  const rows = await names();
  expect(rows.length).toBeGreaterThan(0);
  expect(rows).not.toContain(USER.name);
  await expect(page.locator('.pagination .summary')).toContainText('candidates');
});

test('every protected request sends Authorization: Bearer <token>', async () => {
  expect(searchRequests.length).toBeGreaterThan(0);
  expect(protectedRequests.some((r) => isFilterOptions(r.url()))).toBe(true);
  for (const r of protectedRequests) expect(r.headers().authorization).toMatch(/^Bearer ey/);
});

test('education checkboxes and gender dropdown are rendered from the API, not a local copy', async () => {
  expect(filterOptions).not.toBeNull();
  const checkboxLabels = await page.locator('.filters .checks label').allTextContents();
  expect(checkboxLabels).toEqual(filterOptions?.educations);
  const genderChoices = await page.getByLabel('Gender').locator('option').allTextContents();
  expect(genderChoices).toEqual(['Any', ...(filterOptions?.genders ?? [])]);
});

test('an education value outside the old hard-coded five (B.Sc) can be filtered', async () => {
  await page.getByLabel('B.Sc', { exact: true }).check();
  await expect(page).toHaveURL(/education=B\.Sc/);
  await settled();
  const educations = await column(2);
  expect(educations.length).toBeGreaterThan(0);
  for (const e of educations) expect(e).toBe('B.Sc');
  await page.getByLabel('B.Sc', { exact: true }).uncheck();
  await expect(page).not.toHaveURL(/education=/);
  await settled();
});

test('education checkboxes produce ?education=B.Tech,MBA', async () => {
  const request = page.waitForRequest((r) => isSearch(r.url()) && r.url().includes('education='));
  await page.getByLabel('B.Tech', { exact: true }).check();
  await page.getByLabel('MBA', { exact: true }).check();
  const url = (await request).url();
  await settled();
  const final = searchRequests.at(-1)?.url() ?? url;
  expect(final).toContain('?education=B.Tech,MBA&');
  expect(final).not.toContain('%2C');
  expect(page.url()).toContain('/search?education=B.Tech,MBA');
  for (const e of await column(2)) expect(['B.Tech', 'MBA']).toContain(e);
});

test('one Search with changed filters makes exactly one request', async () => {
  await resetButton().click();
  await settled();
  const before = searchRequests.length;
  await locationInput().fill('Atlantis');
  await searchButton().click();
  await settled();
  await page.waitForTimeout(600); // longer than the debounce: nothing else may fire
  const fired = searchRequests.slice(before).map((r) => r.url());
  expect(fired).toHaveLength(1);
  expect(fired[0]).toContain('location=Atlantis');
});

test('filters that match nothing show the empty state, not a blank table', async () => {
  await expect(tableRows()).toHaveCount(1);
  await expect(tableRows().first()).toHaveText('No candidates match your filters.');
});

test('a visible loading state while a request is in flight', async () => {
  await page.route('**/api/candidates/search**', async (route) => {
    await new Promise((r) => setTimeout(r, 1500));
    await route.continue().catch(() => {}); // the app may have aborted it
  });
  await locationInput().fill('Kochi');
  await searchButton().click();
  await expect(page.locator('.status')).toHaveText('Loading candidates…');
  await expect(page.locator('.table-wrap')).toHaveAttribute('aria-busy', 'true');
  await expect(tableRows().first()).toHaveText('Loading candidates…');
  await settled();
  await page.unroute('**/api/candidates/search**');
});

test('stale-response guard: a slower older response never overwrites a newer one', async () => {
  await page.route('**/api/candidates/search**', async (route) => {
    if (route.request().url().includes('location=Mumbai')) await new Promise((r) => setTimeout(r, 2500));
    await route.continue().catch(() => {});
  });
  const abortedBefore = abortedSearches.length;
  await locationInput().fill('Mumbai');
  await searchButton().click(); // slow
  await page.waitForTimeout(200);
  await locationInput().fill('Pune');
  await searchButton().click(); // fast
  await page.waitForTimeout(3500); // past the moment the Mumbai response would land
  const locations = await column(3);
  expect(locations.length).toBeGreaterThan(0);
  for (const l of locations) expect(l).toBe('Pune');
  expect(abortedSearches.slice(abortedBefore).some((u) => u.includes('location=Mumbai'))).toBe(true);
  await page.unroute('**/api/candidates/search**');
});

test('prev disabled on page 1, next disabled on the last page', async () => {
  await resetButton().click();
  await settled();
  await page.getByLabel('Rows per page').selectOption('10');
  await settled();
  const prev = page.getByRole('button', { name: /Prev/ });
  const next = page.getByRole('button', { name: /Next/ });
  const pager = page.locator('.pager span');

  await expect(pager).toHaveText(/^Page 1 of \d+$/);
  const totalPages = Number((await pager.textContent())?.match(/of (\d+)/)?.[1]);
  expect(totalPages).toBeGreaterThan(1); // the seed has more than one page of 10
  await expect(prev).toBeDisabled();
  await expect(next).toBeEnabled();

  for (let p = 2; p <= totalPages; p++) {
    await next.click();
    await settled();
    await expect(pager).toHaveText(`Page ${p} of ${totalPages}`);
  }
  await expect(next).toBeDisabled();
  await expect(prev).toBeEnabled();
});

test('Reset clears the filters AND returns to page 1', async () => {
  expect(page.url()).toContain('page=');
  await resetButton().click();
  await settled();
  expect(page.url()).not.toContain('page=');
  await expect(page.locator('.pager span')).toHaveText(/^Page 1 of /);
  await expect(locationInput()).toHaveValue('');
});

test('filters live in the URL and survive a refresh', async () => {
  await page.getByLabel('PhD', { exact: true }).check();
  await page.getByLabel('Minimum age').fill('30');
  await page.getByLabel('Minimum age').blur();
  await expect(page).toHaveURL(/minAge=30/);
  await expect(page).toHaveURL(/education=PhD/);
  await settled();
  const before = await names();
  await page.reload();
  await settled();
  expect(await names()).toEqual(before);
  await expect(page.getByLabel('PhD', { exact: true })).toBeChecked();
  await expect(page.getByLabel('Minimum age')).toHaveValue('30');
});

test('backend stopped mid-session: a readable error, not a blank page', async () => {
  await resetButton().click();
  await settled();
  await stopApi();
  await searchButton().click();
  const error = page.locator('td.state-row.error');
  await expect(error).toContainText('Search failed.');
  await expect(error).toContainText('Could not reach the server');
  await expect(error.getByRole('button', { name: 'Retry' })).toBeVisible();
});

test('expired token: token cleared, redirected to login, session-expired message', async () => {
  await startApi({ Jwt__ExpiresInSeconds: '5' });
  await page.goto('/login');
  await login();
  await expect(page).toHaveURL(/\/search/);
  await settled();
  expect((await names()).length).toBeGreaterThan(0); // the fresh token works

  await page.waitForTimeout(6000);
  const response = page.waitForResponse((r) => isSearch(r.url()));
  await searchButton().click();
  const r = await response;
  expect(r.status()).toBe(401);
  expect(await r.headerValue('x-token-expired')).toBe('true');

  await expect(page).toHaveURL(/\/login$/);
  await expect(page.getByRole('status')).toHaveText('Your session has expired. Please log in again.');
  expect(await page.evaluate(() => localStorage.getItem('candidateSearch.token'))).toBeNull();
});

test('after logging in again the user is back on the search screen', async () => {
  await login();
  await expect(page).toHaveURL(/\/search/);
  await settled();
});

test('no unhandled exceptions or promise rejections during the whole run', () => {
  expect(pageErrors).toEqual([]);
});
