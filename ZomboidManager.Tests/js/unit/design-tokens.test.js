const test = require("node:test");
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");

const ROOT = path.resolve(__dirname, "..", "..", "..");
const CSS_DIR = path.join(ROOT, "wwwroot", "css");
const read = (file) => fs.readFileSync(file, "utf8");
const tokens = read(path.join(CSS_DIR, "tokens.css"));
const sheets = fs.readdirSync(CSS_DIR)
  .filter((name) => name !== "tokens.css")
  .map((name) => ({ name, css: read(path.join(CSS_DIR, name)) }));

test("stylesheets take colors and font sizes from tokens.css", () => {
  for (const { name, css } of sheets) {
    // Inline SVG icons cannot read custom properties.
    const rules = css.replace(/url\("data:[^"]*"\)/g, "");
    assert.deepEqual(rules.match(/#[0-9a-f]{3,8}\b(?=[^{}]*;)|rgba?\(\d[^)]*\)|font-size: [\d.]+px/gi) || [], [], name);
  }
});

test("every custom property in use is defined", () => {
  const all = tokens + sheets.map(({ css }) => css).join("\n");
  const defined = new Set([...all.matchAll(/(--[\w-]+)\s*:/g)].map((match) => match[1]));
  const used = new Set([...all.matchAll(/var\((--[\w-]+)/g)].map((match) => match[1]));
  assert.deepEqual([...used].filter((name) => !defined.has(name)), []);
});

test("the C# palette matches tokens.css", () => {
  const cssColors = [...tokens.matchAll(/: (#[0-9a-f]{6});/g)].map((match) => match[1]);
  const csColors = [...read(path.join(ROOT, "UI", "VuscoColors.cs")).matchAll(/FromArgb\((\d+), (\d+), (\d+)\)/g)]
    .map((match) => "#" + match.slice(1).map((part) => Number(part).toString(16).padStart(2, "0")).join(""));
  assert.deepEqual(csColors, cssColors);
});
