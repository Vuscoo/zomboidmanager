const { test, describe, before, after, beforeEach, afterEach } = require("node:test");
const assert = require("node:assert/strict");
const { launchBrowser, openApp } = require("../support/app-harness");

describe("restart schedule and server update options", () => {
  let browser;
  let app;

  before(async () => { browser = await launchBrowser(); });
  after(async () => { await browser.close(); });
  beforeEach(async () => {
    app = await openApp(browser);
    await app.page.evaluate(() => {
      document.querySelector("#tab-restarts").classList.remove("hidden");
    });
    await app.send({
      type: "settings_data",
      payload: {
        uiLanguage: "en",
        selectedHours: [3],
        restartTimes: [{ time: "04:30", days: [1, 5] }],
        schedulerActive: true,
        nextRestart: { time: "04:30", day: 5, daysAhead: 2 },
        restartAfterCrash: true
      }
    });
    await app.clearSent();
  });
  afterEach(async () => {
    assert.deepEqual(app.errors, []);
    await app.close();
  });

  test("times can be added, changed, and saved with the hours", async () => {
    assert.equal(await app.text("#next-restart"), "Next restart: Fri 04:30");
    await app.click("#restart-time-add");
    const row = ".restart-time-row:last-child ";
    await app.setValue(row + "input", "18:15");
    await app.click(row + "[data-day='0']");
    await app.click("#hours-save");
    assert.deepEqual(await app.sent(), [{
      action: "save_hours",
      data: { hours: [3], times: [{ time: "04:30", days: [1, 5] }, { time: "18:15", days: [0] }] }
    }]);
  });

  test("an empty time is not saved, a removed one is gone", async () => {
    await app.setValue(".restart-time-row input", "");
    await app.click("#hours-save");
    assert.deepEqual(await app.sent(), []);

    await app.click(".restart-time-row .btn");
    await app.click("#hours-save");
    assert.deepEqual((await app.lastSent()).data, { hours: [3], times: [] });
  });

  test("a language change keeps unsaved times and translates the days", async () => {
    await app.setValue(".restart-time-row input", "05:45");
    await app.send({ type: "language_saved", payload: { language: "de" } });
    assert.equal(await app.value(".restart-time-row input"), "05:45");
    assert.match(await app.text(".restart-time-row [data-day='3']"), /^Mi/);
    assert.match(await app.text("#next-restart"), /^Nächster Neustart: Fr/);
  });

  test("scheduler without any time says so", async () => {
    await app.send({ type: "scheduler_status", payload: { active: true, nextRestart: null } });
    assert.equal(await app.text("#next-restart"), "No restart time selected");
    await app.send({ type: "scheduler_status", payload: { active: false, nextRestart: null } });
    assert.equal(await app.text("#next-restart"), "");
  });

  test("crash restart shows and saves its state", async () => {
    assert.equal(await app.page.locator("#crash-restart-enabled").isChecked(), true);
    await app.click("#crash-restart-enabled");
    assert.deepEqual(await app.sent(), [{ action: "save_crash_restart", data: { enabled: false } }]);
  });

  test("the update dialog sends the chosen options, or nothing when cancelled", async () => {
    const prompt = {
      type: "confirm_update",
      payload: { message: "Update?", backupFirst: true, warnPlayers: true, startAfter: false }
    };
    await app.send(prompt);
    await app.click("#options-modal-cancel");
    assert.deepEqual(await app.sent(), []);

    await app.send(prompt);
    await app.click("[data-option='warnPlayers']");
    await app.click("#options-modal-confirm");
    const sent = (await app.sent()).filter((entry) => entry.action === "update_server_confirmed");
    assert.deepEqual(sent.map((entry) => entry.data), [{ backupFirst: true, warnPlayers: false, startAfter: false }]);
  });
});
