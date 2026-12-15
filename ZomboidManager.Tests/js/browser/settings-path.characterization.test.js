const { test, describe, before, after, beforeEach, afterEach } = require("node:test");
const assert = require("node:assert/strict");
const { launchBrowser, openApp } = require("../support/app-harness");

function settingsData(overrides = {}) {
  return {
    type: "settings_data",
    payload: {
      selectedHours: [],
      schedulerActive: false,
      announce10MinBeforeRestart: false,
      announce5MinBeforeRestart: false,
      serverPath: "C:\\PZ\\server",
      steamCmdPath: "C:\\steamcmd\\steamcmd.exe",
      steamUpdateBranch: "",
      startBat: "StartServer64.bat",
      rconHost: "127.0.0.1",
      rconPort: 27015,
      rconPassword: "secret",
      zomboidDataPath: "",
      zomboidPathInfo: {
        effectivePath: "C:\\PZ\\Zomboid",
        source: "server folder",
        isAuto: true,
        hint: "Auto: C:\\PZ\\Zomboid (from server folder)",
        warning: "",
        suggestedPath: "",
        suggestedSource: "",
        showUseAuto: false
      },
      lastIniFilePath: "",
      uiLanguage: "en",
      discordWebhookUrl: "",
      discordNotifyEnabled: false,
      discordCustomMessage: "",
      discordCustomHours: [],
      discordEvents: [],
      broadcastMessages: [],
      backupSchedule: {
        enabled: false,
        mode: "recurring",
        days: [],
        time: "03:00",
        oneTimeDateTime: ""
      },
      modUpdateAutoRestart: {
        enabled: false,
        warningMessage: "A mod has been updated. The server will restart in {minutes} minutes.",
        warnMinutesBefore: 5,
        waitForEmpty: false,
        maxWaitMinutes: 60
      },
      statsIntervalMinutes: 2,
      statsRetentionDays: 30,
      manualModMappings: [],
      version: "test",
      ...overrides
    }
  };
}

describe("settings Zomboid data path characterization", () => {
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
    await app.page.evaluate(() => window.switchTab("settings"));
  });

  afterEach(async () => {
    assert.deepEqual(app.errors, []);
    await app.close();
  });

  test("auto path is shown in the field and Save does not persist it", async () => {
    assert.equal(await app.page.locator("#settings-zomboid-path-hint-row").isHidden(), true);
    await app.send(settingsData());

    assert.equal(await app.value("#settings-zomboid-path"), "C:\\PZ\\Zomboid");
    assert.equal(
      await app.page.locator("#settings-zomboid-path").getAttribute("data-auto"),
      "true"
    );
    assert.match(await app.text("#settings-zomboid-path-hint"), /Auto:.*Zomboid/);
    assert.equal(await app.page.locator("#settings-zomboid-path-hint-row").isHidden(), false);
    assert.equal(await app.page.locator("#settings-zomboid-use-auto").isHidden(), true);

    await app.click("#save-all-settings-btn");
    const request = await app.lastSent();
    assert.equal(request.action, "save_settings");
    assert.equal(request.data.zomboidDataPath, "");
  });

  test("stale install path shows a warning and Use auto clears the override", async () => {
    await app.send(settingsData({
      zomboidDataPath: "C:\\PZ\\server",
      zomboidPathInfo: {
        effectivePath: "C:\\PZ\\server",
        source: "manual selection",
        isAuto: false,
        hint: "",
        warning: "The configured folder looks like the server install folder. Detected data folder: C:\\PZ\\Zomboid (server folder)",
        suggestedPath: "C:\\PZ\\Zomboid",
        suggestedSource: "server folder",
        showUseAuto: true
      }
    }));

    assert.equal(await app.value("#settings-zomboid-path"), "C:\\PZ\\server");
    assert.match(await app.text("#settings-zomboid-path-hint"), /install folder/);
    assert.equal(
      await app.page.locator("#settings-zomboid-path-hint").evaluate((el) => el.classList.contains("warning")),
      true
    );
    assert.equal(await app.page.locator("#settings-zomboid-path-hint-row").isHidden(), false);
    assert.equal(await app.page.locator("#settings-zomboid-use-auto").isHidden(), false);

    await app.click("#settings-zomboid-use-auto");
    const request = await app.lastSent();
    assert.equal(request.action, "use_auto_zomboid_path");
  });

  test("valid manual path can be switched back to auto mode", async () => {
    await app.send(settingsData({
      zomboidDataPath: "D:\\Data",
      zomboidPathInfo: {
        effectivePath: "D:\\Data",
        source: "manual selection",
        isAuto: false,
        hint: "Manual data folder. Use auto to detect it from the server folder.",
        warning: "",
        suggestedPath: "",
        suggestedSource: "",
        showUseAuto: true
      }
    }));

    assert.equal(await app.value("#settings-zomboid-path"), "D:\\Data");
    assert.match(await app.text("#settings-zomboid-path-hint"), /Manual data folder/);
    assert.equal(await app.page.locator("#settings-zomboid-use-auto").isHidden(), false);
    assert.equal(await app.page.locator("#settings-zomboid-path-hint-row").isHidden(), false);
  });

  test("use auto updates only the path state and keeps unsaved fields", async () => {
    await app.send(settingsData({
      zomboidDataPath: "C:\\PZ\\server",
      zomboidPathInfo: {
        effectivePath: "C:\\PZ\\server",
        source: "manual selection",
        isAuto: false,
        hint: "",
        warning: "The configured folder looks like the server install folder. Detected data folder: C:\\PZ\\Zomboid (server folder)",
        suggestedPath: "C:\\PZ\\Zomboid",
        suggestedSource: "server folder",
        showUseAuto: true
      }
    }));
    await app.page.fill("#settings-rcon-host", "10.0.0.5");

    await app.click("#settings-zomboid-use-auto");
    const request = await app.lastSent();
    assert.equal(request.action, "use_auto_zomboid_path");

    await app.send({
      type: "zomboid_path_info",
      payload: {
        zomboidDataPath: "",
        zomboidPathInfo: {
          effectivePath: "C:\\PZ\\Zomboid",
          source: "server folder",
          isAuto: true,
          hint: "Auto: C:\\PZ\\Zomboid (from server folder)",
          warning: "",
          suggestedPath: "",
          suggestedSource: "",
          showUseAuto: false
        }
      }
    });

    assert.equal(await app.value("#settings-zomboid-path"), "C:\\PZ\\Zomboid");
    assert.equal(
      await app.page.locator("#settings-zomboid-path").getAttribute("data-auto"),
      "true"
    );
    assert.equal(await app.value("#settings-rcon-host"), "10.0.0.5");
    assert.match(await app.text("#settings-zomboid-path-hint"), /Auto:.*Zomboid/);
  });

  test("manual path matching auto does not offer Use auto", async () => {
    await app.send(settingsData({
      zomboidDataPath: "C:\\PZ\\Zomboid",
      zomboidPathInfo: {
        effectivePath: "C:\\PZ\\Zomboid",
        source: "manual selection",
        isAuto: false,
        hint: "This folder matches the auto-detected data folder.",
        warning: "",
        suggestedPath: "",
        suggestedSource: "",
        showUseAuto: false
      }
    }));

    assert.equal(await app.value("#settings-zomboid-path"), "C:\\PZ\\Zomboid");
    assert.equal(
      await app.page.locator("#settings-zomboid-path").getAttribute("data-auto"),
      "false"
    );
    assert.match(await app.text("#settings-zomboid-path-hint"), /matches the auto-detected/);
    assert.equal(await app.page.locator("#settings-zomboid-use-auto").isHidden(), true);
  });

  test("server folder change clears stale launcher and folder browse shows pending selection", async () => {
    await app.send(settingsData({
      zomboidDataPath: "C:\\PZ\\server",
      zomboidPathInfo: {
        effectivePath: "C:\\PZ\\server",
        source: "manual selection",
        isAuto: false,
        hint: "",
        warning: "The configured folder looks like the server install folder. Detected data folder: C:\\PZ\\Zomboid (server folder)",
        suggestedPath: "C:\\PZ\\Zomboid",
        suggestedSource: "server folder",
        showUseAuto: true
      }
    }));
    assert.equal(await app.page.locator("#settings-zomboid-use-auto").isHidden(), false);

    await app.send({
      type: "server_folder_selected",
      payload: {
        path: "C:\\PZ2",
        startBat: "",
        notice: "No .bat found",
        zomboidPathInfo: {
          effectivePath: "C:\\PZ2\\Zomboid",
          source: "server folder",
          isAuto: true,
          hint: "Auto: C:\\PZ2\\Zomboid (from server folder)",
          warning: "",
          suggestedPath: "",
          suggestedSource: "",
          showUseAuto: false
        }
      }
    });

    assert.equal(await app.value("#settings-server-path"), "C:\\PZ2");
    assert.equal(await app.value("#settings-start-bat"), "");
    assert.match(await app.text("#settings-zomboid-path-hint"), /Auto:.*PZ2/);

    await app.send({
      type: "zomboid_folder_selected",
      payload: { path: "D:\\Data" }
    });

    assert.equal(await app.value("#settings-zomboid-path"), "D:\\Data");
    assert.match(await app.text("#settings-zomboid-path-hint"), /after Save/);
    assert.equal(
      await app.page.locator("#settings-zomboid-path-hint").evaluate((el) => el.classList.contains("warning")),
      false
    );
    assert.equal(await app.page.locator("#settings-zomboid-use-auto").isHidden(), true);

    await app.send({
      type: "server_folder_selected",
      payload: {
        path: "C:\\PZ3",
        startBat: "StartServer64.bat",
        notice: "",
        zomboidPathInfo: {
          effectivePath: "C:\\PZ3\\Zomboid",
          source: "server folder",
          isAuto: true,
          hint: "Auto: C:\\PZ3\\Zomboid (from server folder)",
          warning: "",
          suggestedPath: "",
          suggestedSource: "",
          showUseAuto: false
        }
      }
    });

    assert.equal(await app.value("#settings-zomboid-path"), "D:\\Data");
    assert.match(await app.text("#settings-zomboid-path-hint"), /after Save/);
    assert.equal(await app.page.locator("#settings-zomboid-use-auto").isHidden(), true);
  });
});
