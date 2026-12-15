const { test, describe, before, after, beforeEach, afterEach } = require("node:test");
const assert = require("node:assert/strict");
const { launchBrowser, openApp } = require("../support/app-harness");

const INI_PATH = "C:\\Zomboid\\Server\\servertest.ini";
const B_PATH = "C:\\Zomboid\\Server\\other.ini";
const SANDBOX_PATH = "C:\\Zomboid\\Server\\servertest_SandboxVars.lua";

const enEntries = [
  {
    Key: "PublicName",
    DisplayName: "Public server name",
    Value: "My Server",
    Category: "General",
    InputType: "text",
    Order: 20
  },
  {
    Key: "MaxPlayers",
    DisplayName: "Maximum players",
    Value: "32",
    Category: "Players",
    InputType: "number",
    Order: 10
  },
  {
    Key: "PVP",
    DisplayName: "PvP enabled",
    Value: "true",
    Category: "Combat & PvP",
    InputType: "checkbox",
    Order: 10
  }
];

const deEntries = [
  {
    Key: "PublicName",
    DisplayName: "Öffentlicher Servername",
    Value: "Mein Server",
    Category: "Allgemein",
    InputType: "text",
    Order: 20
  },
  {
    Key: "MaxPlayers",
    DisplayName: "Maximale Spieleranzahl",
    Value: "32",
    Category: "Spieler",
    InputType: "number",
    Order: 10
  },
  {
    Key: "PVP",
    DisplayName: "PvP aktiviert",
    Value: "true",
    Category: "Kampf & PvP",
    InputType: "checkbox",
    Order: 10
  }
];

function iniLoaded(entries, language = "en", extra = {}) {
  return {
    type: "ini_loaded",
    payload: {
      success: true,
      path: INI_PATH,
      entries,
      language,
      ...extra
    }
  };
}

function sandboxLoaded(entries, language = "en", extra = {}) {
  return {
    type: "sandbox_loaded",
    payload: {
      success: true,
      path: SANDBOX_PATH,
      entries,
      language,
      ...extra
    }
  };
}

async function loadEntries(app) {
  await app.send(iniLoaded(enEntries));
}

async function countSent(app, action) {
  return (await app.sent()).filter((message) => message.action === action).length;
}

async function setConfirm(app, answer) {
  await app.page.evaluate((value) => {
    window.confirm = () => value;
  }, answer);
}

// Replaces window.confirm with a spy and returns a reader for the messages it saw.
async function spyConfirm(app, answer) {
  await app.page.evaluate((value) => {
    window.__confirmMessages = [];
    window.confirm = (message) => {
      window.__confirmMessages.push(String(message));
      return value;
    };
  }, answer);
  return () => app.page.evaluate(() => window.__confirmMessages);
}

async function isModified(app, key, containerId = "config-categories-container") {
  return app.page
    .locator(`#${containerId} .config-field:has([data-key="${key}"])`)
    .evaluate((field) => field.classList.contains("modified"));
}

async function requestIniLoad(app, auto = true) {
  await app.page.evaluate(
    ({ path, autoLoad }) => window.requestIniLoad(path, autoLoad),
    { path: INI_PATH, autoLoad: auto }
  );
  const request = await app.lastSent();
  assert.equal(request.action, "load_ini_file");
  assert.equal(request.data.path, INI_PATH);
  assert.ok(request.data.requestId);
  return request.data.requestId;
}

describe("config editor characterization", () => {
  let browser;

  before(async () => {
    browser = await launchBrowser();
  });

  after(async () => {
    await browser.close();
  });

  let app;

  beforeEach(async () => {
    app = await openApp(browser);
    await app.page.evaluate(() => window.switchTab("config"));
  });

  afterEach(async () => {
    assert.deepEqual(app.errors, []);
    await app.close();
  });

  test("renders INI entries with backend category order", async () => {
    await loadEntries(app);

    assert.equal(await app.text("#config-file-label"), "servertest.ini");
    assert.equal(await app.value('[data-key="MaxPlayers"]'), "32");

    const categories = await app.page
      .locator("#config-categories-container .config-category-header span:first-child")
      .allTextContents();
    assert.deepEqual(categories, ["General", "Players", "Combat & PvP"]);

    const label = await app.page
      .locator('#config-categories-container .config-field:has([data-key="MaxPlayers"]) label')
      .textContent();
    assert.match(label, /Maximum players/);
  });

  test("applies a current-language response after a language request", async () => {
    await loadEntries(app);
    const requestId = await requestIniLoad(app);

    await app.send(iniLoaded(deEntries, "de", { requestId }));

    assert.equal(await app.value('[data-key="MaxPlayers"]'), "32");
    const label = await app.page
      .locator('#config-categories-container .config-field:has([data-key="MaxPlayers"]) label')
      .textContent();
    assert.match(label, /Maximale Spieleranzahl/);

    const categories = await app.page
      .locator("#config-categories-container .config-category-header span:first-child")
      .allTextContents();
    assert.deepEqual(categories, ["Allgemein", "Spieler", "Kampf & PvP"]);
  });

  test("ignores stale load responses", async () => {
    await loadEntries(app);
    const firstRequest = await requestIniLoad(app);
    const secondRequest = await requestIniLoad(app);

    await app.send(iniLoaded(deEntries, "de", { requestId: firstRequest }));

    let label = await app.page
      .locator('#config-categories-container .config-field:has([data-key="MaxPlayers"]) label')
      .textContent();
    assert.match(label, /Maximum players/);

    await app.send(iniLoaded(deEntries, "de", { requestId: secondRequest }));

    label = await app.page
      .locator('#config-categories-container .config-field:has([data-key="MaxPlayers"]) label')
      .textContent();
    assert.match(label, /Maximale Spieleranzahl/);
  });

  test("auto reload does not overwrite dirty fields", async () => {
    await loadEntries(app);
    await app.setValue('[data-key="MaxPlayers"]', "99");
    const requestId = await requestIniLoad(app, true);

    await app.send(iniLoaded(deEntries, "de", { requestId }));

    assert.equal(await app.value('[data-key="MaxPlayers"]'), "99");
    const label = await app.page
      .locator('#config-categories-container .config-field:has([data-key="MaxPlayers"]) label')
      .textContent();
    assert.match(label, /Maximum players/);
  });

  test("failed save keeps edits and protects them from auto reload", async () => {
    await loadEntries(app);
    await app.setValue('[data-key="MaxPlayers"]', "99");
    await app.click("#save-ini-btn");

    const saveRequest = await app.lastSent();
    assert.equal(saveRequest.action, "save_ini_file");
    assert.equal(saveRequest.data.values.MaxPlayers, "99");

    await app.send({
      type: "ini_saved",
      payload: {
        success: false,
        message: "denied",
        requestId: saveRequest.data.requestId
      }
    });

    assert.equal(await app.value('[data-key="MaxPlayers"]'), "99");
    const requestId = await requestIniLoad(app, true);
    await app.send(iniLoaded(deEntries, "de", { requestId }));

    assert.equal(await app.value('[data-key="MaxPlayers"]'), "99");
  });

  test("successful save clears markers and allows localization reload", async () => {
    await loadEntries(app);
    await app.setValue('[data-key="MaxPlayers"]', "99");
    await app.click("#save-ini-btn");

    const saveRequest = await app.lastSent();
    assert.equal(saveRequest.action, "save_ini_file");
    assert.equal(saveRequest.data.values.MaxPlayers, "99");

    await app.send({
      type: "ini_saved",
      payload: {
        success: true,
        message: "Saved.",
        requestId: saveRequest.data.requestId
      }
    });

    const requestId = await requestIniLoad(app, true);
    await app.send(iniLoaded(deEntries, "de", { requestId }));

    assert.equal(await app.value('[data-key="MaxPlayers"]'), "32");
    const label = await app.page
      .locator('#config-categories-container .config-field:has([data-key="MaxPlayers"]) label')
      .textContent();
    assert.match(label, /Maximale Spieleranzahl/);
  });

  test("save sends the loaded file stamp and refreshes it after a successful save", async () => {
    await app.send(iniLoaded(enEntries, "en", { stamp: "10:123" }));
    await app.setValue('[data-key="MaxPlayers"]', "99");
    await app.click("#save-ini-btn");

    const saveRequest = await app.lastSent();
    assert.equal(saveRequest.action, "save_ini_file");
    assert.equal(saveRequest.data.expectedStamp, "10:123");

    await app.send({
      type: "ini_saved",
      payload: {
        success: true,
        message: "Saved.",
        requestId: saveRequest.data.requestId,
        stamp: "11:456"
      }
    });

    await app.setValue('[data-key="MaxPlayers"]', "100");
    await app.click("#save-ini-btn");

    const nextSave = await app.lastSent();
    assert.equal(nextSave.action, "save_ini_file");
    assert.equal(nextSave.data.expectedStamp, "11:456");
  });

  test("manual INI reload asks before discarding unsaved changes", async () => {
    await loadEntries(app);
    await app.setValue('[data-key="MaxPlayers"]', "99");
    await app.clearSent();

    await app.page.evaluate(() => { window.confirm = () => false; });
    await app.click("#reload-ini-btn");

    assert.equal(
      (await app.sent()).filter((message) => message.action === "load_ini_file").length,
      0
    );
    assert.equal(await app.value('[data-key="MaxPlayers"]'), "99");

    await app.page.evaluate(() => { window.confirm = () => true; });
    await app.click("#reload-ini-btn");

    const loadRequests = (await app.sent()).filter((message) => message.action === "load_ini_file");
    assert.equal(loadRequests.length, 1);
    const reload = loadRequests[0];
    await app.send(iniLoaded(enEntries, "en", { requestId: reload.data.requestId }));

    assert.equal(await app.value('[data-key="MaxPlayers"]'), "32");
    assert.equal(await isModified(app, "MaxPlayers"), false);
  });

  test("an INI reload response does not overwrite an edit made after the click", async () => {
    await loadEntries(app);
    await app.clearSent();
    await app.click("#reload-ini-btn");
    const reload = await app.lastSent();
    assert.equal(reload.action, "load_ini_file");

    await app.setValue('[data-key="MaxPlayers"]', "99");
    await app.send(iniLoaded(enEntries, "en", { requestId: reload.data.requestId }));

    assert.equal(await app.value('[data-key="MaxPlayers"]'), "99");
    assert.equal(await isModified(app, "MaxPlayers"), true);
    assert.match(await app.text("#toast"), /edited while it loaded/i);
  });

  test("a Sandbox reload response does not overwrite an edit made after the click", async () => {
    await app.send(sandboxLoaded(enEntries));
    await app.page.selectOption("#config-editor-mode", "sandbox");
    await app.clearSent();
    await app.click("#reload-sandbox-btn");
    const reload = await app.lastSent();
    assert.equal(reload.action, "load_sandbox");

    await app.setValue('#sandbox-categories-container [data-key="MaxPlayers"]', "99");
    await app.send(sandboxLoaded(enEntries, "en", { requestId: reload.data.requestId }));

    assert.equal(
      await app.value('#sandbox-categories-container [data-key="MaxPlayers"]'),
      "99"
    );
    assert.equal(
      await isModified(app, "MaxPlayers", "sandbox-categories-container"),
      true
    );
    assert.match(await app.text("#toast"), /edited while it loaded/i);
  });

  test("manual Sandbox reload asks before discarding unsaved changes", async () => {
    await app.send(sandboxLoaded(enEntries));
    await app.page.selectOption("#config-editor-mode", "sandbox");
    await app.setValue('#sandbox-categories-container [data-key="MaxPlayers"]', "99");
    await app.clearSent();

    await app.page.evaluate(() => { window.confirm = () => false; });
    await app.click("#reload-sandbox-btn");

    assert.equal(
      (await app.sent()).filter((message) => message.action === "load_sandbox").length,
      0
    );
    assert.equal(
      await app.value('#sandbox-categories-container [data-key="MaxPlayers"]'),
      "99"
    );

    await app.page.evaluate(() => { window.confirm = () => true; });
    await app.click("#reload-sandbox-btn");

    const loadRequests = (await app.sent()).filter((message) => message.action === "load_sandbox");
    assert.equal(loadRequests.length, 1);
    const reload = loadRequests[0];
    await app.send(sandboxLoaded(enEntries, "en", { requestId: reload.data.requestId }));

    assert.equal(
      await app.value('#sandbox-categories-container [data-key="MaxPlayers"]'),
      "32"
    );
    assert.equal(
      await isModified(app, "MaxPlayers", "sandbox-categories-container"),
      false
    );
  });

  test("editing a field back to its loaded value clears the modified marker", async () => {
    await loadEntries(app);
    await app.setValue('[data-key="MaxPlayers"]', "99");
    assert.equal(await isModified(app, "MaxPlayers"), true);
    await app.setValue('[data-key="MaxPlayers"]', "32");
    assert.equal(await isModified(app, "MaxPlayers"), false);

    await app.page.evaluate(() => {
      window.__confirmCalls = 0;
      window.confirm = () => {
        window.__confirmCalls++;
        return true;
      };
    });
    await app.clearSent();
    await app.click("#reload-ini-btn");

    assert.equal(await app.page.evaluate(() => window.__confirmCalls), 0);
    assert.equal(
      (await app.sent()).filter((message) => message.action === "load_ini_file").length,
      1
    );
  });

  test("after a save, editing back to the old value counts as a change", async () => {
    await loadEntries(app);
    await app.setValue('[data-key="MaxPlayers"]', "99");
    await app.click("#save-ini-btn");
    const saveRequest = await app.lastSent();
    assert.equal(saveRequest.action, "save_ini_file");

    await app.send({
      type: "ini_saved",
      payload: {
        success: true,
        message: "Saved.",
        requestId: saveRequest.data.requestId
      }
    });
    assert.equal(await isModified(app, "MaxPlayers"), false);

    await app.setValue('[data-key="MaxPlayers"]', "32");
    assert.equal(await isModified(app, "MaxPlayers"), true);
  });

  test("sandbox reload keeps the displayed path", async () => {
    await app.send(sandboxLoaded(enEntries));

    assert.equal(await app.text("#sandbox-file-label"), SANDBOX_PATH);

    await app.page.selectOption("#config-editor-mode", "sandbox");
    await app.click("#reload-sandbox-btn");
    const request = await app.lastSent();
    assert.equal(request.action, "load_sandbox");
    assert.equal(request.data.path, SANDBOX_PATH);

    await app.send(sandboxLoaded(enEntries, "en", { requestId: request.data.requestId }));
    assert.equal(await app.text("#sandbox-file-label"), SANDBOX_PATH);
  });

  test("browse then save cannot write old fields into the new file", async () => {
    await loadEntries(app);
    await app.send({ type: "ini_file_selected", payload: { path: B_PATH } });
    const loadRequest = await app.lastSent();
    assert.equal(loadRequest.action, "load_ini_file");
    assert.equal(loadRequest.data.path, B_PATH);

    await app.click("#save-ini-btn");
    assert.equal(
      (await app.sent()).filter((message) => message.action === "save_ini_file").length,
      0
    );

    const bEntries = enEntries.map((entry) =>
      entry.Key === "MaxPlayers" ? { ...entry, Value: "16" } : entry
    );
    await app.send(iniLoaded(bEntries, "en", {
      path: B_PATH,
      requestId: loadRequest.data.requestId
    }));
    assert.equal(await app.value('[data-key="MaxPlayers"]'), "16");

    await app.click("#save-ini-btn");
    const saveRequest = await app.lastSent();
    assert.equal(saveRequest.action, "save_ini_file");
    assert.equal(saveRequest.data.path, B_PATH);
    assert.equal(saveRequest.data.values.MaxPlayers, "16");
  });

  test("checkbox and textarea edits stay dirty across an automatic reload", async () => {
    const formEntries = [
      {
        Key: "PVP",
        DisplayName: "PvP enabled",
        Value: "true",
        Category: "Combat",
        InputType: "checkbox",
        Order: 10
      },
      {
        Key: "Mods",
        DisplayName: "Mod IDs",
        Value: "ModA",
        Category: "Mods & Workshop",
        InputType: "modlist",
        Order: 20
      }
    ];
    await app.send(iniLoaded(formEntries));
    await app.page.locator('[data-key="PVP"]').uncheck();
    await app.setValue('[data-key="Mods"]', "ModB");

    const requestId = await requestIniLoad(app, true);
    const changed = formEntries.map((entry) =>
      entry.Key === "PVP"
        ? { ...entry, Value: "false" }
        : { ...entry, Value: "ModC" }
    );
    await app.send(iniLoaded(changed, "de", { requestId }));

    assert.equal(await app.page.locator('[data-key="PVP"]').isChecked(), false);
    assert.equal(await app.value('[data-key="Mods"]'), "ModB");
  });

  test("an edit made after Save stays dirty after the success response", async () => {
    await loadEntries(app);
    await app.setValue('[data-key="MaxPlayers"]', "99");
    await app.click("#save-ini-btn");
    const saveRequest = await app.lastSent();
    await app.setValue('[data-key="MaxPlayers"]', "100");

    await app.send({
      type: "ini_saved",
      payload: {
        success: true,
        message: "Saved.",
        requestId: saveRequest.data.requestId
      }
    });

    assert.equal(await app.value('[data-key="MaxPlayers"]'), "100");
    const modified = await app.page
      .locator('.config-field:has([data-key="MaxPlayers"])')
      .evaluate((field) => field.classList.contains("modified"));
    assert.equal(modified, true);
  });

  test("a stale save success does not clear a newer pending save", async () => {
    await loadEntries(app);
    await app.setValue('[data-key="MaxPlayers"]', "99");
    await app.click("#save-ini-btn");
    const first = await app.lastSent();
    await app.click("#save-ini-btn");
    const second = await app.lastSent();

    assert.ok(first.data.requestId);
    assert.ok(second.data.requestId);
    assert.notEqual(first.data.requestId, second.data.requestId);

    await app.send({
      type: "ini_saved",
      payload: {
        success: true,
        message: "Saved.",
        requestId: first.data.requestId
      }
    });
    assert.equal(await isModified(app, "MaxPlayers"), true);

    await app.send({
      type: "ini_saved",
      payload: {
        success: true,
        message: "Saved.",
        requestId: second.data.requestId
      }
    });
    assert.equal(await isModified(app, "MaxPlayers"), false);
  });

  test("a save response without a request id is ignored", async () => {
    await loadEntries(app);
    await app.setValue('[data-key="MaxPlayers"]', "99");
    await app.click("#save-ini-btn");
    const saveRequest = await app.lastSent();

    await app.send({
      type: "ini_saved",
      payload: { success: true, message: "Saved." }
    });
    assert.equal(await isModified(app, "MaxPlayers"), true);

    await app.send({
      type: "ini_saved",
      payload: {
        success: true,
        message: "Saved.",
        requestId: saveRequest.data.requestId
      }
    });
    assert.equal(await isModified(app, "MaxPlayers"), false);
  });

  test("a stale save failure does not drop a newer pending save", async () => {
    await loadEntries(app);
    await app.setValue('[data-key="MaxPlayers"]', "99");
    await app.click("#save-ini-btn");
    const first = await app.lastSent();
    await app.setValue('[data-key="MaxPlayers"]', "100");
    await app.click("#save-ini-btn");
    const second = await app.lastSent();

    await app.send({
      type: "ini_saved",
      payload: {
        success: false,
        message: "denied",
        requestId: first.data.requestId
      }
    });
    assert.equal(await isModified(app, "MaxPlayers"), true);

    await app.send({
      type: "ini_saved",
      payload: {
        success: true,
        message: "Saved.",
        requestId: second.data.requestId
      }
    });
    assert.equal(await isModified(app, "MaxPlayers"), false);
  });

  test("a file dialog error does not consume a pending save", async () => {
    await loadEntries(app);
    await app.setValue('[data-key="MaxPlayers"]', "99");
    await app.click("#save-ini-btn");
    const saveRequest = await app.lastSent();

    await app.send({
      type: "file_dialog_error",
      payload: { success: false, message: "Dialog error: busy" }
    });
    assert.match(await app.text("#toast"), /Dialog error/);
    assert.equal(await isModified(app, "MaxPlayers"), true);

    await app.send({
      type: "ini_saved",
      payload: {
        success: true,
        message: "Saved.",
        requestId: saveRequest.data.requestId
      }
    });
    assert.equal(await isModified(app, "MaxPlayers"), false);
  });

  test("sandbox saves carry request ids and ignore a stale response", async () => {
    await app.send(sandboxLoaded(enEntries));
    await app.page.selectOption("#config-editor-mode", "sandbox");
    await app.setValue('#sandbox-categories-container [data-key="MaxPlayers"]', "99");
    await app.click("#save-sandbox-btn");
    const first = await app.lastSent();
    assert.equal(first.action, "save_sandbox");
    assert.ok(first.data.requestId);

    await app.click("#save-sandbox-btn");
    const second = await app.lastSent();
    assert.notEqual(first.data.requestId, second.data.requestId);

    await app.send({
      type: "sandbox_saved",
      payload: {
        success: true,
        message: "Saved.",
        requestId: first.data.requestId
      }
    });
    assert.equal(
      await isModified(app, "MaxPlayers", "sandbox-categories-container"),
      true
    );

    await app.send({
      type: "sandbox_saved",
      payload: {
        success: true,
        message: "Saved.",
        requestId: second.data.requestId
      }
    });
    assert.equal(
      await isModified(app, "MaxPlayers", "sandbox-categories-container"),
      false
    );
  });

  test("changing the UI language requests a reload for the current INI", async () => {
    await loadEntries(app);
    await app.page.evaluate(() => window.switchTab("settings"));
    await app.page.selectOption("#settings-ui-language", "de");

    const request = (await app.sent())
      .filter((message) => message.action === "load_ini_file")
      .at(-1);
    assert.ok(request);
    assert.equal(request.data.path, INI_PATH);

    await app.send(iniLoaded(deEntries, "de", { requestId: request.data.requestId }));
    const label = await app.page
      .locator('#config-categories-container .config-field:has([data-key="MaxPlayers"]) label')
      .textContent();
    assert.match(label, /Maximale Spieleranzahl/);
  });

  test("Load configuration asks before discarding unsaved changes", async () => {
    await loadEntries(app);
    await app.setValue('[data-key="MaxPlayers"]', "99");
    await app.clearSent();

    await setConfirm(app, false);
    await app.click("#load-ini-btn");
    assert.equal(await countSent(app, "load_ini_file"), 0);
    assert.equal(await app.value('[data-key="MaxPlayers"]'), "99");

    await setConfirm(app, true);
    await app.click("#load-ini-btn");
    const request = await app.lastSent();
    assert.equal(request.action, "load_ini_file");
    assert.equal(request.data.path, INI_PATH);

    await app.send(iniLoaded(enEntries, "en", { requestId: request.data.requestId }));
    assert.equal(await app.value('[data-key="MaxPlayers"]'), "32");
    assert.equal(await isModified(app, "MaxPlayers"), false);
  });

  test("Load configuration from a clean form protects edits made while it loads", async () => {
    await loadEntries(app);
    const confirmCalls = await spyConfirm(app, true);
    await app.clearSent();

    await app.click("#load-ini-btn");
    const request = await app.lastSent();
    assert.equal(request.action, "load_ini_file");
    assert.deepEqual(await confirmCalls(), []);

    await app.setValue('[data-key="MaxPlayers"]', "99");
    await app.send(iniLoaded(enEntries, "en", { requestId: request.data.requestId }));
    assert.equal(await app.value('[data-key="MaxPlayers"]'), "99");
    assert.match(await app.text("#toast"), /edited while it loaded/i);
  });

  test("an edit after confirming an INI discard is kept", async () => {
    await loadEntries(app);
    await app.setValue('[data-key="MaxPlayers"]', "99");
    await setConfirm(app, true);
    await app.clearSent();

    await app.click("#load-ini-btn");
    const request = await app.lastSent();
    assert.equal(request.action, "load_ini_file");

    await app.setValue('[data-key="MaxPlayers"]', "100");
    await app.send(iniLoaded(enEntries, "en", { requestId: request.data.requestId }));

    assert.equal(await app.value('[data-key="MaxPlayers"]'), "100");
    assert.equal(await isModified(app, "MaxPlayers"), true);
    assert.match(await app.text("#toast"), /edited while it loaded/i);
  });

  test("an edit after confirming a Sandbox discard is kept", async () => {
    await app.send(sandboxLoaded(enEntries));
    await app.page.selectOption("#config-editor-mode", "sandbox");
    await app.setValue('#sandbox-categories-container [data-key="MaxPlayers"]', "99");
    await setConfirm(app, true);
    await app.clearSent();

    await app.click("#load-sandbox-btn");
    const request = await app.lastSent();
    assert.equal(request.action, "load_sandbox");

    await app.setValue('#sandbox-categories-container [data-key="MaxPlayers"]', "100");
    await app.send(sandboxLoaded(enEntries, "en", { requestId: request.data.requestId }));

    assert.equal(
      await app.value('#sandbox-categories-container [data-key="MaxPlayers"]'),
      "100"
    );
    assert.equal(
      await isModified(app, "MaxPlayers", "sandbox-categories-container"),
      true
    );
    assert.match(await app.text("#toast"), /edited while it loaded/i);
  });

  test("Sandbox Load asks before discarding unsaved changes", async () => {
    await app.send(sandboxLoaded(enEntries));
    await app.page.selectOption("#config-editor-mode", "sandbox");
    await app.setValue('#sandbox-categories-container [data-key="MaxPlayers"]', "99");
    await app.clearSent();

    await setConfirm(app, false);
    await app.click("#load-sandbox-btn");
    assert.equal(await countSent(app, "load_sandbox"), 0);

    await setConfirm(app, true);
    await app.click("#load-sandbox-btn");
    const request = await app.lastSent();
    assert.equal(request.action, "load_sandbox");
    assert.equal(request.data.path, SANDBOX_PATH);

    await app.send(sandboxLoaded(enEntries, "en", { requestId: request.data.requestId }));
    assert.equal(
      await app.value('#sandbox-categories-container [data-key="MaxPlayers"]'),
      "32"
    );
  });

  test("Browse INI asks before replacing unsaved edits", async () => {
    await loadEntries(app);
    await app.setValue('[data-key="MaxPlayers"]', "99");
    await app.clearSent();

    await setConfirm(app, false);
    await app.send({ type: "ini_file_selected", payload: { path: B_PATH } });
    assert.equal(await countSent(app, "load_ini_file"), 0);
    assert.equal(await app.value('[data-key="MaxPlayers"]'), "99");
    assert.equal(await app.value("#ini-file-path"), INI_PATH);
    assert.equal(await app.text("#config-file-label"), "servertest.ini");

    await setConfirm(app, true);
    await app.send({ type: "ini_file_selected", payload: { path: B_PATH } });
    const request = await app.lastSent();
    assert.equal(request.action, "load_ini_file");
    assert.equal(request.data.path, B_PATH);
  });

  test("Browse Sandbox loads the chosen file through a tracked request", async () => {
    const otherSandbox = "C:\\Zomboid\\Server\\other_SandboxVars.lua";
    await app.send(sandboxLoaded(enEntries));
    await app.page.selectOption("#config-editor-mode", "sandbox");
    await app.setValue('#sandbox-categories-container [data-key="MaxPlayers"]', "99");
    await app.clearSent();

    await setConfirm(app, false);
    await app.send({ type: "sandbox_file_selected", payload: { path: otherSandbox } });
    assert.equal(await countSent(app, "load_sandbox"), 0);
    assert.equal(await app.text("#sandbox-file-label"), SANDBOX_PATH);

    await setConfirm(app, true);
    await app.send({ type: "sandbox_file_selected", payload: { path: otherSandbox } });
    const request = await app.lastSent();
    assert.equal(request.action, "load_sandbox");
    assert.equal(request.data.path, otherSandbox);
    assert.ok(request.data.requestId);

    await app.send(sandboxLoaded(enEntries, "en", {
      path: otherSandbox,
      requestId: request.data.requestId
    }));
    assert.equal(await app.text("#sandbox-file-label"), otherSandbox);
    assert.equal(
      await app.value('#sandbox-categories-container [data-key="MaxPlayers"]'),
      "32"
    );
  });

  test("Sandbox Save is blocked while a Sandbox load is pending", async () => {
    await app.send(sandboxLoaded(enEntries));
    await app.page.selectOption("#config-editor-mode", "sandbox");
    await app.click("#reload-sandbox-btn");
    const reload = await app.lastSent();
    assert.equal(reload.action, "load_sandbox");
    await app.clearSent();

    await app.click("#save-sandbox-btn");
    assert.equal(await countSent(app, "save_sandbox"), 0);
    assert.match(await app.text("#toast"), /Waiting for the configuration to load/);

    await app.send(sandboxLoaded(enEntries, "en", { requestId: reload.data.requestId }));
    await app.click("#save-sandbox-btn");
    assert.equal(await countSent(app, "save_sandbox"), 1);
  });

  test("a requestless INI load failure keeps the pending reload", async () => {
    await loadEntries(app);
    await app.click("#reload-ini-btn");
    const reload = await app.lastSent();

    await app.send({ type: "ini_loaded", payload: { success: false, message: "boom" } });
    const changed = enEntries.map((entry) =>
      entry.Key === "MaxPlayers" ? { ...entry, Value: "16" } : entry
    );
    await app.send(iniLoaded(changed, "en", { requestId: reload.data.requestId }));
    assert.equal(await app.value('[data-key="MaxPlayers"]'), "16");
  });

  test("a requestless Sandbox load failure keeps the pending reload", async () => {
    await app.send(sandboxLoaded(enEntries));
    await app.page.selectOption("#config-editor-mode", "sandbox");
    await app.click("#reload-sandbox-btn");
    const reload = await app.lastSent();

    await app.send({ type: "sandbox_loaded", payload: { success: false, message: "boom" } });
    const changed = enEntries.map((entry) =>
      entry.Key === "MaxPlayers" ? { ...entry, Value: "16" } : entry
    );
    await app.send(sandboxLoaded(changed, "en", { requestId: reload.data.requestId }));
    assert.equal(
      await app.value('#sandbox-categories-container [data-key="MaxPlayers"]'),
      "16"
    );
  });

  test("loading a profile warns when the editor has unsaved edits", async () => {
    await loadEntries(app);
    await app.send({
      type: "config_profiles",
      payload: { success: true, profiles: [{ id: "p1", name: "Weekend" }] }
    });
    const confirmCalls = await spyConfirm(app, false);
    const clickLoad = () => app.page.evaluate(() =>
      document.querySelector('[data-profile-action="load"]').click()
    );

    await clickLoad();
    await app.setValue('[data-key="MaxPlayers"]', "99");
    await clickLoad();

    const messages = await confirmCalls();
    assert.equal(messages.length, 2);
    assert.match(messages[0], /Weekend/);
    assert.doesNotMatch(messages[0], /Unsaved changes/);
    assert.match(messages[1], /Unsaved changes in the config editor will be lost/);
    assert.equal(await countSent(app, "load_config_profile"), 0);
  });

  test("restart warning changes report the save result", async () => {
    await app.send({ type: "restart_warnings_saved", payload: { success: true } });
    assert.equal(await app.text("#toast"), "Saved.");

    await app.page.evaluate(() => {
      document.getElementById("announce-10-min").checked = true;
      document.getElementById("announce-5-min").checked = false;
    });
    await app.send({
      type: "restart_warnings_saved",
      payload: {
        success: false,
        message: "Access denied",
        announce10MinBeforeRestart: false,
        announce5MinBeforeRestart: true
      }
    });
    assert.equal(await app.text("#toast"), "Access denied");
    assert.equal(
      await app.page.locator("#announce-10-min").evaluate((el) => el.checked),
      false
    );
    assert.equal(
      await app.page.locator("#announce-5-min").evaluate((el) => el.checked),
      true
    );
  });

  test("a stale restart-warning failure does not roll back a newer save", async () => {
    await app.page.locator('li[data-tab="restarts"]').click();
    await app.page.evaluate(() => {
      document.getElementById("announce-10-min").checked = false;
      document.getElementById("announce-5-min").checked = false;
    });

    await app.page.locator("#announce-10-min").click();
    const first = await app.lastSent();
    assert.equal(first.action, "save_restart_warnings");
    assert.ok(first.data.requestId);

    await app.page.locator("#announce-10-min").click();
    const second = await app.lastSent();
    assert.notEqual(first.data.requestId, second.data.requestId);

    await app.send({
      type: "restart_warnings_saved",
      payload: {
        success: false,
        message: "Old failure",
        requestId: first.data.requestId,
        announce10MinBeforeRestart: true,
        announce5MinBeforeRestart: true
      }
    });
    assert.equal(
      await app.page.locator("#announce-10-min").evaluate((el) => el.checked),
      false
    );

    await app.send({
      type: "restart_warnings_saved",
      payload: { success: true, requestId: second.data.requestId }
    });
    assert.equal(await app.text("#toast"), "Saved.");
  });

  test("a stale success followed by a failed save keeps the edit marked", async () => {
    // Conservative by design: the file already holds the first save's values, but
    // the latest save failed, so the field stays marked as unsaved.
    await loadEntries(app);
    await app.setValue('[data-key="MaxPlayers"]', "99");
    await app.click("#save-ini-btn");
    const first = await app.lastSent();
    await app.click("#save-ini-btn");
    const second = await app.lastSent();
    assert.deepEqual(first.data.values, second.data.values);

    await app.send({
      type: "ini_saved",
      payload: { success: true, message: "Saved.", requestId: first.data.requestId }
    });
    await app.send({
      type: "ini_saved",
      payload: { success: false, message: "denied", requestId: second.data.requestId }
    });
    assert.equal(await isModified(app, "MaxPlayers"), true);
    assert.equal(await app.value('[data-key="MaxPlayers"]'), "99");
  });

  test("collapsed categories stay with their category when another file loads", async () => {
    await loadEntries(app);
    await app.page
      .locator("#config-categories-container .config-category-header", { hasText: "Players" })
      .click();

    // File B has no General category, so every category moves up one position.
    await app.send(iniLoaded(enEntries.filter((entry) => entry.Key !== "PublicName"), "en", {
      path: B_PATH
    }));

    const collapsed = await app.page
      .locator("#config-categories-container .config-category")
      .evaluateAll((sections) =>
        sections.map((section) => [section.dataset.category, section.classList.contains("collapsed")])
      );
    assert.deepEqual(collapsed, [
      ["Players", true],
      ["Combat & PvP", false]
    ]);
  });
});
