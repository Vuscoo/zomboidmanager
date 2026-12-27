const { test, describe, before, after, beforeEach, afterEach } = require("node:test");
const assert = require("node:assert/strict");
const { launchBrowser, openApp } = require("../support/app-harness");

const INFO = {
  type: "reset_map_info",
  payload: {
    success: true,
    configured: true,
    worldName: "servertest",
    worldPath: "C:\\Zomboid\\Saves\\Multiplayer\\servertest",
    worldExists: true,
    fileCount: 1234,
    sizeLabel: "15.2 MB",
    hasPlayersDb: true,
    serverRunning: false,
    rconConfigured: true
  }
};

describe("reset map tool", () => {
  let browser;
  let app;

  before(async () => { browser = await launchBrowser(); });
  after(async () => { await browser.close(); });

  beforeEach(async () => {
    app = await openApp(browser);
    await app.page.evaluate(() => {
      document.querySelector("#tab-tools").classList.remove("hidden");
      window.openResetMapTool();
    });
    await app.send(INFO);
    await app.clearSent();
  });

  afterEach(async () => {
    assert.deepEqual(app.errors, []);
    await app.close();
  });

  test("shows the world and save details and enables reset", async () => {
    const info = await app.text("#reset-map-info");
    assert.match(info, /servertest/);
    assert.match(info, /1,234 files/);
    assert.match(info, /15\.2 MB/);
    assert.match(info, /Stopped/);
    assert.equal(await app.page.locator("#reset-map-start").isDisabled(), false);
  });

  test("confirmation sends the selected mode and checked options", async () => {
    await app.page.check("#reset-mode-keep-players");
    await app.click("#reset-map-start");
    assert.equal(await app.page.locator("#options-modal").isVisible(), true);
    assert.match(await app.text("#options-modal-message"), /players\.db/);
    await app.click("#options-modal-confirm");
    assert.deepEqual(await app.sent(), [{
      action: "reset_map",
      data: { mode: "keepPlayers", backupFirst: true, startAfter: true }
    }]);
    assert.equal(await app.page.locator("#reset-map-start").isDisabled(), true);
  });

  test("declining the confirmation sends nothing and leaves reset enabled", async () => {
    await app.click("#reset-map-start");
    await app.click("#options-modal-cancel");
    assert.deepEqual(await app.sent(), []);
    assert.equal(await app.page.locator("#reset-map-start").isDisabled(), false);
  });

  test("a missing save disables reset and explains why", async () => {
    await app.send({
      type: "reset_map_info",
      payload: { ...INFO.payload, worldExists: false, fileCount: 0, sizeLabel: "", hasPlayersDb: false }
    });
    assert.equal(await app.page.locator("#reset-map-start").isDisabled(), true);
    assert.match(await app.text("#reset-map-info"), /No world save folder/);
  });

  test("a running server without RCON disables reset and warns", async () => {
    await app.send({
      type: "reset_map_info",
      payload: { ...INFO.payload, serverRunning: true, rconConfigured: false }
    });
    assert.equal(await app.page.locator("#reset-map-start").isDisabled(), true);
    assert.match(await app.text("#reset-map-info"), /RCON is required/);
  });

  test("missing players.db shows the keep-characters note only in that mode", async () => {
    await app.send({
      type: "reset_map_info",
      payload: { ...INFO.payload, hasPlayersDb: false }
    });
    assert.equal(await app.page.locator("#reset-keep-players-note").isVisible(), false);
    await app.page.check("#reset-mode-keep-players");
    assert.equal(await app.page.locator("#reset-keep-players-note").isVisible(), true);
    await app.page.check("#reset-mode-full");
    assert.equal(await app.page.locator("#reset-keep-players-note").isVisible(), false);
  });

  test("reset progress uses its own title and the result refreshes the tool", async () => {
    await app.click("#reset-map-start");
    await app.click("#options-modal-confirm");
    await app.clearSent();
    await app.send({
      type: "backup_progress",
      payload: { operation: "reset", active: true, done: 0, total: 0, percent: 0, file: "Deleting the world save.", cancellable: false }
    });
    assert.equal(await app.text("#backup-progress-title"), "Resetting map.");
    assert.equal(await app.page.locator("#backup-progress-cancel").isDisabled(), true);

    await app.send({
      type: "backup_result",
      payload: { operation: "reset", success: true, message: "Map servertest was reset." }
    });
    assert.deepEqual((await app.sent()).map((entry) => entry.action), ["get_reset_map_info", "list_backups"]);
    assert.equal(await app.page.locator("#backup-progress-modal").isVisible(), false);
  });
});
