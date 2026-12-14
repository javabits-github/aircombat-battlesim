import { expect, test } from '@playwright/test';

// E5 (C8's residual) / J4: nothing else executes the published WASM in a real browser -
// the C# bundle tests pin the artifact's *shape* and the shipped JS, not its runtime.
// This test boots the published viewer, waits for a live rendered frame (the HUD clock
// advancing, aircraft on the map, squadrons in the list - all fed by the sim->frame->view
// seam), and fails on any console error or uncaught page error. A runtime break (a
// missing .wasm, a JS host regression, an interop failure) turns the page red here.
test('the published viewer boots, renders a live frame, and logs no errors', async ({ page }) => {
  const errors: string[] = [];
  page.on('console', (message) => {
    if (message.type() === 'error') {
      const detail = `console: ${message.text()}`;
      errors.push(detail);
      // Mirror the error into the job log as it happens: a broken bundle usually fails
      // an assertion before the final clean-console check, and the 404/runtime error is
      // the explanation (the trace carries it too, but the log should stand alone).
      process.stderr.write(`[viewer] ${detail}\n`);
    }
  });
  page.on('pageerror', (error) => errors.push(`pageerror: ${error.message}`));

  await page.goto('/');

  // The shell (E4): the title and the version chip come from the WASM build, so seeing
  // them means the app assembly loaded and executed - not just that the HTML was served.
  await expect(page).toHaveTitle(/AirCombat/);
  await expect(page.locator('header.topbar .version')).toHaveText(/^v\d+\.\d+\.\d+$/);

  // The first frame: the HUD clock, the five stat rows, and the squadron list are all
  // rendered from FrameData by the same loop that advances the sim.
  const clock = page.locator('aside.hud .clock');
  await expect(clock).toHaveText(/^\d{2}:\d{2}$/);
  await expect(page.locator('aside.hud .stats .stat')).toHaveCount(5);
  await expect(page.locator('.squadrons .squadron')).not.toHaveCount(0);

  // The map drew the battle: the flat ground diamond (the default map), and at least
  // one projected entity group with an aircraft dart polygon.
  await expect(page.locator('svg.map polygon.map-ground')).toHaveCount(1);
  await expect(page.locator('svg.map g[transform] polygon').first()).toBeVisible();
  const blueAircraft = page.locator('.stats .stat', { hasText: 'Blue aircraft' }).locator('b');
  await expect(blueAircraft).toHaveText(/^\d+$/);
  expect(Number(await blueAircraft.textContent())).toBeGreaterThan(0);

  // The loop is live: the clock advances within a few display frames (10 Hz; the sim
  // clock ticks 0.1 s per tick, so a whole displayed second is ~1 s of wall time).
  const first = await clock.textContent();
  await expect.poll(async () => clock.textContent(), { timeout: 30_000 }).not.toBe(first);

  // Give the runtime one more paint after the advance, then assert a clean console.
  await page.waitForTimeout(500);
  expect(errors, `the viewer logged ${errors.length} error(s):\n${errors.join('\n')}`).toEqual([]);
});
