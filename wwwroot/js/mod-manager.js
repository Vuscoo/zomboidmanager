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
      // New mods added from multi-option packages use -(addedIndex + 1) tokens.
      order: (payload?.modIds || []).map((_, index) => index),
      removedWorkshopIds: [],
      addedModIds: [],
      addedWorkshopIds: []
    };
  }

  function ensureDraft(draft) {
    if (!draft) {
      return draft;
    }
    if (!Array.isArray(draft.addedModIds)) {
      draft.addedModIds = [];
    }
    if (!Array.isArray(draft.addedWorkshopIds)) {
      draft.addedWorkshopIds = [];
    }
    return draft;
  }

  function sameList(a, b) {
    return a.length === b.length && a.every((value, index) => value === b[index]);
  }

  function draftMatches(draft, payload) {
    return sameList(draft.modIds, payload?.modIds || [])
      && sameList(draft.workshopIds, payload?.workshopIds || []);
  }

  function findOriginalModIndex(payload, modId) {
    const id = String(modId || "").trim().toLowerCase();
    if (!id) {
      return -1;
    }
    const mods = Array.isArray(payload?.mods) ? payload.mods : [];
    return mods.findIndex((row) => String(row?.modId || "").trim().toLowerCase() === id);
  }

  function findAddedModIndex(draft, modId) {
    const id = String(modId || "").trim().toLowerCase();
    if (!id) {
      return -1;
    }
    return (draft?.addedModIds || [])
      .findIndex((value) => String(value || "").trim().toLowerCase() === id);
  }

  function isOptionEnabledInDraft(draft, payload, modId) {
    ensureDraft(draft);
    if (!draft || !Array.isArray(draft.order)) {
      return false;
    }
    const originalIndex = findOriginalModIndex(payload, modId);
    if (originalIndex >= 0) {
      return draft.order.includes(originalIndex);
    }
    const addedIndex = findAddedModIndex(draft, modId);
    if (addedIndex < 0) {
      return false;
    }
    return draft.order.includes(-(addedIndex + 1));
  }

  function toggleOptionInDraft(draft, payload, modId) {
    ensureDraft(draft);
    const id = String(modId || "").trim();
    if (!draft || !id || !Array.isArray(draft.order)) {
      return false;
    }
    const originalIndex = findOriginalModIndex(payload, id);
    if (originalIndex >= 0) {
      const position = draft.order.indexOf(originalIndex);
      if (position >= 0) {
        draft.order.splice(position, 1);
        return true;
      }
      // Put a re-enabled original option back into its relative load position.
      let insertAt = draft.order.findIndex((token) => token >= 0 && token > originalIndex);
      if (insertAt < 0) {
        let lastOriginal = -1;
        draft.order.forEach((token, index) => {
          if (token >= 0) {
            lastOriginal = index;
          }
        });
        insertAt = lastOriginal + 1;
      }
      draft.order.splice(insertAt, 0, originalIndex);
      return true;
    }

    const addedIndex = findAddedModIndex(draft, id);
    if (addedIndex >= 0) {
      const token = -(addedIndex + 1);
      const position = draft.order.indexOf(token);
      if (position >= 0) {
        draft.order.splice(position, 1);
      }
      draft.addedModIds.splice(addedIndex, 1);
      draft.order = draft.order.map((value) => (value < token ? value + 1 : value));
      return true;
    }

    draft.addedModIds.push(id);
    draft.order.push(-draft.addedModIds.length);
    return true;
  }

  function removeDraftEntry(draft, position) {
    ensureDraft(draft);
    if (!draft || !Array.isArray(draft.order) || position < 0 || position >= draft.order.length) {
      return false;
    }
    const token = draft.order[position];
    draft.order.splice(position, 1);
    if (token < 0) {
      const addedIndex = -token - 1;
      draft.addedModIds.splice(addedIndex, 1);
      draft.order = draft.order.map((value) => (value < token ? value + 1 : value));
    }
    return true;
  }

  function draftChanges(draft) {
    ensureDraft(draft);
    const originalTokens = draft.order.filter((value) => value >= 0);
    return {
      removed: draft.modIds.length - new Set(originalTokens).size,
      added: draft.order.filter((value) => value < 0).length,
      removedWorkshops: draft.removedWorkshopIds.length,
      addedWorkshops: draft.addedWorkshopIds.length,
      reordered: originalTokens.some((value, index) => index > 0 && value < originalTokens[index - 1])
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
  function workshopIdsToRemove(draft, mods, addedMods = []) {
    ensureDraft(draft);
    const keptIndexes = new Set(draft.order.filter((value) => value >= 0));
    const kept = new Set(
      mods
        .filter((_, index) => keptIndexes.has(index))
        .map((mod) => mod?.workshopId)
        .filter(Boolean));
    for (const added of addedMods || []) {
      if (added?.workshopId) {
        kept.add(added.workshopId);
      }
    }
    const orphaned = mods
      .filter((mod, index) => !keptIndexes.has(index) && mod.workshopId && !kept.has(mod.workshopId))
      .map((mod) => mod.workshopId);
    return [...new Set([...orphaned, ...draft.removedWorkshopIds])]
      .filter((id) => draft.workshopIds.includes(id));
  }

  return {
    createListDraft,
    ensureDraft,
    draftMatches,
    draftChanges,
    moveDraftEntry,
    workshopIdsToRemove,
    findOriginalModIndex,
    findAddedModIndex,
    isOptionEnabledInDraft,
    toggleOptionInDraft,
    removeDraftEntry,
    normalizeAddPreview,
    collectSelectedModIds,
    canApply,
    splitModIdList
  };
});
