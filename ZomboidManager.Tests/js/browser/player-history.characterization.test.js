const { test, describe, before, after, beforeEach, afterEach } = require("node:test");
const assert = require("node:assert/strict");
const { launchBrowser, openApp } = require("../support/app-harness");

const HISTORY = {
  type: "player_history",
  payload: {
    success: true,
    players: [
      { name: "Alice", firstSeen: "2026-12-01T10:00:00Z", lastSeen: "2026-12-02T10:00:00Z", playMinutes: 125, sessions: 2, note: "Builder", online: true },
      { name: "<b>Bob</b>", firstSeen: null, lastSeen: null, playMinutes: 0, sessions: 0, note: "", online: false }
    ],
    punishments: [
      { time: "2026-12-02T10:00:00Z", player: "Bob", steamId: "", kind: "ban", reason: "Griefing", expires: "2026-12-03T10:00:00Z", ended: null },
      { time: "2026-12-01T10:00:00Z", player: "alice", steamId: "", kind: "warn", reason: "Spam", expires: null, ended: null }
    ]
  }
};

describe("player history and punishments", () => {
  let browser;
  let app;

  before(async () => { browser = await launchBrowser(); });
  after(async () => { await browser.close(); });
  beforeEach(async () => {
    app = await openApp(browser);
    await app.page.evaluate(() => window.openPlayersTool());
    await app.send(HISTORY);
    await app.clearSent();
  });
  afterEach(async () => {
    assert.deepEqual(app.errors, []);
    await app.close();
  });

  const actions = async () => (await app.sent())
    .filter((message) => message.action === "player_action")
    .map((message) => message.data);
  const rows = () => app.page.locator("#history-list .history-row");

  test("the list shows playtime and opens visits, note, and punishments", async () => {
    assert.match(await rows().first().textContent(), /Total: 2 h 5 min · Visits: 2/);
    assert.match(await rows().nth(1).textContent(), /<b>Bob<\/b>[\s\S]*Never seen online/);

    await rows().first().click();
    assert.deepEqual(await app.lastSent(), { action: "get_player_sessions", data: { name: "Alice" } });
    await app.send({
      type: "player_sessions",
      payload: { name: "Alice", sessions: [{ start: "2026-12-02T09:00:00Z", end: "2026-12-02T10:30:00Z" }] }
    });
    const details = await app.text("#history-list .history-details");
    assert.match(details, /1 h 30 min/);
    assert.match(details, /Warning[\s\S]*Spam/);
    assert.equal(await app.value("#pm-player"), "Alice");
  });

  test("a note is saved and survives new data while it is being written", async () => {
    await rows().first().click();
    const note = app.page.locator("#history-list textarea");
    assert.equal(await note.inputValue(), "Builder");
    await note.fill("Builder, friendly");
    await app.send(HISTORY);
    assert.equal(await note.inputValue(), "Builder, friendly");
    await app.click("#history-list .history-details .btn");
    assert.deepEqual(await app.lastSent(), {
      action: "save_player_note",
      data: { name: "Alice", note: "Builder, friendly" }
    });
  });

  test("the search covers names, notes, and reasons", async () => {
    await app.setValue("#history-search", "build");
    assert.equal(await rows().count(), 1);
    await app.click("[data-history-view='punishments']");
    assert.equal(await app.text("#history-list"), "No punishments recorded.");
    await app.setValue("#history-search", "grief");
    assert.match(await app.text("#history-list"), /Bob[\s\S]*Griefing[\s\S]*until/);
  });

  test("an active ban can be lifted from the list", async () => {
    await app.click("[data-history-view='punishments']");
    const lift = app.page.locator("#history-list button");
    assert.equal(await lift.count(), 1);
    await lift.click();
    assert.deepEqual(await actions(), [{ action: "unban", player: "Bob", steamId: "" }]);
  });

  test("a temporary ban asks with its duration and sends it", async () => {
    await app.page.evaluate(() => { window.confirm = (text) => { window.__question = text; return true; }; });
    await app.setValue("#pm-player", "Bob");
    await app.page.selectOption("#pm-ban-duration", "1440");
    assert.equal(await app.page.locator("#pm-ban-duration-hint").isVisible(), true);
    await app.click("#pm-ban");
    const [request] = await actions();
    assert.deepEqual([request.action, request.banMinutes], ["ban", 1440]);
    assert.equal(await app.page.evaluate(() => window.__question), "Ban this player for 1 day?");
  });

  test("a warning needs a reason", async () => {
    await app.setValue("#pm-player", "Bob");
    await app.click("#pm-warn");
    assert.deepEqual(await actions(), []);
    await app.setValue("#pm-reason", "Spam");
    await app.click("#pm-warn");
    const [request] = await actions();
    assert.deepEqual([request.action, request.player, request.reason], ["warn", "Bob", "Spam"]);
  });

  test("another player resets the ban duration", async () => {
    await app.page.selectOption("#pm-ban-duration", "60");
    await rows().first().click();
    assert.equal(await app.value("#pm-ban-duration"), "0");
  });
});
