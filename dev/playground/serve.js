const fs = require("node:fs");
const http = require("node:http");
const path = require("node:path");

const ROOT = path.resolve(__dirname, "..", "..");
const WEB_ROOT = path.join(ROOT, "wwwroot");
const PLAYGROUND_ROOT = __dirname;
const INDEX_FILE = path.join(WEB_ROOT, "index.html");

const CONTENT_TYPES = {
  ".html": "text/html; charset=utf-8",
  ".js": "text/javascript; charset=utf-8",
  ".css": "text/css; charset=utf-8",
  ".json": "application/json; charset=utf-8",
  ".svg": "image/svg+xml",
  ".png": "image/png",
  ".ico": "image/x-icon",
  ".txt": "text/plain; charset=utf-8"
};

function readAppVersion() {
  try {
    const csproj = fs.readFileSync(path.join(ROOT, "ZomboidManager.csproj"), "utf8");
    const match = csproj.match(/<Version>([^<]+)<\/Version>/);
    return match ? match[1].trim() : "dev";
  } catch {
    return "dev";
  }
}

function injectPlayground(html, version) {
  const injection = [
    "<head>",
    `  <script>window.__ZM_PLAYGROUND_BOOT__ = { version: ${JSON.stringify(version)} };</script>`,
    '  <script src="/__playground/scenarios.js"></script>',
    '  <script src="/__playground/bridge.js"></script>',
    '  <link rel="stylesheet" href="/__playground/panel.css" />'
  ].join("\n");
  return html.replace("<head>", injection);
}

function resolveStaticFile(urlPath) {
  let decoded;
  try {
    decoded = decodeURIComponent(urlPath);
  } catch {
    return null;
  }
  if (decoded.includes("\0")) {
    return null;
  }

  const isPlayground = decoded.startsWith("/__playground/");
  const base = isPlayground ? PLAYGROUND_ROOT : WEB_ROOT;
  const relative = isPlayground
    ? decoded.slice("/__playground/".length)
    : decoded.replace(/^\/+/, "");
  const target = relative === "" ? "index.html" : relative;

  const filePath = path.resolve(base, target);
  const normalizedBase = base.toLowerCase();
  const normalizedFile = filePath.toLowerCase();
  if (normalizedFile !== normalizedBase && !normalizedFile.startsWith(normalizedBase + path.sep)) {
    return null;
  }
  return filePath;
}

function send(res, statusCode, headers, body) {
  res.writeHead(statusCode, headers);
  res.end(body);
}

function createPlaygroundServer() {
  const version = readAppVersion();
  const indexHtml = injectPlayground(fs.readFileSync(INDEX_FILE, "utf8"), version);

  return http.createServer((req, res) => {
    if (req.method !== "GET" && req.method !== "HEAD") {
      send(res, 405, { "Content-Type": "text/plain; charset=utf-8" }, "Method not allowed");
      return;
    }

    let url;
    try {
      url = new URL(req.url, "http://127.0.0.1");
    } catch {
      send(res, 400, { "Content-Type": "text/plain; charset=utf-8" }, "Bad request");
      return;
    }

    const filePath = resolveStaticFile(url.pathname);
    if (!filePath) {
      send(res, 404, { "Content-Type": "text/plain; charset=utf-8" }, "Not found");
      return;
    }

    if (url.pathname === "/favicon.ico") {
      send(res, 204, { "Cache-Control": "no-store" }, "");
      return;
    }

    const headers = { "Cache-Control": "no-store" };
    if (filePath.toLowerCase() === INDEX_FILE.toLowerCase()) {
      send(res, 200, { ...headers, "Content-Type": CONTENT_TYPES[".html"] }, indexHtml);
      return;
    }

    fs.readFile(filePath, (error, data) => {
      if (error) {
        const statusCode = error.code === "ENOENT" || error.code === "EISDIR" ? 404 : 500;
        send(res, statusCode, { "Content-Type": "text/plain; charset=utf-8" }, "Not found");
        return;
      }
      const contentType = CONTENT_TYPES[path.extname(filePath).toLowerCase()]
        || "application/octet-stream";
      send(res, 200, { ...headers, "Content-Type": contentType }, data);
    });
  });
}

module.exports = { createPlaygroundServer };

if (require.main === module) {
  const port = Number(process.env.PORT || 5179);
  const server = createPlaygroundServer();
  server.on("error", (error) => {
    console.error(`UI playground failed to start: ${error.message}`);
    process.exitCode = 1;
  });
  server.listen(port, "127.0.0.1", () => {
    console.log(`UI playground: http://127.0.0.1:${port}/`);
  });
}
