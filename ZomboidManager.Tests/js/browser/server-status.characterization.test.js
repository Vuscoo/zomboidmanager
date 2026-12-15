const { test, describe, before, after, beforeEach, afterEach } = require("node:test");
const assert = require("node:assert/strict");
const { launchBrowser, openApp } = require("../support/app-harness");

function statusPayload(extra = {}) {
  return {
    type: "server_status",
    payload: {
      status: "unverified",
      rconConfigured: true,
      address: "",
      rconAddress: "127.0.0.1:27015",
      players: "–",
      playerCount: 0,
      maxPlayers: 32,
      lastRestart: "02.12.2026 16:52:00",
      ...extra
    }
  };
}

describe("server status characterization", () => {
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
    await app.page.evaluate(() => window.switchTab("server"));
  });

  afterEach(async () => {
    assert.deepEqual(app.errors, []);
    await app.close();
  });

  test("renders unverified status and labels the RCON endpoint", async () => {
    await app.send(statusPayload());

    assert.equal(await app.text("#server-status-text"), "Server running");
    assert.match(await app.text("#server-status-sub"), /readiness could not be confirmed/i);
    assert.equal(await app.text("#server-address-text"), "RCON 127.0.0.1:27015");
    assert.equal(
      await app.page.locator("#dash-status-dot").evaluate((el) => el.classList.contains("unverified")),
      true
    );
    assert.equal(
      await app.page.locator("#btn-server-start").evaluate((el) => el.disabled),
      true
    );
    assert.equal(
      await app.page.locator("#btn-server-start").evaluate((el) => el.classList.contains("disabled")),
      true
    );
    assert.notEqual(
      await app.page.locator("#btn-server-start").evaluate((el) => el.title),
      ""
    );
    assert.equal(
      await app.page.locator("#btn-server-start").getAttribute("aria-disabled"),
      "true"
    );
    assert.notEqual(
      await app.page.locator("#btn-server-start").evaluate((el) => getComputedStyle(el).opacity),
      "1"
    );
  });

  test("renders the game address when the backend provides one", async () => {
    await app.send(statusPayload({
      status: "online",
      address: "play.example.com:16261"
    }));

    assert.equal(await app.text("#server-status-text"), "Online");
    assert.equal(await app.text("#server-address-text"), "play.example.com:16261");
    assert.equal(
      await app.page.locator("#server-control-warning").isVisible(),
      false
    );
    assert.equal(
      await app.page.locator("#btn-server-start").evaluate((el) => el.disabled),
      true
    );
  });

  test("disables Start while the server is starting", async () => {
    await app.send(statusPayload({ status: "starting" }));

    assert.equal(await app.text("#server-status-text"), "Server is starting");
    assert.equal(
      await app.page.locator("#btn-server-start").evaluate((el) => el.disabled),
      true
    );
    assert.notEqual(
      await app.page.locator("#btn-server-start").evaluate((el) => el.title),
      ""
    );
  });

  test("warns and blocks Stop when RCON is not configured", async () => {
    await app.send(statusPayload({ status: "online", rconConfigured: false }));

    assert.equal(
      await app.page.locator("#server-control-warning").isVisible(),
      true
    );
    await app.clearSent();
    await app.page.evaluate(() => window.requestStopServer());

    const sent = await app.sent();
    assert.equal(sent.some((message) => message.action === "stop_server"), false);
    assert.match(await app.text("#toast"), /RCON is off/i);
  });

  test("warns and blocks Restart when RCON is not configured", async () => {
    await app.send(statusPayload({ status: "online", rconConfigured: false }));
    await app.clearSent();
    await app.page.evaluate(() => window.confirmManualRestart());

    const sent = await app.sent();
    assert.equal(sent.some((message) => message.action === "manual_restart"), false);
    assert.match(await app.text("#toast"), /RCON is off/i);
  });

  test("re-enables Start after online transitions to offline", async () => {
    await app.send(statusPayload({ status: "online", address: "play.example.com:16261" }));
    assert.equal(
      await app.page.locator("#btn-server-start").evaluate((el) => el.disabled),
      true
    );

    await app.send(statusPayload({ status: "offline" }));

    assert.equal(await app.text("#server-status-text"), "Offline");
    assert.equal(await app.text("#server-address-text"), "RCON 127.0.0.1:27015");
    assert.equal(
      await app.page.locator("#btn-server-start").evaluate((el) => el.disabled),
      false
    );
    assert.equal(
      await app.page.locator("#btn-server-start").evaluate((el) => el.classList.contains("disabled")),
      false
    );
    assert.equal(
      await app.page.locator("#btn-server-start").evaluate((el) => el.title),
      ""
    );
    assert.equal(
      await app.page.locator("#btn-server-start").getAttribute("aria-disabled"),
      "false"
    );
  });

  test("does not send start_server while Start is disabled", async () => {
    await app.send(statusPayload());
    assert.equal(
      await app.page.locator("#btn-server-start").evaluate((el) => el.disabled),
      true
    );
    await app.clearSent();

    await app.page.evaluate(() => window.requestStartServer());

    const sent = await app.sent();
    assert.equal(sent.some((message) => message.action === "start_server"), false);
  });

  test("sends start_server when Start is enabled", async () => {
    await app.send(statusPayload({ status: "offline" }));
    await app.clearSent();

    await app.page.evaluate(() => window.requestStartServer());

    const sent = await app.sent();
    assert.equal(sent.some((message) => message.action === "start_server"), true);
  });

  test("blocks server and mod restart controls while a SteamCMD update runs", async () => {
    await app.send(statusPayload({ status: "offline" }));
    assert.equal(
      await app.page.locator("#btn-server-start").evaluate((el) => el.disabled),
      false
    );

    await app.send({
      type: "steamcmd_update_status",
      payload: { active: true, label: "Running SteamCMD update…" }
    });

    for (const selector of [
      "#btn-server-start",
      "#btn-server-stop",
      "#btn-server-restart",
      "#mod-restart-now",
      "#mod-restart-schedule"
    ]) {
      assert.equal(
        await app.page.locator(selector).evaluate((el) => el.disabled),
        true,
        selector
      );
    }
    assert.equal(
      await app.page.locator("#btn-server-start").evaluate((el) => el.title),
      "A server update is already running."
    );

    await app.clearSent();
    await app.page.evaluate(() => window.requestStartServer());
    assert.equal(
      (await app.sent()).some((message) => message.action === "start_server"),
      false
    );

    await app.send(statusPayload({ status: "offline" }));
    assert.equal(
      await app.page.locator("#btn-server-start").evaluate((el) => el.disabled),
      true
    );
  });

  test("re-enables controls after a SteamCMD update according to server status", async () => {
    await app.send({
      type: "steamcmd_update_status",
      payload: { active: true, label: "Running SteamCMD update…" }
    });
    await app.send(statusPayload({ status: "online" }));
    await app.send({
      type: "steamcmd_update_status",
      payload: { active: false, label: "" }
    });

    assert.equal(
      await app.page.locator("#btn-server-start").evaluate((el) => el.disabled),
      true
    );
    assert.equal(
      await app.page.locator("#btn-server-stop").evaluate((el) => el.disabled),
      false
    );
    assert.equal(
      await app.page.locator("#btn-server-restart").evaluate((el) => el.disabled),
      false
    );
    assert.equal(
      await app.page.locator("#mod-restart-now").evaluate((el) => el.disabled),
      false
    );

    await app.send(statusPayload({ status: "offline" }));
    assert.equal(
      await app.page.locator("#btn-server-start").evaluate((el) => el.disabled),
      false
    );
  });
});
