const { test, describe, before, after, beforeEach, afterEach } = require("node:test");
const assert = require("node:assert/strict");
const { launchBrowser, openApp } = require("../support/app-harness");

const LIST = {
  type: "backup_list",
  payload: {
    backups: [
      { name: "2026-12-06.zip", createdAt: "2026-12-06 03:00:00", sizeLabel: "82 MB", isZip: true, path: "C:\\B\\2026-12-06.zip" },
      { name: "old-folder", createdAt: "2026-08-01 03:00:00", sizeLabel: "", isZip: false, path: "C:\\B\\old-folder" },
      { name: "<b>x</b>\".zip", createdAt: "", sizeLabel: "", isZip: true, path: "" }
    ]
  }
};

describe("backup restore", () => {
  let browser;
  let app;

  before(async () => { browser = await launchBrowser(); });
  after(async () => { await browser.close(); });
  beforeEach(async () => {
    app = await openApp(browser);
    await app.page.evaluate(() => {
      document.querySelector("#tab-tools").classList.remove("hidden");
      window.openBackupTool();
    });
    await app.send(LIST);
    await app.clearSent();
  });
  afterEach(async () => {
    assert.deepEqual(app.errors, []);
    await app.close();
  });

  test("backups are in a dropdown, only zips can be restored, names are escaped", async () => {
    const names = await app.page.locator("#backup-select option")
      .evaluateAll((options) => options.map((option) => option.value));
    assert.deepEqual(names, ["2026-12-06.zip", "old-folder", "<b>x</b>\".zip"]);
    assert.equal(await app.page.locator("#backup-list b").count(), 0);
    assert.equal(await app.text("#backup-selected-path"), "C:\\B\\2026-12-06.zip");

    await app.page.selectOption("#backup-select", "old-folder");
    assert.equal(await app.text("#backup-selected-path"), "C:\\B\\old-folder");
    assert.equal(await app.page.locator("#backup-restore").isVisible(), false);

    await app.page.selectOption("#backup-select", "<b>x</b>\".zip");
    await app.click("#backup-restore");
    await app.click("#options-modal-confirm");
    assert.equal((await app.lastSent()).data.name, "<b>x</b>\".zip");
  });

  test("a refresh keeps an older choice, otherwise the newest backup is shown", async () => {
    const newer = { name: "2026-12-07.zip", isZip: true };
    const newest = { name: "2026-12-08.zip", isZip: true };
    const send = (...added) => app.send({
      type: "backup_list", payload: { backups: [...added, ...LIST.payload.backups] }
    });
    await send(newer);
    assert.equal(await app.value("#backup-select"), "2026-12-07.zip");
    await app.page.selectOption("#backup-select", "2026-12-06.zip");
    await send(newest, newer);
    assert.equal(await app.value("#backup-select"), "2026-12-06.zip");

    await app.send({ type: "backup_list", payload: { backups: [] } });
    assert.equal(await app.page.locator("#backup-picker").isVisible(), false);
    assert.equal(await app.page.locator("#backup-empty").isVisible(), true);
  });

  test("the next backup follows the selected language", async () => {
    await app.send({
      type: "backup_schedule_status",
      payload: { backupSchedule: { enabled: true, mode: "recurring", days: [3], time: "03:00", nextBackupAt: "2026-12-16T03:00:00" } }
    });
    assert.match(await app.text("#backup-next-label"), /^Next backup: Wednesday.*03:00$/);
    await app.send({ type: "language_saved", payload: { language: "de" } });
    assert.match(await app.text("#backup-next-label"), /^Nächstes Backup: Mittwoch.*03:00$/);
  });

  test("restore sends the name after confirmation", async () => {
    await app.send({ type: "backup_list", payload: { ...LIST.payload, restoreStartAfter: true } });
    await app.click("#backup-restore");
    assert.deepEqual(await app.sent(), []);
    await app.click("#options-modal-confirm");
    assert.deepEqual(await app.sent(), [
      { action: "restore_backup", data: { name: "2026-12-06.zip", startAfter: true } }
    ]);
  });

  test("declining the confirmation sends nothing", async () => {
    await app.click("#backup-restore");
    await app.click("#options-modal-cancel");
    await app.click("#backup-restore");
    await app.page.keyboard.press("Escape");
    assert.equal(await app.page.locator("#options-modal").isVisible(), false);
    assert.deepEqual(await app.sent(), []);
  });

  test("a running server is only stopped after a second confirmation", async () => {
    const prompt = { type: "confirm_restore_stop", payload: { name: "2026-12-06.zip", message: "Stop?" } };
    await app.page.evaluate(() => { window.confirm = () => false; });
    await app.send(prompt);
    assert.deepEqual(await app.sent(), []);

    await app.page.evaluate(() => { window.confirm = () => true; });
    await app.send(prompt);
    assert.deepEqual(await app.sent(), [
      { action: "restore_backup", data: { name: "2026-12-06.zip", stopServer: true, startAfter: false } }
    ]);
  });

  test("the mod loading card appears only while mods load", async () => {
    const card = app.page.locator("#mod-loading-modal");
    await app.send({ type: "mod_list_loading", payload: { active: true } });
    await card.waitFor({ state: "visible" });
    await app.send({ type: "mod_list_loading", payload: { active: false } });
    await card.waitFor({ state: "hidden" });

    await app.send({ type: "mod_list_loading", payload: { active: true } });
    await app.send({ type: "mod_list_loading", payload: { active: false } });
    await app.page.waitForTimeout(300);
    assert.equal(await card.isVisible(), false);
  });

  test("the credits open both GitHub projects", async () => {
    await app.page.evaluate(() => {
      document.querySelectorAll("a[data-external-link]").forEach((link) => link.click());
    });
    assert.deepEqual((await app.sent()).map((entry) => [entry.action, entry.data.url]), [
      ["open_url", "https://github.com/Vuscoo/zomboidmanager"],
      ["open_url", "https://github.com/catgirl3d/zomboidmanager"]
    ]);
  });

  test("keep count is shown, validated, and saved", async () => {
    await app.send({ type: "backup_list", payload: { keepCount: 7, backups: [] } });
    assert.equal(await app.value("#backup-keep-count"), "7");

    for (const invalid of ["", "-1", "2.5"]) {
      await app.setValue("#backup-keep-count", invalid);
      await app.click("#backup-keep-save");
    }
    assert.deepEqual(await app.sent(), []);

    await app.setValue("#backup-keep-count", "5");
    await app.click("#backup-keep-save");
    assert.deepEqual(await app.sent(), [{ action: "save_backup_retention", data: { keepCount: 5 } }]);
  });

  test("progress shows the restore title and locks Cancel during the swap", async () => {
    const progress = { operation: "restore", active: true, done: 1, total: 2, percent: 50, file: "a" };
    await app.send({ type: "backup_progress", payload: { ...progress, cancellable: true } });
    assert.equal(await app.text("#backup-progress-title"), "Restoring backup…");
    assert.equal(await app.page.locator("#backup-progress-cancel").isDisabled(), false);

    await app.send({ type: "backup_progress", payload: { ...progress, cancellable: false } });
    assert.equal(await app.page.locator("#backup-progress-cancel").isDisabled(), true);

    await app.send({ type: "backup_result", payload: { operation: "restore", success: true, message: "ok" } });
    await app.send({ type: "backup_progress", payload: { active: true, done: 0, total: 0, file: "" } });
    assert.equal(await app.text("#backup-progress-title"), "Creating backup…");
  });
});
