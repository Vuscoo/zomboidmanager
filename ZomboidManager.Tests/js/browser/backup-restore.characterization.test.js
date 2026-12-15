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

  test("only zip backups can be restored and names are escaped", async () => {
    const names = await app.page.locator("[data-restore-backup]")
      .evaluateAll((buttons) => buttons.map((button) => button.dataset.restoreBackup));
    assert.deepEqual(names, ["2026-12-06.zip", "<b>x</b>\".zip"]);
    assert.equal(await app.page.locator("#backup-list b").count(), 0);
  });

  test("restore sends the name after confirmation", async () => {
    await app.click("[data-restore-backup='2026-12-06.zip']");
    assert.deepEqual(await app.sent(), [{ action: "restore_backup", data: { name: "2026-12-06.zip" } }]);
  });

  test("declining the confirmation sends nothing", async () => {
    await app.page.evaluate(() => { window.confirm = () => false; });
    await app.click("[data-restore-backup='2026-12-06.zip']");
    assert.deepEqual(await app.sent(), []);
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
