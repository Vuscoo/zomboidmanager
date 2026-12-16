(function (root, factory) {
  if (typeof module === "object" && module.exports) {
    module.exports = factory();
    return;
  }
  root.ZMModManager = factory();
})(typeof globalThis !== "undefined" ? globalThis : this, function () {
  "use strict";

  function splitModIdList(value) {
    return String(value || "")
      .split(/[;,\n]/)
      .map((id) => id.trim())
      .filter(Boolean);
  }

  function normalizeAddPreview(payload) {
    if (!payload) {
      return null;
    }

    const mods = Array.isArray(payload.mods) ? payload.mods : [];
    return {
      previewId: String(payload.previewId || "").trim(),
      workshopId: String(payload.workshopId || "").trim(),
      title: String(payload.title || "").trim(),
      mods: mods
        .map((mod) => {
          const alreadyConfigured = Boolean(
            mod.alreadyConfigured ?? mod.AlreadyConfigured
          );
          return {
            modId: String(mod.modId || mod.ModId || "").trim(),
            name: String(mod.name || mod.Name || "").trim(),
            alreadyConfigured,
            selected: !alreadyConfigured
          };
        })
        .filter((mod) => mod.modId),
      needsManualModIds: Boolean(payload.needsManualModIds),
      steamCmdMissing: Boolean(payload.steamCmdMissing),
      warnings: Array.isArray(payload.warnings)
        ? payload.warnings.map((warning) => String(warning))
        : []
    };
  }

  function collectSelectedModIds(preview, manualValue) {
    const ids = [];
    const seen = new Set();

    function add(id) {
      const value = String(id || "").trim();
      if (!value) {
        return;
      }
      const key = value.toLowerCase();
      if (seen.has(key)) {
        return;
      }
      seen.add(key);
      ids.push(value);
    }

    for (const mod of preview?.mods || []) {
      if (mod.selected) {
        add(mod.modId);
      }
    }
    for (const id of splitModIdList(manualValue)) {
      add(id);
    }

    return ids;
  }

  function canApply(preview) {
    return Boolean(preview && preview.workshopId && preview.previewId);
  }

  function createListDraft(payload) {
    return {
      workshopIds: [...(payload?.workshopIds || [])],
      modIds: [...(payload?.modIds || [])],
      // Positions in modIds, so duplicate IDs stay separate entries.
      order: (payload?.modIds || []).map((_, index) => index),
      removedWorkshopIds: []
    };
  }

  function sameList(a, b) {
    return a.length === b.length && a.every((value, index) => value === b[index]);
  }

  function draftMatches(draft, payload) {
    return sameList(draft.modIds, payload?.modIds || [])
      && sameList(draft.workshopIds, payload?.workshopIds || []);
  }

  function draftChanges(draft) {
    return {
      removed: draft.modIds.length - draft.order.length,
      removedWorkshops: draft.removedWorkshopIds.length,
      reordered: draft.order.some((value, index) => index > 0 && value < draft.order[index - 1])
    };
  }

  function moveDraftEntry(draft, from, to) {
    if (from === to || from < 0 || to < 0 || from >= draft.order.length || to >= draft.order.length) {
      return false;
    }
    draft.order.splice(to, 0, ...draft.order.splice(from, 1));
    return true;
  }

  // A Workshop item goes with the last of its mods; it stays while another mod still needs it.
  function workshopIdsToRemove(draft, mods) {
    const kept = new Set(draft.order.map((index) => mods[index]?.workshopId).filter(Boolean));
    const keptIndexes = new Set(draft.order);
    const orphaned = mods
      .filter((mod, index) => !keptIndexes.has(index) && mod.workshopId && !kept.has(mod.workshopId))
      .map((mod) => mod.workshopId);
    return [...new Set([...orphaned, ...draft.removedWorkshopIds])]
      .filter((id) => draft.workshopIds.includes(id));
  }

  return {
    createListDraft,
    draftMatches,
    draftChanges,
    moveDraftEntry,
    workshopIdsToRemove,
    normalizeAddPreview,
    collectSelectedModIds,
    canApply,
    splitModIdList
  };
});
