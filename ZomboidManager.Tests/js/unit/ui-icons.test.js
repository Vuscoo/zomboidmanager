const test = require("node:test");
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");

const root = path.resolve(__dirname, "..", "..", "..");
const html = fs.readFileSync(path.join(root, "wwwroot", "index.html"), "utf8");
const i18n = fs.readFileSync(path.join(root, "wwwroot", "js", "i18n.js"), "utf8");
const locales = ["en", "de", "uk"].map((locale) =>
  fs.readFileSync(path.join(root, "wwwroot", "js", "locales", `${locale}.js`), "utf8")
);
const emoji = /[\p{Extended_Pictographic}\u{2300}-\u{23FF}\u{2600}-\u{27BF}\u{FE0F}]/gu;

test("web UI and translations contain no emoji", () => {
  assert.equal(html.match(emoji), null);
  assert.equal([i18n, ...locales].join("\n").match(emoji), null);
});

test("every SVG icon reference resolves to a sprite symbol", () => {
  const symbols = new Set(
    [...html.matchAll(/<symbol id="([^"]+)"/g)].map((match) => match[1])
  );
  const references = [
    ...html.matchAll(/<use[^>]+href="#([^"]+)"/g)
  ].map((match) => match[1]);

  assert.ok(references.length > 0);
  assert.deepEqual(
    [...new Set(references.filter((reference) => !symbols.has(reference)))],
    []
  );
});

test("no icon lives inside a node whose text i18n replaces", () => {
  const voidTags = new Set([
    "area", "base", "br", "col", "embed", "hr", "img", "input",
    "link", "meta", "param", "source", "track", "wbr"
  ]);
  const stack = [];
  const nestedIcons = [];

  for (const match of html.matchAll(/<!--[\s\S]*?-->|<(\/?)([a-zA-Z][\w:-]*)([^>]*?)(\/?)>/g)) {
    const [, closing, tag, attributes, selfClosing] = match;
    if (!tag) {
      continue;
    }
    if (closing) {
      const index = stack.map((entry) => entry.tag).lastIndexOf(tag);
      if (index >= 0) stack.length = index;
      continue;
    }

    if (tag === "svg" && stack.some((entry) => entry.i18n)) {
      nestedIcons.push(tag);
    }

    if (!voidTags.has(tag) && !selfClosing) {
      stack.push({
        tag,
        i18n: /\bdata-i18n(?:-placeholder|-html)?=/.test(attributes)
      });
    }
  }

  assert.deepEqual(nestedIcons, []);
});
