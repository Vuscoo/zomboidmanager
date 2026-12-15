(function (root, factory) {
  if (typeof module === "object" && module.exports) {
    module.exports = factory();
    return;
  }
  root.ZMConfigLoadPolicy = factory();
})(typeof globalThis !== "undefined" ? globalThis : this, function () {
  "use strict";

  function needsReload({ renderedLanguage, pendingLanguage, hasFields, language, dirty }) {
    if (dirty) {
      return false;
    }
    if (hasFields && renderedLanguage !== language) {
      return true;
    }
    return Boolean(pendingLanguage && pendingLanguage !== language);
  }

  function shouldApplyLoad({ requestId, pending, dirty }) {
    if (!requestId) {
      return true;
    }
    if (!pending || String(pending.requestId) !== String(requestId)) {
      return false;
    }
    return !(pending.auto && dirty);
  }

  function shouldClearSavedMarker(savedValue, currentValue) {
    return String(savedValue ?? "") === String(currentValue);
  }

  // Category names are translated, and the category set differs between files,
  // so a category is identified by its alphabetically first setting key.
  function categoryStateKey(containerId, entryKeys) {
    const anchor = (entryKeys || [])
      .map((key) => String(key ?? ""))
      .filter(Boolean)
      .sort()[0] || "";
    return `${containerId}:${anchor}`;
  }

  return {
    needsReload,
    shouldApplyLoad,
    shouldClearSavedMarker,
    categoryStateKey
  };
});
