const { test, describe, before, after, beforeEach, afterEach } = require("node:test");
const assert = require("node:assert/strict");
const { launchBrowser, openApp } = require("../support/app-harness");

const mod = (index, modId, workshopId) => ({ index, modId, name: modId, workshopId, status: "linked" });
const payload = {
  success: true,
  path: "C:/Server/servertest.ini",
  modIds: ["A", "B", "C"],
  workshopIds: ["111", "222", "333"],
  mods: [mod(1, "A", "111"), mod(2, "B", "222"), mod(3, "C", "222")],
  workshopOnly: [{ workshopId: "333", name: "Library", steamUrl: "" }]
};

describe("removing and sorting mods", () => {
  let browser;
  let app;

  before(async () => { browser = await launchBrowser(); });
  after(async () => { await browser.close(); });
  beforeEach(async () => {
    app = await openApp(browser);
    await app.page.evaluate(() => {
      document.querySelector("#tab-tools").classList.remove("hidden");
      window.openModListTool();
    });
    await app.send({ type: "mod_list_data", payload });
    await app.clearSent();
  });
  afterEach(async () => {
    assert.deepEqual(app.errors, []);
    await app.close();
  });

  const titles = () => app.page.locator("#mod-list-container > .mod-row .mod-row-title").allTextContents();
  const row = (n) => `#mod-list-container > .mod-row:nth-child(${n}) `;
  const barHidden = () => app.page.locator("#mod-draft-bar").isHidden();

  test("arrows sort, and undoing the move leaves nothing to save", async () => {
    assert.equal(await barHidden(), true);
    await app.click(row(1) + "[data-mod-move='1']");
    assert.deepEqual(await titles(), ["B", "A", "C"]);
    assert.equal(await barHidden(), false);
    await app.page.keyboard.press("Enter");
    assert.deepEqual(await titles(), ["B", "C", "A"]);

    await app.click(row(3) + "[data-mod-move='-1']");
    await app.click(row(2) + "[data-mod-move='-1']");
    assert.deepEqual(await titles(), ["A", "B", "C"]);
    assert.equal(await barHidden(), true);
    assert.deepEqual(await app.sent(), []);
  });

  test("a mod can be dragged to another place", async () => {
    await app.page.dragAndDrop(row(3), row(1), { targetPosition: { x: 200, y: 3 } });
    assert.deepEqual(await titles(), ["C", "A", "B"]);
    await app.page.dragAndDrop(row(1), row(2), { targetPosition: { x: 200, y: 3 } });
    assert.deepEqual(await titles(), ["C", "A", "B"]);
  });

  test("a Workshop item is only removed with its last mod", async () => {
    await app.click(row(2) + "[data-mod-remove]");
    await app.click("#mod-draft-save");
    assert.deepEqual((await app.lastSent()).data, {
      path: payload.path,
      workshopIds: payload.workshopIds,
      modIds: payload.modIds,
      order: [0, 2],
      removeWorkshopIds: []
    });
    await app.send({ type: "mod_list_saved", payload: { success: false, message: "Stop the server" } });
    assert.deepEqual(await titles(), ["A", "C"]);

    await app.click(row(2) + "[data-mod-remove]");
    await app.click(".mod-workshop-only summary");
    await app.click(".mod-workshop-only [data-mod-remove]");
    assert.equal(await app.text("#mod-draft-summary"), "3 removed");
    await app.click("#mod-draft-save");
    const { data } = await app.lastSent();
    assert.deepEqual(data.order, [0]);
    assert.deepEqual(data.removeWorkshopIds.sort(), ["222", "333"]);

    await app.send({ type: "mod_list_saved", payload: { success: true, message: "Saved" } });
    assert.equal(await barHidden(), true);
  });

  test("a late name lookup keeps the edit, a changed file drops it", async () => {
    await app.click(row(1) + "[data-mod-remove]");
    const named = payload.mods.map((item) => ({ ...item, name: item.modId + " name" }));
    await app.send({ type: "mod_list_data", payload: { ...payload, mods: named } });
    assert.deepEqual(await titles(), ["B name", "C name"]);

    await app.send({ type: "mod_list_data", payload: { ...payload, modIds: ["C"], mods: [mod(1, "C", "222")] } });
    assert.deepEqual(await titles(), ["C"]);
    assert.equal(await barHidden(), true);
  });

  test("discard restores the saved list", async () => {
    await app.click(row(1) + "[data-mod-remove]");
    await app.click("#mod-draft-discard");
    assert.deepEqual(await titles(), ["A", "B", "C"]);
    assert.equal(await barHidden(), true);
  });
});
