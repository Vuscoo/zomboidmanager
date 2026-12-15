const path = require("node:path");
const { pathToFileURL } = require("node:url");
const { chromium } = require("playwright-core");

const INDEX_URL = pathToFileURL(
  path.resolve(__dirname, "..", "..", "..", "wwwroot", "index.html")
).href;

async function launchBrowser() {
  try {
    return await chromium.launch({ channel: "msedge", headless: true });
  } catch {
    return await chromium.launch({ channel: "chrome", headless: true });
  }
}

class AppPage {
  constructor(page, errors) {
    this.page = page;
    this.errors = errors;
  }

  async send(message) {
    await this.page.evaluate((payload) => window.handleCSharpMessage(payload), message);
  }

  async dispatchFromHost(message) {
    await this.page.evaluate((payload) => {
      if (!window.__zmDispatch) {
        throw new Error("WebView bridge listener was not registered");
      }
      // PostWebMessageAsJson delivers an already parsed object to WebView2.
      window.__zmDispatch({ data: payload });
    }, message);
  }

  async dispatchJsonFromHost(message) {
    await this.page.evaluate((payload) => {
      if (!window.__zmDispatch) {
        throw new Error("WebView bridge listener was not registered");
      }
      window.__zmDispatch({ data: JSON.stringify(payload) });
    }, message);
  }

  async sent() {
    return this.page.evaluate(() => window.__zmSent.slice());
  }

  async lastSent() {
    return this.page.evaluate(() => window.__zmSent[window.__zmSent.length - 1] || null);
  }

  async clearSent() {
    await this.page.evaluate(() => {
      window.__zmSent.length = 0;
    });
  }

  async text(selector) {
    return (await this.page.locator(selector).textContent())?.trim() ?? "";
  }

  async value(selector) {
    return this.page.locator(selector).inputValue();
  }

  async setValue(selector, value) {
    await this.page.locator(selector).fill(value);
  }

  async click(selector) {
    await this.page.locator(selector).click();
  }

  async close() {
    await this.page.close();
  }
}

async function openApp(browser) {
  const page = await browser.newPage({
    viewport: { width: 1600, height: 1000 }
  });
  const errors = [];
  page.on("pageerror", (error) => errors.push(String(error)));

  await page.addInitScript(() => {
    window.__zmSent = [];
    window.__zmDispatch = null;
    window.confirm = () => true;
    window.alert = () => {};

    const webview = {
      addEventListener: (type, callback) => {
        if (type === "message") {
          window.__zmDispatch = callback;
        }
      },
      postMessage: (payload) => {
        try {
          window.__zmSent.push(JSON.parse(payload));
        } catch {
          window.__zmSent.push(payload);
        }
      }
    };

    try {
      window.chrome = window.chrome || {};
      window.chrome.webview = webview;
    } catch {
      Object.defineProperty(window, "chrome", {
        configurable: true,
        value: { webview }
      });
    }
  });

  await page.goto(INDEX_URL, { waitUntil: "load" });
  await page.waitForFunction(() => typeof window.handleCSharpMessage === "function");
  await page.waitForFunction(() => typeof window.__zmDispatch === "function");
  await page.evaluate(() => {
    window.__zmSent.length = 0;
  });

  return new AppPage(page, errors);
}

module.exports = {
  INDEX_URL,
  launchBrowser,
  openApp
};
