const { test, describe, before, after, beforeEach, afterEach } = require("node:test");
const assert = require("node:assert/strict");
const { launchBrowser, openApp } = require("../support/app-harness");

const options = {
  soundOnline: true,
  soundCrash: false,
  windowsNotifications: true,
  closeToTray: true,
  startWithWindows: false,
  startServerWithWindows: false,
  lowDiskWarnGb: 10,
  cpuPriority: "normal",
  cpuCores: [1],
  cpuCoreCount: 4
};

describe("notification and startup options", () => {
  let browser;
  let app;

  before(async () => { browser = await launchBrowser(); });
  after(async () => { await browser.close(); });
  beforeEach(async () => {
    app = await openApp(browser);
    await app.page.evaluate(() => document.querySelector("#tab-settings").classList.remove("hidden"));
    await app.send({ type: "settings_data", payload: { uiLanguage: "en", appOptions: options } });
    await app.clearSent();
  });
  afterEach(async () => {
    assert.deepEqual(app.errors, []);
    await app.close();
  });

  const input = (name) => app.page.locator(`[data-app-option='${name}']`);

  test("options show the stored values and are saved one by one", async () => {
    assert.equal(await input("soundOnline").isChecked(), true);
    assert.equal(await input("soundCrash").isChecked(), false);
    await input("soundCrash").check();
    await input("lowDiskWarnGb").selectOption("20");
    assert.deepEqual(await app.sent(), [
      { action: "save_app_option", data: { name: "soundCrash", value: true } },
      { action: "save_app_option", data: { name: "lowDiskWarnGb", value: 20 } }
    ]);
  });

  test("starting the server needs the Windows autostart", async () => {
    assert.equal(await input("startServerWithWindows").isDisabled(), true);
    await app.send({ type: "app_options", payload: { options: { ...options, startWithWindows: true }, error: "" } });
    assert.equal(await input("startServerWithWindows").isDisabled(), false);
  });

  test("a failed change shows the real state and the error", async () => {
    await input("startWithWindows").check();
    await app.send({ type: "app_options", payload: { options, error: "No access" } });
    assert.equal(await input("startWithWindows").isChecked(), false);
    assert.equal(await app.text("#toast"), "No access");
  });

  test("CPU priority and cores are saved", async () => {
    assert.equal(await input("cpuPriority").inputValue(), "normal");
    await input("cpuPriority").selectOption("high");
    const cores = app.page.locator("#cpu-cores button");
    assert.equal(await cores.count(), 4);
    assert.equal(await cores.nth(1).getAttribute("aria-pressed"), "true");
    await cores.nth(3).click();
    await cores.nth(1).click();
    await app.click("#cpu-all-cores");
    assert.deepEqual((await app.sent()).map((message) => message.data), [
      { name: "cpuPriority", value: "high" },
      { name: "cpuCores", value: [1, 3] },
      { name: "cpuCores", value: [] },
      { name: "cpuCores", value: [] }
    ]);
  });

  test("the disk notice appears, follows the language, and disappears", async () => {
    const banner = app.page.locator("#low-disk-banner");
    assert.equal(await banner.isHidden(), true);
    await app.send({ type: "low_disk", payload: { drives: ["C:\\ (4.2 GB)"] } });
    assert.match(await app.text("#low-disk-text"), /^Little free disk space: C:\\ \(4\.2 GB\)\./);
    await app.send({ type: "language_saved", payload: { language: "de" } });
    assert.match(await app.text("#low-disk-text"), /^Wenig freier Speicherplatz/);
    await app.send({ type: "low_disk", payload: { drives: [] } });
    assert.equal(await banner.isHidden(), true);
  });
});
