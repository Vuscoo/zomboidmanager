(() => {
  const LOCALES = window.I18N_LOCALES || {};
  const EN = LOCALES.en || {};
  const DE = LOCALES.de || {};
  const UK = LOCALES.uk || {};

  const DICTS = {
    en: EN,
    de: DE,
    uk: UK
  };

  let currentLang = "en";

  function t(key) {
    const dict = DICTS[currentLang] || EN;
    return dict[key] || EN[key] || key;
  }

  function setLanguage(lang) {
    currentLang = Object.prototype.hasOwnProperty.call(DICTS, lang) ? lang : "en";
    document.documentElement.lang = currentLang;
    applyI18n();
    return currentLang;
  }

  function applyI18n() {
    document.querySelectorAll("[data-i18n]").forEach((el) => {
      const key = el.getAttribute("data-i18n");
      if (!key) return;
      // Skip dynamic runtime targets (paths, connection, live status).
      if (el.id === "config-server-path-info"
          || el.id === "rcon-connection-info"
          || el.id === "server-status-text"
          || el.id === "server-lastrestart-text"
          || el.classList.contains("status-text")) {
        return;
      }
      const value = t(key);
      if (el.tagName === "INPUT" || el.tagName === "TEXTAREA") {
        // placeholders via data-i18n-placeholder
      } else {
        el.textContent = value;
      }
    });

    document.querySelectorAll("[data-i18n-placeholder]").forEach((el) => {
      const key = el.getAttribute("data-i18n-placeholder");
      if (key) el.setAttribute("placeholder", t(key));
    });

    // Controls without a visible label get a translated accessible name and tooltip.
    document.querySelectorAll("[data-i18n-aria-label]").forEach((el) => {
      const key = el.getAttribute("data-i18n-aria-label");
      if (!key) return;
      el.setAttribute("aria-label", t(key));
      el.setAttribute("title", t(key));
    });

    document.querySelectorAll("[data-i18n-html]").forEach((el) => {
      const key = el.getAttribute("data-i18n-html");
      if (key) el.innerHTML = t(key);
    });

    // Refresh dynamic page title for active tab
    const active = document.querySelector(".sidebar li.active");
    const pageTitle = document.getElementById("page-title");
    if (active && pageTitle && active.dataset.tab) {
      pageTitle.textContent = t(`title.${active.dataset.tab}`);
    }

    // Scheduler button label if present
    const sched = document.getElementById("scheduler-toggle-btn");
    const schedLabel = document.getElementById("scheduler-toggle-label");
    if (sched && schedLabel && sched.dataset.active !== undefined) {
      const activeSched = sched.dataset.active === "1";
      schedLabel.textContent = activeSched ? t("restarts.stopScheduler") : t("restarts.startScheduler");
    }
  }

  window.I18N = { DICTS, t, setLanguage, applyI18n, getLang: () => currentLang };
  window.t = t;
})();
