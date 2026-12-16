const { test, describe, before, after, beforeEach, afterEach } = require("node:test");
const assert = require("node:assert/strict");
const { launchBrowser, openApp } = require("../support/app-harness");

const REPORT = {
  time: "2026-12-02T10:00:00Z",
  exitCode: 1,
  cause: "memory",
  logPath: "C:/logs/DebugLog-server.txt",
  errors: ["OutOfMemoryError <script>"],
  suspects: [
    { name: "Plain Mod", errors: 1, steamUrl: "" },
    { name: "Car Mod", errors: 4, steamUrl: "https://steamcommunity.com/sharedfiles/filedetails/?id=1" }
  ]
};

describe("crash report", () => {
  let browser;
  let app;

  before(async () => { browser = await launchBrowser(); });
  after(async () => { await browser.close(); });
  beforeEach(async () => {
    app = await openApp(browser);
  });
  afterEach(async () => {
    assert.deepEqual(app.errors, []);
    await app.close();
  });

  test("the report explains the crash", async () => {
    assert.equal(await app.page.locator("#crash-report").isHidden(), true);
    await app.send({ type: "crash_report", payload: { report: REPORT } });
    assert.equal(await app.page.locator("#crash-report").isVisible(), true);
    const text = await app.text("#crash-report-body");
    assert.match(text, /ran out of memory/);
    assert.match(text, /Car Mod\s+4 errors/);
    assert.match(text, /OutOfMemoryError <script>/);
    await app.click("#crash-report .steam-link");
    assert.equal((await app.lastSent()).data.url, REPORT.suspects[1].steamUrl);
  });

  test("the log opens and the report can be dismissed", async () => {
    await app.send({ type: "crash_report", payload: { report: REPORT } });
    await app.click("#crash-report-dismiss");
    assert.equal((await app.lastSent()).action, "dismiss_crash_report");
    await app.click("#crash-report-log");
    assert.ok((await app.sent()).some((message) =>
      message.action === "analyze_log" && message.data.path === REPORT.logPath));
    await app.send({ type: "crash_report", payload: { report: null } });
    assert.equal(await app.page.locator("#crash-report").evaluate((el) => el.classList.contains("hidden")), true);
  });
});
