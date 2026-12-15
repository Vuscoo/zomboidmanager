const { test, describe, before, after, beforeEach, afterEach } = require("node:test");
const assert = require("node:assert/strict");
const { launchBrowser, openApp } = require("../support/app-harness");

const PLAYERS = {
  type: "player_list",
  payload: {
    success: true,
    raw: "Players connected (2):\n-Alice\n-Bob",
    players: [
      { name: "Alice", steamId: "76561198000000001", status: "online" },
      { name: "Bob", steamId: "", status: "online" }
    ]
  }
};

function whitelist(aliceLevel) {
  return {
    type: "whitelist_data",
    payload: {
      success: true,
      message: "OK",
      dbPath: "C:/Zomboid/db/servertest.db",
      worldName: "servertest",
      openJoin: false,
      users: [
        { username: "alice", accessLevel: aliceLevel, steamId: "76561198000000001", banned: false, extra: "" },
        { username: "Carol", accessLevel: "", steamId: "76561198000000003", banned: true, extra: "" }
      ]
    }
  };
}

async function playerActions(app) {
  return (await app.sent()).filter((message) => message.action === "player_action").map((message) => message.data);
}

describe("player management characterization", () => {
  let browser;
  let app;

  before(async () => {
    browser = await launchBrowser();
  });

  after(async () => {
    await browser.close();
  });

  beforeEach(async () => {
    app = await openApp(browser);
    await app.page.evaluate(() => window.openPlayersTool());
    await app.send(PLAYERS);
    await app.clearSent();
  });

  afterEach(async () => {
    assert.deepEqual(app.errors, []);
    await app.close();
  });

  const aliceMenu = '#players-list .player-row[data-player="Alice"] .player-action-menu';

  test("row menu removes access with level none instead of re-granting the card default", async () => {
    await app.send(whitelist("admin"));
    assert.equal(await app.text('#players-list .player-row[data-player="Alice"] .access-badge'), "admin");

    // The current level is marked and cannot be picked again.
    assert.equal(await app.page.locator(`${aliceMenu} option[value="access:admin"]`).isDisabled(), true);

    await app.page.selectOption(aliceMenu, "access:none");
    assert.deepEqual(
      (await playerActions(app)).map(({ action, player, level }) => ({ action, player, level })),
      [{ action: "setaccess", player: "Alice", level: "none" }]
    );
  });

  test("row menu sends the level that was picked, not the Actions card select", async () => {
    await app.send(whitelist(""));
    await app.page.selectOption("#pm-level", "observer");

    await app.page.selectOption(aliceMenu, "access:moderator");
    const [request] = await playerActions(app);
    assert.equal(request.action, "setaccess");
    assert.equal(request.level, "moderator");
  });

  test("whitelist data arriving after the player list updates badges and the current level", async () => {
    await app.page.locator('#players-list .player-row[data-player="Alice"] .player-row-main').click();
    assert.equal(await app.value("#pm-player"), "Alice");
    assert.equal(await app.value("#pm-steamid"), "76561198000000001");

    await app.send(whitelist("moderator"));
    assert.equal(await app.text('#players-list .player-row[data-player="Alice"] .access-badge'), "moderator");
    assert.match(await app.text("#pm-current-level"), /moderator/);
    assert.equal(
      await app.page.locator('#players-list .player-row[data-player="Alice"]').getAttribute("class"),
      "player-row is-selected"
    );
  });

  test("Set access in the card needs an explicit level", async () => {
    await app.setValue("#pm-player", "Bob");
    await app.click("#pm-access");
    assert.deepEqual(await playerActions(app), []);

    await app.page.selectOption("#pm-level", "none");
    await app.click("#pm-access");
    const [request] = await playerActions(app);
    assert.equal(request.action, "setaccess");
    assert.equal(request.player, "Bob");
    assert.equal(request.level, "none");
  });

  test("selecting a whitelisted offline account fills its SteamID for unban", async () => {
    await app.send(whitelist(""));
    await app.page.locator('#whitelist-list .player-row[data-player="Carol"] .player-row-main').click();
    assert.equal(await app.value("#pm-player"), "Carol");
    assert.equal(await app.value("#pm-steamid"), "76561198000000003");

    await app.click("#pm-unbanid");
    const [request] = await playerActions(app);
    assert.equal(request.action, "unbanid");
    assert.equal(request.steamId, "76561198000000003");
  });

  test("row menu actions that need details do not fire with empty fields", async () => {
    await app.page.selectOption(aliceMenu, "teleport_to");
    assert.deepEqual(await playerActions(app), []);
    assert.equal(await app.value("#pm-player"), "Alice");
    assert.equal(await app.page.evaluate(() => document.activeElement?.id), "pm-target");
  });

  test("switching to another player clears the reason typed for the previous one", async () => {
    await app.page.locator('#players-list .player-row[data-player="Alice"] .player-row-main').click();
    await app.setValue("#pm-reason", "griefing");
    await app.page.locator('#players-list .player-row[data-player="Alice"] .player-row-main').click();
    assert.equal(await app.value("#pm-reason"), "griefing");

    await app.page.locator('#players-list .player-row[data-player="Bob"] .player-row-main').click();
    assert.equal(await app.value("#pm-reason"), "");
  });

  test("typing a player name keeps the level picked in the card", async () => {
    await app.send(whitelist("admin"));
    await app.page.selectOption("#pm-level", "observer");
    await app.setValue("#pm-player", "alice");
    assert.equal(await app.value("#pm-level"), "observer");
    assert.equal(await app.value("#pm-steamid"), "76561198000000001");
  });

  test("whitelist passwords with double quotes are refused instead of altered", async () => {
    await app.setValue("#wl-username", "Dave");
    await app.setValue("#wl-password", 'pa"ss');
    await app.click("#wl-add-btn");
    assert.deepEqual(await playerActions(app), []);
  });

  test("Give XP sends the bare perk ID", async () => {
    await app.setValue("#pm-player", "Alice");
    await app.page.selectOption("#pm-skill", "Woodwork");
    await app.setValue("#pm-xp", "75");
    await app.click("#pm-addxp");
    const [request] = await playerActions(app);
    assert.equal(request.action, "addxp");
    assert.equal(request.skill, "Woodwork");
    assert.equal(request.xpAmount, "75");
  });
});

describe("player management load order", () => {
  let browser;
  let app;

  before(async () => {
    browser = await launchBrowser();
  });

  after(async () => {
    await browser.close();
  });

  beforeEach(async () => {
    app = await openApp(browser);
    await app.page.evaluate(() => window.openPlayersTool());
  });

  afterEach(async () => {
    assert.deepEqual(app.errors, []);
    await app.close();
  });

  test("whitelist data arriving first does not flash an empty online list", async () => {
    await app.send(whitelist("admin"));
    assert.equal(await app.text("#players-list"), "");

    await app.send(PLAYERS);
    assert.equal(await app.text('#players-list .player-row[data-player="Alice"] .access-badge'), "admin");
  });
});
