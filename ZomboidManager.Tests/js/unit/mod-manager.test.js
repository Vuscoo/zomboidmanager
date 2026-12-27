const test = require("node:test");
const assert = require("node:assert/strict");

const modManager = require("../../../wwwroot/js/mod-manager.js");

test("normalizeAddPreview selects new mods and leaves configured ones unchecked", () => {
  const preview = modManager.normalizeAddPreview({
    previewId: "preview-1",
    workshopId: "3811483602",
    title: "Zombie Dismemberment",
    mods: [
      { modId: "ZombieDismembermentB42", name: "Zombie Dismemberment", alreadyConfigured: false },
      { modId: "AlreadyLoaded", name: "Already Loaded", alreadyConfigured: true }
    ],
    warnings: []
  });

  assert.equal(preview.previewId, "preview-1");
  assert.equal(preview.workshopId, "3811483602");
  assert.equal(preview.title, "Zombie Dismemberment");
  assert.equal(preview.mods.length, 2);
  assert.equal(preview.mods[0].selected, true);
  assert.equal(preview.mods[1].selected, false);
});

test("normalizeAddPreview preserves the missing SteamCMD flag", () => {
  const preview = modManager.normalizeAddPreview({
    workshopId: "111",
    steamCmdMissing: true,
    mods: [],
    warnings: []
  });

  assert.equal(preview.steamCmdMissing, true);
});

test("collectSelectedModIds merges selected and manually typed ids without duplicates", () => {
  const preview = modManager.normalizeAddPreview({
    workshopId: "3811483602",
    mods: [
      { modId: "ZombieDismembermentB42", name: "", alreadyConfigured: false }
    ]
  });

  const ids = modManager.collectSelectedModIds(
    preview,
    "ZombieDismembermentB42; ExtraMod, extraMod ; ThirdMod"
  );

  assert.deepEqual(ids, ["ZombieDismembermentB42", "ExtraMod", "ThirdMod"]);
});

test("collectSelectedModIds keeps unchecked mods out unless typed manually", () => {
  const preview = modManager.normalizeAddPreview({
    workshopId: "111",
    mods: [
      { modId: "UncheckedMod", name: "", alreadyConfigured: true }
    ]
  });

  assert.deepEqual(modManager.collectSelectedModIds(preview, ""), []);
  assert.deepEqual(
    modManager.collectSelectedModIds(preview, "OtherMod"),
    ["OtherMod"]
  );
});

test("toggleOptionInDraft disables, re-enables and adds options with token order", () => {
  const payload = {
    modIds: ["A", "B"],
    workshopIds: ["111"],
    mods: [{ modId: "A", workshopId: "111" }, { modId: "B", workshopId: "111" }]
  };
  const draft = modManager.createListDraft(payload);

  modManager.toggleOptionInDraft(draft, payload, "B");
  assert.deepEqual(draft.order, [0]);
  modManager.toggleOptionInDraft(draft, payload, "C");
  assert.deepEqual(draft.addedModIds, ["C"]);
  assert.deepEqual(draft.order, [0, -1]);
  modManager.toggleOptionInDraft(draft, payload, "D");
  assert.deepEqual(draft.order, [0, -1, -2]);

  modManager.removeDraftEntry(draft, 1);
  assert.deepEqual(draft.addedModIds, ["D"]);
  assert.deepEqual(draft.order, [0, -1]);

  modManager.toggleOptionInDraft(draft, payload, "B");
  assert.deepEqual(draft.order, [0, 1, -1]);
  assert.equal(modManager.isOptionEnabledInDraft(draft, payload, "B"), true);
  assert.deepEqual(modManager.draftChanges(draft), {
    removed: 0,
    added: 1,
    removedWorkshops: 0,
    addedWorkshops: 0,
    reordered: false
  });
});

test("workshopIdsToRemove keeps a Workshop item used by an added option", () => {
  const mods = [{ modId: "A", workshopId: "111" }];
  const draft = modManager.createListDraft({ modIds: ["A"], workshopIds: ["111"] });
  modManager.toggleOptionInDraft(draft, {
    mods,
    modIds: ["A"],
    workshopIds: ["111"]
  }, "A");
  assert.deepEqual(modManager.workshopIdsToRemove(draft, mods, [{ modId: "B", workshopId: "111" }]), []);
  assert.deepEqual(modManager.workshopIdsToRemove(draft, mods, []), ["111"]);
});

test("canApply requires a workshop id and a preview id", () => {
  assert.equal(modManager.canApply(null), false);
  assert.equal(
    modManager.canApply(modManager.normalizeAddPreview({ workshopId: "111", mods: [] })),
    false
  );
  const preview = modManager.normalizeAddPreview({
    previewId: "preview-1",
    workshopId: "111",
    mods: []
  });
  assert.equal(modManager.canApply(preview), true);
});
