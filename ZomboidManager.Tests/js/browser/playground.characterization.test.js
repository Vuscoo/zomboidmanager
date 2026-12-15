const test = require("node:test");
const assert = require("node:assert/strict");

const { launchBrowser } = require("../support/app-harness");
const { createPlaygroundServer } = require("../../../dev/playground/serve.js");

async function openPlayground(t) {
  const server = createPlaygroundServer();
  await new Promise((resolve) => server.listen(0, "127.0.0.1", resolve));
  const baseUrl = `http://127.0.0.1:${server.address().port}/`;

  const browser = await launchBrowser();
  const page = await browser.newPage({ viewport: { width: 1600, height: 1000 } });
  const errors = [];
  page.on("pageerror", (error) => errors.push(String(error)));

  t.after(async () => {
    await browser.close();
    await new Promise((resolve) => server.close(resolve));
  });

  await page.goto(baseUrl, { waitUntil: "load" });
  await page.waitForFunction(
    () => window.__ZM_PLAYGROUND__ && document.getElementById("server-status-text")
  );

  return { page, errors };
}

async function statusText(page) {
  return (await page.locator("#server-status-text").textContent()).trim();
}

test("playground boots the real UI against mocked host data", async (t) => {
  const { page, errors } = await openPlayground(t);

  await page.waitForFunction(
    () => document.getElementById("server-status-text").textContent.trim() === "Online"
  );
  assert.equal(
    await page.locator("#settings-server-path").inputValue(),
    "C:\\ZomboidServer\\Server"
  );
  assert.equal(await page.locator("#zm-playground-panel").count(), 1);

  await page.evaluate(() => window.__ZM_PLAYGROUND__.setScenario("offline"));
  await page.waitForFunction(
    () => document.getElementById("server-status-text").textContent.trim() === "Offline"
  );

  await page.evaluate(() => window.sendToCSharp("totally_unmocked_action", {}));
  await page.waitForFunction(() =>
    window.__ZM_PLAYGROUND__.unmockedActions().includes("totally_unmocked_action")
  );

  assert.deepEqual(errors, []);
});

test("playground simulates a server start through the offline scenario", async (t) => {
  const { page } = await openPlayground(t);

  await page.evaluate(() => window.__ZM_PLAYGROUND__.setScenario("offline"));
  await page.evaluate(() => window.__ZM_PLAYGROUND__.setTransitionMs(400));
  assert.equal(await statusText(page), "Offline");

  await page.locator("#btn-server-start").click();
  await page.waitForFunction(
    () => document.getElementById("dash-status-dot").classList.contains("starting")
  );
  await page.waitForFunction(
    () => document.getElementById("dash-status-dot").classList.contains("online")
  );
});
