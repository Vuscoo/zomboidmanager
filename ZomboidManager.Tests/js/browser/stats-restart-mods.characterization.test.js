const { test, describe, before, after, beforeEach, afterEach } = require("node:test");
const assert = require("node:assert/strict");
const { launchBrowser, openApp } = require("../support/app-harness");

function statsPayload(restarts) {
  const now = Date.now();
  return {
    type: "stats_history",
    payload: {
      range: "24h",
      fromTs: now - 24 * 60 * 60 * 1000,
      toTs: now,
      intervalMinutes: 2,
      retentionDays: 30,
      sampleCount: 0,
      samples: [],
      restarts,
      uptime: { hasData: false, percent: 0 }
    }
  };
}

describe("statistics restart history with mod updates", () => {
  let browser;
  let app;

  before(async () => { browser = await launchBrowser(); });
  after(async () => { await browser.close(); });

  beforeEach(async () => {
    app = await openApp(browser);
    await app.page.evaluate(() => window.switchTab("stats"));
    await app.clearSent();
  });

  afterEach(async () => {
    assert.deepEqual(app.errors, []);
    await app.close();
  });

  test("mod-update rows list the updated mods with Steam Workshop links", async () => {
    const now = Date.now();
    await app.send(statsPayload([
      {
        t: now - 60000,
        reason: "mod-update",
        at: "19.12.2026 12:00:00",
        mods: [
          { workshopId: "111", name: "Some Mod", steamUrl: "https://steamcommunity.com/sharedfiles/filedetails/?id=111" },
          { workshopId: "222", name: "RV Military", steamUrl: "https://steamcommunity.com/sharedfiles/filedetails/?id=222" }
        ]
      },
      { t: now - 120000, reason: "scheduled", at: "19.12.2026 11:00:00", mods: [] }
    ]));

    const modRow = app.page.locator('.stats-restart-item[data-reason="mod-update"]');
    assert.equal(await modRow.locator(".stats-restart-reason").textContent(), "Mod update (2)");
    assert.deepEqual(
      await modRow.locator(".stats-mod-link").allTextContents(),
      ["Some Mod", "RV Military"]
    );
    assert.equal(await modRow.locator(".stats-restart-mods-note").count(), 0);
    assert.equal(await app.page.locator('.stats-restart-item[data-reason="scheduled"] .stats-restart-mods').count(), 0);

    await modRow.locator(".stats-mod-link").first().click();
    assert.deepEqual(await app.sent(), [
      { action: "open_url", data: { url: "https://steamcommunity.com/sharedfiles/filedetails/?id=111" } }
    ]);
  });

  test("older mod-update rows without details explain that mod names were not recorded", async () => {
    await app.send(statsPayload([
      { t: Date.now() - 60000, reason: "mod-update", at: "19.12.2026 12:00:00", mods: [] }
    ]));

    const row = app.page.locator('.stats-restart-item[data-reason="mod-update"]');
    assert.equal(await row.locator(".stats-restart-reason").textContent(), "Mod update");
    assert.equal(await row.locator(".stats-mod-link").count(), 0);
    assert.match(await row.locator(".stats-restart-mods-note").textContent(), /not recorded/);
  });

  test("mod names are rendered as text, not HTML", async () => {
    await app.send(statsPayload([
      {
        t: Date.now() - 60000,
        reason: "mod-update",
        mods: [{ workshopId: "333", name: "<img src=x onerror=alert(1)>", steamUrl: "https://steamcommunity.com/sharedfiles/filedetails/?id=333" }]
      }
    ]));

    const row = app.page.locator('.stats-restart-item[data-reason="mod-update"]');
    assert.equal(await row.locator("img").count(), 0);
    assert.equal(await row.locator(".stats-mod-link").textContent(), "<img src=x onerror=alert(1)>");
  });
});
