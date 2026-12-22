import { defineConfig, devices } from '@playwright/test';
import { APP_URL, API_URL } from './e2e/support/env.ts';

/**
 * End-to-end tests: a real browser against the real Vite dev server, the real
 * API and PostgreSQL. Runs on its own ports (Vite :5174, API :5055) so it never
 * collides with dev servers on :5173 / :5000. See README.md ("End-to-end tests").
 */
export default defineConfig({
  testDir: './e2e',
  // One browser, one API process, shared seeded data: the suite is sequential.
  workers: 1,
  fullyParallel: false,
  timeout: 60_000,
  expect: { timeout: 10_000 },
  globalSetup: './e2e/support/global-setup.ts',
  reporter: [['list'], ['html', { open: 'never', outputFolder: 'playwright-report' }]],
  outputDir: 'test-results',
  use: {
    ...devices['Desktop Chrome'],
    baseURL: APP_URL,
    // E2E_BROWSER_CHANNEL=chrome|msedge uses an installed browser instead of
    // Playwright's bundled Chromium.
    channel: process.env.E2E_BROWSER_CHANNEL,
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
  },
  webServer: {
    // --bypass-lock: Vite 8 allows one dev server per project by default; this
    // test instance (own port, own API URL) must coexist with `npm run dev`.
    command: `npx vite --host 127.0.0.1 --port ${new URL(APP_URL).port} --strictPort --bypass-lock`,
    url: APP_URL,
    reuseExistingServer: false,
    timeout: 60_000,
    // Point this Vite instance at the test API (process env beats .env files).
    env: { VITE_API_BASE_URL: API_URL },
  },
});
