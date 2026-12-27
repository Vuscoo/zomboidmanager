const { test, describe, before, after, beforeEach, afterEach } = require("node:test");
const assert = require("node:assert/strict");
const { launchBrowser, openApp } = require("../support/app-harness");

function infoPayload(extra = {}) {
  return {
    type: "map_reload_info",
    payload: {
      success: true,
      configured: true,
      worldName: "servertest",
      worldPath: "C:\\Zomboid\\Saves\\Multiplayer\\servertest",
      worldExists: true,
      savedChunks: 12,
      savedChunkData: 3,
      serverRunning: false,
      rconConfigured: true,
      minCellX: 0, maxCellX: 3, minCellY: 0, maxCellY: 2,
      chunksPerCell: 32,
      backgroundDataUrl: null,
      sources: [
        { id: "base:muldraugh, ky", name: "Base: Muldraugh, KY", mapFolder: "Muldraugh, KY", kind: "base", zoneOnly: false, cellCount: 12, minCellX: 0, maxCellX: 3, minCellY: 0, maxCellY: 2, overlapWithBase: 0, conflictsWith: [], cells: null },
        { id: "mod:lvinternationalairport", name: "LV International Airport — Simon_MDs LV International Airport", mapFolder: "lvinternationalairport", kind: "mod", workshopId: "3045726312", zoneOnly: false, cellCount: 2, minCellX: 1, maxCellX: 2, minCellY: 1, maxCellY: 1, overlapWithBase: 2, conflictsWith: [], cells: [[1, 1], [2, 1]] }
      ],
      conflicts: [],
      backups: [],
      ...extra
    }
  };
}

async function cellPoint(app, cellX, cellY, cols = 4, rows = 3) {
  return app.page.evaluate(({ cellX, cellY, cols, rows }) => {
    const c = document.getElementById("map-reload-canvas");
    const r = c.getBoundingClientRect();
    const pad = 14;
    const cellPx = Math.max(2, Math.floor(Math.min((c.width - pad * 2) / cols, (c.height - pad * 2) / rows)));
    const ox = Math.floor((c.width - cols * cellPx) / 2);
    const oy = Math.floor((c.height - rows * cellPx) / 2);
    return {
      x: r.left + (ox + (cellX + 0.5) * cellPx) * (r.width / c.width),
      y: r.top + (oy + (cellY + 0.5) * cellPx) * (r.height / c.height)
    };
  }, { cellX, cellY, cols, rows });
}

describe("map reloader", () => {
  let browser;
  let app;

  before(async () => { browser = await launchBrowser(); });
  after(async () => { await browser.close(); });

  beforeEach(async () => {
    app = await openApp(browser);
    await app.page.evaluate(() => {
      document.querySelector("#tab-tools").classList.remove("hidden");
      window.openMapReloadTool();
    });
    await app.send(infoPayload());
    await app.clearSent();
  });

  afterEach(async () => {
    assert.deepEqual(app.errors, []);
    await app.close();
  });

  test("shows map sources, placement details and backup list", async () => {
    const sources = await app.text("#map-reload-sources");
    assert.match(sources, /No cell-level conflicts/);
    assert.match(sources, /LV International Airport/);
    assert.match(sources, /2 cells/);
    assert.match(sources, /overlays base at 2 cells/);
    assert.match(await app.text("#map-reload-info"), /12 saved chunks/);
    assert.equal(await app.page.locator("#map-reload-apply").isDisabled(), true);
  });

  test("clicking a cell selects it, previews and applies through confirmation", async () => {
    const p = await cellPoint(app, 1, 1);
    await app.page.mouse.click(p.x, p.y);
    await app.page.waitForTimeout(260);

    const previewReq = (await app.sent()).find((entry) => entry.action === "preview_map_reload");
    assert.ok(previewReq, "preview request was sent");
    assert.equal(previewReq.data.mode, "selected");
    assert.deepEqual(previewReq.data.wholeCells, ["1,1"]);
    assert.deepEqual(previewReq.data.partialChunks, []);

    await app.send({
      type: "map_reload_preview",
      payload: { success: true, canApply: true, files: 5, chunks: 2, isoregions: 1, cellFiles: 2, vehicles: 3, bytes: 2048, sizeLabel: "2.0 KB", wholeCells: 1, partialChunks: 0 }
    });
    assert.equal(await app.page.locator("#map-reload-apply").isDisabled(), false);
    assert.match(await app.text("#map-reload-preview"), /5 files/);
    assert.match(await app.text("#map-reload-preview"), /2\.0 KB/);
    assert.match(await app.text("#map-reload-preview"), /3 vehicles/);

    await app.clearSent();
    await app.click("#map-reload-apply");
    assert.equal(await app.page.locator("#options-modal").isVisible(), true);
    assert.match(await app.text("#options-modal-message"), /Reload selected sections/);
    await app.click("#options-modal-confirm");
    assert.deepEqual(await app.sent(), [{
      action: "apply_map_reload",
      data: { mode: "selected", wholeCells: ["1,1"], partialChunks: [] }
    }]);
    assert.equal(await app.page.locator("#map-reload-apply").isDisabled(), true);
  });

  test("except mode sends the selected sections as the exclusion list", async () => {
    await app.page.check('input[name="map-reload-mode"][value="except"]');
    const p = await cellPoint(app, 0, 2);
    await app.page.mouse.click(p.x, p.y);
    await app.page.waitForTimeout(260);
    const previewReq = (await app.sent()).findLast((entry) => entry.action === "preview_map_reload");
    assert.equal(previewReq.data.mode, "except");
    assert.deepEqual(previewReq.data.wholeCells, ["0,2"]);
  });

  test("except mode warns that everything outside the selection is reset", async () => {
    await app.page.check('input[name="map-reload-mode"][value="except"]');
    const preview = { success: true, canApply: true, files: 900, chunks: 800, isoregions: 90, cellFiles: 10, vehicles: 7, bytes: 2048, sizeLabel: "2.0 KB", wholeCells: 1, partialChunks: 0 };
    await app.send({ type: "map_reload_preview", payload: { ...preview, canApply: false, needsSelection: true, wholeCells: 0 } });
    assert.match(await app.text("#map-reload-preview"), /want to keep first/);
    assert.equal(await app.page.locator("#map-reload-apply").isDisabled(), true);

    const p = await cellPoint(app, 0, 2);
    await app.page.mouse.click(p.x, p.y);
    await app.send({ type: "map_reload_preview", payload: preview });
    await app.click("#map-reload-apply");
    const message = await app.text("#options-modal-message");
    assert.match(message, /OUTSIDE your selection will be reset/);
    assert.doesNotMatch(message, /Only the selected sections regenerate/);
  });

  test("double-clicking a painted cell keeps its chunks", async () => {
    const p = await cellPoint(app, 1, 1);
    await app.page.mouse.dblclick(p.x, p.y);
    const chunk = await app.page.evaluate(() => {
      const r = document.getElementById("map-reload-canvas").getBoundingClientRect();
      return { x: r.left + r.width / 2, y: r.top + r.height / 2 };
    });
    await app.page.mouse.click(chunk.x + 3, chunk.y + 3);
    assert.match(await app.text("#map-reload-selection"), /cells: 1, chunks: 1$/);
    await app.click("#map-reload-back");
    await app.page.mouse.dblclick(p.x, p.y);
    assert.equal(await app.page.locator("#map-reload-back").isVisible(), true);
    assert.match(await app.text("#map-reload-selection"), /cells: 1, chunks: 1$/);
  });

  test("select all selects every cell and deselect all clears them", async () => {
    await app.click("#map-reload-select-all");
    assert.match(await app.text("#map-reload-selection"), /cells: 12,/);
    assert.match(await app.text("#map-reload-selection"), /chunks: 12,288$/);
    await app.page.waitForTimeout(240);
    const previewReq = (await app.sent()).find((entry) => entry.action === "preview_map_reload");
    assert.equal(previewReq.data.wholeCells.length, 12);
    await app.clearSent();
    await app.click("#map-reload-deselect-all");
    assert.match(await app.text("#map-reload-selection"), /Select sections on the map/);
  });

  test("zoom buttons change the percentage and reset back to 100%", async () => {
    await app.click("#map-reload-zoom-in");
    assert.equal(await app.text("#map-reload-zoom-label"), "150%");
    await app.click("#map-reload-zoom-in");
    assert.equal(await app.text("#map-reload-zoom-label"), "200%");
    await app.click("#map-reload-zoom-out");
    assert.equal(await app.text("#map-reload-zoom-label"), "150%");
    await app.click("#map-reload-zoom-reset");
    assert.equal(await app.text("#map-reload-zoom-label"), "100%");
  });

  test("double-click opens chunk view and whole-cell shortcuts work there", async () => {
    const p = await cellPoint(app, 1, 1);
    await app.page.mouse.dblclick(p.x, p.y);
    await app.page.waitForTimeout(120);
    assert.equal(await app.page.locator("#map-reload-back").isVisible(), true);
    assert.equal(await app.page.locator("#map-reload-cell-select").isVisible(), true);
    await app.click("#map-reload-cell-select");
    assert.match(await app.text("#map-reload-selection"), /cells: 1,/);
    assert.match(await app.text("#map-reload-selection"), /chunks: 1,024$/);
    await app.click("#map-reload-cell-clear");
    assert.match(await app.text("#map-reload-selection"), /Select sections on the map/);
    await app.click("#map-reload-back");
    assert.equal(await app.page.locator("#map-reload-select-all").isVisible(), true);
  });

  test("saved chunks are drawn green and the legend follows the view", async () => {
    await app.send(infoPayload({ savedChunksByCell: { "1,1": [0, 1] } }));
    assert.match(await app.text("#map-reload-legend-saved"), /cell has saved chunks/);

    const p = await cellPoint(app, 1, 1);
    await app.page.mouse.dblclick(p.x, p.y);
    await app.page.waitForTimeout(120);
    assert.match(await app.text("#map-reload-legend-saved"), /saved chunk data exists/);

    const pixels = await app.page.evaluate(() => {
      const c = document.getElementById("map-reload-canvas");
      const pad = 14;
      const chunkPx = Math.max(4, Math.floor(Math.min((c.width - pad * 2) / 32, (c.height - pad * 2) / 32)));
      const ox = Math.floor((c.width - chunkPx * 32) / 2);
      const oy = Math.floor((c.height - chunkPx * 32) / 2);
      const ctx = c.getContext("2d");
      const read = (col, row) => Array.from(ctx.getImageData(
        Math.floor(ox + (col + 0.5) * chunkPx),
        Math.floor(oy + (row + 0.5) * chunkPx), 1, 1).data);
      return { saved: read(0, 0), fresh: read(2, 2) };
    });
    assert.ok(pixels.saved[1] > pixels.saved[0] + 30, `saved chunk should be green, got ${pixels.saved}`);
    assert.ok(pixels.saved[1] > 60, `saved chunk should be visibly green, got ${pixels.saved}`);
    assert.ok(pixels.fresh[1] < pixels.fresh[0] + 10, `fresh chunk should not be green, got ${pixels.fresh}`);
  });

  test("backup delete asks for confirmation first", async () => {
    await app.send(infoPayload({
      backups: [{ name: "2026-12-19_12-00-00_before-map-reload.zip", createdAt: "2026-12-19 12:00:00", sizeLabel: "15 MB" }]
    }));
    await app.clearSent();
    await app.page.evaluate(() => { window.confirm = () => false; });
    await app.page.locator("#map-reload-backups button").click();
    assert.deepEqual(await app.sent(), []);

    await app.page.evaluate(() => { window.confirm = () => true; });
    await app.page.locator("#map-reload-backups button").click();
    assert.deepEqual(await app.sent(), [
      { action: "delete_map_reload_backup", data: { name: "2026-12-19_12-00-00_before-map-reload.zip" } }
    ]);
  });
});
