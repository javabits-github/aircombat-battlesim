import { defineConfig } from '@playwright/test';

// E5/J4: the in-browser smoke leg. `npm test` serves the *published* bundle with
// serve.mjs (BUNDLE_DIR, default ../../bundle/wwwroot); CI publishes it first.
// Opt-in locally - the .NET build and the xunit suite never depend on Node.
export default defineConfig({
  testDir: '.',
  // One browser and one test at a time: the assertions are about the live WASM frame,
  // not throughput, and serial execution makes a failure's trace unambiguous.
  fullyParallel: false,
  workers: 1,
  timeout: 90_000,
  expect: { timeout: 30_000 },
  // CI reads annotations (the same self-explaining runs as the .NET jobs); locally a
  // plain list is enough.
  reporter: process.env.CI ? [['list'], ['github']] : 'list',
  use: {
    baseURL: 'http://127.0.0.1:4173',
    headless: true,
    viewport: { width: 1280, height: 900 },
    trace: 'retain-on-failure',
    screenshot: 'only-on-failure',
  },
  // The static host - the same shell, MIME types, and SPA fallback a real deployment has.
  webServer: {
    command: 'node serve.mjs',
    url: 'http://127.0.0.1:4173/',
    reuseExistingServer: !process.env.CI,
    timeout: 30_000,
  },
  projects: [{ name: 'chromium', use: { browserName: 'chromium' } }],
});
