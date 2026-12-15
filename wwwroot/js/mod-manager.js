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

  return {
    normalizeAddPreview,
    collectSelectedModIds,
    canApply,
    splitModIdList
  };
});
