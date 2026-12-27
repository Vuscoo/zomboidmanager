const { test } = require("node:test");
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");

const LOCALES = path.resolve(__dirname, "../../../wwwroot/js/locales");
const read = (name) => fs.readFileSync(path.join(LOCALES, `${name}.js`), "utf8");

for (const language of ["de", "uk"]) {
  test(`${language}: the English fallback never replaces a translated text`, () => {
    const context = { window: {} };
    vm.createContext(context);
    vm.runInContext(read("en"), context);
    const source = read(language);
    vm.runInContext(source, context);

    const shown = context.window.I18N_LOCALES[language];
    const replaced = [...source.matchAll(/^\s*("(?:[^"\\]|\\.)+"):\s*("(?:[^"\\]|\\.)*")/gm)]
      .map(([, key, value]) => [JSON.parse(key), JSON.parse(value)])
      .filter(([key, value]) => shown[key] !== value)
      .map(([key]) => key);
    assert.deepEqual(replaced, []);
  });
}
