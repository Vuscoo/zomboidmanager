const { test, describe, before, after, beforeEach, afterEach } = require("node:test");
const assert = require("node:assert/strict");
const { launchBrowser, openApp } = require("../support/app-harness");

const mod = (index, modId, workshopId, optionCount, enabledOptionCount) => ({
  index,
  modId,
  name: modId,
  workshopId,
  status: "linked",
  steamUrl: `https://steamcommunity.com/sharedfiles/filedetails/?id=${workshopId}`,
  optionCount,
  enabledOptionCount
});

const payload = {
  success: true,
  path: "C:/Server/servertest.ini",
  modCount: 3,
  workshopCount: 2,
  workshopIds: ["111", "222"],
  modIds: ["PackA", "Single", "PackB"],
  mods: [
    mod(1, "PackA", "111", 3, 2),
    mod(2, "Single", "222", 0, 0),
    mod(3, "PackB", "111", 3, 2)
  ],
  multiOptionGroups: [
    {
      workshopId: "111",
      name: "Pack",
      steamUrl: "https://steamcommunity.com/sharedfiles/filedetails/?id=111",
      optionCount: 3,
      enabledCount: 2,
      options: [
        { modId: "PackA", name: "Pack A", enabled: true, index: 1 },
        { modId: "PackB", name: "Pack B", enabled: true, index: 3 },
        { modId: "PackC", name: "Pack C", enabled: false, index: 0 }
      ]
    }
  ],
  workshopOnly: [],
  scanRoots: [],
  warningCount: 0
};

describe("multi-option mods", () => {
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
  });

  afterEach(async () => {
    assert.deepEqual(app.errors, []);
    await app.close();
  });

  const chip = (text) => app.page.locator("#mod-multi-options .mod-option-chip", { hasText: text });

  test("lists packages with multiple options above the mods list and marks rows", async () => {
    await app.send({ type: "mod_list_data", payload });
    await app.clearSent();

    assert.equal(await app.page.locator("#mod-multi-options").isVisible(), true);
    assert.equal(await app.page.locator("#mod-multi-options details").getAttribute("open"), "");
    assert.match(await app.text("#mod-multi-options summary"), /Mods with multiple options \(1\)/);
    assert.match(await app.text("#mod-multi-options summary"), /3 options, 2 enabled, 1 not enabled/);
    assert.equal(await app.page.locator("#mod-multi-options .mod-multi-option-group").count(), 1);
    assert.equal(await app.text("#mod-multi-options .mod-multi-option-name"), "Pack");
    assert.equal(await app.page.locator("#mod-multi-options .mod-option-chip").count(), 3);
    assert.equal(await app.page.locator("#mod-multi-options .mod-option-chip.is-enabled").count(), 2);
    assert.equal(await app.page.locator("#mod-multi-options .mod-option-chip.is-disabled").count(), 1);
    const body = await app.text("#mod-multi-options");
    assert.match(body, /Pack A/);
    assert.match(body, /PackB/);
    assert.match(body, /#1 Enabled/);
    assert.match(body, /#3 Enabled/);
    assert.match(body, /Pack C/);
    assert.match(body, /Not enabled/);

    const badges = await app.page.locator("#mod-list-container > .mod-row .mod-option-badge").allTextContents();
    assert.deepEqual(badges, ["2/3 options", "2/3 options"]);
    assert.equal(await app.page.locator("#mod-list-container > .mod-row").count(), 3);

    await app.page.locator("#mod-multi-options .mod-multi-option-link").click();
    assert.deepEqual(await app.sent(), [{
      action: "open_url",
      data: { url: "https://steamcommunity.com/sharedfiles/filedetails/?id=111" }
    }]);
  });

  test("clicking an option toggles it, highlights it yellow and adds it to the list", async () => {
    await app.send({ type: "mod_list_data", payload });
    await app.click("#mod-multi-options .mod-option-chip:has-text('Pack C')");

    assert.equal(await chip("Pack C").evaluate((el) => el.classList.contains("is-enabled")), true);
    assert.equal(await chip("Pack C").evaluate((el) => el.classList.contains("is-pending")), true);
    assert.match(await app.text("#mod-multi-options summary"), /3 options, 3 enabled, 0 not enabled/);
    assert.match(await app.text("#mod-draft-bar"), /1 added/);
    assert.equal(await app.page.locator("#mod-list-container > .mod-row-pending").count(), 1);
    assert.match(await app.text("#mod-list-container > .mod-row-pending"), /Pack C/);
    assert.match(await app.text("#mod-list-container > .mod-row-pending"), /Pending add/);
    assert.deepEqual(
      await app.page.locator("#mod-list-container > .mod-row .mod-option-badge").allTextContents(),
      ["3/3 options", "3/3 options", "3/3 options"]);

    await app.click("#mod-draft-save");
    const save = await app.lastSent();
    assert.equal(save.action, "save_mod_list");
    assert.deepEqual(save.data.addedModIds, ["PackC"]);
    assert.deepEqual(save.data.order, [0, 1, 2, -1]);
    assert.equal(save.data.addedWorkshopIds, undefined);
  });

  test("clicking an enabled option disables it and toggling back clears the draft", async () => {
    await app.send({ type: "mod_list_data", payload });
    await app.click("#mod-multi-options .mod-option-chip:has-text('Pack A')");

    assert.equal(await chip("Pack A").evaluate((el) => el.classList.contains("is-disabled")), true);
    assert.equal(await chip("Pack A").evaluate((el) => el.classList.contains("is-pending")), true);
    assert.match(await app.text("#mod-multi-options summary"), /3 options, 1 enabled, 2 not enabled/);
    assert.match(await app.text("#mod-draft-bar"), /1 removed/);
    assert.deepEqual(await app.page.locator("#mod-list-container > .mod-row .mod-row-ids code").allTextContents(), ["Single", "PackB"]);
    assert.equal(await app.page.locator("#mod-list-container > .mod-row-pending").count(), 0);

    await app.click("#mod-multi-options .mod-option-chip:has-text('Pack A')");
    assert.equal(await app.page.locator("#mod-draft-bar").isVisible(), false);
    assert.equal(await chip("Pack A").evaluate((el) => el.classList.contains("is-pending")), false);
    assert.equal(await chip("Pack A").evaluate((el) => el.classList.contains("is-enabled")), true);
    assert.deepEqual(await app.page.locator("#mod-list-container > .mod-row .mod-row-ids code").allTextContents(), ["PackA", "Single", "PackB"]);
  });

  test("draft removals update the enabled counts in the section and badge", async () => {
    await app.send({ type: "mod_list_data", payload });
    await app.click("#mod-list-container > .mod-row:nth-child(1) [data-mod-remove]");

    assert.match(await app.text("#mod-multi-options summary"), /3 options, 1 enabled, 2 not enabled/);
    assert.deepEqual(
      await app.page.locator("#mod-multi-options .mod-option-chip.is-disabled").allTextContents(),
      ["Pack APackANot enabled · Pending save", "Pack CPackCNot enabled"]);
    assert.deepEqual(
      await app.page.locator("#mod-list-container > .mod-row .mod-option-badge").allTextContents(),
      ["1/3 options"]);
  });

  test("stays hidden when there are no multi-option packages", async () => {
    await app.send({
      type: "mod_list_data",
      payload: { ...payload, multiOptionGroups: [] }
    });
    assert.equal(await app.page.locator("#mod-multi-options").isVisible(), false);
  });
});
