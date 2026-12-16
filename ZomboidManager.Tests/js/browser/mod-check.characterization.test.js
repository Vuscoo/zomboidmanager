const { test, describe, before, after, beforeEach, afterEach } = require("node:test");
const assert = require("node:assert/strict");
const { launchBrowser, openApp } = require("../support/app-harness");

const CHECK = {
  checking: false,
  steamFailed: false,
  path: "C:/Zomboid/Server/servertest.ini",
  duplicateMods: ["CarMod"],
  duplicateWorkshopIds: [],
  missing: [
    { modId: "Base", name: "Base Lib", requiredBy: ["Car Mod", "Truck"], workshopId: "3", installed: true },
    { modId: "Core", name: "Core", requiredBy: ["Base Lib"], workshopId: "4", installed: true },
    { modId: "Tires", name: "Tires", requiredBy: ["Car Mod"], workshopId: "5", installed: false },
    { modId: "Lost&Found", name: "Lost&Found", requiredBy: ["Car Mod"], workshopId: null, installed: false }
  ],
  unavailable: [{ workshopId: "9", name: "Gone", steamUrl: "https://steamcommunity.com/sharedfiles/filedetails/?id=9" }]
};

describe("mod check", () => {
  let browser;
  let app;

  before(async () => { browser = await launchBrowser(); });
  after(async () => { await browser.close(); });
  beforeEach(async () => {
    app = await openApp(browser);
    await app.page.evaluate(() => window.openModListTool());
    await app.send({ type: "mod_check", payload: CHECK });
    await app.clearSent();
  });
  afterEach(async () => {
    assert.deepEqual(app.errors, []);
    await app.close();
  });

  const button = (text) => app.page.locator("#mod-check button", { hasText: text });

  test("problems are listed and all installed dependencies are added at once", async () => {
    const text = await app.text("#mod-check");
    assert.match(text, /Base Lib is missing\. Needed by: Car Mod, Truck/);
    assert.match(text, /Listed more than once: CarMod/);
    assert.match(text, /Gone is no longer available/);
    await button("Add all missing").click();
    assert.deepEqual(await app.lastSent(), {
      action: "add_missing_mods",
      data: { path: CHECK.path, mods: [{ modId: "Base", workshopId: "3" }, { modId: "Core", workshopId: "4" }] }
    });
  });

  test("duplicates are removed on request", async () => {
    await button("Remove duplicates").click();
    assert.deepEqual(await app.lastSent(), { action: "remove_duplicate_mods", data: { path: CHECK.path } });
  });

  test("mods that are not installed lead to the Workshop", async () => {
    await button("Search the Workshop").click();
    assert.match((await app.lastSent()).data.url, /searchtext=Lost%26Found$/);
    await button("Find & add").click();
    assert.equal(await app.value("#mod-add-input"), "5");
  });

  test("a clean list and an unreachable Steam are told apart", async () => {
    const clean = { ...CHECK, duplicateMods: [], missing: [], unavailable: [] };
    await app.send({ type: "mod_check", payload: { ...clean, checking: true } });
    assert.match(await app.text("#mod-check"), /Asking Steam/);
    await app.send({ type: "mod_check", payload: { ...clean, steamFailed: true } });
    assert.match(await app.text("#mod-check"), /Steam could not be reached/);
    await app.send({ type: "mod_check", payload: clean });
    assert.match(await app.text("#mod-check"), /No problems found/);
  });
});
