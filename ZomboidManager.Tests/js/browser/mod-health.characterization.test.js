const { test, describe, before, after, beforeEach, afterEach } = require("node:test");
const assert = require("node:assert/strict");
const { launchBrowser, openApp } = require("../support/app-harness");

function modListPayload() {
  return {
    type: "mod_list_data",
    payload: {
      success: true,
      path: "C:\\Zomboid\\Server\\servertest.ini",
      workshopCount: 3,
      modCount: 3,
      linkedCount: 3,
      localCount: 0,
      unconfiguredCount: 0,
      unknownCount: 0,
      workshopIds: ["100", "200", "300"],
      modIds: ["Addon", "AlphaMod", "BetaMod"],
      mappings: [],
      mods: [
        { index: 1, workshopId: "100", modId: "Addon", modIds: ["Addon"], grouped: false, manualMapping: false, steamUrl: "https://steamcommunity.com/sharedfiles/filedetails/?id=100", name: "Addon", status: "linked" },
        { index: 2, workshopId: "200", modId: "AlphaMod", modIds: ["AlphaMod"], grouped: false, manualMapping: false, steamUrl: "https://steamcommunity.com/sharedfiles/filedetails/?id=200", name: "Alpha Mod", status: "linked" },
        { index: 3, workshopId: "300", modId: "BetaMod", modIds: ["BetaMod"], grouped: false, manualMapping: false, steamUrl: "https://steamcommunity.com/sharedfiles/filedetails/?id=300", name: "Beta Mod", status: "linked" }
      ],
      workshopOnly: [],
      scanRoots: [],
      warningCount: 0
    }
  };
}

function healthIssues() {
  return [
    {
      category: "missing-library",
      severity: "error",
      title: "Addon requires missing library Lib",
      detail: "'Addon' declares require=Lib, but 'Lib' is not enabled in Mods=.",
      suggestion: "Enable 'Lib' in Mods= before 'Addon'.",
      modIds: ["Addon", "Lib"],
      workshopIds: ["100"],
      links: [{ label: "Workshop 100", url: "https://steamcommunity.com/sharedfiles/filedetails/?id=100" }]
    },
    {
      category: "malformed",
      severity: "warning",
      title: "Duplicate Mods= entry: Addon",
      detail: "'Addon' appears 2 times in Mods=.",
      suggestion: "Remove the duplicate entry from Mods=.",
      modIds: ["Addon"],
      workshopIds: [],
      links: []
    },
    {
      category: "load-order",
      severity: "warning",
      title: "Load order: BetaMod should load before Addon",
      detail: "'Addon' requires 'BetaMod', but 'BetaMod' appears later in Mods=.",
      suggestion: "Move 'BetaMod' before 'Addon' in the Mods= line.",
      modIds: ["Addon", "BetaMod"],
      modNames: { Addon: "Addon", BetaMod: "Beta Mod" },
      moveModId: "BetaMod",
      moveBeforeModId: "Addon",
      workshopIds: [],
      links: []
    },
    {
      category: "conflict",
      severity: "error",
      title: "Conflict: Alpha Mod and Beta Mod",
      detail: "'AlphaMod' declares that it is incompatible with 'BetaMod', and both are enabled in Mods=.",
      suggestion: "Disable or remove one of them.",
      modIds: ["AlphaMod", "BetaMod"],
      modNames: { AlphaMod: "Alpha Mod", BetaMod: "Beta Mod" },
      workshopIds: ["100", "200"],
      links: []
    }
  ];
}

function healthResult() {
  return {
    success: true,
    serverBuild: "42.23.0",
    checkedMods: 1,
    checkedWorkshopItems: 1,
    errorCount: 2,
    warningCount: 2,
    issues: healthIssues()
  };
}

describe("mod health check", () => {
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
    await app.send(modListPayload());
    await app.clearSent();
  });

  afterEach(async () => {
    assert.deepEqual(app.errors, []);
    await app.close();
  });

  test("runs the check, shows grouped suggestions and opens Workshop links", async () => {
    await app.click("#mod-health-check");
    assert.deepEqual(await app.sent(), [{ action: "check_mod_health", data: {} }]);
    assert.equal(await app.page.locator("#mod-health-check").isDisabled(), true);

    await app.send({
      type: "mod_health_result",
      payload: healthResult()
    });

    assert.equal(await app.page.locator("#mod-health-panel").isVisible(), true);
    assert.equal(await app.page.locator("#mod-health-check").isDisabled(), false);
    assert.match(await app.text("#mod-health-summary"), /Checked 1 Mod IDs and 1 Workshop items/);
    assert.match(await app.text("#mod-health-body"), /Missing required libraries \(1\)/);
    assert.match(await app.text("#mod-health-body"), /Malformed mods and config \(1\)/);
    assert.match(await app.text("#mod-health-body"), /Enable 'Lib' in Mods= before 'Addon'/);
    assert.match(await app.text("#mod-health-body"), /Suggestion:/);
    assert.equal(await app.page.locator("#mod-health-body .mod-health-issue-side select").count(), 1);
    const resolveSelect = app.page.locator("#mod-health-body .mod-health-issue-side select");
    const optionTexts = await resolveSelect.locator("option").allTextContents();
    assert.deepEqual(optionTexts, ["Choose which to keep...", "Keep Alpha Mod enabled", "Keep Beta Mod enabled"]);

    await app.clearSent();
    await resolveSelect.selectOption("BetaMod");
    assert.deepEqual(await app.sent(), []);
    const conflictCard = app.page.locator("#mod-health-body .mod-health-issue.is-pending");
    assert.equal(await conflictCard.count(), 1);
    assert.match(await app.text("#mod-health-body .mod-health-issue.is-pending"), /Conflict: Alpha Mod and Beta Mod/);
    assert.match(await app.text("#mod-health-body .mod-health-issue.is-pending"), /Pending save/);
    assert.equal(await app.value("#mod-health-body .mod-health-issue.is-pending select"), "BetaMod");
    assert.equal(await app.page.locator("#mod-draft-bar").isVisible(), true);
    assert.match(await app.text("#mod-draft-summary"), /1 removed/);
    assert.deepEqual(
      await app.page.locator("#mod-list-container > .mod-row .mod-row-ids code").allTextContents(),
      ["Addon", "BetaMod"]);

    await app.click("#mod-draft-save");
    assert.deepEqual(await app.lastSent(), {
      action: "save_mod_list",
      data: {
        path: "C:\\Zomboid\\Server\\servertest.ini",
        workshopIds: ["100", "200", "300"],
        modIds: ["Addon", "AlphaMod", "BetaMod"],
        order: [0, 2],
        removeWorkshopIds: ["200"]
      }
    });

    // A failed save (for example because the server is still running) keeps the yellow draft.
    await app.send({ type: "mod_list_saved", payload: { success: false, message: "Stop the server first." } });
    assert.equal(await app.page.locator("#mod-health-body .mod-health-issue.is-pending").count(), 1);
    assert.equal(await app.page.locator("#mod-draft-bar").isVisible(), true);

    await app.clearSent();
    await app.send({ type: "mod_list_saved", payload: { success: true, message: "Saved" } });
    assert.deepEqual(await app.sent(), [{ action: "check_mod_health", data: {} }]);
    assert.equal(await app.page.locator("#mod-draft-bar").isVisible(), false);

    await app.clearSent();
    await app.page.locator(".mod-health-links a").first().click();
    assert.deepEqual(await app.sent(), [{
      action: "open_url",
      data: { url: "https://steamcommunity.com/sharedfiles/filedetails/?id=100" }
    }]);

    await app.click("#mod-health-clear");
    assert.equal(await app.page.locator("#mod-health-panel").isVisible(), false);
  });

  test("puts load order above malformed mods and shows Move above fixes", async () => {
    await app.click("#mod-health-check");
    await app.send({ type: "mod_health_result", payload: healthResult() });
    await app.clearSent();

    const body = await app.text("#mod-health-body");
    const missingAt = body.indexOf("Missing required libraries (1)");
    const conflictAt = body.indexOf("Conflict groups (1)");
    const loadOrderAt = body.indexOf("Load order (1)");
    const malformedAt = body.indexOf("Malformed mods and config (1)");
    assert.ok(missingAt >= 0 && conflictAt > missingAt && loadOrderAt > conflictAt && malformedAt > loadOrderAt);

    const moveButton = app.page.locator("#mod-health-body .mod-health-move-above");
    assert.equal(await moveButton.count(), 1);
    assert.equal(await moveButton.textContent(), "Move above");
    assert.equal(await moveButton.getAttribute("title"), "Move Beta Mod above Addon");
    await moveButton.click();

    assert.deepEqual(await app.sent(), []);
    const loadOrderCard = app.page.locator("#mod-health-body .mod-health-issue.is-pending", {
      hasText: "Load order: BetaMod should load before Addon"
    });
    assert.equal(await loadOrderCard.count(), 1);
    assert.match(await loadOrderCard.textContent(), /Pending save/);
    assert.equal(await app.page.locator("#mod-draft-bar").isVisible(), true);
    assert.match(await app.text("#mod-draft-summary"), /Order changed/);
    assert.deepEqual(
      await app.page.locator("#mod-list-container > .mod-row .mod-row-ids code").allTextContents(),
      ["BetaMod", "Addon", "AlphaMod"]);

    await app.click("#mod-draft-save");
    assert.deepEqual(await app.lastSent(), {
      action: "save_mod_list",
      data: {
        path: "C:\\Zomboid\\Server\\servertest.ini",
        workshopIds: ["100", "200", "300"],
        modIds: ["Addon", "AlphaMod", "BetaMod"],
        order: [2, 0, 1],
        removeWorkshopIds: []
      }
    });
  });

  test("shows a clean result when no issues are found", async () => {
    await app.click("#mod-health-check");
    await app.send({
      type: "mod_health_result",
      payload: {
        success: true,
        serverBuild: "42.23.0",
        checkedMods: 2,
        checkedWorkshopItems: 2,
        errorCount: 0,
        warningCount: 0,
        issues: []
      }
    });
    assert.match(await app.text("#mod-health-body"), /No problems found/);
    assert.equal(await app.page.locator("#mod-health-check").isDisabled(), false);
  });
});
