const { test, describe, before, after, beforeEach, afterEach } = require("node:test");
const assert = require("node:assert/strict");
const { launchBrowser, openApp } = require("../support/app-harness");

const COMMANDS = [
  { enabled: true, trigger: "time", time: "18:30", days: [1, 5], intervalMinutes: 60, command: "save" },
  { enabled: false, trigger: "interval", time: "12:00", days: [], intervalMinutes: 45, command: "servermsg \"<b>Tip</b>\"" }
];

describe("scheduled commands", () => {
  let browser;
  let app;

  before(async () => { browser = await launchBrowser(); });
  after(async () => { await browser.close(); });
  beforeEach(async () => {
    app = await openApp(browser);
    await app.page.evaluate(() => window.openCommandsTool());
    await app.send({ type: "scheduled_commands", payload: { message: "", commands: COMMANDS } });
    await app.clearSent();
  });
  afterEach(async () => {
    assert.deepEqual(app.errors, []);
    await app.close();
  });

  const row = (index) => app.page.locator("#commands-list .command-row").nth(index);

  test("rows show only the fields of their trigger and are saved unchanged", async () => {
    assert.equal(await row(0).locator("input[type='time']").isVisible(), true);
    assert.equal(await row(0).locator("input[type='number']").isVisible(), false);
    assert.equal(await row(1).locator("input[type='number']").isVisible(), true);
    await app.click("#commands-save");
    assert.deepEqual(await app.lastSent(), { action: "save_scheduled_commands", data: { commands: COMMANDS } });
  });

  test("a greeting is added, a row removed, and unsaved rows survive a language change", async () => {
    await row(1).locator("[data-command-remove]").click();
    await app.click("#commands-add-greeting");
    await app.send({ type: "language_saved", payload: { language: "de" } });
    await app.click("#commands-save");
    const { commands } = (await app.lastSent()).data;
    assert.deepEqual(commands.map((command) => command.trigger), ["time", "join"]);
    assert.equal(commands[1].command, 'servermsg "Welcome, {player}!"');
  });

  test("a command can be tested and shows the answer", async () => {
    await row(0).locator("[data-command-test]").click();
    assert.deepEqual(await app.lastSent(), { action: "test_scheduled_command", data: { command: "save" } });
    await app.send({ type: "scheduled_command_result", payload: { success: false, message: "Offline" } });
    assert.equal(await app.text("#commands-result"), "Offline");
  });

  test("no commands show a hint", async () => {
    await app.send({ type: "scheduled_commands", payload: { message: "Saved", commands: [] } });
    assert.equal(await app.text("#commands-list"), "No commands yet.");
    assert.equal(await app.text("#toast"), "Saved");
  });
});
