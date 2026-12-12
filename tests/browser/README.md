# Browser smoke test (E5 + J4)

The one test that **executes** the published web viewer in a real browser. The xunit
suite (`tests/AirCombat.Web.Tests`) pins the bundle's shape (publish integrity, the
fingerprinted WASM payload, the embedded data) and the dev server's serving, but it
never runs the WASM. This Playwright test does: it loads the published bundle, waits
for the HUD clock to advance and the map/squadron panels to render, and fails on any
console error or uncaught page error.

It is **opt-in and CI-only**: Node is not part of the .NET build, so
`dotnet build` / `dotnet test` stay dependency-free. CI runs it in
`.github/workflows/browser.yml` on the GitHub mirror (decision 3); on the Gitea host
the job is skipped, like the Pages deploy.

## What it asserts

- the shell boots from the WASM: the page title and the version chip (E4's
  `BuildInfo`), not just the served HTML;
- a live frame: the HUD clock matches `mm:ss` and then **advances** (the sim loop is
  running), five HUD stat rows, the squadron list, the flat-map ground diamond, and
  at least one projected aircraft dart;
- the console is clean — no `console.error` and no `pageerror` for the whole run.

## Run it locally

```
dotnet publish src/AirCombat.Web -c Release -o bundle --nologo
cd tests/browser
npm ci
npx playwright install --with-deps chromium   # first time only
BUNDLE_DIR="$PWD/../../bundle/wwwroot" npm test
```

`serve.mjs` serves `BUNDLE_DIR` (default `../../bundle/wwwroot`) on
`http://127.0.0.1:4173` with the MIME types a static host uses (`application/wasm`
included) and 404s anything missing — it deliberately has no SPA route fallback,
because the deployed site is static (`StaticWebAssetSpaFallbackEnabled` is false).
Playwright starts and stops it via `webServer` in `playwright.config.ts`.

Without the browser install, the test fails at launch with a missing shared library
(`libnspr4.so` etc.) — `--with-deps` is what installs them. On a machine where that is
unavailable, the CI job is the supported way to run it.

## Proving it catches a broken bundle

Delete the runtime WASM from a copy of the publish and point `BUNDLE_DIR` at it:

```
cp -r bundle/wwwroot /tmp/broken
rm /tmp/broken/_framework/dotnet.native.*.wasm
BUNDLE_DIR=/tmp/broken npm test     # fails: the app never boots (and the 404 is logged)
```

The J4 CHANGELOG entry records the measured pass/fail on `main`.
