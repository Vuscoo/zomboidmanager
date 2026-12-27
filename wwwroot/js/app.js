(() => {
  const loadPolicy = window.ZMConfigLoadPolicy;
  const loadPolicyMethods = ["needsReload", "shouldApplyLoad", "shouldClearSavedMarker", "categoryStateKey"];
  if (!loadPolicy || loadPolicyMethods.some((name) => typeof loadPolicy[name] !== "function")) {
    throw new Error("config-load-policy.js must be loaded before app.js");
  }

  let statusIntervalId = null;
  let statsPollId = null;
  let statsRange = "24h";
  let currentTabName = "server";
  let currentIniPath = "";
  let currentIniStamp = "";
  let currentIniEntries = [];
  let currentSandboxPath = "";
  let iniRenderedLanguage = "";
  let sandboxRenderedLanguage = "";
  let nextConfigLoadId = 1;
  let nextConfigSaveId = 1;
  let nextRestartWarningSaveId = 1;
  let iniPendingLoad = null;
  let sandboxPendingLoad = null;
  const iniSaveState = { pending: null };
  const sandboxSaveState = { pending: null };
  const restartWarningSaveState = { pending: null };
  let toastHideTimer = null;
  let toastFadeTimer = null;
  let hasAutoLoadedIni = false;
  let lastServerStatus = null;
  let lastZomboidPathInfo = null;
  let pendingZomboidDataPath = null;
  let steamCmdUpdateActive = false;
  let steamCmdDownloadActive = false;
  let steamCmdFound = false;
  let lastSteamCmdInfo = null;
  let lastSteamCmdFailure = "";
  let pendingModAddRetryInput = null;

  function tr(key) {
    return typeof window.t === "function" ? window.t(key) : key;
  }

  /** Parse a minutes field; empty/NaN → fallback; 0 is preserved when min allows it. */
  function parseMinutesField(value, fallback, min, max) {
    if (value === "" || value == null) {
      return fallback;
    }
    const n = Number(value);
    if (!Number.isFinite(n)) {
      return fallback;
    }
    return Math.max(min, Math.min(max, Math.trunc(n)));
  }

  function applyUiLanguage(lang) {
    if (window.I18N && typeof window.I18N.setLanguage === "function") {
      window.I18N.setLanguage(lang || "en");
    }
    renderRestartTimes(collectRestartTimes());
    renderNextRestart();
    renderBackupSelection();
    renderNextBackup();
    renderLowDiskBanner();
    renderCrashReport();
    renderCpuCores();
    renderPlayerHistory();
    renderModCheck();
    renderScheduledCommands(collectScheduledCommands());
    if (lastModListPayload) {
      renderModList(lastModListPayload);
    }
  }

  let lowDiskDrives = [];

  function renderLowDiskBanner() {
    const banner = document.getElementById("low-disk-banner");
    banner?.classList.toggle("hidden", !lowDiskDrives.length);
    if (lowDiskDrives.length) {
      document.getElementById("low-disk-text").textContent =
        fillTemplate("disk.lowBanner", { drives: lowDiskDrives.join(", ") });
    }
  }

  function handleCSharpLowDisk(message) {
    lowDiskDrives = Array.isArray(message.payload?.drives) ? message.payload.drives : [];
    renderLowDiskBanner();
  }

  function applyAppOptions(options) {
    if (!options) {
      return;
    }
    document.querySelectorAll("[data-app-option]").forEach((input) => {
      const value = options[input.dataset.appOption];
      if (input.type === "checkbox") {
        input.checked = Boolean(value);
        return;
      }
      // config.json may hold a limit that is not in the list.
      if (![...input.options].some((option) => option.value === String(value))) {
        input.add(new Option(`< ${value} GB`, String(value)));
      }
      input.value = String(value);
    });
    document.querySelector("[data-app-option='startServerWithWindows']").disabled = !options.startWithWindows;
    cpuCoreCount = options.cpuCoreCount || 0;
    cpuSelectedCores = options.cpuCores || [];
    renderCpuCores();
  }

  let cpuCoreCount = 0;
  let cpuSelectedCores = [];

  function saveCpuCores(cores) {
    sendToCSharp("save_app_option", { name: "cpuCores", value: cores });
  }

  function renderCpuCores() {
    document.getElementById("cpu-cores")?.replaceChildren(...Array.from({ length: cpuCoreCount }, (_, core) => {
      const button = document.createElement("button");
      const selected = cpuSelectedCores.includes(core);
      button.type = "button";
      button.className = "restart-day";
      button.textContent = String(core + 1);
      button.setAttribute("aria-label", fillTemplate("cpu.core", { number: core + 1 }));
      button.setAttribute("aria-pressed", String(selected));
      button.addEventListener("click", () => {
        saveCpuCores(selected
          ? cpuSelectedCores.filter((other) => other !== core)
          : [...cpuSelectedCores, core]);
      });
      return button;
    }));
  }

  let crashReport = null;

  function formatDateTime(value) {
    return new Date(value).toLocaleString(currentUiLanguage(), { dateStyle: "short", timeStyle: "short" });
  }

  function handleCSharpCrashReport(message) {
    crashReport = message.payload?.report || null;
    renderCrashReport();
  }

  function renderCrashReport() {
    document.getElementById("crash-report")?.classList.toggle("hidden", !crashReport);
    if (!crashReport) {
      return;
    }
    document.getElementById("crash-report-meta").textContent =
      `${formatDateTime(crashReport.time)} · ${tr("crashReport.exitCode")}: ${crashReport.exitCode ?? "?"}`;
    document.getElementById("crash-report-log").disabled = !crashReport.logPath;

    const cause = { memory: "crashReport.causeMemory", port: "crashReport.causePort", java: "crashReport.causeJava" }[crashReport.cause];
    const errors = crashReport.errors || [];
    const suspects = crashReport.suspects || [];
    const body = document.getElementById("crash-report-body");
    body.innerHTML = `
      ${cause ? `<p class="crash-report-cause">${escapeHtml(tr(cause))}</p>` : ""}
      ${suspects.length ? `
        <h5>${escapeHtml(tr("crashReport.suspects"))}</h5>
        <ul class="crash-report-suspects">${suspects.map((mod) => `
          <li><strong>${escapeHtml(mod.name)}</strong>
            <span class="muted">${escapeHtml(fillTemplate("crashReport.errorCount", { count: mod.errors }))}</span>
            ${mod.steamUrl ? `<a href="#" class="steam-link">${escapeHtml(tr("mod.openSteam"))}</a>` : ""}</li>`).join("")}
        </ul>` : errors.length ? `<p class="muted">${escapeHtml(tr("crashReport.noSuspects"))}</p>` : ""}
      <details${suspects.length || cause ? "" : " open"}>
        <summary>${escapeHtml(tr("crashReport.errors"))} (${errors.length})</summary>
        ${errors.length
          ? errors.map((text) => `<pre>${escapeHtml(text)}</pre>`).join("")
          : `<p class="muted">${escapeHtml(tr("crashReport.noErrors"))}</p>`}
      </details>`;
    const linked = suspects.filter((mod) => mod.steamUrl);
    body.querySelectorAll(".steam-link").forEach((link, index) => {
      link.addEventListener("click", (event) => {
        event.preventDefault();
        sendToCSharp("open_url", { url: linked[index].steamUrl });
      });
    });
  }

  function setupCrashReport() {
    document.getElementById("crash-report-dismiss").addEventListener("click", () => sendToCSharp("dismiss_crash_report"));
    document.getElementById("crash-report-log").addEventListener("click", () => {
      window.openLogViewerTool();
      setLogLoading(true, 0);
      sendToCSharp("analyze_log", { path: crashReport.logPath });
    });
  }

  function handleCSharpAppOptions(message) {
    const payload = message.payload || {};
    applyAppOptions(payload.options);
    showToast(payload.error || tr("settings.saved"), !payload.error);
  }

  function setupAppOptions() {
    document.querySelectorAll("[data-app-option]").forEach((input) => {
      input.addEventListener("change", () => {
        const number = Number(input.value);
        sendToCSharp("save_app_option", {
          name: input.dataset.appOption,
          value: input.type === "checkbox" ? input.checked : Number.isNaN(number) ? input.value : number
        });
      });
    });
    document.getElementById("cpu-all-cores").addEventListener("click", () => saveCpuCores([]));
  }

  let closeOptionsDialog = null;

  // Like confirm(), but with checkboxes. Resolves to { id: checked } or null when cancelled.
  function showOptionsDialog({ title, message, confirmText, options = [] }) {
    closeOptionsDialog?.(null);
    const modal = document.getElementById("options-modal");
    const confirmButton = document.getElementById("options-modal-confirm");
    const cancelButton = document.getElementById("options-modal-cancel");
    const list = document.getElementById("options-modal-options");
    document.getElementById("options-modal-title").textContent = title;
    document.getElementById("options-modal-message").textContent = message;
    confirmButton.textContent = confirmText;
    list.replaceChildren(...options.map((option) => {
      const row = document.createElement("label");
      row.className = "options-modal-option";
      const line = document.createElement("span");
      line.className = "checkbox-row";
      const input = document.createElement("input");
      input.type = "checkbox";
      input.checked = Boolean(option.checked);
      input.dataset.option = option.id;
      const label = document.createElement("span");
      label.textContent = option.label;
      line.append(input, label);
      row.append(line);
      if (option.hint) {
        const hint = document.createElement("small");
        hint.textContent = option.hint;
        row.append(hint);
      }
      return row;
    }));

    return new Promise((resolve) => {
      const previousFocus = document.activeElement;
      const onKey = (event) => {
        if (event.key === "Escape") {
          closeOptionsDialog?.(null);
        }
      };
      closeOptionsDialog = (result) => {
        closeOptionsDialog = null;
        document.removeEventListener("keydown", onKey);
        modal.classList.add("hidden");
        previousFocus?.focus?.();
        resolve(result);
      };
      confirmButton.onclick = () => closeOptionsDialog?.(Object.fromEntries(
        Array.from(list.querySelectorAll("[data-option]")).map((input) => [input.dataset.option, input.checked])
      ));
      cancelButton.onclick = () => closeOptionsDialog?.(null);
      document.addEventListener("keydown", onKey);
      modal.classList.remove("hidden");
      confirmButton.focus();
    });
  }

  function weekdayShort(day) {
    // 7 January 2024 was a Sunday, which is day 0.
    return new Date(2024, 0, 7 + day).toLocaleDateString(currentUiLanguage(), { weekday: "short" });
  }

  function collectRestartTimes() {
    return Array.from(document.querySelectorAll("#restart-times-list .restart-time-row")).map((row) => ({
      time: row.querySelector("input[type='time']").value,
      days: collectDays(row)
    }));
  }

  function createDayButtons(selectedDays) {
    return [1, 2, 3, 4, 5, 6, 0].map((day) => {
      const button = document.createElement("button");
      button.type = "button";
      button.className = "restart-day";
      button.dataset.day = String(day);
      button.textContent = weekdayShort(day);
      button.setAttribute("aria-pressed", String((selectedDays || []).includes(day)));
      button.addEventListener("click", () => {
        button.setAttribute("aria-pressed", String(button.getAttribute("aria-pressed") !== "true"));
      });
      return button;
    });
  }

  function collectDays(row) {
    return Array.from(row.querySelectorAll(".restart-day[aria-pressed='true']"))
      .map((button) => Number(button.dataset.day));
  }

  function renderRestartTimes(times) {
    const list = document.getElementById("restart-times-list");
    if (!list) {
      return;
    }
    list.replaceChildren(...(times || []).map((slot) => {
      const row = document.createElement("div");
      row.className = "restart-time-row";
      const input = document.createElement("input");
      input.type = "time";
      input.required = true;
      input.value = slot.time || "";
      input.setAttribute("aria-label", tr("restarts.timeLabel"));
      row.append(input, ...createDayButtons(slot.days));
      const remove = document.createElement("button");
      remove.type = "button";
      remove.className = "btn secondary btn-sm";
      remove.textContent = tr("restarts.timeRemove");
      remove.addEventListener("click", () => row.remove());
      row.append(remove);
      return row;
    }));
  }

  let lastSchedulerStatus = null;

  function renderNextRestart() {
    const label = document.getElementById("next-restart");
    if (!label) {
      return;
    }
    if (!lastSchedulerStatus?.active) {
      label.textContent = "";
      return;
    }
    const next = lastSchedulerStatus.nextRestart;
    if (next === undefined) {
      label.textContent = "";
      return;
    }
    label.textContent = next
      ? fillTemplate("restarts.next", { time: `${weekdayShort(next.day)} ${next.time}` })
      : tr("restarts.nextNone");
  }

  function currentUiLanguage() {
    return window.I18N?.getLang?.() || "en";
  }

  function requestIniLoad(path, auto = false, protectDirty = false, snapshot = null) {
    if (!path) {
      if (!auto) {
        showToast(tr("config.noIni"), false);
      }
      return;
    }
    const requestId = String(nextConfigLoadId++);
    hasAutoLoadedIni = true;
    iniPendingLoad = {
      requestId,
      auto,
      protectDirty,
      snapshot,
      language: currentUiLanguage()
    };
    sendToCSharp("load_ini_file", { path, requestId });
  }

  function requestSandboxLoad(path = "", auto = false, protectDirty = false, snapshot = null) {
    const requestId = String(nextConfigLoadId++);
    sandboxPendingLoad = {
      requestId,
      auto,
      protectDirty,
      snapshot,
      language: currentUiLanguage()
    };
    sendToCSharp("load_sandbox", path ? { path, requestId } : { requestId });
  }

  function confirmDiscardConfigEdits(containerId) {
    return !isConfigDirty(containerId) || confirm(tr("config.discardEditsConfirm"));
  }

  // User-initiated load (Reload, Load, Browse). Unsaved edits are discarded only
  // after confirmation; a load from a clean form still protects edits typed
  // while the response is in flight.
  function requestManualIniLoad(path) {
    if (!path) {
      showToast(tr("config.noIni"), false);
      return false;
    }
    const dirty = isConfigDirty("config-categories-container");
    if (dirty && !confirm(tr("config.discardEditsConfirm"))) {
      return false;
    }
    requestIniLoad(
      path,
      false,
      true,
      collectIniValues("config-categories-container")
    );
    return true;
  }

  function requestManualSandboxLoad(path) {
    const dirty = isConfigDirty("sandbox-categories-container");
    if (dirty && !confirm(tr("config.discardEditsConfirm"))) {
      return false;
    }
    requestSandboxLoad(
      path,
      false,
      true,
      collectIniValues("sandbox-categories-container")
    );
    return true;
  }

  window.requestIniLoad = (path = currentIniPath, auto = false) =>
    auto ? requestIniLoad(path, true) : requestManualIniLoad(path);
  window.requestSandboxLoad = (path = currentSandboxPath, auto = false) =>
    auto ? requestSandboxLoad(path, true) : requestManualSandboxLoad(path);

  function reloadLocalizedConfigEntries() {
    const language = currentUiLanguage();
    const iniContainer = document.getElementById("config-categories-container");
    if (currentIniPath
        && iniContainer
        && loadPolicy.needsReload({
          renderedLanguage: iniRenderedLanguage,
          pendingLanguage: iniPendingLoad?.language || "",
          hasFields: Boolean(iniContainer.querySelector(".config-field")),
          language,
          dirty: Boolean(iniContainer.querySelector(".config-field.modified"))
        })) {
      requestIniLoad(currentIniPath, true);
    }

    const sandboxContainer = document.getElementById("sandbox-categories-container");
    if (currentSandboxPath
        && sandboxContainer
        && loadPolicy.needsReload({
          renderedLanguage: sandboxRenderedLanguage,
          pendingLanguage: sandboxPendingLoad?.language || "",
          hasFields: Boolean(sandboxContainer.querySelector(".config-field")),
          language,
          dirty: Boolean(sandboxContainer.querySelector(".config-field.modified"))
        })) {
      requestSandboxLoad(currentSandboxPath, true);
    }
  }

  /** Full server status. Pass { includePlayers: false } for a cheap online check (no RCON). */
  function requestServerStatus(options = {}) {
    const includePlayers = options.includePlayers !== undefined
      ? Boolean(options.includePlayers)
      : true;
    sendToCSharp("get_server_status", { includePlayers });
  }

  function requestSettings() {
    sendToCSharp("get_settings");
  }

  function startStatusPolling() {
    stopStatusPolling();
    statusIntervalId = setInterval(() => {
      requestServerStatus();
    }, 15000);
  }

  function stopStatusPolling() {
    if (statusIntervalId !== null) {
      clearInterval(statusIntervalId);
      statusIntervalId = null;
    }
  }

  function activateTab(tabName) {
    currentTabName = tabName;
    const items = document.querySelectorAll(".sidebar li");
    const panels = document.querySelectorAll(".tab-content");
    const pageTitle = document.getElementById("page-title");

    items.forEach((item) => {
      item.classList.toggle("active", item.dataset.tab === tabName);
    });

    panels.forEach((panel) => {
      panel.classList.add("hidden");
    });

    const target = document.getElementById(`tab-${tabName}`);
    if (target) {
      target.classList.remove("hidden");
    }

    if (pageTitle) {
      pageTitle.textContent = tr(`title.${tabName}`) || tabName;
    }

    if (tabName === "server") {
      // Immediate refresh — do not wait for the next 15s tick.
      requestServerStatus();
      startStatusPolling();
      sendToCSharp("start_hardware_monitor");
    } else {
      stopStatusPolling();
      sendToCSharp("stop_hardware_monitor");
    }

    if (tabName !== "tools") {
      releaseLogAnalyzerSession();
    }

    if (tabName === "stats") {
      requestStatsHistory();
      startStatsPolling();
    } else {
      stopStatsPolling();
    }

    if (tabName === "rcon" || tabName === "settings") {
      requestSettings();
    }

    if (tabName === "config") {
      sendToCSharp("list_config_profiles");
    }
  }

  window.switchTab = function switchTab(tabName) {
    activateTab(tabName);
  };

  function setupTabNavigation() {
    const items = document.querySelectorAll(".sidebar li");
    items.forEach((item) => {
      item.addEventListener("click", () => {
        const tabName = item.dataset.tab;
        if (!tabName) {
          return;
        }
        activateTab(tabName);
      });
    });

    activateTab("server");
  }

  function setupRestartControls() {
    document.querySelectorAll("#hours-grid .hour-tile").forEach((tile) => {
      tile.addEventListener("click", () => {
        tile.classList.toggle("selected");
      });
    });

    const selectAll = document.getElementById("hours-select-all");
    const selectNone = document.getElementById("hours-select-none");
    const saveHours = document.getElementById("hours-save");
    const toggleBtn = document.getElementById("scheduler-toggle-btn");

    if (selectAll) {
      selectAll.addEventListener("click", () => {
        document.querySelectorAll("#hours-grid .hour-tile").forEach((tile) => tile.classList.add("selected"));
      });
    }

    if (selectNone) {
      selectNone.addEventListener("click", () => {
        document.querySelectorAll("#hours-grid .hour-tile").forEach((tile) => tile.classList.remove("selected"));
      });
    }

    if (saveHours) {
      saveHours.addEventListener("click", () => {
        const hours = Array.from(document.querySelectorAll("#hours-grid .hour-tile.selected"))
          .map((tile) => Number(tile.dataset.hour))
          .filter((hour) => Number.isInteger(hour));
        const invalid = document.querySelector("#restart-times-list input:invalid");
        if (invalid) {
          invalid.reportValidity();
          invalid.focus();
          return;
        }
        sendToCSharp("save_hours", { hours, times: collectRestartTimes() });
      });
    }

    document.getElementById("restart-time-add")?.addEventListener("click", () => {
      const times = collectRestartTimes();
      if (times.length >= 20) {
        return;
      }
      renderRestartTimes([...times, { time: "04:30", days: [] }]);
      document.querySelector("#restart-times-list .restart-time-row:last-child input")?.focus();
    });

    document.getElementById("crash-restart-enabled")?.addEventListener("change", (event) => {
      sendToCSharp("save_crash_restart", { enabled: event.target.checked });
    });

    if (toggleBtn) {
      toggleBtn.addEventListener("click", () => {
        sendToCSharp("toggle_scheduler");
      });
    }

    const persistRestartWarnings = () => {
      const requestId = String(nextRestartWarningSaveId++);
      restartWarningSaveState.pending = requestId;
      sendToCSharp("save_restart_warnings", {
        announce10MinBeforeRestart: Boolean(document.getElementById("announce-10-min")?.checked),
        announce5MinBeforeRestart: Boolean(document.getElementById("announce-5-min")?.checked),
        requestId
      });
    };

    document.getElementById("announce-10-min")?.addEventListener("change", persistRestartWarnings);
    document.getElementById("announce-5-min")?.addEventListener("change", persistRestartWarnings);

    const syncMaxWaitVisibility = () => {
      const wrap = document.getElementById("mod-restart-max-wait-wrap");
      const wait = document.getElementById("mod-restart-wait-empty");
      if (wrap && wait) {
        wrap.classList.toggle("hidden", !wait.checked);
      }
    };
    document.getElementById("mod-restart-wait-empty")?.addEventListener("change", syncMaxWaitVisibility);
    syncMaxWaitVisibility();

    document.getElementById("mod-restart-save")?.addEventListener("click", () => {
      sendToCSharp("save_mod_update_auto_restart", {
        enabled: Boolean(document.getElementById("mod-restart-enabled")?.checked),
        warningMessage: document.getElementById("mod-restart-warning")?.value || "",
        warnMinutesBefore: parseMinutesField(
          document.getElementById("mod-restart-warn-minutes")?.value, 5, 0, 240),
        waitForEmpty: Boolean(document.getElementById("mod-restart-wait-empty")?.checked),
        maxWaitMinutes: parseMinutesField(
          document.getElementById("mod-restart-max-wait")?.value, 60, 1, 240)
      });
      showToast(tr("modRestart.saved"), true);
    });

    document.getElementById("mod-restart-check")?.addEventListener("click", () => {
      sendToCSharp("mod_update_check_now");
    });

    document.getElementById("mod-restart-now")?.addEventListener("click", () => {
      if (!confirm(tr("modRestart.confirmNow"))) {
        return;
      }
      sendToCSharp("mod_update_restart_now");
    });

    document.getElementById("mod-restart-schedule")?.addEventListener("click", () => {
      const minutes = parseMinutesField(
        document.getElementById("mod-restart-warn-minutes")?.value, 5, 1, 240);
      sendToCSharp("mod_update_schedule_restart", { minutes });
    });

    document.getElementById("mod-restart-cancel")?.addEventListener("click", () => {
      sendToCSharp("mod_update_cancel_restart");
    });

    setupModAddControls();
  }

  let modAddPreview = null;
  let modAddBusy = false;
  let modAddRequestSeq = 0;
  let modAddActiveRequestId = 0;

  function setModAddStatus(text, isError = false) {
    const status = document.getElementById("mod-add-status");
    if (!status) {
      return;
    }

    status.textContent = text || "";
    status.style.color = isError ? "var(--error)" : "";
  }

  function setModAddBusy(busy, downloading = false) {
    modAddBusy = busy;
    const check = document.getElementById("mod-add-check");
    const cancel = document.getElementById("mod-add-cancel-download");
    const input = document.getElementById("mod-add-input");
    if (check) {
      check.disabled = busy;
    }
    if (input) {
      input.disabled = busy;
    }
    if (cancel) {
      cancel.classList.toggle("hidden", !downloading);
      cancel.disabled = !downloading;
    }
  }

  function requestModAddPreview() {
    if (modAddBusy) {
      return;
    }

    pendingModAddRetryInput = null;
    const input = document.getElementById("mod-add-input")?.value.trim() || "";
    if (!input) {
      setModAddStatus(tr("modAdd.invalidId"), true);
      return;
    }

    const requestId = ++modAddRequestSeq;
    modAddActiveRequestId = requestId;
    modAddPreview = null;
    renderModAddPreview();
    setModAddBusy(true);
    setModAddStatus(tr("modAdd.checking"));
    sendToCSharp("preview_add_mod", { input, requestId });
  }

  function renderModAddPreview() {
    const box = document.getElementById("mod-add-preview");
    if (!box) {
      return;
    }

    if (!modAddPreview) {
      box.innerHTML = "";
      box.classList.add("hidden");
      return;
    }

    const preview = modAddPreview;
    const title = preview.title || preview.workshopId;
    const steamUrl =
      `https://steamcommunity.com/sharedfiles/filedetails/?id=${encodeURIComponent(preview.workshopId)}`;
    const rows = preview.mods.map((mod, index) => `
      <label class="mod-add-row">
        <input type="checkbox" data-index="${index}" ${mod.selected ? "checked" : ""} />
        <span>
          <strong>${escapeHtml(mod.name || mod.modId)}</strong>
          <code>${escapeHtml(mod.modId)}</code>
          ${mod.alreadyConfigured ? `<span class="muted"> · ${tr("modAdd.inMods")}</span>` : ""}
        </span>
      </label>
    `).join("");
    const warnings = preview.warnings.length
      ? `<ul class="mod-add-warnings">${preview.warnings
          .map((warning) => `<li>${escapeHtml(warning)}</li>`)
          .join("")}</ul>`
      : "";
    const steamCmdDownload = preview.steamCmdMissing
      ? `<div class="button-row" style="margin-top:8px"><button class="btn secondary" type="button" id="mod-add-download-steamcmd">${tr("modAdd.downloadSteamCmd")}</button></div>`
      : "";
    const manual = `
      <label class="form-field mod-add-manual">
        <span>${tr(preview.needsManualModIds ? "modAdd.manualModIds" : "modAdd.additionalModIds")}</span>
        <input id="mod-add-manual" type="text" placeholder="ModA; ModB" autocomplete="off" />
      </label>`;

    box.innerHTML = `
      <div class="mod-add-preview-head">
        <strong>${escapeHtml(title)}</strong>
        <code>${escapeHtml(preview.workshopId)}</code>
        <a href="#" class="mod-add-steam">${tr("mod.openSteam")}</a>
      </div>
      ${warnings}
      ${steamCmdDownload}
      ${rows || `<p class="muted">${tr("modAdd.noDetectedMods")}</p>`}
      ${manual}
      <div class="button-row" style="margin-top:10px;flex-wrap:wrap">
        <button class="btn" type="button" id="mod-add-apply">${tr("modAdd.apply")}</button>
        <button class="btn secondary" type="button" id="mod-add-clear">${tr("modAdd.clear")}</button>
      </div>
    `;
    box.classList.remove("hidden");

    box.querySelector(".mod-add-steam")?.addEventListener("click", (event) => {
      event.preventDefault();
      sendToCSharp("open_url", { url: steamUrl });
    });
    box.querySelectorAll("input[type=checkbox][data-index]").forEach((input) => {
      input.addEventListener("change", () => {
        const index = Number(input.dataset.index);
        if (modAddPreview?.mods[index]) {
          modAddPreview.mods[index].selected = input.checked;
        }
      });
    });
    box.querySelector("#mod-add-clear")?.addEventListener("click", () => {
      modAddPreview = null;
      pendingModAddRetryInput = null;
      renderModAddPreview();
      setModAddStatus("");
    });
    box.querySelector("#mod-add-download-steamcmd")?.addEventListener("click", (event) => {
      event.currentTarget.disabled = true;
      // Non-null marks a download started here, even when the input is empty.
      pendingModAddRetryInput =
        document.getElementById("mod-add-input")?.value.trim() || "";
      setModAddStatus(tr("modAdd.downloadingSteamCmd"));
      sendToCSharp("download_steamcmd");
    });
    box.querySelector("#mod-add-apply")?.addEventListener("click", (event) => {
      if (hasModListChanges()) {
        showToast(tr("modList.saveFirst"), false);
        return;
      }
      const manualValue = document.getElementById("mod-add-manual")?.value || "";
      const modIds = ZMModManager.collectSelectedModIds(modAddPreview, manualValue);
      event.currentTarget.disabled = true;
      setModAddBusy(true);
      setModAddStatus(tr("modAdd.applying"));
      sendToCSharp("apply_add_mod", {
        requestId: modAddActiveRequestId,
        previewId: modAddPreview.previewId,
        workshopId: modAddPreview.workshopId,
        modIds
      });
    });
  }

  function isCurrentModAddRequest(payload) {
    const requestId = Number(payload?.requestId ?? 0);
    return !requestId || requestId === modAddActiveRequestId;
  }

  function handleModAddStatus(payload) {
    if (!isCurrentModAddRequest(payload)) {
      return;
    }

    const phase = payload?.phase || "";
    if (phase === "downloading") {
      setModAddBusy(true, true);
      setModAddStatus(tr("modAdd.downloading"));
      return;
    }
    if (phase === "checking") {
      setModAddBusy(true, false);
      setModAddStatus(tr("modAdd.checking"));
    }
  }

  function handleModAddResult(payload) {
    if (!isCurrentModAddRequest(payload)) {
      return;
    }

    const phase = payload?.phase || "";
    setModAddBusy(false);
    if (phase === "busy") {
      const message = payload?.message || tr("modAdd.busy");
      setModAddBusy(true, Boolean(payload?.downloading));
      setModAddStatus(message, true);
      return;
    }
    if (phase === "error") {
      const message = payload?.message || tr("modAdd.failed", "");
      setModAddStatus(message, true);
      showToast(message, false);
      if (payload?.invalidatePreview) {
        modAddPreview = null;
        renderModAddPreview();
        return;
      }
      const apply = document.getElementById("mod-add-apply");
      if (apply) {
        apply.disabled = false;
      }
      return;
    }
    if (phase === "applied") {
      const message = payload?.message || tr("modAdd.saved");
      modAddPreview = null;
      renderModAddPreview();
      setModAddStatus(message);
      showToast(message, true);
      // The Mod Manager rewrote server.ini; reload a clean editor so it shows the new Mods= line.
      // A dirty editor keeps its edits and the stamp check refuses a stale save instead.
      if (currentIniPath && !isConfigDirty("config-categories-container")) {
        requestIniLoad(currentIniPath, true);
      }
      return;
    }
    if (phase === "preview") {
      modAddPreview = ZMModManager.normalizeAddPreview(payload);
      renderModAddPreview();
      setModAddStatus(payload?.downloadMessage || tr("modAdd.previewReady"));
    }
  }

  let modAddControlsReady = false;
  function setupModAddControls() {
    if (modAddControlsReady) {
      return;
    }
    modAddControlsReady = true;
    document.getElementById("mod-add-check")?.addEventListener("click", requestModAddPreview);
    document.getElementById("mod-add-input")?.addEventListener("keydown", (event) => {
      if (event.key === "Enter") {
        requestModAddPreview();
      }
    });
    document.getElementById("mod-add-input")?.addEventListener("input", () => {
      if (modAddBusy) {
        return;
      }
      if (modAddPreview) {
        modAddPreview = null;
        renderModAddPreview();
      }
      setModAddStatus("");
    });
    document.getElementById("mod-add-cancel-download")?.addEventListener("click", () => {
      modAddActiveRequestId = ++modAddRequestSeq;
      modAddPreview = null;
      renderModAddPreview();
      setModAddBusy(false);
      setModAddStatus(tr("modAdd.downloadCancelled"));
      sendToCSharp("cancel_add_mod");
    });
  }

  function applyModUpdateAutoRestart(payload) {
    const cfg = payload?.modUpdateAutoRestart || payload;
    if (!cfg) {
      return;
    }
    const enabled = document.getElementById("mod-restart-enabled");
    if (enabled) enabled.checked = Boolean(cfg.enabled);
    const warning = document.getElementById("mod-restart-warning");
    if (warning) {
      warning.value = cfg.warningMessage || tr("modRestart.defaultWarning");
    }
    const warnMin = document.getElementById("mod-restart-warn-minutes");
    if (warnMin) warnMin.value = String(parseMinutesField(cfg.warnMinutesBefore, 5, 0, 240));
    const waitEmpty = document.getElementById("mod-restart-wait-empty");
    if (waitEmpty) waitEmpty.checked = Boolean(cfg.waitForEmpty);
    const maxWait = document.getElementById("mod-restart-max-wait");
    if (maxWait) maxWait.value = String(parseMinutesField(cfg.maxWaitMinutes, 60, 1, 240));
    const wrap = document.getElementById("mod-restart-max-wait-wrap");
    if (wrap && waitEmpty) {
      wrap.classList.toggle("hidden", !waitEmpty.checked);
    }
  }

  function formatStatusRemaining(ms) {
    const totalSeconds = Math.max(0, Math.ceil(ms / 1000));
    const minutes = Math.floor(totalSeconds / 60);
    const seconds = totalSeconds % 60;
    return `${minutes}:${String(seconds).padStart(2, "0")}`;
  }

  function buildModUpdateRestartLabel(payload) {
    if (!payload) {
      return tr("modRestart.statusIdle");
    }

    const phase = String(payload.phase || "");
    if (!phase || phase === "Idle") {
      return tr("modRestart.statusIdle");
    }

    if (phase === "Countdown") {
      const endsAt = Date.parse(payload.countdownEndsAt || "");
      if (Number.isFinite(endsAt)) {
        const remaining = endsAt - Date.now();
        return remaining > 0
          ? tr("modRestart.statusCountdown").replace("{time}", formatStatusRemaining(remaining))
          : tr("modRestart.statusStartingSoon");
      }
      return payload.label || tr("modRestart.statusStartingSoon");
    }

    if (phase === "WaitingForEmpty") {
      const startedAt = Date.parse(payload.phaseStartedAt || "");
      if (Number.isFinite(startedAt)) {
        const elapsedMinutes = Math.max(0, Math.floor((Date.now() - startedAt) / 60000));
        return tr("modRestart.statusWaitingEmpty")
          .replace("{elapsed}", String(elapsedMinutes))
          .replace("{max}", String(payload.maxWaitMinutes ?? ""));
      }
      return tr("modRestart.statusWaitingEmptySimple");
    }

    if (phase === "ShuttingDown") return tr("modRestart.statusShuttingDown");
    if (phase === "Starting") return tr("modRestart.statusStarting");
    if (phase === "Cancelled") return tr("modRestart.statusCancelled");

    if (phase === "Failed") {
      const detail = String(payload.detail || "").trim();
      return detail
        ? tr("modRestart.statusFailedDetail").replace("{detail}", detail)
        : tr("modRestart.statusFailed");
    }

    return payload.label || tr("modRestart.statusIdle");
  }

  function applyModUpdateRestartStatus(payload) {
    const el = document.getElementById("mod-restart-status");
    if (!el) return;
    el.textContent = buildModUpdateRestartLabel(payload);
  }

  function applyModUpdateCheckResult(payload) {
    const el = document.getElementById("mod-restart-check-result");
    const text = payload?.message || "";
    if (el) {
      el.textContent = text;
    }
    if (text && payload?.silent !== true) {
      showToast(text, payload?.success !== false);
    }
  }

  function applyRestartWarnings(payload) {
    if (!payload) {
      return;
    }
    const a10 = document.getElementById("announce-10-min");
    if (a10) {
      a10.checked = Boolean(payload.announce10MinBeforeRestart);
    }
    const a5 = document.getElementById("announce-5-min");
    if (a5) {
      a5.checked = Boolean(payload.announce5MinBeforeRestart);
    }
  }

  function formatConsoleStamp() {
    return new Date().toLocaleTimeString("de-DE", {
      hour: "2-digit",
      minute: "2-digit",
      second: "2-digit",
      hour12: false
    });
  }

  const CONSOLE_MAX_LINES = 500;

  function appendCappedConsoleLine(output, text, className) {
    if (!output) {
      return;
    }

    const line = document.createElement("div");
    line.className = `console-line${className ? ` ${className}` : ""}`;

    if (output.id === "server-console-output") {
      if (String(text).startsWith(">")) {
        line.classList.add("is-command");
      }
      const time = document.createElement("span");
      time.className = "console-time";
      time.textContent = formatConsoleStamp();
      const msg = document.createElement("span");
      msg.className = "console-msg";
      msg.textContent = text;
      line.appendChild(time);
      line.appendChild(msg);
    } else {
      line.textContent = `[${formatConsoleStamp()}] ${text}`;
    }

    output.appendChild(line);

    while (output.childElementCount > CONSOLE_MAX_LINES) {
      output.removeChild(output.firstElementChild);
    }

    output.scrollTop = output.scrollHeight;
  }

  function appendConsoleLine(text, className) {
    appendCappedConsoleLine(document.getElementById("rcon-console-output"), text, className);
  }

  window.sendRconCommand = function sendRconCommand(cmd) {
    const command = String(cmd || "").trim();
    if (!command) {
      return;
    }

    appendConsoleLine(`> ${command}`, "command");
    sendToCSharp("send_rcon_command", { command });
  };

  function setupRconControls() {
    const sendBtn = document.getElementById("rcon-send-btn");
    const input = document.getElementById("rcon-command-input");
    const quickPlayers = document.getElementById("rcon-quick-players");
    const quickSave = document.getElementById("rcon-quick-save");
    const quickMsg = document.getElementById("rcon-quick-msg");
    const quickQuit = document.getElementById("rcon-quick-quit");

    function submitCommandInput() {
      if (!input) {
        return;
      }
      const value = input.value.trim();
      if (!value) {
        return;
      }
      sendRconCommand(value);
      input.value = "";
      input.focus();
    }

    if (sendBtn) {
      sendBtn.addEventListener("click", submitCommandInput);
    }

    if (input) {
      input.addEventListener("keydown", (event) => {
        if (event.key === "Enter") {
          event.preventDefault();
          submitCommandInput();
        }
      });
    }

    if (quickPlayers) {
      quickPlayers.addEventListener("click", () => sendRconCommand("players"));
    }

    if (quickSave) {
      quickSave.addEventListener("click", () => sendRconCommand("save"));
    }

    if (quickMsg) {
      quickMsg.addEventListener("click", () => {
        const text = prompt(tr("rcon.msgPrompt"));
        if (text === null) {
          return;
        }
        const trimmed = text.trim();
        if (!trimmed) {
          return;
        }
        sendRconCommand(`servermsg "${trimmed}"`);
      });
    }

    if (quickQuit) {
      quickQuit.addEventListener("click", () => {
        if (confirm(tr("rcon.confirmQuit"))) {
          sendRconCommand("quit");
        }
      });
    }
  }

  function setupSettingsControls() {
    const saveBtn = document.getElementById("save-all-settings-btn");
    if (!saveBtn) {
      return;
    }

    saveBtn.addEventListener("click", () => {
      const serverPath = document.getElementById("settings-server-path")?.value?.trim() || "";
      const startBat = document.getElementById("settings-start-bat")?.value?.trim() || "";
      const zomboidInput = document.getElementById("settings-zomboid-path");
      const zomboidDataPath = zomboidInput?.dataset.auto === "true"
        ? ""
        : (zomboidInput?.value?.trim() || "");
      const rconHost = document.getElementById("settings-rcon-host")?.value?.trim() || "";
      const rconPort = Number(document.getElementById("settings-rcon-port")?.value || 0);
      const rconPassword = document.getElementById("settings-rcon-password")?.value || "";
      const uiLanguage = document.getElementById("settings-ui-language")?.value || "en";
      const steamCmdPath = document.getElementById("settings-steamcmd-path")?.value?.trim() || "";
      const steamUpdateBranch = document.getElementById("settings-steam-branch")?.value?.trim() || "";

      sendToCSharp("save_settings", {
        serverPath,
        startBat,
        zomboidDataPath,
        rconHost,
        rconPort,
        rconPassword,
        uiLanguage,
        steamCmdPath,
        steamUpdateBranch
      });
    });

    const steamCmdDownloadBtn = document.getElementById("settings-steamcmd-download");
    if (steamCmdDownloadBtn) {
      steamCmdDownloadBtn.addEventListener("click", () => {
        if (steamCmdDownloadActive) {
          return;
        }
        steamCmdDownloadBtn.disabled = true;
        sendToCSharp("download_steamcmd");
      });
    }

    const steamCmdUseFoundBtn = document.getElementById("settings-steamcmd-use-found");
    if (steamCmdUseFoundBtn) {
      steamCmdUseFoundBtn.addEventListener("click", () => {
        if (steamCmdDownloadActive) {
          return;
        }
        steamCmdUseFoundBtn.disabled = true;
        sendToCSharp("use_detected_steamcmd_path");
      });
    }

    const steamCmdCancelBtn = document.getElementById("settings-steamcmd-cancel");
    if (steamCmdCancelBtn) {
      steamCmdCancelBtn.addEventListener("click", () => {
        if (!steamCmdDownloadActive) {
          return;
        }
        steamCmdCancelBtn.disabled = true;
        sendToCSharp("cancel_steamcmd_download");
      });
    }
  }

  function fileNameFromPath(path) {
    const parts = String(path || "").split(/[/\\]/);
    return parts[parts.length - 1] || String(path || "");
  }

  function setConfigFileLabel(path) {
    const label = document.getElementById("config-file-label");
    if (label) {
      label.textContent = fileNameFromPath(path);
    }
  }

  function normalizeIniEntry(entry) {
    return {
      key: entry.key ?? entry.Key ?? "",
      displayName: entry.displayName ?? entry.DisplayName ?? entry.key ?? entry.Key ?? "",
      value: entry.value ?? entry.Value ?? "",
      category: entry.category ?? entry.Category ?? tr("config.categoryOther"),
      inputType: entry.inputType ?? entry.InputType ?? "text",
      description: entry.description ?? entry.Description ?? "",
      order: entry.order ?? entry.Order ?? 100
    };
  }

  function markModified(el) {
    const field = el.closest(".config-field");
    if (field) {
      field.classList.toggle("modified", inputCurrentValue(el) !== (el.dataset.baseline ?? ""));
    }
  }

  function createIniInput(entry) {
    const type = String(entry.inputType || "text").toLowerCase();

    if (type === "modlist") {
      const input = document.createElement("textarea");
      input.dataset.key = entry.key;
      input.value = entry.value ?? "";
      input.placeholder = tr("config.modListPlaceholder");
      input.dataset.baseline = inputCurrentValue(input);
      input.addEventListener("input", () => markModified(input));
      return input;
    }

    if (type === "lua_table" || type === "textarea") {
      const input = document.createElement("textarea");
      input.dataset.key = entry.key;
      input.className = "lua-table-editor";
      input.value = entry.value ?? "";
      const lineCount = String(entry.value || "").split(/\r?\n/).length;
      input.rows = Math.min(24, Math.max(6, lineCount + 1));
      input.spellcheck = false;
      input.dataset.baseline = inputCurrentValue(input);
      input.addEventListener("input", () => markModified(input));
      return input;
    }

    const input = document.createElement("input");
    input.dataset.key = entry.key;

    if (type === "checkbox") {
      input.type = "checkbox";
      input.checked = String(entry.value).toLowerCase() === "true";
      input.addEventListener("change", () => markModified(input));
    } else if (type === "number") {
      input.type = "number";
      input.value = entry.value ?? "";
      input.addEventListener("input", () => markModified(input));
    } else if (type === "password") {
      input.type = "password";
      input.value = entry.value ?? "";
      input.addEventListener("input", () => markModified(input));
    } else {
      input.type = "text";
      input.value = entry.value ?? "";
      input.addEventListener("input", () => markModified(input));
    }

    input.dataset.baseline = inputCurrentValue(input);
    return input;
  }

  const categoryOpenState = {};

  function renderIniForm(entries, options = {}) {
    const containerId = options.containerId || "config-categories-container";
    const editorCardId = options.editorCardId || "config-editor-card";
    const searchId = options.searchId || "config-search";

    const container = document.getElementById(containerId);
    const editorCard = document.getElementById(editorCardId);
    if (!container) {
      return;
    }

    container.innerHTML = "";

    const normalized = (entries || []).map(normalizeIniEntry).filter((e) => e.key);

    const grouped = new Map();
    normalized.forEach((entry) => {
      const category = entry.category || tr("config.categoryOther");
      if (!grouped.has(category)) {
        grouped.set(category, []);
      }
      grouped.get(category).push(entry);
    });

    const categories = Array.from(grouped.keys());

    categories.forEach((categoryName) => {
      const section = document.createElement("div");
      const categoryEntries = grouped.get(categoryName);
      const stateKey = loadPolicy.categoryStateKey(
        containerId,
        categoryEntries.map((entry) => entry.key)
      );
      const isCollapsed = categoryOpenState[stateKey] === false;
      section.className = `config-category${isCollapsed ? " collapsed" : ""}`;
      section.dataset.stateKey = stateKey;
      section.dataset.category = categoryName;

      const header = document.createElement("button");
      header.type = "button";
      header.className = "config-category-header";
      header.innerHTML = `<span>${escapeHtml(categoryName)}</span><span class="chevron">${isCollapsed ? "▸" : "▾"}</span>`;
      header.addEventListener("click", () => {
        const collapsed = section.classList.toggle("collapsed");
        categoryOpenState[stateKey] = !collapsed;
        header.querySelector(".chevron").textContent = collapsed ? "▸" : "▾";
      });
      section.appendChild(header);

      const body = document.createElement("div");
      body.className = "config-category-body";

      if (categoryEntries.some((entry) => {
        const key = String(entry.key || "").toLowerCase();
        return key === "workshopitems" || key === "mods";
      })) {
        const tip = document.createElement("p");
        tip.className = "muted";
        tip.textContent =
          tr("config.modListTip");
        body.appendChild(tip);
      }

      const grid = document.createElement("div");
      grid.className = "config-grid";

      grouped.get(categoryName).forEach((entry) => {
        const field = document.createElement("div");
        field.className = "config-field";
        const type = String(entry.inputType || "text").toLowerCase();
        if (type === "modlist" || type === "lua_table" || type === "textarea") {
          field.style.gridColumn = "1 / -1";
          if (type === "lua_table" || type === "textarea") {
            field.classList.add("config-field-lua-table");
          }
        }

        const label = document.createElement("label");
        label.title = entry.key;
        label.innerHTML = `${escapeHtml(entry.displayName || entry.key)}<span class="field-key">${escapeHtml(entry.key)}</span>`;
        field.appendChild(label);
        field.appendChild(createIniInput(entry));
        grid.appendChild(field);
      });

      body.appendChild(grid);
      section.appendChild(body);
      container.appendChild(section);
    });

    if (editorCard && editorCardId === "config-editor-card") {
      editorCard.style.display = "block";
    }

    const search = document.getElementById(searchId);
    if (search) {
      filterConfigFields(search.value, containerId);
    }
  }

  function collectIniValues(containerId = "config-categories-container") {
    const values = {};
    const container = document.getElementById(containerId);
    if (!container) {
      return values;
    }

    container.querySelectorAll("[data-key]").forEach((input) => {
      const key = input.getAttribute("data-key");
      if (!key) {
        return;
      }

      if (input.type === "checkbox") {
        values[key] = input.checked ? "true" : "false";
      } else {
        values[key] = input.value;
      }
    });

    return values;
  }

  function filterConfigFields(query, containerId = "config-categories-container") {
    const needle = String(query || "").trim().toLowerCase();
    const categories = document.querySelectorAll(`#${containerId} .config-category`);

    categories.forEach((category) => {
      let visibleCount = 0;
      category.querySelectorAll(".config-field").forEach((field) => {
        const label = field.querySelector("label");
        const text = (label?.textContent || "").toLowerCase();
        const match = !needle || text.includes(needle);
        field.style.display = match ? "" : "none";
        if (match) {
          visibleCount += 1;
        }
      });

      if (needle && visibleCount > 0) {
        category.classList.remove("collapsed");
        const chevron = category.querySelector(".chevron");
        if (chevron) {
          chevron.textContent = "▾";
        }
      }

      category.style.display = visibleCount > 0 ? "" : "none";
    });
  }

  function inputCurrentValue(input) {
    return input.type === "checkbox"
      ? (input.checked ? "true" : "false")
      : input.value;
  }

  function isConfigDirty(containerId) {
    return Boolean(
      document
        .getElementById(containerId)
        ?.querySelector(".config-field.modified")
    );
  }

  function configValuesMatch(containerId, snapshot) {
    const current = collectIniValues(containerId);
    return Object.keys(snapshot || {}).every(
      (key) => String(current[key] ?? "") === String(snapshot[key] ?? "")
    );
  }

  function clearSavedModifiedMarkers(containerId, savedValues) {
    if (!savedValues) {
      return;
    }
    document.querySelectorAll(`#${containerId} [data-key]`).forEach((input) => {
      const key = input.getAttribute("data-key");
      if (Object.prototype.hasOwnProperty.call(savedValues, key)) {
        input.dataset.baseline = String(savedValues[key] ?? "");
      }
    });
    document.querySelectorAll(`#${containerId} .config-field.modified`).forEach((field) => {
      const input = field.querySelector("[data-key]");
      if (!input) {
        return;
      }
      const key = input.getAttribute("data-key");
      if (loadPolicy.shouldClearSavedMarker(savedValues[key], inputCurrentValue(input))) {
        field.classList.remove("modified");
      }
    });
  }

  function showToast(message, success = true, durationMs = 3000) {
    const toast = document.getElementById("toast");
    if (!toast) {
      return;
    }

    if (toastHideTimer) {
      clearTimeout(toastHideTimer);
      toastHideTimer = null;
    }
    if (toastFadeTimer) {
      clearTimeout(toastFadeTimer);
      toastFadeTimer = null;
    }

    toast.textContent = message || "";
    toast.classList.remove("toast-success", "toast-error");
    toast.classList.add(success ? "toast-success" : "toast-error");
    toast.style.display = "block";
    toast.style.opacity = "0";

    requestAnimationFrame(() => {
      requestAnimationFrame(() => {
        toast.style.opacity = "1";
      });
    });

    toastHideTimer = setTimeout(() => {
      toast.style.opacity = "0";
      toastFadeTimer = setTimeout(() => {
        toast.style.display = "none";
      }, 300);
    }, durationMs);
  }

  function setupConfigControls() {
    const search = document.getElementById("config-search");
    const saveBtn = document.getElementById("save-ini-btn");
    const reloadBtn = document.getElementById("reload-ini-btn");
    const sandboxSearch = document.getElementById("sandbox-search");
    const saveSandboxBtn = document.getElementById("save-sandbox-btn");
    const reloadSandboxBtn = document.getElementById("reload-sandbox-btn");

    if (search) {
      search.addEventListener("input", () => {
        filterConfigFields(search.value, "config-categories-container");
      });
    }

    if (sandboxSearch) {
      sandboxSearch.addEventListener("input", () => {
        filterConfigFields(sandboxSearch.value, "sandbox-categories-container");
      });
    }

    if (saveBtn) {
      saveBtn.addEventListener("click", () => {
        if (!currentIniPath) {
          showToast(tr("config.noIni"), false);
          return;
        }

        if (iniPendingLoad) {
          showToast(tr("config.loadInProgress"), false);
          return;
        }

        if (!currentIniEntries.length) {
          showToast(tr("config.noEntries"), false);
          return;
        }

        const values = collectIniValues("config-categories-container");
        const requestId = String(nextConfigSaveId++);
        iniSaveState.pending = { requestId, values };
        sendToCSharp("save_ini_file", { path: currentIniPath, values, requestId, expectedStamp: currentIniStamp });
      });
    }

    if (reloadBtn) {
      reloadBtn.addEventListener("click", () => {
        requestManualIniLoad(currentIniPath);
      });
    }

    if (saveSandboxBtn) {
      saveSandboxBtn.addEventListener("click", () => {
        if (!currentSandboxPath) {
          showToast(tr("sandbox.noFile"), false);
          return;
        }

        if (sandboxPendingLoad) {
          showToast(tr("config.loadInProgress"), false);
          return;
        }

        const values = collectIniValues("sandbox-categories-container");
        const requestId = String(nextConfigSaveId++);
        sandboxSaveState.pending = { requestId, values };
        sendToCSharp("save_sandbox", { path: currentSandboxPath, values, requestId });
      });
    }

    if (reloadSandboxBtn) {
      reloadSandboxBtn.addEventListener("click", () => {
        requestManualSandboxLoad(currentSandboxPath);
      });
    }

    document.getElementById("config-show-all")?.addEventListener("click", () => {
      setCategoryCollapsed("config-categories-container", false);
    });
    document.getElementById("config-hide-all")?.addEventListener("click", () => {
      setCategoryCollapsed("config-categories-container", true);
    });
    document.getElementById("sandbox-show-all")?.addEventListener("click", () => {
      setCategoryCollapsed("sandbox-categories-container", false);
    });
    document.getElementById("sandbox-hide-all")?.addEventListener("click", () => {
      setCategoryCollapsed("sandbox-categories-container", true);
    });

    document.getElementById("config-editor-mode")?.addEventListener("change", (e) => {
      applyConfigEditorMode(e.target.value);
    });

    document.getElementById("btn-clear-console")?.addEventListener("click", () => {
      const output = document.getElementById("server-console-output");
      if (output) {
        output.innerHTML = "";
      }
    });

    document.getElementById("btn-show-players")?.addEventListener("click", () => {
      openPlayersModal();
    });
    document.getElementById("players-modal-close")?.addEventListener("click", () => {
      document.getElementById("players-modal")?.classList.add("hidden");
    });

    setupConfigProfilesControls();
  }

  function renderConfigProfiles(payload) {
    const list = document.getElementById("config-profiles-list");
    if (!list) return;
    const profiles = payload?.profiles || [];
    if (!profiles.length) {
      list.innerHTML = `<p class="muted">${tr("profiles.empty")}</p>`;
      return;
    }

    list.innerHTML = profiles.map((p) => {
      const applied = p.lastApplied
        ? `${tr("profiles.lastApplied")}: ${escapeHtml(p.lastApplied)}`
        : tr("profiles.neverApplied");
      return `<div class="config-profile-row" data-id="${escapeHtml(p.id)}">
        <div class="config-profile-meta">
          <strong>${escapeHtml(p.name || p.id)}</strong>
          <div class="muted">${tr("profiles.created")}: ${escapeHtml(p.created || "–")} · ${applied}</div>
          <div class="muted">${escapeHtml(p.iniFileName || "")} · ${escapeHtml(p.sandboxFileName || "")}</div>
        </div>
        <div class="config-profile-actions">
          <button type="button" class="btn btn-sm" data-profile-action="load">${tr("profiles.load")}</button>
          <button type="button" class="btn secondary btn-sm" data-profile-action="rename">${tr("profiles.rename")}</button>
          <button type="button" class="btn secondary btn-sm" data-profile-action="delete">${tr("profiles.delete")}</button>
        </div>
      </div>`;
    }).join("");
  }

  function setupConfigProfilesControls() {
    document.getElementById("profile-save-btn")?.addEventListener("click", () => {
      const name = prompt(tr("profiles.namePrompt"), "");
      if (name === null) return;
      const trimmed = String(name).trim();
      if (!trimmed) {
        showToast(tr("profiles.nameRequired"), false);
        return;
      }
      sendToCSharp("save_config_profile", { name: trimmed });
    });

    document.getElementById("profile-refresh-btn")?.addEventListener("click", () => {
      sendToCSharp("list_config_profiles");
    });

    document.getElementById("config-profiles-list")?.addEventListener("click", (ev) => {
      const btn = ev.target.closest("[data-profile-action]");
      const row = ev.target.closest(".config-profile-row");
      if (!btn || !row) return;
      const id = row.getAttribute("data-id");
      const name = row.querySelector("strong")?.textContent || id;
      const action = btn.getAttribute("data-profile-action");
      if (!id) return;

      if (action === "load") {
        let text = fillTemplate("profiles.confirmLoad", { name });
        if (isConfigDirty("config-categories-container")
            || isConfigDirty("sandbox-categories-container")) {
          text += `\n\n${tr("profiles.unsavedEditsWarning")}`;
        }
        if (!confirm(text)) return;
        sendToCSharp("load_config_profile", { id });
        return;
      }

      if (action === "rename") {
        const next = prompt(tr("profiles.renamePrompt"), name);
        if (next === null) return;
        const trimmed = String(next).trim();
        if (!trimmed) {
          showToast(tr("profiles.nameRequired"), false);
          return;
        }
        sendToCSharp("rename_config_profile", { id, name: trimmed });
        return;
      }

      if (action === "delete") {
        if (!confirm(fillTemplate("profiles.confirmDelete", { name }))) return;
        sendToCSharp("delete_config_profile", { id });
      }
    });
  }

  function handleConfigProfileLoaded(payload) {
    const success = Boolean(payload?.success);
    if (!success) {
      showToast(payload?.message || tr("profiles.empty"), false);
      return;
    }

    showToast(payload?.message || tr("profiles.saved"), true);
    const name = payload?.profileName || payload?.profile?.name || "";
    if (confirm(fillTemplate("profiles.confirmRestart", { name }))) {
      sendToCSharp("manual_restart");
    } else {
      showToast(tr("profiles.restartLater"), true, 4500);
    }
  }

  function applySelectedHours(hours) {
    const selected = new Set((hours || []).map((h) => Number(h)));
    document.querySelectorAll("#hours-grid .hour-tile").forEach((tile) => {
      const hour = Number(tile.dataset.hour);
      tile.classList.toggle("selected", selected.has(hour));
    });
  }

  function applySchedulerButton(isActive) {
    const toggleBtn = document.getElementById("scheduler-toggle-btn");
    if (!toggleBtn) {
      return;
    }

    toggleBtn.dataset.active = isActive ? "1" : "0";
    toggleBtn.classList.remove("success", "danger");
    const label = document.getElementById("scheduler-toggle-label");
    const icon = document.getElementById("scheduler-toggle-icon");
    if (isActive) {
      if (label) label.textContent = tr("restarts.stopScheduler");
      if (icon) icon.setAttribute("href", "#i-square");
      toggleBtn.classList.add("btn", "danger");
    } else {
      if (label) label.textContent = tr("restarts.startScheduler");
      if (icon) icon.setAttribute("href", "#i-play");
      toggleBtn.classList.add("btn", "success");
    }
  }

  function appendServerConsoleLine(text) {
    appendCappedConsoleLine(document.getElementById("server-console-output"), text);
  }

  const cpuSparkHistory = [];
  const CPU_SPARK_POINTS = 30;

  function drawCpuSparkline(pct) {
    const canvas = document.getElementById("hw-cpu-spark");
    if (!canvas) return;

    cpuSparkHistory.push(Math.max(0, Math.min(100, Number(pct) || 0)));
    while (cpuSparkHistory.length > CPU_SPARK_POINTS) {
      cpuSparkHistory.shift();
    }

    const dpr = window.devicePixelRatio || 1;
    const cssW = canvas.clientWidth || 280;
    const cssH = canvas.clientHeight || 48;
    canvas.width = Math.floor(cssW * dpr);
    canvas.height = Math.floor(cssH * dpr);

    const ctx = canvas.getContext("2d");
    if (!ctx) return;
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
    ctx.clearRect(0, 0, cssW, cssH);

    if (cpuSparkHistory.length < 2) return;

    // The tile sets --tile-rgb (accent, or amber/red under load); fall back to the accent.
    const rgb = getComputedStyle(canvas).getPropertyValue("--tile-rgb").trim() || cssToken("--accent-rgb");
    const padY = 5;
    const min = 0;
    const max = 100;
    const stepX = (cssW - padY) / Math.max(1, CPU_SPARK_POINTS - 1);
    const points = cpuSparkHistory.map((v, i) => [
      i * stepX,
      cssH - padY - ((v - min) / (max - min)) * (cssH - padY * 2)
    ]);
    const tracePath = () => {
      ctx.beginPath();
      points.forEach(([x, y], i) => {
        if (i === 0) ctx.moveTo(x, y);
        else ctx.lineTo(x, y);
      });
    };

    tracePath();
    const [lastX, lastY] = points[points.length - 1];
    ctx.lineTo(lastX, cssH);
    ctx.lineTo(0, cssH);
    ctx.closePath();
    const fill = ctx.createLinearGradient(0, 0, 0, cssH);
    fill.addColorStop(0, `rgba(${rgb}, 0.32)`);
    fill.addColorStop(1, `rgba(${rgb}, 0)`);
    ctx.fillStyle = fill;
    ctx.fill();

    tracePath();
    ctx.strokeStyle = `rgb(${rgb})`;
    ctx.lineWidth = 2;
    ctx.lineJoin = "round";
    ctx.lineCap = "round";
    ctx.stroke();

    ctx.beginPath();
    ctx.arc(lastX, lastY, 3, 0, Math.PI * 2);
    ctx.fillStyle = `rgb(${rgb})`;
    ctx.fill();
  }

  /** Writes "<main><span class=dash-value-unit|sub>suffix</span>" so the suffix renders smaller. */
  function setDashValue(id, main, suffix, suffixClass = "dash-value-unit") {
    const el = document.getElementById(id);
    if (!el) return;
    el.textContent = main;
    if (suffix) {
      const small = document.createElement("span");
      small.className = suffixClass;
      small.textContent = suffix;
      el.appendChild(small);
    }
  }

  /** Tints a dashboard tile amber at 75% and red at 90%. */
  function setDashTileLevel(tileId, pct) {
    const tile = document.getElementById(tileId);
    if (!tile) return;
    const level = pct >= 90 ? "crit" : pct >= 75 ? "warn" : "";
    if (level) tile.dataset.level = level;
    else delete tile.dataset.level;
  }

  function applyHardwareStats(payload) {
    const hw = payload?.hardware || {};
    const setText = (id, value) => {
      const el = document.getElementById(id);
      if (el) el.textContent = value;
    };
    setText("hw-cpu-name", hw.cpuName || "–");
    document.getElementById("hw-cpu-name")?.setAttribute("title", hw.cpuName || "");
    setText("hw-ram-total", hw.ramTotalGb != null ? `${hw.ramUsedGb ?? "–"} / ${hw.ramTotalGb} GB` : "–");
    setText("hw-disk-total", hw.diskTotalGb != null
      ? `${hw.diskRoot ? `${hw.diskRoot}  ` : ""}${hw.diskUsedGb ?? "–"} / ${hw.diskTotalGb} GB`
      : "–");

    const cpuPct = Number(hw.cpuUsage) || 0;
    const ramPct = hw.ramTotalBytes > 0 ? Math.round((hw.ramUsedBytes / hw.ramTotalBytes) * 100) : 0;
    const diskPct = hw.diskTotalBytes > 0 ? Math.round((hw.diskUsedBytes / hw.diskTotalBytes) * 100) : 0;

    setDashValue("hw-cpu-pct", cpuPct.toFixed(0), "%");
    if (hw.ramTotalBytes > 0) setDashValue("hw-ram-pct", String(ramPct), "%");
    else setText("hw-ram-pct", "–");
    if (hw.diskTotalBytes > 0) setDashValue("hw-disk-pct", String(diskPct), "%");
    else setText("hw-disk-pct", "–");

    const setBar = (id, pct) => {
      const el = document.getElementById(id);
      if (el) el.style.width = `${Math.max(0, Math.min(100, pct))}%`;
    };
    setBar("hw-ram-bar", ramPct);
    setBar("hw-disk-bar", diskPct);
    setDashTileLevel("tile-cpu", cpuPct);
    setDashTileLevel("tile-ram", ramPct);
    setDashTileLevel("tile-disk", diskPct);
    drawCpuSparkline(cpuPct);

    const portsEl = document.getElementById("hw-ports");
    if (portsEl) {
      const ports = payload?.ports || [];
      portsEl.replaceChildren();
      if (!ports.length) {
        portsEl.textContent = "–";
      }
      for (const p of ports) {
        const chip = document.createElement("span");
        chip.className = "dash-port";
        const name = document.createElement("span");
        name.className = "dash-port-name";
        name.textContent = p.name;
        const value = document.createElement("span");
        value.className = "dash-port-value";
        value.textContent = p.value;
        chip.append(name, value);
        portsEl.appendChild(chip);
      }
    }
  }

  function requestStatsHistory() {
    sendToCSharp("get_stats_history", { range: statsRange });
  }

  function startStatsPolling() {
    stopStatsPolling();
    statsPollId = setInterval(requestStatsHistory, 60000);
  }

  function stopStatsPolling() {
    if (statsPollId !== null) {
      clearInterval(statsPollId);
      statsPollId = null;
    }
  }

  function setStatsLoading(loading) {
    document.querySelector("#tab-stats .stats-board")?.classList.toggle("is-loading", loading);
  }

  function setupStatsControls() {
    document.querySelectorAll("#stats-range [data-range]").forEach((btn) => {
      btn.addEventListener("click", () => {
        statsRange = btn.dataset.range || "24h";
        document.querySelectorAll("#stats-range [data-range]").forEach((other) => {
          other.classList.toggle("active", other === btn);
        });
        setStatsLoading(true);
        requestStatsHistory();
      });
    });

    document.getElementById("stats-refresh")?.addEventListener("click", () => {
      setStatsLoading(true);
      requestStatsHistory();
    });

    document.getElementById("stats-save-settings")?.addEventListener("click", () => {
      sendToCSharp("save_stats_settings", {
        range: statsRange,
        intervalMinutes: Number(document.getElementById("stats-interval")?.value) || 2,
        retentionDays: Number(document.getElementById("stats-retention")?.value) || 30
      });
    });

    bindStatsChartInteractions("stats-players-chart");
    bindStatsChartInteractions("stats-hw-chart");

    window.addEventListener("resize", () => {
      const tab = document.getElementById("tab-stats");
      if (tab && !tab.classList.contains("hidden") && window.__lastStatsPayload) {
        applyStatsHistory(window.__lastStatsPayload);
      }
    });
  }

  function statsReasonLabel(reason) {
    switch (reason) {
      case "scheduled": return tr("stats.reasonScheduled");
      case "manual": return tr("stats.reasonManual");
      case "mod-update": return tr("stats.reasonModUpdate");
      case "crash-recovery": return tr("stats.reasonCrash");
      default: return reason || "–";
    }
  }

  function fillTemplate(key, values) {
    let text = tr(key);
    Object.keys(values || {}).forEach((name) => {
      text = text.replaceAll(`{${name}}`, String(values[name]));
    });
    return text;
  }

  // Backend averages samples into buckets for the longer ranges (StatsHistoryStore.ResolveBucketMs).
  const STATS_BUCKET_MS = { "7d": 15 * 60 * 1000, "30d": 60 * 60 * 1000 };
  const cssToken = (name) => getComputedStyle(document.documentElement).getPropertyValue(name).trim();

  function statsLocale() {
    const lang = currentUiLanguage();
    if (lang === "de") return "de-DE";
    if (lang === "uk") return "uk-UA";
    return "en-GB";
  }

  /** Splits minutes into a short [value, unit] pair: 4.5 min, 28 min, 2.5 h. */
  function formatStatsDuration(minutes) {
    const m = Math.max(0, Number(minutes) || 0);
    if (m >= 120) return [(m / 60).toFixed(1), "h"];
    if (m >= 10) return [String(Math.round(m)), "min"];
    return [m.toFixed(1), "min"];
  }

  function applyStatsHistory(payload) {
    window.__lastStatsPayload = payload;
    const samples = Array.isArray(payload.samples) ? payload.samples : [];
    const restarts = Array.isArray(payload.restarts) ? payload.restarts : [];
    const uptime = payload.uptime || {};
    const range = payload.range || statsRange;
    const bucketMs = STATS_BUCKET_MS[range] || 0;

    const intervalEl = document.getElementById("stats-interval");
    if (intervalEl && payload.intervalMinutes) {
      intervalEl.value = String(payload.intervalMinutes);
    }
    const retentionEl = document.getElementById("stats-retention");
    if (retentionEl && payload.retentionDays) {
      retentionEl.value = String(payload.retentionDays);
    }

    const setText = (id, value) => {
      const el = document.getElementById(id);
      if (el) el.textContent = value;
    };

    const uptimePct = Math.max(0, Math.min(100, Number(uptime.percent || 0)));
    if (uptime.hasData) {
      setDashValue("stats-uptime-pct", uptimePct.toFixed(1), "%");
    } else {
      setText("stats-uptime-pct", "–");
    }
    const uptimeBar = document.getElementById("stats-uptime-bar");
    if (uptimeBar) uptimeBar.style.width = `${uptime.hasData ? uptimePct : 0}%`;
    setText("stats-uptime-detail", uptime.hasData
      ? fillTemplate("stats.uptimeDetail", {
          actual: Number(uptime.actualHours || 0).toFixed(1),
          expected: Number(uptime.expectedHours || 0).toFixed(1)
        })
      : tr("stats.noData"));

    if (uptime.hasData) {
      const [value, unit] = formatStatsDuration(uptime.unexpectedDowntimeMinutes);
      setDashValue("stats-unexpected", value, ` ${unit}`);
    } else {
      setText("stats-unexpected", "–");
    }
    setText("stats-planned", uptime.hasData
      ? fillTemplate("stats.planned", { minutes: Number(uptime.plannedDowntimeMinutes || 0).toFixed(1) })
      : tr("stats.plannedEmpty"));

    const playerValues = samples
      .map((s) => (s.players == null ? null : Number(s.players)))
      .filter((v) => v != null && Number.isFinite(v));
    if (playerValues.length) {
      const avg = playerValues.reduce((sum, v) => sum + v, 0) / playerValues.length;
      const peak = Math.max(...playerValues);
      setText("stats-players-avg", avg.toFixed(1));
      setText("stats-players-peak", fillTemplate(bucketMs ? "stats.peakAveraged" : "stats.peak", { peak }));
    } else {
      setText("stats-players-avg", "–");
      setText("stats-players-peak", tr("stats.peakEmpty"));
    }

    setText("stats-restart-count", String(restarts.length));
    const breakdown = document.getElementById("stats-restart-breakdown");
    if (breakdown) {
      breakdown.replaceChildren();
      // Fixed reason order so each reason keeps its place (and color) across ranges.
      const counts = new Map(["scheduled", "manual", "mod-update", "crash-recovery"].map((r) => [r, 0]));
      restarts.forEach((r) => counts.set(r.reason || "", (counts.get(r.reason || "") || 0) + 1));
      for (const [reason, count] of counts) {
        if (!count) counts.delete(reason);
      }
      if (!counts.size) {
        const none = document.createElement("span");
        none.className = "stats-kpi-sub";
        none.textContent = tr("stats.noRestartsShort");
        breakdown.appendChild(none);
      }
      for (const [reason, count] of counts) {
        const chip = document.createElement("span");
        chip.className = "stats-reason-chip";
        chip.dataset.reason = reason;
        const dot = document.createElement("i");
        dot.className = "stats-reason-dot";
        const label = document.createElement("span");
        label.textContent = `${count} ${statsReasonLabel(reason)}`;
        chip.append(dot, label);
        breakdown.appendChild(chip);
      }
    }

    setText("stats-sample-count", Number(payload.sampleCount ?? samples.length).toLocaleString(statsLocale()));
    const last = samples.length ? samples[samples.length - 1] : null;
    setText("stats-disk-latest", last && last.diskFreeGb != null ? `${last.diskFreeGb} GB` : "–");

    const playerPoints = samples.map((s) => ({ t: s.t, y: s.players == null ? null : Number(s.players) }));
    const cpuPoints = samples.map((s) => ({ t: s.t, y: Number(s.cpu) }));
    const ramPoints = samples.map((s) => ({ t: s.t, y: Number(s.ram) }));
    const hasChartData = [playerPoints, cpuPoints, ramPoints]
      .some((pts) => pts.some((p) => p.y != null && Number.isFinite(p.y)));
    document.getElementById("stats-charts")?.classList.toggle("is-empty", !hasChartData);
    const minStepMs = bucketMs || Math.max(1, Number(payload.intervalMinutes) || 1) * 60 * 1000;
    const chartOptions = { fromTs: payload.fromTs, toTs: payload.toTs, bucketMs, minStepMs };

    drawLineChart("stats-players-chart", "stats-players-empty", [
      { label: tr("stats.players"), color: cssToken("--chart-1"), points: playerPoints }
    ], { ...chartOptions, integer: true });

    drawLineChart("stats-hw-chart", "stats-hw-empty", [
      { label: "CPU", color: cssToken("--chart-2"), points: cpuPoints },
      { label: "RAM", color: cssToken("--chart-3"), points: ramPoints }
    ], { ...chartOptions, yMax: 100, unit: "%" });

    renderStatsRestartList(restarts);
  }

  function renderStatsRestartList(restarts) {
    const list = document.getElementById("stats-restart-body");
    if (!list) return;
    list.replaceChildren();
    if (!restarts.length) {
      const empty = document.createElement("li");
      empty.className = "stats-restart-empty";
      empty.textContent = tr("stats.noRestarts");
      list.appendChild(empty);
      return;
    }

    const relative = typeof Intl.RelativeTimeFormat === "function"
      ? new Intl.RelativeTimeFormat(statsLocale(), { numeric: "auto" })
      : null;
    restarts.forEach((item) => {
      const row = document.createElement("li");
      row.className = "stats-restart-item";
      row.dataset.reason = item.reason || "";
      const mods = Array.isArray(item.mods) ? item.mods : [];

      const dot = document.createElement("i");
      dot.className = "stats-reason-dot";

      const main = document.createElement("div");
      main.className = "stats-restart-main";
      const reason = document.createElement("span");
      reason.className = "stats-restart-reason";
      reason.textContent = item.reason === "mod-update" && mods.length
        ? fillTemplate("stats.reasonModUpdateCount", { count: mods.length })
        : statsReasonLabel(item.reason);
      main.appendChild(reason);

      // Mod-update rows list the Workshop items with links to their patch notes.
      if (item.reason === "mod-update") {
        if (mods.length) {
          const modsList = document.createElement("div");
          modsList.className = "stats-restart-mods";
          mods.forEach((mod) => {
            const name = mod.name || mod.workshopId || "?";
            if (mod.steamUrl) {
              const link = document.createElement("a");
              link.href = "#";
              link.className = "stats-mod-link";
              link.textContent = name;
              link.title = tr("stats.openModPage");
              link.addEventListener("click", (event) => {
                event.preventDefault();
                sendToCSharp("open_url", { url: mod.steamUrl });
              });
              modsList.appendChild(link);
            } else {
              const label = document.createElement("span");
              label.className = "stats-mod-name";
              label.textContent = name;
              modsList.appendChild(label);
            }
          });
          main.appendChild(modsList);
        } else {
          const note = document.createElement("span");
          note.className = "stats-restart-mods-note";
          note.textContent = tr("stats.modUpdateNoMods");
          main.appendChild(note);
        }
      }

      const when = document.createElement("span");
      when.className = "stats-restart-when";
      const at = document.createElement("span");
      at.className = "stats-restart-at";
      at.textContent = item.at || formatStatsTime(item.t);
      when.appendChild(at);
      if (relative && Number(item.t)) {
        const ago = document.createElement("span");
        ago.className = "stats-restart-ago";
        ago.textContent = formatRelativeTime(relative, Number(item.t));
        when.appendChild(ago);
      }
      row.append(dot, main, when);
      list.appendChild(row);
    });
  }

  function formatRelativeTime(rtf, ts) {
    const diffMin = (ts - Date.now()) / 60000;
    const abs = Math.abs(diffMin);
    if (abs < 60) return rtf.format(Math.round(diffMin), "minute");
    if (abs < 48 * 60) return rtf.format(Math.round(diffMin / 60), "hour");
    return rtf.format(Math.round(diffMin / (24 * 60)), "day");
  }

  function formatStatsTime(ts) {
    if (!ts) return "–";
    try {
      return new Date(Number(ts)).toLocaleString(statsLocale());
    } catch {
      return String(ts);
    }
  }

  function niceStatsStep(rough) {
    const pow = 10 ** Math.floor(Math.log10(rough));
    const n = rough / pow;
    return (n <= 1 ? 1 : n <= 2 ? 2 : n <= 5 ? 5 : 10) * pow;
  }

  /** Ticks on round local-time boundaries; at most maxTicks across the span. */
  function buildStatsTimeTicks(fromTs, toTs, maxTicks) {
    const H = 3600 * 1000;
    const D = 24 * H;
    const span = Math.max(1, toTs - fromTs);
    const steps = [H, 2 * H, 3 * H, 4 * H, 6 * H, 12 * H, D, 2 * D, 3 * D, 5 * D, 7 * D, 14 * D];
    const step = steps.find((s) => span / s <= maxTicks) || steps[steps.length - 1];
    const ticks = [];
    const d = new Date(fromTs);
    if (step < D) {
      const stepH = step / H;
      d.setMinutes(0, 0, 0);
      while (d.getTime() < fromTs || d.getHours() % stepH !== 0) d.setHours(d.getHours() + 1);
      for (; d.getTime() <= toTs; d.setHours(d.getHours() + stepH)) {
        ticks.push({ t: d.getTime(), midnight: d.getHours() === 0 });
      }
    } else {
      const stepD = step / D;
      d.setHours(0, 0, 0, 0);
      if (d.getTime() < fromTs) d.setDate(d.getDate() + 1);
      for (; d.getTime() <= toTs; d.setDate(d.getDate() + stepD)) {
        ticks.push({ t: d.getTime(), midnight: true });
      }
    }
    return ticks;
  }

  function formatStatsTick(tick) {
    const d = new Date(tick.t);
    return tick.midnight
      ? d.toLocaleDateString(statsLocale(), { day: "2-digit", month: "short" })
      : d.toLocaleTimeString(statsLocale(), { hour: "2-digit", minute: "2-digit", hour12: false });
  }

  /** Breaks a series where the server was down, so downtime reads as a gap rather than a slope. */
  function splitStatsSegments(points, minStepMs) {
    if (points.length < 2) return points.length ? [points] : [];
    const diffs = [];
    for (let i = 1; i < points.length; i++) diffs.push(points[i].t - points[i - 1].t);
    diffs.sort((a, b) => a - b);
    const limit = Math.max(diffs[Math.floor(diffs.length / 2)], minStepMs) * 2.5;
    const segments = [[points[0]]];
    for (let i = 1; i < points.length; i++) {
      if (points[i].t - points[i - 1].t > limit) segments.push([]);
      segments[segments.length - 1].push(points[i]);
    }
    return segments;
  }

  function statsAlpha(hex, alpha) {
    return `${hex}${Math.round(alpha * 255).toString(16).padStart(2, "0")}`;
  }

  function formatStatsValue(chart, value) {
    return chart.unit ? `${Math.round(value)}${chart.unit}` : String(Math.round(value * 10) / 10);
  }

  function drawLineChart(canvasId, emptyId, series, options) {
    const canvas = document.getElementById(canvasId);
    const empty = document.getElementById(emptyId);
    if (!canvas || !canvas.getContext("2d")) return;

    const clean = series.map((s) => ({
      ...s,
      points: (s.points || []).filter((p) => p.y != null && Number.isFinite(p.y))
    }));
    const allPoints = clean.flatMap((s) => s.points);
    empty?.classList.toggle("hidden", allPoints.length > 0);
    hideStatsTooltip(canvas);

    if (!allPoints.length) {
      canvas.__chart = null;
      paintStatsChart(canvas, null);
      return;
    }

    const times = [...new Set(allPoints.map((p) => p.t))].sort((a, b) => a - b);
    const fromTs = options.fromTs || times[0];
    const toTs = Math.max(options.toTs || times[times.length - 1], fromTs + 1);

    let yMax = options.yMax;
    let yStep;
    if (yMax != null) {
      yStep = yMax / 4;
    } else {
      const top = Math.max(...allPoints.map((p) => p.y), options.integer ? 4 : 1);
      yStep = niceStatsStep(top / 4);
      if (options.integer) yStep = Math.max(1, yStep);
      yMax = Math.ceil((top * 1.05) / yStep) * yStep;
    }

    canvas.__chart = {
      series: clean.map((s) => ({
        ...s,
        segments: splitStatsSegments(s.points, options.minStepMs || 0),
        byTime: new Map(s.points.map((p) => [p.t, p.y]))
      })),
      times,
      fromTs,
      toTs,
      yMax,
      yStep,
      unit: options.unit || "",
      bucketMs: options.bucketMs || 0,
      hoverIndex: null
    };
    paintStatsChart(canvas, null);
  }

  function paintStatsChart(canvas, hoverIndex) {
    const ctx = canvas.getContext("2d");
    const dpr = window.devicePixelRatio || 1;
    const width = canvas.clientWidth || 900;
    const height = canvas.clientHeight || 200;
    if (canvas.width !== Math.floor(width * dpr) || canvas.height !== Math.floor(height * dpr)) {
      canvas.width = Math.floor(width * dpr);
      canvas.height = Math.floor(height * dpr);
    }
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
    ctx.clearRect(0, 0, width, height);

    const chart = canvas.__chart;
    if (!chart) return;
    chart.hoverIndex = hoverIndex;

    const surface = cssToken("--bg-card");
    const ink = cssToken("--text-secondary");
    ctx.font = "11px \"Segoe UI\", sans-serif";
    ctx.textBaseline = "middle";

    const yTicks = [];
    for (let v = 0; v <= chart.yMax + 1e-9; v += chart.yStep) yTicks.push(v);
    const yLabel = (v) => (chart.unit ? `${Math.round(v)}${chart.unit}` : String(Math.round(v)));
    const gutter = Math.ceil(Math.max(...yTicks.map((v) => ctx.measureText(yLabel(v)).width)));
    const pad = { top: 10, right: 14, bottom: 26, left: gutter + 14 };
    const plotW = Math.max(10, width - pad.left - pad.right);
    const plotH = Math.max(10, height - pad.top - pad.bottom);
    const span = chart.toTs - chart.fromTs;
    const xOf = (t) => pad.left + ((t - chart.fromTs) / span) * plotW;
    const yOf = (y) => pad.top + (1 - y / chart.yMax) * plotH;
    Object.assign(chart, { pad, plotW, plotH, width, height, xOf, yOf });

    // Recessive solid hairline grid; the baseline one step stronger.
    yTicks.forEach((v) => {
      const y = Math.round(yOf(v)) + 0.5;
      ctx.strokeStyle = v === 0 ? "rgba(255, 255, 255, 0.16)" : "rgba(255, 255, 255, 0.06)";
      ctx.lineWidth = 1;
      ctx.beginPath();
      ctx.moveTo(pad.left, y);
      ctx.lineTo(width - pad.right, y);
      ctx.stroke();
      ctx.fillStyle = ink;
      ctx.textAlign = "right";
      ctx.fillText(yLabel(v), pad.left - 10, y);
    });

    const ticks = buildStatsTimeTicks(chart.fromTs, chart.toTs, Math.max(2, Math.floor(plotW / 86)));
    ctx.textAlign = "center";
    let lastRight = -Infinity;
    ticks.forEach((tick) => {
      const label = formatStatsTick(tick);
      const w = ctx.measureText(label).width;
      const x = Math.min(Math.max(xOf(tick.t), pad.left + w / 2), width - pad.right - w / 2);
      if (x - w / 2 < lastRight + 10) return;
      lastRight = x + w / 2;
      ctx.fillStyle = ink;
      ctx.fillText(label, x, height - pad.bottom / 2 + 2);
    });

    const baseY = yOf(0);
    chart.series.forEach((set) => {
      set.segments.forEach((seg) => {
        if (seg.length === 1) {
          ctx.beginPath();
          ctx.arc(xOf(seg[0].t), yOf(seg[0].y), 2.5, 0, Math.PI * 2);
          ctx.fillStyle = set.color;
          ctx.fill();
          return;
        }
        const trace = () => {
          ctx.beginPath();
          seg.forEach((p, i) => (i === 0 ? ctx.moveTo(xOf(p.t), yOf(p.y)) : ctx.lineTo(xOf(p.t), yOf(p.y))));
        };
        trace();
        ctx.lineTo(xOf(seg[seg.length - 1].t), baseY);
        ctx.lineTo(xOf(seg[0].t), baseY);
        ctx.closePath();
        const wash = ctx.createLinearGradient(0, pad.top, 0, baseY);
        wash.addColorStop(0, statsAlpha(set.color, 0.2));
        wash.addColorStop(1, statsAlpha(set.color, 0));
        ctx.fillStyle = wash;
        ctx.fill();

        trace();
        ctx.strokeStyle = set.color;
        ctx.lineWidth = 2;
        ctx.lineJoin = "round";
        ctx.lineCap = "round";
        ctx.stroke();
      });
    });

    const drawMarker = (t, y, color) => {
      ctx.beginPath();
      ctx.arc(xOf(t), yOf(y), 6, 0, Math.PI * 2);
      ctx.fillStyle = surface;
      ctx.fill();
      ctx.beginPath();
      ctx.arc(xOf(t), yOf(y), 4, 0, Math.PI * 2);
      ctx.fillStyle = color;
      ctx.fill();
    };

    if (hoverIndex == null) {
      chart.series.forEach((set) => {
        const lastPoint = set.points[set.points.length - 1];
        if (lastPoint) drawMarker(lastPoint.t, lastPoint.y, set.color);
      });
      return;
    }

    const t = chart.times[hoverIndex];
    const x = Math.round(xOf(t)) + 0.5;
    ctx.strokeStyle = "rgba(255, 255, 255, 0.28)";
    ctx.lineWidth = 1;
    ctx.beginPath();
    ctx.moveTo(x, pad.top);
    ctx.lineTo(x, baseY);
    ctx.stroke();
    chart.series.forEach((set) => {
      const y = set.byTime.get(t);
      if (y != null) drawMarker(t, y, set.color);
    });
  }

  function hideStatsTooltip(canvas) {
    const tip = canvas.parentElement?.querySelector(".stats-tooltip");
    if (tip) tip.hidden = true;
  }

  function showStatsHover(canvas, index) {
    const chart = canvas.__chart;
    if (!chart || index == null) {
      if (chart && chart.hoverIndex != null) paintStatsChart(canvas, null);
      hideStatsTooltip(canvas);
      return;
    }
    paintStatsChart(canvas, index);

    const wrap = canvas.parentElement;
    let tip = wrap.querySelector(".stats-tooltip");
    if (!tip) {
      tip = document.createElement("div");
      tip.className = "stats-tooltip";
      tip.setAttribute("role", "status");
      wrap.appendChild(tip);
    }
    tip.replaceChildren();

    const t = chart.times[index];
    const locale = statsLocale();
    const head = document.createElement("div");
    head.className = "stats-tip-time";
    const start = new Date(t).toLocaleString(locale, {
      weekday: "short", day: "2-digit", month: "short", hour: "2-digit", minute: "2-digit", hour12: false
    });
    head.textContent = chart.bucketMs
      ? `${start} – ${new Date(t + chart.bucketMs).toLocaleTimeString(locale, { hour: "2-digit", minute: "2-digit", hour12: false })}`
      : start;
    tip.appendChild(head);

    chart.series.forEach((set) => {
      const y = set.byTime.get(t);
      if (y == null) return;
      const row = document.createElement("div");
      row.className = "stats-tip-row";
      const key = document.createElement("i");
      key.className = "stats-tip-key";
      key.style.background = set.color;
      const value = document.createElement("strong");
      value.textContent = formatStatsValue(chart, y);
      const name = document.createElement("span");
      name.textContent = set.label;
      row.append(key, value, name);
      tip.appendChild(row);
    });

    tip.hidden = false;
    const x = chart.xOf(t);
    const tipW = tip.offsetWidth;
    const left = x + 14 + tipW > chart.width ? x - 14 - tipW : x + 14;
    tip.style.left = `${Math.max(0, left)}px`;
    tip.style.top = `${chart.pad.top}px`;
  }

  function nearestStatsIndex(chart, offsetX) {
    const t = chart.fromTs + ((offsetX - chart.pad.left) / chart.plotW) * (chart.toTs - chart.fromTs);
    const times = chart.times;
    let lo = 0;
    let hi = times.length - 1;
    while (lo < hi) {
      const mid = (lo + hi) >> 1;
      if (times[mid] < t) lo = mid + 1;
      else hi = mid;
    }
    return lo > 0 && Math.abs(times[lo - 1] - t) <= Math.abs(times[lo] - t) ? lo - 1 : lo;
  }

  /** Bound once per canvas; handlers read the latest chart state stored on the canvas. */
  function bindStatsChartInteractions(canvasId) {
    const canvas = document.getElementById(canvasId);
    if (!canvas || canvas.__statsBound) return;
    canvas.__statsBound = true;

    canvas.addEventListener("pointermove", (event) => {
      const chart = canvas.__chart;
      if (!chart || !chart.pad) return;
      const rect = canvas.getBoundingClientRect();
      const x = event.clientX - rect.left;
      if (x < chart.pad.left - 8 || x > chart.width - chart.pad.right + 8) {
        showStatsHover(canvas, null);
        return;
      }
      showStatsHover(canvas, nearestStatsIndex(chart, x));
    });
    canvas.addEventListener("pointerleave", () => showStatsHover(canvas, null));
    canvas.addEventListener("blur", () => showStatsHover(canvas, null));
    canvas.addEventListener("focus", () => {
      const chart = canvas.__chart;
      if (chart) showStatsHover(canvas, chart.times.length - 1);
    });
    canvas.addEventListener("keydown", (event) => {
      const chart = canvas.__chart;
      if (!chart) return;
      const lastIndex = chart.times.length - 1;
      const current = chart.hoverIndex ?? lastIndex;
      const jump = Math.max(1, Math.round(chart.times.length / 24));
      const next = {
        ArrowLeft: current - 1,
        ArrowRight: current + 1,
        PageUp: current - jump,
        PageDown: current + jump,
        Home: 0,
        End: lastIndex
      }[event.key];
      if (next == null) return;
      event.preventDefault();
      showStatsHover(canvas, Math.max(0, Math.min(lastIndex, next)));
    });
  }

  const TOOLS_PANELS = ["mod-list-panel", "backup-panel", "reset-map-panel", "map-reload-panel", "broadcast-panel", "commands-panel", "players-panel", "discord-panel", "admin-commands-panel", "log-viewer-panel"];

  function hideToolsPanels() {
    hideLogRowMenu();
    TOOLS_PANELS.forEach((id) => {
      document.getElementById(id)?.classList.add("hidden");
    });
    document.getElementById("tools-grid")?.classList.remove("hidden");
  }

  function showToolsPanel(panelId) {
    const logPanel = document.getElementById("log-viewer-panel");
    const leavingLog = logPanel && !logPanel.classList.contains("hidden") && panelId !== "log-viewer-panel";
    if (leavingLog) {
      releaseLogAnalyzerSession();
    }

    const mapPanelLeaving = panelId !== "map-reload-panel"
      && !document.getElementById("map-reload-panel")?.classList.contains("hidden");
    if (mapPanelLeaving) {
      mapReloadBgImage = null;
      sendToCSharp("release_map_reload_cache");
    }

    switchTab("tools");
    document.getElementById("tools-grid")?.classList.add("hidden");
    TOOLS_PANELS.forEach((id) => {
      document.getElementById(id)?.classList.add("hidden");
    });
    document.getElementById(panelId)?.classList.remove("hidden");
  }

  function setCategoryCollapsed(containerId, collapsed) {
    document.querySelectorAll(`#${containerId} .config-category`).forEach((section) => {
      section.classList.toggle("collapsed", collapsed);
      const chevron = section.querySelector(".chevron");
      if (chevron) {
        chevron.textContent = collapsed ? "▸" : "▾";
      }
      if (section.dataset.stateKey) {
        categoryOpenState[section.dataset.stateKey] = !collapsed;
      }
    });
  }

  function applyConfigEditorMode(mode) {
    const iniSection = document.getElementById("config-ini-section");
    const sandboxSection = document.getElementById("config-sandbox-section");
    const select = document.getElementById("config-editor-mode");
    if (select && mode) {
      select.value = mode;
    }
    const isSandbox = (select?.value || mode) === "sandbox";
    iniSection?.classList.toggle("hidden", isSandbox);
    sandboxSection?.classList.toggle("hidden", !isSandbox);
    if (isSandbox && !currentSandboxPath) {
      requestSandboxLoad("", false);
    }
  }

  function setSteamCmdProgressModal(active, label) {
    const modal = document.getElementById("steamcmd-progress-modal");
    if (!modal) {
      return;
    }
    modal.classList.toggle("hidden", !active);
    const labelEl = document.getElementById("steamcmd-progress-label");
    if (labelEl) {
      labelEl.textContent = label || tr("steamcmd.progressWait");
    }
    const card = document.getElementById("tool-server-update");
    if (card) {
      card.classList.toggle("tool-card-busy", active);
      card.setAttribute("aria-busy", active ? "true" : "false");
    }
  }

  window.requestServerUpdate = function requestServerUpdate() {
    const card = document.getElementById("tool-server-update");
    if (card?.classList.contains("tool-card-busy")) {
      showToast(tr("steamcmd.busy"), false);
      return;
    }
    sendToCSharp("update_server");
  };

  function setSteamCmdDownloadStatus(message, isError = false) {
    const status = document.getElementById("settings-steamcmd-status");
    const row = document.getElementById("settings-steamcmd-hint-row");
    if (status) {
      status.textContent = message || "";
      status.classList.toggle("warning", isError);
    }
    if (row) {
      row.classList.toggle("hidden", !message);
    }
  }

  function handleCSharpSteamcmdInfo(message) {
    const payload = message.payload || {};
    lastSteamCmdInfo = {
      found: Boolean(payload.found),
      effectivePath: payload.effectivePath || "",
      usingFallback: Boolean(payload.usingFallback)
    };
    if (lastSteamCmdInfo.found) {
      lastSteamCmdFailure = "";
    }
    renderSteamCmdInfo();
  }

  function renderSteamCmdInfo() {
    if (!lastSteamCmdInfo || steamCmdDownloadActive) {
      return;
    }

    const { found, effectivePath, usingFallback } = lastSteamCmdInfo;
    steamCmdFound = found;

    const button = document.getElementById("settings-steamcmd-download");
    if (button) {
      button.classList.toggle("hidden", found);
      button.disabled = false;
    }
    const useFound = document.getElementById("settings-steamcmd-use-found");
    if (useFound) {
      useFound.classList.toggle("hidden", !(found && usingFallback));
      useFound.disabled = false;
    }

    if (found) {
      setSteamCmdDownloadStatus(fillTemplate("settings.steamCmdFound", { path: effectivePath }));
    } else {
      // A failure text comes from C# already localized; keep it instead of the generic hint.
      setSteamCmdDownloadStatus(lastSteamCmdFailure || tr("settings.steamCmdMissing"), true);
    }
  }

  function setSteamCmdDownloadBusy(active) {
    steamCmdDownloadActive = active;
    const button = document.getElementById("settings-steamcmd-download");
    if (button) {
      button.disabled = active;
      button.classList.toggle("hidden", active || steamCmdFound);
    }
    const cancel = document.getElementById("settings-steamcmd-cancel");
    if (cancel) {
      cancel.disabled = false;
      cancel.classList.toggle("hidden", !active);
    }
    if (active) {
      document.getElementById("settings-steamcmd-use-found")?.classList.add("hidden");
    }
  }

  function handleCSharpSteamcmdPathSaved(message) {
    const payload = message.payload || {};
    if (payload.success === false) {
      // C# sends steamcmd_info right after, which re-enables the button.
      showToast(payload.message || "", false);
      return;
    }
    const path = payload.path || "";
    if (path) {
      setInputValue("settings-steamcmd-path", path);
    }
  }

  function dropModAddSteamCmdDownloadButton() {
    if (modAddPreview) {
      modAddPreview.steamCmdMissing = false;
    }
    document.getElementById("mod-add-download-steamcmd")?.closest(".button-row")?.remove();
  }

  function handleCSharpSteamcmdDownloadStatus(message) {
    const payload = message.payload || {};
    const active = Boolean(payload.active);
    const success = Boolean(payload.success);
    const text = payload.message || "";
    setSteamCmdDownloadBusy(active);

    if (active) {
      lastSteamCmdFailure = "";
      if (text) {
        setSteamCmdDownloadStatus(text, false);
        if (pendingModAddRetryInput !== null) {
          setModAddStatus(text);
        }
      }
      return;
    }

    const startedFromModAdd = pendingModAddRetryInput !== null;
    const retryInput = pendingModAddRetryInput;
    pendingModAddRetryInput = null;

    if (success) {
      lastSteamCmdFailure = "";
      lastSteamCmdInfo = {
        found: true,
        effectivePath: payload.path || lastSteamCmdInfo?.effectivePath || ""
      };
      renderSteamCmdInfo();
      showToast(text || tr("settings.steamCmdInstalled"), true);

      // The preview's download offer is stale now, whether or not it is retried below.
      dropModAddSteamCmdDownloadButton();
      const currentInput = document.getElementById("mod-add-input")?.value.trim() || "";
      if (retryInput && currentInput === retryInput) {
        requestModAddPreview();
      } else if (startedFromModAdd && text) {
        setModAddStatus(text);
      }
      return;
    }

    lastSteamCmdFailure = text;
    if (lastSteamCmdInfo) {
      renderSteamCmdInfo();
    } else if (text) {
      setSteamCmdDownloadStatus(text, true);
    }
    document.getElementById("mod-add-download-steamcmd")?.removeAttribute("disabled");
    if (startedFromModAdd) {
      setModAddStatus(text, true);
    }
    if (text) {
      showToast(text, false);
    }
  }

  function setBackupProgressModal(active, done, file, total, percent, operation = "backup", cancellable = true) {
    const modal = document.getElementById("backup-progress-modal");
    if (!modal) {
      return;
    }
    const op = operation === true || operation === "restore"
      ? "restore"
      : (operation === "reset" ? "reset" : (operation === "map-reload" ? "map-reload" : "backup"));
    modal.classList.toggle("hidden", !active);
    const count = document.getElementById("backup-progress-count");
    const fileEl = document.getElementById("backup-progress-file");
    const bar = document.getElementById("backup-progress-bar");
    const title = document.getElementById("backup-progress-title");
    if (title && active) {
      title.textContent = op === "restore"
        ? tr("backup.restoreProgressTitle")
        : (op === "reset"
          ? tr("reset.progressTitle")
          : (op === "map-reload" ? tr("mapReload.progressTitle") : tr("backup.progressTitle")));
    }
    const cancelBtn = document.getElementById("backup-progress-cancel");

    const totalN = Number(total) || 0;
    const doneN = Number(done) || 0;
    const pct = totalN > 0
      ? Math.max(0, Math.min(100, Number(percent) || Math.round((doneN / totalN) * 100)))
      : 0;

    if (count) {
      if (totalN > 0) {
        count.textContent = fillTemplate("backup.progressCount", {
          done: doneN.toLocaleString(),
          total: totalN.toLocaleString(),
          percent: pct
        });
      } else {
        count.textContent = doneN ? `${doneN.toLocaleString()}…` : "";
      }
    }
    if (bar) {
      bar.classList.toggle("indeterminate", active && totalN <= 0);
      bar.style.width = active && totalN > 0 ? `${pct}%` : (active ? "30%" : "0%");
    }
    if (fileEl && file) {
      fileEl.textContent = file;
    } else if (fileEl && active) {
      fileEl.textContent = op === "restore"
        ? tr("backup.restoreProgressWait")
        : (op === "reset"
          ? tr("reset.progressWait")
          : (op === "map-reload" ? tr("mapReload.progressWait") : tr("backup.progressWait")));
    }
    if (cancelBtn) {
      cancelBtn.disabled = !active || !cancellable;
    }
  }

  function setupBackupProgressControls() {
    document.getElementById("backup-progress-cancel")?.addEventListener("click", () => {
      sendToCSharp("cancel_backup");
      const cancelBtn = document.getElementById("backup-progress-cancel");
      if (cancelBtn) {
        cancelBtn.disabled = true;
        cancelBtn.textContent = tr("backup.cancelling");
      }
    });
  }

  function prependLog(message) {
    const log = document.getElementById("restart-log");
    if (!log) {
      return;
    }

    const now = new Date();
    const stamp = now.toLocaleTimeString("de-DE", {
      hour: "2-digit",
      minute: "2-digit",
      second: "2-digit",
      hour12: false
    });

    const line = document.createElement("div");
    line.className = "log-line";
    line.textContent = `[${stamp}] ${message}`;
    log.prepend(line);
  }

  function setInputValue(id, value) {
    const el = document.getElementById(id);
    if (el) {
      el.value = value ?? "";
    }
  }

  window.confirmManualRestart = function confirmManualRestart() {
    if (lastServerStatus && lastServerStatus.rconConfigured === false) {
      const message = tr("server.rconRequiredRestart");
      showToast(message, false, 9000);
      appendServerConsoleLine(message);
      return;
    }
    if (confirm(tr("server.confirmRestart"))) {
      sendToCSharp("manual_restart");
    }
  };

  window.requestStopServer = function requestStopServer() {
    if (lastServerStatus && lastServerStatus.rconConfigured === false) {
      const message = tr("server.rconRequiredStop");
      showToast(message, false, 9000);
      appendServerConsoleLine(message);
      return;
    }
    appendServerConsoleLine("> stop_server");
    sendToCSharp("stop_server");
  };

  window.requestStartServer = function requestStartServer() {
    const startBtn = document.getElementById("btn-server-start");
    if (startBtn && startBtn.disabled) {
      return;
    }
    appendServerConsoleLine("> start_server");
    sendToCSharp("start_server");
  };

  window.sendToCSharp = function sendToCSharp(action, data = {}) {
    const payload = JSON.stringify({ action, data });
    if (window.chrome && window.chrome.webview) {
      window.chrome.webview.postMessage(payload);
      return;
    }
    console.warn("WebView2 bridge unavailable. Message not sent:", payload);
  };

  window.showToast = showToast;

  window.useAutoZomboidPath = function useAutoZomboidPath() {
    pendingZomboidDataPath = null;
    window.sendToCSharp("use_auto_zomboid_path");
  };

  let modViewMode = "list";
  let lastModListPayload = null;
  let modListDraft = null;
  let lastModHealthReport = null;
  let modHealthBusy = false;
  const MOD_HEALTH_CATEGORY_ORDER = ["missing-library", "conflict", "load-order", "malformed", "version"];
  const MOD_HEALTH_CATEGORY_KEYS = {
    "missing-library": "modHealth.groupMissing",
    "conflict": "modHealth.groupConflict",
    "malformed": "modHealth.groupMalformed",
    "load-order": "modHealth.groupLoadOrder",
    "version": "modHealth.groupVersion"
  };

  function clearModHealthPanel() {
    lastModHealthReport = null;
    document.getElementById("mod-health-panel")?.classList.add("hidden");
    const summary = document.getElementById("mod-health-summary");
    if (summary) summary.textContent = "";
    const body = document.getElementById("mod-health-body");
    if (body) body.replaceChildren();
  }

  function updateModHealthButton() {
    const button = document.getElementById("mod-health-check");
    if (!button) return;
    button.disabled = modHealthBusy;
    button.classList.toggle("disabled", modHealthBusy);
    const label = button.querySelector("span");
    if (label) label.textContent = modHealthBusy ? tr("modHealth.checking") : tr("modHealth.check");
  }

  function requestModHealthCheck() {
    if (modHealthBusy) return;
    modHealthBusy = true;
    updateModHealthButton();
    sendToCSharp("check_mod_health");
  }

  function isHealthModEnabled(modId, payload) {
    if (!payload) {
      return true;
    }
    if (modListDraft) {
      return ZMModManager.isOptionEnabledInDraft(modListDraft, payload, modId);
    }
    return ZMModManager.findOriginalModIndex(payload, modId) >= 0;
  }

  function resolveModConflictInDraft(issue, keepModId) {
    if (!lastModListPayload || !Array.isArray(lastModListPayload.mods)) return;
    const keep = String(keepModId || "").toLowerCase();
    const modIds = Array.isArray(issue?.modIds) ? issue.modIds.map(String) : [];
    if (!keep || modIds.length < 2) return;
    editModListDraft((draft) => {
      modIds.forEach((modId) => {
        const shouldKeep = modId.toLowerCase() === keep;
        let guard = 0;
        while (ZMModManager.isOptionEnabledInDraft(draft, lastModListPayload, modId) !== shouldKeep
               && guard < 4) {
          ZMModManager.toggleOptionInDraft(draft, lastModListPayload, modId);
          guard++;
        }
      });
    });
  }

  function draftTokenModId(draft, token, payload) {
    if (token >= 0) {
      const mods = Array.isArray(payload?.mods) ? payload.mods : [];
      return String(mods[token]?.modId || "");
    }
    return String((draft?.addedModIds || [])[-token - 1] || "");
  }

  function findDraftTokenForModId(draft, payload, modId) {
    if (!draft || !Array.isArray(draft.order)) return null;
    const id = String(modId || "").trim().toLowerCase();
    if (!id) return null;
    for (const token of draft.order) {
      if (draftTokenModId(draft, token, payload).trim().toLowerCase() === id) {
        return token;
      }
    }
    return null;
  }

  function isLoadOrderFixedInDraft(issue, payload) {
    if (!modListDraft || !payload) return false;
    const moveId = String(issue?.moveModId || "").trim().toLowerCase();
    const beforeId = String(issue?.moveBeforeModId || "").trim().toLowerCase();
    if (!moveId || !beforeId) return false;
    let movePos = -1;
    let beforePos = -1;
    modListDraft.order.forEach((token, position) => {
      const normalized = draftTokenModId(modListDraft, token, payload).trim().toLowerCase();
      if (normalized === moveId && movePos < 0) movePos = position;
      if (normalized === beforeId && beforePos < 0) beforePos = position;
    });
    return movePos >= 0 && beforePos >= 0 && movePos < beforePos;
  }

  function moveModAboveInDraft(issue) {
    if (!lastModListPayload || !issue?.moveModId || !issue?.moveBeforeModId) return;
    editModListDraft((draft) => {
      const moveToken = findDraftTokenForModId(draft, lastModListPayload, issue.moveModId);
      const beforeToken = findDraftTokenForModId(draft, lastModListPayload, issue.moveBeforeModId);
      if (moveToken === null || beforeToken === null || moveToken === beforeToken) return;
      const fromPos = draft.order.indexOf(moveToken);
      const targetPos = draft.order.indexOf(beforeToken);
      if (fromPos < 0 || targetPos < 0) return;
      if (fromPos + 1 === targetPos) return;
      draft.order.splice(fromPos, 1);
      const newTargetPos = draft.order.indexOf(beforeToken);
      if (newTargetPos < 0) {
        draft.order.splice(fromPos, 0, moveToken);
        return;
      }
      draft.order.splice(newTargetPos, 0, moveToken);
    });
  }

  function buildModHealthMoveControl(issue) {
    const moveModId = String(issue?.moveModId || "");
    const beforeId = String(issue?.moveBeforeModId || "");
    if (!moveModId || !beforeId) return null;
    const side = document.createElement("div");
    side.className = "mod-health-issue-side";
    const label = document.createElement("span");
    label.className = "mod-health-resolve-label";
    label.textContent = tr("modHealth.fix");
    const button = document.createElement("button");
    button.type = "button";
    button.className = "btn secondary btn-sm mod-health-move-above";
    button.textContent = tr("modHealth.moveAbove");
    const names = issue.modNames && typeof issue.modNames === "object" ? issue.modNames : {};
    const moveName = names[moveModId] || names[moveModId.toLowerCase()] || moveModId;
    const beforeName = names[beforeId] || names[beforeId.toLowerCase()] || beforeId;
    button.title = fillTemplate("modHealth.moveAboveTitle", { mod: moveName, before: beforeName });
    button.setAttribute("aria-label", button.title);
    button.addEventListener("click", () => moveModAboveInDraft(issue));
    side.append(label, button);
    return side;
  }

  function buildModHealthResolveControl(issue, pending, keptModId) {
    const modIds = Array.isArray(issue?.modIds) ? issue.modIds.map(String).filter(Boolean) : [];
    if (modIds.length < 2) return null;
    const side = document.createElement("div");
    side.className = "mod-health-issue-side";
    const label = document.createElement("label");
    label.className = "mod-health-resolve-label";
    const selectId = `mod-health-resolve-${Math.random().toString(36).slice(2, 10)}`;
    label.htmlFor = selectId;
    label.textContent = tr("modHealth.resolve");
    const select = document.createElement("select");
    select.id = selectId;
    select.className = "select-sm mod-health-resolve-select";
    select.setAttribute("aria-label", tr("modHealth.resolveAria"));
    const placeholder = document.createElement("option");
    placeholder.value = "";
    placeholder.textContent = tr("modHealth.resolveChoice");
    placeholder.disabled = true;
    placeholder.selected = true;
    select.append(placeholder);
    const names = issue.modNames && typeof issue.modNames === "object" ? issue.modNames : {};
    modIds.forEach((modId) => {
      const option = document.createElement("option");
      option.value = modId;
      option.title = modId;
      const displayName = names[modId] || names[modId.toLowerCase()] || modId;
      option.textContent = fillTemplate("modHealth.keepOption", { name: displayName });
      select.append(option);
    });
    if (pending && keptModId) {
      select.value = keptModId;
      select.classList.add("is-pending");
    }
    select.addEventListener("change", () => {
      const keepModId = select.value;
      if (keepModId) {
        resolveModConflictInDraft(issue, keepModId);
      }
    });
    side.append(label, select);
    return side;
  }

  function buildModHealthIssue(issue) {
    const card = document.createElement("div");
    card.className = `mod-health-issue ${issue.severity === "error" ? "is-error" : "is-warning"}`;
    const modIds = Array.isArray(issue?.modIds) ? issue.modIds.map(String).filter(Boolean) : [];
    let pending = false;
    let keptModId = "";
    if (String(issue?.category || "") === "conflict" && modIds.length >= 2) {
      const enabledIds = modIds.filter((modId) => isHealthModEnabled(modId, lastModListPayload));
      pending = enabledIds.length < modIds.length;
      if (pending && enabledIds.length === 1) {
        keptModId = enabledIds[0];
      }
    } else if (String(issue?.category || "") === "load-order") {
      pending = isLoadOrderFixedInDraft(issue, lastModListPayload);
    }
    if (pending) {
      card.classList.add("is-pending");
    }
    const layout = document.createElement("div");
    layout.className = "mod-health-issue-layout";
    const content = document.createElement("div");
    content.className = "mod-health-issue-content";
    const head = document.createElement("div");
    head.className = "mod-health-issue-head";
    const badge = document.createElement("span");
    badge.className = "mod-health-badge";
    badge.textContent = issue.severity === "error" ? tr("modHealth.severityError") : tr("modHealth.severityWarning");
    const title = document.createElement("strong");
    title.textContent = issue.title || "";
    head.append(badge, title);
    if (pending) {
      const pendingBadge = document.createElement("span");
      pendingBadge.className = "mod-health-pending-badge";
      pendingBadge.textContent = tr("mod.multiOptionPending");
      head.append(pendingBadge);
    }
    content.append(head);
    if (issue.detail) {
      const detail = document.createElement("div");
      detail.className = "mod-health-detail";
      detail.textContent = issue.detail;
      content.append(detail);
    }
    if (issue.suggestion) {
      const suggestion = document.createElement("div");
      suggestion.className = "mod-health-suggestion";
      const label = document.createElement("span");
      label.className = "mod-health-suggestion-label";
      label.textContent = `${tr("modHealth.suggestion")} `;
      suggestion.append(label, document.createTextNode(issue.suggestion));
      content.append(suggestion);
    }
    const links = Array.isArray(issue.links) ? issue.links : [];
    if (links.length) {
      const linkRow = document.createElement("div");
      linkRow.className = "mod-health-links";
      links.forEach((link) => {
        if (!link?.url) return;
        const anchor = document.createElement("a");
        anchor.href = "#";
        anchor.textContent = link.label || tr("mod.openSteam");
        anchor.addEventListener("click", (event) => {
          event.preventDefault();
          sendToCSharp("open_url", { url: link.url });
        });
        linkRow.append(anchor);
      });
      if (linkRow.childElementCount) content.append(linkRow);
    }
    layout.append(content);
    if (String(issue.category || "") === "conflict") {
      const resolveControl = buildModHealthResolveControl(issue, pending, keptModId);
      if (resolveControl) layout.append(resolveControl);
    } else if (String(issue.category || "") === "load-order") {
      const moveControl = buildModHealthMoveControl(issue);
      if (moveControl) layout.append(moveControl);
    }
    card.append(layout);
    return card;
  }

  function renderModHealthReport(payload) {
    lastModHealthReport = payload || null;
    const panel = document.getElementById("mod-health-panel");
    const summary = document.getElementById("mod-health-summary");
    const body = document.getElementById("mod-health-body");
    if (!panel || !summary || !body) return;
    panel.classList.remove("hidden");
    summary.textContent = "";
    body.replaceChildren();
    if (!payload || payload.success === false) {
      const error = document.createElement("p");
      error.className = "muted";
      error.textContent = payload?.message || tr("modHealth.failed");
      body.append(error);
      return;
    }

    const issues = Array.isArray(payload.issues) ? payload.issues : [];
    summary.textContent = fillTemplate("modHealth.summary", {
      mods: Number(payload.checkedMods || 0).toLocaleString(statsLocale()),
      workshop: Number(payload.checkedWorkshopItems || 0).toLocaleString(statsLocale()),
      errors: Number(payload.errorCount || 0).toLocaleString(statsLocale()),
      warnings: Number(payload.warningCount || 0).toLocaleString(statsLocale()),
      build: payload.serverBuild || ""
    });
    if (!issues.length) {
      const ok = document.createElement("div");
      ok.className = "mod-health-empty";
      ok.textContent = tr("modHealth.none");
      body.append(ok);
      return;
    }

    const grouped = new Map();
    issues.forEach((issue) => {
      const category = String(issue.category || "malformed");
      if (!grouped.has(category)) grouped.set(category, []);
      grouped.get(category).push(issue);
    });
    const ordered = [
      ...MOD_HEALTH_CATEGORY_ORDER.filter((category) => grouped.has(category)),
      ...Array.from(grouped.keys()).filter((category) => !MOD_HEALTH_CATEGORY_ORDER.includes(category))
    ];
    ordered.forEach((category) => {
      const section = document.createElement("section");
      const heading = document.createElement("h4");
      heading.className = "mod-health-group-title";
      const label = tr(MOD_HEALTH_CATEGORY_KEYS[category] || "modHealth.groupOther");
      heading.textContent = `${label} (${grouped.get(category).length})`;
      section.append(heading);
      grouped.get(category).forEach((issue) => section.append(buildModHealthIssue(issue)));
      body.append(section);
    });
  }

  function handleCSharpModHealthResult(message) {
    modHealthBusy = false;
    updateModHealthButton();
    renderModHealthReport(message.payload || {});
  }

  window.openModListTool = function openModListTool() {
    ensureLazySetup("modList", setupModListControls);
    clearModHealthPanel();
    modHealthBusy = false;
    updateModHealthButton();
    showToolsPanel("mod-list-panel");
    modCheck = null;
    renderModCheck();
    sendToCSharp("get_mod_list");
  };

  window.closeModListTool = function closeModListTool() {
    clearModHealthPanel();
    modHealthBusy = false;
    updateModHealthButton();
    hideToolsPanels();
  };

  window.openBackupTool = function openBackupTool() {
    showToolsPanel("backup-panel");
    sendToCSharp("list_backups");
    sendToCSharp("get_backup_schedule");
  };

  function applyBackupSchedule(payload) {
    const s = payload?.backupSchedule || payload || {};
    const enabled = document.getElementById("backup-schedule-enabled");
    if (enabled) enabled.checked = Boolean(s.enabled);
    const mode = document.getElementById("backup-schedule-mode");
    if (mode) mode.value = s.mode === "oneTime" ? "oneTime" : "recurring";
    const time = document.getElementById("backup-schedule-time");
    if (time) time.value = s.time || "03:00";
    const oneTime = document.getElementById("backup-schedule-onetime");
    if (oneTime) {
      const raw = s.oneTimeDateTime || "";
      if (raw) {
        const d = new Date(raw);
        if (!Number.isNaN(d.getTime())) {
          const pad = (n) => String(n).padStart(2, "0");
          oneTime.value = `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}T${pad(d.getHours())}:${pad(d.getMinutes())}`;
        } else {
          oneTime.value = String(raw).slice(0, 16);
        }
      } else {
        oneTime.value = "";
      }
    }
    const days = new Set((s.days || []).map((d) => Number(d)));
    document.querySelectorAll("#backup-days input[data-day]").forEach((cb) => {
      cb.checked = days.has(Number(cb.dataset.day));
    });
    nextBackupAt = s.nextBackupAt || null;
    renderNextBackup();
    updateBackupScheduleModeUi();
  }

  function updateBackupScheduleModeUi() {
    const mode = document.getElementById("backup-schedule-mode")?.value || "recurring";
    document.getElementById("backup-recurring-fields")?.classList.toggle("hidden", mode === "oneTime");
    document.getElementById("backup-onetime-fields")?.classList.toggle("hidden", mode !== "oneTime");
  }

  function setupBackupScheduleControls() {
    document.getElementById("backup-keep-save")?.addEventListener("click", () => {
      const input = document.getElementById("backup-keep-count");
      // An empty or invalid value must never turn into "delete more than intended".
      if (!input || input.value.trim() === "" || !input.checkValidity()) {
        input?.reportValidity();
        input?.focus();
        return;
      }
      sendToCSharp("save_backup_retention", { keepCount: Number(input.value) });
      showToast(tr("backup.keepSaved"), true);
    });
    document.getElementById("backup-schedule-mode")?.addEventListener("change", updateBackupScheduleModeUi);
    document.getElementById("backup-schedule-save")?.addEventListener("click", () => {
      const days = Array.from(document.querySelectorAll("#backup-days input[data-day]:checked"))
        .map((cb) => Number(cb.dataset.day))
        .filter((d) => Number.isInteger(d));
      sendToCSharp("save_backup_schedule", {
        backupSchedule: {
          enabled: Boolean(document.getElementById("backup-schedule-enabled")?.checked),
          mode: document.getElementById("backup-schedule-mode")?.value || "recurring",
          days,
          time: document.getElementById("backup-schedule-time")?.value || "03:00",
          oneTimeDateTime: document.getElementById("backup-schedule-onetime")?.value || ""
        }
      });
      showToast(tr("backup.scheduleSaved"), true);
    });
  }

  window.closeBackupTool = function closeBackupTool() {
    hideToolsPanels();
  };

  let resetMapInfo = null;
  let resetMapBusy = false;

  function updateResetMapButtons() {
    const button = document.getElementById("reset-map-start");
    const keepNote = document.getElementById("reset-keep-players-note");
    const info = resetMapInfo;
    const keepSelected = Boolean(document.getElementById("reset-mode-keep-players")?.checked);
    keepNote?.classList.toggle("hidden", !(keepSelected && info?.worldExists && !info?.hasPlayersDb));
    if (!button) return;
    const blockedByRcon = Boolean(info?.serverRunning && info?.rconConfigured === false);
    button.disabled = resetMapBusy || !info?.worldExists || blockedByRcon;
  }

  function appendResetInfoRow(container, label, value, codeValue = "") {
    const row = document.createElement("div");
    row.className = "reset-map-info-row";
    const labelEl = document.createElement("div");
    labelEl.className = "reset-map-info-label";
    labelEl.textContent = label;
    const valueEl = document.createElement("div");
    valueEl.className = "reset-map-info-value";
    const text = document.createElement("span");
    text.textContent = value;
    valueEl.append(text);
    if (codeValue) {
      const code = document.createElement("code");
      code.textContent = codeValue;
      valueEl.append(code);
    }
    row.append(labelEl, valueEl);
    container.append(row);
  }

  function renderResetMapInfo(payload) {
    resetMapInfo = payload || null;
    const box = document.getElementById("reset-map-info");
    const status = document.getElementById("reset-map-status");
    if (status) status.textContent = "";
    if (!box) return;
    box.replaceChildren();
    if (!payload?.success) {
      const message = document.createElement("p");
      message.className = "muted";
      message.style.margin = "0";
      message.textContent = payload?.message || tr("reset.worldMissing");
      box.append(message);
      updateResetMapButtons();
      return;
    }
    appendResetInfoRow(box, tr("reset.worldLabel"), payload.worldName || "-", payload.worldPath || "");
    const size = payload.worldExists
      ? fillTemplate("reset.size", {
        files: Number(payload.fileCount || 0).toLocaleString(statsLocale()),
        size: payload.sizeLabel || "0 B"
      })
      : tr("reset.worldMissing");
    appendResetInfoRow(box, tr("reset.saveLabel"), size, payload.worldExists ? "" : (payload.worldPath || ""));
    appendResetInfoRow(
      box,
      tr("reset.statusLabel"),
      payload.serverRunning ? tr("reset.statusRunning") : tr("reset.statusStopped")
    );
    if (payload.serverRunning && payload.rconConfigured === false) {
      const warning = document.createElement("p");
      warning.className = "reset-map-inline-warning";
      warning.textContent = tr("reset.rconRequired");
      box.append(warning);
    }
    updateResetMapButtons();
  }

  async function requestResetMap() {
    if (!resetMapInfo?.success || !resetMapInfo.worldExists || resetMapBusy) return;
    if (resetMapInfo.serverRunning && resetMapInfo.rconConfigured === false) {
      showToast(tr("reset.rconRequired"), false, 9000);
      return;
    }
    const mode = document.querySelector('input[name="reset-mode"]:checked')?.value === "keepPlayers"
      ? "keepPlayers"
      : "full";
    const messageKey = mode === "keepPlayers" ? "reset.confirmKeepPlayers" : "reset.confirmFull";
    const options = await showOptionsDialog({
      title: tr("reset.confirmTitle"),
      message: fillTemplate(messageKey, { world: resetMapInfo.worldName || "" }),
      confirmText: tr("reset.resetButton"),
      options: [
        {
          id: "backupFirst",
          label: tr("reset.backupOption"),
          hint: tr("reset.backupOptionHint"),
          checked: true
        },
        { id: "startAfter", label: tr("reset.startOption"), checked: true }
      ]
    });
    if (!options) return;
    resetMapBusy = true;
    updateResetMapButtons();
    sendToCSharp("reset_map", {
      mode,
      backupFirst: Boolean(options.backupFirst),
      startAfter: Boolean(options.startAfter)
    });
  }

  function setupResetMapControls() {
    document.querySelectorAll('input[name="reset-mode"]').forEach((radio) => {
      radio.addEventListener("change", updateResetMapButtons);
    });
    document.getElementById("reset-map-start")?.addEventListener("click", requestResetMap);
  }

  window.openResetMapTool = function openResetMapTool() {
    ensureLazySetup("resetMap", setupResetMapControls);
    resetMapBusy = false;
    showToolsPanel("reset-map-panel");
    sendToCSharp("get_reset_map_info");
  };

  window.closeResetMapTool = function closeResetMapTool() {
    hideToolsPanels();
  };

  // ===== Map Reloader =====
  let mapReloadInfo = null;
  let mapReloadWholeCells = new Set();
  let mapReloadPartialChunks = new Set();
  let mapReloadMode = "selected";
  let mapReloadViewCell = null;
  let mapReloadBgImage = null;
  let mapReloadPreview = null;
  let mapReloadSavedChunks = new Map();
  let mapReloadPreviewTimer = null;
  let mapReloadBusy = false;
  let mapReloadDragging = false;
  let mapReloadDragValue = true;
  let mapReloadHover = null;
  let mapReloadGeom = null;
  let mapReloadZoom = 1;
  let mapReloadPan = { x: 0, y: 0 };
  let mapReloadPanning = false;
  let mapReloadPanStart = null;
  let mapReloadCellPresses = [];
  const MAP_RELOAD_ZOOM_LEVELS = [1, 1.5, 2, 3, 4, 6, 8];
  const MAP_RELOAD_COLORS = ["#a78bfa", "#f97316", "#22d3ee", "#f43f5e", "#84cc16", "#eab308", "#ec4899", "#14b8a6"];

  const cp = (cx, cy) => `${cx},${cy}`;
  const cellOfChunk = (cx, cy) => `${Math.floor(cx / 32)},${Math.floor(cy / 32)}`;

  function mapReloadSavedChunkSet(x, y) {
    return mapReloadSavedChunks.get(cp(x, y)) || null;
  }

  function mapReloadSavedChunkCount(x, y) {
    return mapReloadSavedChunkSet(x, y)?.size || 0;
  }

  function isSavedChunk(cx, cy) {
    const x = Math.floor(cx / 32);
    const y = Math.floor(cy / 32);
    const set = mapReloadSavedChunks.get(cp(x, y));
    if (!set) return false;
    return set.has((cx - x * 32) * 32 + (cy - y * 32));
  }

  function mapReloadSourceColor(source, index) {
    if (source.kind === "base") return "#94a3b8";
    const modIndex = (mapReloadInfo?.sources || []).filter((s) => s.kind === "mod").indexOf(source);
    return MAP_RELOAD_COLORS[(modIndex >= 0 ? modIndex : index) % MAP_RELOAD_COLORS.length];
  }

  function mapReloadSelectedCellCount() {
    const partialCells = new Set();
    for (const key of mapReloadPartialChunks) {
      const [cx, cy] = key.split(",").map(Number);
      partialCells.add(cellOfChunk(cx, cy));
    }
    for (const key of mapReloadWholeCells) partialCells.add(key);
    return partialCells.size;
  }

  function mapReloadSelectedChunkCount() {
    return mapReloadWholeCells.size * 1024 + mapReloadPartialChunks.size;
  }

  function isChunkSelected(cx, cy) {
    return mapReloadWholeCells.has(cellOfChunk(cx, cy)) || mapReloadPartialChunks.has(cp(cx, cy));
  }

  function removePartialChunksInCell(x, y) {
    for (const key of Array.from(mapReloadPartialChunks)) {
      const [cx, cy] = key.split(",").map(Number);
      if (Math.floor(cx / 32) === x && Math.floor(cy / 32) === y) mapReloadPartialChunks.delete(key);
    }
  }

  function cellSelectionSnapshot(x, y) {
    return {
      x,
      y,
      whole: mapReloadWholeCells.has(cp(x, y)),
      chunks: Array.from(mapReloadPartialChunks).filter((key) => {
        const [cx, cy] = key.split(",").map(Number);
        return cellOfChunk(cx, cy) === cp(x, y);
      })
    };
  }

  function restoreCellSelection(snapshot) {
    removePartialChunksInCell(snapshot.x, snapshot.y);
    mapReloadWholeCells.delete(cp(snapshot.x, snapshot.y));
    if (snapshot.whole) mapReloadWholeCells.add(cp(snapshot.x, snapshot.y));
    snapshot.chunks.forEach((key) => mapReloadPartialChunks.add(key));
    mapReloadSelectionChanged();
  }

  function promoteCellIfFull(x, y) {
    const prefix = `${x * 32},`;
    let count = 0;
    for (const key of mapReloadPartialChunks) {
      const [cx, cy] = key.split(",").map(Number);
      if (Math.floor(cx / 32) === x && Math.floor(cy / 32) === y) count++;
    }
    if (count >= 1024) {
      removePartialChunksInCell(x, y);
      mapReloadWholeCells.add(cp(x, y));
    }
  }

  function setWholeCell(x, y, on) {
    const key = cp(x, y);
    if (on) {
      removePartialChunksInCell(x, y);
      mapReloadWholeCells.add(key);
    } else {
      mapReloadWholeCells.delete(key);
      removePartialChunksInCell(x, y);
    }
    mapReloadSelectionChanged();
  }

  function setChunk(cx, cy, on) {
    const x = Math.floor(cx / 32);
    const y = Math.floor(cy / 32);
    const ck = cp(x, y);
    if (mapReloadWholeCells.has(ck)) {
      if (on) return;
      mapReloadWholeCells.delete(ck);
      for (let dx = 0; dx < 32; dx++) {
        for (let dy = 0; dy < 32; dy++) {
          if (x * 32 + dx === cx && y * 32 + dy === cy) continue;
          mapReloadPartialChunks.add(cp(x * 32 + dx, y * 32 + dy));
        }
      }
    } else if (on) {
      mapReloadPartialChunks.add(cp(cx, cy));
      promoteCellIfFull(x, y);
    } else {
      mapReloadPartialChunks.delete(cp(cx, cy));
    }
    mapReloadSelectionChanged();
  }

  function mapReloadSelectionPayload() {
    return {
      mode: mapReloadMode,
      wholeCells: Array.from(mapReloadWholeCells),
      partialChunks: Array.from(mapReloadPartialChunks)
    };
  }

  function updateMapReloadButtons() {
    const apply = document.getElementById("map-reload-apply");
    if (apply) {
      apply.disabled = mapReloadBusy || !mapReloadInfo?.worldExists || !mapReloadPreview?.success || !mapReloadPreview?.canApply;
    }
    const back = document.getElementById("map-reload-back");
    back?.classList.toggle("hidden", !mapReloadViewCell);
    const inChunks = Boolean(mapReloadViewCell);
    document.getElementById("map-reload-cell-select")?.classList.toggle("hidden", !inChunks);
    document.getElementById("map-reload-cell-clear")?.classList.toggle("hidden", !inChunks);
    document.getElementById("map-reload-zoom-controls")?.classList.toggle("hidden", inChunks);
    document.getElementById("map-reload-select-all")?.classList.toggle("hidden", inChunks);
    document.getElementById("map-reload-deselect-all")?.classList.toggle("hidden", inChunks);
    document.getElementById("map-reload-clear")?.classList.toggle("hidden", inChunks);
    const zoomLabel = document.getElementById("map-reload-zoom-label");
    if (zoomLabel) zoomLabel.textContent = `${Math.round(mapReloadZoom * 100)}%`;
    const title = document.getElementById("map-reload-view-title");
    if (title) {
      title.textContent = mapReloadViewCell
        ? fillTemplate("mapReload.chunkView", { x: mapReloadViewCell.x, y: mapReloadViewCell.y })
        : tr("mapReload.worldView");
    }
    const legendSaved = document.getElementById("map-reload-legend-saved");
    if (legendSaved) {
      legendSaved.textContent = tr(inChunks ? "mapReload.legendSavedChunk" : "mapReload.legendSavedCell");
    }
  }

  function mapReloadSelectionChanged() {
    const cells = mapReloadSelectedCellCount();
    const chunks = mapReloadSelectedChunkCount();
    const sel = document.getElementById("map-reload-selection");
    if (sel) {
      sel.textContent = cells || chunks
        ? fillTemplate("mapReload.selection", {
          cells: cells.toLocaleString(statsLocale()),
          chunks: chunks.toLocaleString(statsLocale())
        })
        : tr("mapReload.fill");
    }
    const preview = document.getElementById("map-reload-preview");
    if (preview) preview.textContent = tr("mapReload.previewBusy");
    mapReloadPreview = null;
    updateMapReloadButtons();
    drawMapReload();
    if (mapReloadPreviewTimer) clearTimeout(mapReloadPreviewTimer);
    mapReloadPreviewTimer = setTimeout(() => {
      mapReloadPreviewTimer = null;
      if (!mapReloadInfo?.worldExists) return;
      sendToCSharp("preview_map_reload", mapReloadSelectionPayload());
    }, 160);
  }

  function updateMapReloadMode() {
    mapReloadMode = document.querySelector('input[name="map-reload-mode"]:checked')?.value === "except" ? "except" : "selected";
    mapReloadSelectionChanged();
  }

  function appendResetMapInfoRow(container, label, value, codeValue = "") {
    const row = document.createElement("div");
    row.className = "reset-map-info-row";
    const labelEl = document.createElement("div");
    labelEl.className = "reset-map-info-label";
    labelEl.textContent = label;
    const valueEl = document.createElement("div");
    valueEl.className = "reset-map-info-value";
    const text = document.createElement("span");
    text.textContent = value;
    valueEl.append(text);
    if (codeValue) {
      const code = document.createElement("code");
      code.textContent = codeValue;
      valueEl.append(code);
    }
    row.append(labelEl, valueEl);
    container.append(row);
  }

  function renderMapReloadInfo(payload) {
    mapReloadInfo = payload || null;
    mapReloadBgImage = null;
    mapReloadWholeCells = new Set();
    mapReloadPartialChunks = new Set();
    mapReloadPreview = null;
    mapReloadSavedChunks = new Map();
    mapReloadViewCell = null;
    mapReloadZoom = 1;
    mapReloadPan = { x: 0, y: 0 };
    mapReloadPanning = false;
    mapReloadPanStart = null;
    mapReloadBusy = false;
    const savedByCell = payload?.savedChunksByCell;
    if (savedByCell && typeof savedByCell === "object") {
      for (const [key, values] of Object.entries(savedByCell)) {
        if (!Array.isArray(values)) continue;
        const indexes = new Set();
        for (const value of values) {
          const index = Number(value);
          if (Number.isInteger(index) && index >= 0 && index < 1024) indexes.add(index);
        }
        if (indexes.size) mapReloadSavedChunks.set(key, indexes);
      }
    }
    document.getElementById("map-reload-loading")?.classList.add("hidden");
    const box = document.getElementById("map-reload-info");
    if (box) {
      box.replaceChildren();
      if (!payload?.success) {
        const p = document.createElement("p");
        p.className = "muted";
        p.style.margin = "0";
        p.textContent = payload?.message || tr("mapReload.worldMissing");
        box.append(p);
      } else {
        appendResetMapInfoRow(box, tr("mapReload.worldLabel"), payload.worldName || "-", payload.worldPath || "");
        appendResetMapInfoRow(
          box,
          tr("mapReload.savedLabel"),
          fillTemplate("mapReload.savedValue", {
            chunks: Number(payload.savedChunks || 0).toLocaleString(statsLocale()),
            cellFiles: Number(payload.savedChunkData || 0).toLocaleString(statsLocale())
          })
        );
        appendResetMapInfoRow(
          box,
          tr("mapReload.statusLabel"),
          payload.serverRunning ? tr("mapReload.statusRunning") : tr("mapReload.statusStopped")
        );
        if (payload.serverRunning && payload.rconConfigured === false) {
          const w = document.createElement("p");
          w.className = "reset-map-inline-warning";
          w.textContent = tr("mapReload.rconRequired");
          box.append(w);
        }
      }
    }
    if (payload?.backgroundUrl || payload?.backgroundDataUrl) {
      const img = new Image();
      img.onload = () => { mapReloadBgImage = img; drawMapReload(); };
      img.src = payload.backgroundUrl || payload.backgroundDataUrl;
    }
    renderMapReloadSources(payload);
    renderMapReloadBackups(payload);
    const preview = document.getElementById("map-reload-preview");
    if (preview) preview.textContent = "";
    const sel = document.getElementById("map-reload-selection");
    if (sel) sel.textContent = tr("mapReload.fill");
    updateMapReloadButtons();
    drawMapReload();
  }

  function renderMapReloadSources(payload) {
    const host = document.getElementById("map-reload-sources");
    if (!host) return;
    host.replaceChildren();
    if (!payload?.success) return;
    const conflicts = Array.isArray(payload.conflicts) ? payload.conflicts : [];
    const conflictBox = document.createElement("div");
    conflictBox.className = conflicts.length ? "map-reload-conflicts" : "map-reload-conflicts-ok";
    conflictBox.textContent = conflicts.length
      ? `${fillTemplate("mapReload.conflictsFound", { count: conflicts.length })} ${conflicts.join("; ")}`
      : tr("mapReload.conflictsNone");
    host.append(conflictBox);

    const sources = Array.isArray(payload.sources) ? payload.sources.slice() : [];
    sources.sort((a, b) => (a.kind === b.kind ? 0 : a.kind === "base" ? -1 : 1));
    sources.forEach((source, index) => {
      const row = document.createElement("div");
      row.className = "map-reload-source";
      const main = document.createElement("div");
      main.className = "map-reload-source-main";
      const swatch = document.createElement("span");
      swatch.className = "map-reload-swatch";
      swatch.style.background = mapReloadSourceColor(source, index);
      const text = document.createElement("div");
      const name = document.createElement("div");
      name.className = "map-reload-source-name";
      name.textContent = source.name || source.mapFolder || "?";
      const meta = document.createElement("div");
      meta.className = "map-reload-source-meta";
      if (source.zoneOnly) {
        meta.textContent = `${source.kind === "base" ? tr("mapReload.sourcesBase") : tr("mapReload.sourcesMod")} · ${tr("mapReload.sourcesZoneOnly")}`;
      } else {
        const parts = [
          source.kind === "base" ? tr("mapReload.sourcesBase") : tr("mapReload.sourcesMod"),
          fillTemplate("mapReload.sourcesCells", { count: source.cellCount }),
          fillTemplate("mapReload.sourcesRange", { minX: source.minCellX, maxX: source.maxCellX, minY: source.minCellY, maxY: source.maxCellY })
        ];
        if (source.overlapWithBase > 0) parts.push(fillTemplate("mapReload.sourcesOverlapBase", { count: source.overlapWithBase }));
        meta.textContent = parts.join(" · ");
      }
      text.append(name, meta);
      main.append(swatch, text);
      const tags = document.createElement("div");
      tags.className = "map-reload-source-tags";
      if (source.kind === "mod") {
        const tag = document.createElement("span");
        tag.className = "map-reload-tag map-reload-tag-mod";
        tag.textContent = source.workshopId ? `Workshop ${source.workshopId}` : "Mod";
        tags.append(tag);
      }
      if (source.conflictsWith?.length) {
        const tag = document.createElement("span");
        tag.className = "map-reload-tag map-reload-tag-conflict";
        tag.textContent = fillTemplate("mapReload.sourcesConflict", { names: source.conflictsWith.join(", ") });
        tags.append(tag);
      }
      row.append(main, tags);
      host.append(row);
    });
  }

  function renderMapReloadBackups(payload) {
    const host = document.getElementById("map-reload-backups");
    if (!host) return;
    host.replaceChildren();
    const backups = Array.isArray(payload?.backups) ? payload.backups : [];
    if (!backups.length) {
      const p = document.createElement("p");
      p.className = "muted";
      p.style.margin = "0";
      p.textContent = tr("mapReload.backupsEmpty");
      host.append(p);
      return;
    }
    backups.forEach((backup) => {
      const row = document.createElement("div");
      row.className = "map-reload-backup-row";
      const left = document.createElement("div");
      const name = document.createElement("div");
      name.className = "map-reload-backup-name";
      name.textContent = backup.name || "";
      const meta = document.createElement("div");
      meta.className = "map-reload-backup-meta";
      meta.textContent = [backup.createdAt, backup.sizeLabel].filter(Boolean).join(" · ");
      left.append(name, meta);
      const del = document.createElement("button");
      del.type = "button";
      del.className = "btn secondary btn-sm";
      del.textContent = tr("mapReload.deleteBackup");
      del.addEventListener("click", () => {
        if (!confirm(fillTemplate("mapReload.deleteBackupConfirm", { name: backup.name || "" }))) return;
        sendToCSharp("delete_map_reload_backup", { name: backup.name || "" });
      });
      row.append(left, del);
      host.append(row);
    });
  }

  function mapReloadWorldGeometry(canvas, info) {
    const cols = Math.max(1, info.maxCellX - info.minCellX + 1);
    const rows = Math.max(1, info.maxCellY - info.minCellY + 1);
    const pad = 14;
    const fitCellPx = Math.max(2, Math.floor(Math.min((canvas.width - pad * 2) / cols, (canvas.height - pad * 2) / rows)));
    const cellPx = Math.max(2, Math.floor(fitCellPx * mapReloadZoom));
    const totalW = cols * cellPx;
    const totalH = rows * cellPx;
    const baseOx = Math.floor((canvas.width - totalW) / 2);
    const baseOy = Math.floor((canvas.height - totalH) / 2);
    if (totalW <= canvas.width + 1) {
      mapReloadPan.x = 0;
    } else {
      const minX = canvas.width - totalW - baseOx;
      const maxX = -baseOx;
      mapReloadPan.x = Math.min(maxX, Math.max(minX, mapReloadPan.x));
    }
    if (totalH <= canvas.height + 1) {
      mapReloadPan.y = 0;
    } else {
      const minY = canvas.height - totalH - baseOy;
      const maxY = -baseOy;
      mapReloadPan.y = Math.min(maxY, Math.max(minY, mapReloadPan.y));
    }
    return {
      kind: "world", cellPx, fitCellPx, cols, rows, totalW, totalH, baseOx, baseOy,
      ox: baseOx + Math.round(mapReloadPan.x),
      oy: baseOy + Math.round(mapReloadPan.y)
    };
  }

  function mapReloadZoomStep(direction, clientX = null, clientY = null) {
    if (mapReloadViewCell || !mapReloadInfo?.worldExists) return;
    const canvas = document.getElementById("map-reload-canvas");
    if (!canvas) return;
    const levels = MAP_RELOAD_ZOOM_LEVELS;
    let idx;
    if (direction > 0) {
      idx = levels.findIndex((z) => z > mapReloadZoom + 0.001);
      if (idx < 0) return;
    } else {
      idx = levels.findIndex((z) => z >= mapReloadZoom - 0.001);
      idx = idx > 0 ? idx - 1 : 0;
    }
    const newZoom = levels[idx];
    if (newZoom === mapReloadZoom) return;
    const oldGeom = mapReloadGeom;
    const rect = canvas.getBoundingClientRect();
    const useAnchor = clientX != null && oldGeom?.kind === "world";
    let px = 0, py = 0, colF = 0, rowF = 0;
    if (useAnchor) {
      px = (clientX - rect.left) * (canvas.width / rect.width);
      py = (clientY - rect.top) * (canvas.height / rect.height);
      colF = (px - oldGeom.ox) / oldGeom.cellPx;
      rowF = (py - oldGeom.oy) / oldGeom.cellPx;
    }
    mapReloadZoom = newZoom;
    if (useAnchor) {
      const cols = oldGeom.cols, rows = oldGeom.rows, pad = 14;
      const fitCellPx = Math.max(2, Math.floor(Math.min((canvas.width - pad * 2) / cols, (canvas.height - pad * 2) / rows)));
      const cellPx = Math.max(2, Math.floor(fitCellPx * newZoom));
      const totalW = cols * cellPx, totalH = rows * cellPx;
      const baseOx = Math.floor((canvas.width - totalW) / 2);
      const baseOy = Math.floor((canvas.height - totalH) / 2);
      mapReloadPan.x = px - colF * cellPx - baseOx;
      mapReloadPan.y = py - rowF * cellPx - baseOy;
    } else if (newZoom === 1) {
      mapReloadPan = { x: 0, y: 0 };
    }
    drawMapReload();
    updateMapReloadButtons();
  }

  function mapReloadZoomReset() {
    mapReloadZoom = 1;
    mapReloadPan = { x: 0, y: 0 };
    drawMapReload();
    updateMapReloadButtons();
  }

  function mapReloadChunkGeometry(canvas) {
    const pad = 14;
    const chunkPx = Math.max(4, Math.floor(Math.min((canvas.width - pad * 2) / 32, (canvas.height - pad * 2) / 32)));
    return {
      kind: "chunks",
      chunkPx,
      ox: Math.floor((canvas.width - chunkPx * 32) / 2),
      oy: Math.floor((canvas.height - chunkPx * 32) / 2)
    };
  }

  function mapReloadCellRect(geom, info, x, y) {
    return {
      x: geom.ox + (x - info.minCellX) * geom.cellPx,
      y: geom.oy + (y - info.minCellY) * geom.cellPx,
      w: geom.cellPx,
      h: geom.cellPx
    };
  }

  function mapReloadCellAt(geom, info, px, py) {
    const col = Math.floor((px - geom.ox) / geom.cellPx);
    const row = Math.floor((py - geom.oy) / geom.cellPx);
    if (col < 0 || row < 0 || col >= geom.cols || row >= geom.rows) return null;
    return { x: info.minCellX + col, y: info.minCellY + row };
  }

  function mapReloadChunkAt(geom, cell, px, py) {
    const col = Math.floor((px - geom.ox) / geom.chunkPx);
    const row = Math.floor((py - geom.oy) / geom.chunkPx);
    if (col < 0 || row < 0 || col >= 32 || row >= 32) return null;
    return { cx: cell.x * 32 + col, cy: cell.y * 32 + row, col, row };
  }

  function mapReloadCellSources(x, y) {
    if (!mapReloadInfo?.sources) return [];
    return mapReloadInfo.sources.filter((s) => s.kind === "mod" && Array.isArray(s.cells) && s.cells.some((c) => c[0] === x && c[1] === y));
  }

  function drawMapReload() {
    const canvas = document.getElementById("map-reload-canvas");
    if (!canvas) return;
    const host = canvas.parentElement;
    const cw = host?.clientWidth || 900;
    const ch = host?.clientHeight || 560;
    if (canvas.width !== cw) canvas.width = cw;
    if (canvas.height !== ch) canvas.height = ch;
    const ctx = canvas.getContext("2d");
    if (!ctx) return;
    ctx.clearRect(0, 0, canvas.width, canvas.height);
    ctx.fillStyle = "#12111e";
    ctx.fillRect(0, 0, canvas.width, canvas.height);
    const info = mapReloadInfo;
    if (!info?.worldExists) return;

    const partialCells = new Map();
    for (const key of mapReloadPartialChunks) {
      const [cx, cy] = key.split(",").map(Number);
      const ck = cellOfChunk(cx, cy);
      partialCells.set(ck, (partialCells.get(ck) || 0) + 1);
    }

    if (mapReloadViewCell) {
      const cell = mapReloadViewCell;
      const geom = mapReloadChunkGeometry(canvas);
      mapReloadGeom = geom;
      const size = geom.chunkPx * 32;
      if (mapReloadBgImage && info.baseImageMinCellX != null) {
        const baseCols = info.baseImageMaxCellX - info.baseImageMinCellX + 1;
        const baseRows = info.baseImageMaxCellY - info.baseImageMinCellY + 1;
        const sx = (cell.x - info.baseImageMinCellX) / baseCols * mapReloadBgImage.width;
        const sy = (cell.y - info.baseImageMinCellY) / baseRows * mapReloadBgImage.height;
        const sw = mapReloadBgImage.width / baseCols;
        const sh = mapReloadBgImage.height / baseRows;
        ctx.globalAlpha = 0.78;
        ctx.imageSmoothingEnabled = true;
        ctx.drawImage(mapReloadBgImage, sx, sy, sw, sh, geom.ox, geom.oy, size, size);
        ctx.globalAlpha = 1;
      }
      // Selected chunks (whole-cell selection turns every chunk on).
      ctx.fillStyle = "rgba(138, 92, 246, 0.42)";
      for (let col = 0; col < 32; col++) {
        for (let row = 0; row < 32; row++) {
          const cx = cell.x * 32 + col, cy = cell.y * 32 + row;
          if (!isChunkSelected(cx, cy)) continue;
          ctx.fillRect(geom.ox + col * geom.chunkPx, geom.oy + row * geom.chunkPx, geom.chunkPx, geom.chunkPx);
        }
      }
      // Chunks that already have saved data (green).
      const savedInCell = mapReloadSavedChunkSet(cell.x, cell.y);
      if (savedInCell) {
        for (const index of savedInCell) {
          const col = Math.floor(index / 32);
          const row = index % 32;
          const x = geom.ox + col * geom.chunkPx;
          const y = geom.oy + row * geom.chunkPx;
          ctx.fillStyle = "rgba(34, 197, 94, 0.46)";
          ctx.fillRect(x, y, geom.chunkPx, geom.chunkPx);
          if (geom.chunkPx >= 7) {
            ctx.strokeStyle = "#4ade80";
            ctx.lineWidth = 1;
            ctx.strokeRect(x + 0.5, y + 0.5, geom.chunkPx - 1, geom.chunkPx - 1);
          }
        }
      }
      // Mod map outline around this cell.
      mapReloadCellSources(cell.x, cell.y).forEach((source) => {
        ctx.strokeStyle = mapReloadSourceColor(source);
        ctx.lineWidth = 3;
        ctx.strokeRect(geom.ox + 1, geom.oy + 1, size - 2, size - 2);
      });
      // Grid.
      ctx.strokeStyle = "rgba(255,255,255,0.12)";
      ctx.lineWidth = 1;
      for (let i = 0; i <= 32; i++) {
        const p = geom.ox + i * geom.chunkPx + 0.5;
        ctx.beginPath(); ctx.moveTo(p, geom.oy); ctx.lineTo(p, geom.oy + size); ctx.stroke();
        const q = geom.oy + i * geom.chunkPx + 0.5;
        ctx.beginPath(); ctx.moveTo(geom.ox, q); ctx.lineTo(geom.ox + size, q); ctx.stroke();
      }
      if (mapReloadHover?.kind === "chunk") {
        ctx.fillStyle = "rgba(255,255,255,0.18)";
        ctx.fillRect(geom.ox + mapReloadHover.col * geom.chunkPx, geom.oy + mapReloadHover.row * geom.chunkPx, geom.chunkPx, geom.chunkPx);
      }
      ctx.strokeStyle = "rgba(255,255,255,0.35)";
      ctx.lineWidth = 1;
      ctx.strokeRect(geom.ox + 0.5, geom.oy + 0.5, size, size);
      return;
    }

    const geom = mapReloadWorldGeometry(canvas, info);
    mapReloadGeom = geom;
    if (mapReloadBgImage && info.baseImageMinCellX != null) {
      const bx = geom.ox + (info.baseImageMinCellX - info.minCellX) * geom.cellPx;
      const by = geom.oy + (info.baseImageMinCellY - info.minCellY) * geom.cellPx;
      const bw = (info.baseImageMaxCellX - info.baseImageMinCellX + 1) * geom.cellPx;
      const bh = (info.baseImageMaxCellY - info.baseImageMinCellY + 1) * geom.cellPx;
      ctx.globalAlpha = 0.82;
      ctx.imageSmoothingEnabled = true;
      ctx.drawImage(mapReloadBgImage, bx, by, bw, bh);
      ctx.globalAlpha = 1;
    }
    // Selected whole cells + partial cells.
    ctx.fillStyle = "rgba(138, 92, 246, 0.5)";
    for (const key of mapReloadWholeCells) {
      const [x, y] = key.split(",").map(Number);
      const r = mapReloadCellRect(geom, info, x, y);
      ctx.fillRect(r.x, r.y, r.w, r.h);
    }
    ctx.fillStyle = "rgba(249, 115, 22, 0.55)";
    for (const [key, count] of partialCells) {
      const [x, y] = key.split(",").map(Number);
      const r = mapReloadCellRect(geom, info, x, y);
      ctx.fillRect(r.x, r.y, r.w, r.h);
      if (geom.cellPx >= 14) {
        ctx.fillStyle = "#fed7aa";
        ctx.font = "10px Segoe UI, sans-serif";
        ctx.textAlign = "left";
        ctx.textBaseline = "top";
        ctx.fillText(`${count}`, r.x + 2, r.y + 1);
        ctx.fillStyle = "rgba(249, 115, 22, 0.55)";
      }
    }
    // Cells with any saved chunk data (green tint, outline and optional count).
    for (const [key, indexes] of mapReloadSavedChunks) {
      if (!indexes?.size) continue;
      const [x, y] = key.split(",").map(Number);
      const r = mapReloadCellRect(geom, info, x, y);
      ctx.fillStyle = "rgba(34, 197, 94, 0.24)";
      ctx.fillRect(r.x, r.y, r.w, r.h);
      if (geom.cellPx >= 3) {
        ctx.strokeStyle = "#4ade80";
        ctx.lineWidth = Math.max(1, Math.min(2, geom.cellPx / 12));
        ctx.strokeRect(r.x + 0.5, r.y + 0.5, Math.max(1, r.w - 1), Math.max(1, r.h - 1));
      }
      if (geom.cellPx >= 18) {
        ctx.fillStyle = "#bbf7d0";
        ctx.font = "10px Segoe UI, sans-serif";
        ctx.textAlign = "right";
        ctx.textBaseline = "top";
        ctx.fillText(indexes.size.toLocaleString(statsLocale()), r.x + r.w - 2, r.y + 1);
        ctx.textAlign = "left";
      }
    }
    // Grid.
    ctx.strokeStyle = "rgba(255,255,255,0.10)";
    ctx.lineWidth = 1;
    for (let col = 0; col <= geom.cols; col++) {
      const p = geom.ox + col * geom.cellPx + 0.5;
      ctx.beginPath(); ctx.moveTo(p, geom.oy); ctx.lineTo(p, geom.oy + geom.rows * geom.cellPx); ctx.stroke();
    }
    for (let row = 0; row <= geom.rows; row++) {
      const q = geom.oy + row * geom.cellPx + 0.5;
      ctx.beginPath(); ctx.moveTo(geom.ox, q); ctx.lineTo(geom.ox + geom.cols * geom.cellPx, q); ctx.stroke();
    }
    // Mod map cells.
    for (const source of info.sources || []) {
      if (source.kind !== "mod" || !Array.isArray(source.cells) || !source.cells.length) continue;
      const color = mapReloadSourceColor(source);
      ctx.strokeStyle = color;
      ctx.lineWidth = Math.max(1.5, Math.min(3, geom.cellPx / 6));
      for (const cell of source.cells) {
        const r = mapReloadCellRect(geom, info, cell[0], cell[1]);
        ctx.strokeRect(r.x + 1.5, r.y + 1.5, Math.max(1, r.w - 3), Math.max(1, r.h - 3));
      }
    }
    if (mapReloadHover?.kind === "cell") {
      const r = mapReloadCellRect(geom, info, mapReloadHover.x, mapReloadHover.y);
      ctx.strokeStyle = "#ffffff";
      ctx.lineWidth = 2;
      ctx.strokeRect(r.x + 1, r.y + 1, r.w - 2, r.h - 2);
    }
    // Legend hint for mod map labels in corners.
    const mods = (info.sources || []).filter((s) => s.kind === "mod" && s.cellCount > 0);
    ctx.font = "11px Segoe UI, sans-serif";
    ctx.textAlign = "left";
    ctx.textBaseline = "top";
    let lx = 10, ly = 8;
    mods.forEach((source) => {
      const color = mapReloadSourceColor(source);
      if (geom.cellPx >= 6) {
        const r = mapReloadCellRect(geom, info, source.minCellX, source.minCellY);
        ctx.fillStyle = "rgba(0,0,0,0.62)";
        const label = (source.name || source.mapFolder || "").slice(0, 28);
        const tw = ctx.measureText(label).width + 10;
        ctx.fillRect(r.x + 2, r.y + 2, tw, 15);
        ctx.fillStyle = color;
        ctx.fillText(label, r.x + 7, r.y + 4);
      }
    });
  }

  function mapReloadHoverText(hit) {
    const el = document.getElementById("map-reload-hover");
    if (!el) return;
    if (!hit) { el.textContent = ""; return; }
    if (hit.kind === "cell") {
      const sources = mapReloadCellSources(hit.x, hit.y).map((s) => s.name);
      const sourceText = sources.length ? sources.join(", ") : "";
      const savedCount = mapReloadSavedChunkCount(hit.x, hit.y);
      let text = fillTemplate("mapReload.hoverCell", {
        x: hit.x, y: hit.y,
        tileX: hit.x * 256, tileY: hit.y * 256,
        sources: sourceText ? " · " + sourceText : ""
      });
      if (savedCount > 0) {
        text += " · " + fillTemplate("mapReload.hoverCellSaved", {
          count: savedCount.toLocaleString(statsLocale())
        });
      }
      el.textContent = text;
    } else {
      let text = fillTemplate("mapReload.hoverChunk", {
        cx: hit.cx, cy: hit.cy, x: Math.floor(hit.cx / 32), y: Math.floor(hit.cy / 32)
      });
      if (isSavedChunk(hit.cx, hit.cy)) text += " · " + tr("mapReload.hoverChunkSaved");
      el.textContent = text;
    }
  }

  function mapReloadEventHit(event) {
    const canvas = document.getElementById("map-reload-canvas");
    const info = mapReloadInfo;
    if (!canvas || !info?.worldExists || !mapReloadGeom) return null;
    const rect = canvas.getBoundingClientRect();
    const px = (event.clientX - rect.left) * (canvas.width / rect.width);
    const py = (event.clientY - rect.top) * (canvas.height / rect.height);
    if (mapReloadViewCell) {
      const hit = mapReloadChunkAt(mapReloadGeom, mapReloadViewCell, px, py);
      return hit ? { kind: "chunk", ...hit } : null;
    }
    const cell = mapReloadCellAt(mapReloadGeom, info, px, py);
    return cell ? { kind: "cell", ...cell } : null;
  }

  function setupMapReloadControls() {
    const canvas = document.getElementById("map-reload-canvas");
    document.querySelectorAll('input[name="map-reload-mode"]').forEach((radio) => {
      radio.addEventListener("change", updateMapReloadMode);
    });
    document.getElementById("map-reload-back")?.addEventListener("click", () => {
      mapReloadViewCell = null;
      mapReloadHover = null;
      mapReloadHoverText(null);
      updateMapReloadButtons();
      drawMapReload();
    });
    document.getElementById("map-reload-clear")?.addEventListener("click", () => {
      mapReloadWholeCells = new Set();
      mapReloadPartialChunks = new Set();
      mapReloadSelectionChanged();
    });
    document.getElementById("map-reload-select-all")?.addEventListener("click", () => {
      const info = mapReloadInfo;
      if (!info?.worldExists) return;
      mapReloadPartialChunks = new Set();
      for (let x = info.minCellX; x <= info.maxCellX; x++) {
        for (let y = info.minCellY; y <= info.maxCellY; y++) mapReloadWholeCells.add(cp(x, y));
      }
      mapReloadSelectionChanged();
    });
    document.getElementById("map-reload-deselect-all")?.addEventListener("click", () => {
      mapReloadWholeCells = new Set();
      mapReloadPartialChunks = new Set();
      mapReloadSelectionChanged();
    });
    document.getElementById("map-reload-cell-select")?.addEventListener("click", () => {
      const cell = mapReloadViewCell;
      if (cell) setWholeCell(cell.x, cell.y, true);
    });
    document.getElementById("map-reload-cell-clear")?.addEventListener("click", () => {
      const cell = mapReloadViewCell;
      if (!cell) return;
      mapReloadWholeCells.delete(cp(cell.x, cell.y));
      removePartialChunksInCell(cell.x, cell.y);
      mapReloadSelectionChanged();
    });
    document.getElementById("map-reload-zoom-in")?.addEventListener("click", () => mapReloadZoomStep(1));
    document.getElementById("map-reload-zoom-out")?.addEventListener("click", () => mapReloadZoomStep(-1));
    document.getElementById("map-reload-zoom-reset")?.addEventListener("click", mapReloadZoomReset);
    document.getElementById("map-reload-apply")?.addEventListener("click", requestMapReloadApply);

    canvas?.addEventListener("contextmenu", (event) => event.preventDefault());
    canvas?.addEventListener("wheel", (event) => {
      if (mapReloadViewCell) return;
      event.preventDefault();
      mapReloadZoomStep(event.deltaY < 0 ? 1 : -1, event.clientX, event.clientY);
    }, { passive: false });

    canvas?.addEventListener("pointerdown", (event) => {
      if (!mapReloadViewCell && (event.button === 2 || event.button === 1)) {
        event.preventDefault();
        mapReloadPanning = true;
        mapReloadPanStart = { x: event.clientX, y: event.clientY, panX: mapReloadPan.x, panY: mapReloadPan.y };
        canvas.setPointerCapture?.(event.pointerId);
        return;
      }
      const hit = mapReloadEventHit(event);
      if (!hit) return;
      event.preventDefault();
      mapReloadDragging = true;
      canvas.setPointerCapture?.(event.pointerId);
      if (hit.kind === "chunk") {
        mapReloadDragValue = !isChunkSelected(hit.cx, hit.cy);
        setChunk(hit.cx, hit.cy, mapReloadDragValue);
      } else {
        mapReloadCellPresses = [...mapReloadCellPresses.slice(-1), cellSelectionSnapshot(hit.x, hit.y)];
        mapReloadDragValue = !mapReloadWholeCells.has(cp(hit.x, hit.y));
        setWholeCell(hit.x, hit.y, mapReloadDragValue);
      }
    });
    canvas?.addEventListener("pointermove", (event) => {
      if (mapReloadPanning && mapReloadPanStart) {
        const rect = canvas.getBoundingClientRect();
        mapReloadPan.x = mapReloadPanStart.panX + (event.clientX - mapReloadPanStart.x) * (canvas.width / rect.width);
        mapReloadPan.y = mapReloadPanStart.panY + (event.clientY - mapReloadPanStart.y) * (canvas.height / rect.height);
        drawMapReload();
        return;
      }
      const hit = mapReloadEventHit(event);
      mapReloadHover = hit;
      mapReloadHoverText(hit);
      if (mapReloadDragging && hit) {
        if (hit.kind === "chunk") setChunk(hit.cx, hit.cy, mapReloadDragValue);
        else setWholeCell(hit.x, hit.y, mapReloadDragValue);
      } else {
        drawMapReload();
      }
    });
    const endDrag = () => { mapReloadDragging = false; mapReloadPanning = false; mapReloadPanStart = null; };
    canvas?.addEventListener("pointerup", endDrag);
    canvas?.addEventListener("pointercancel", endDrag);
    canvas?.addEventListener("pointerleave", () => {
      endDrag();
      mapReloadHover = null;
      mapReloadHoverText(null);
      drawMapReload();
    });
    canvas?.addEventListener("dblclick", (event) => {
      if (mapReloadViewCell) return;
      const hit = mapReloadEventHit(event);
      if (hit?.kind !== "cell") return;
      // The two presses of the double-click toggled the cell; put back what was painted before.
      const pressed = mapReloadCellPresses[0];
      if (mapReloadCellPresses.length === 2 && pressed.x === hit.x && pressed.y === hit.y) {
        restoreCellSelection(pressed);
      }
      mapReloadCellPresses = [];
      mapReloadViewCell = { x: hit.x, y: hit.y };
      mapReloadHover = null;
      mapReloadHoverText(null);
      updateMapReloadButtons();
      drawMapReload();
    });
    window.addEventListener("resize", () => {
      const panel = document.getElementById("map-reload-panel");
      if (panel && !panel.classList.contains("hidden")) drawMapReload();
    });
  }

  async function requestMapReloadApply() {
    if (!mapReloadInfo?.worldExists || mapReloadBusy || !mapReloadPreview?.canApply) return;
    const modeLabel = tr(mapReloadMode === "except" ? "mapReload.modeExcept" : "mapReload.modeSelected");
    const message = fillTemplate(mapReloadMode === "except" ? "mapReload.confirmExcept" : "mapReload.confirmMessage", {
      mode: modeLabel,
      files: Number(mapReloadPreview.files || 0).toLocaleString(statsLocale()),
      size: mapReloadPreview.sizeLabel || "0 B",
      cells: Number(mapReloadPreview.wholeCells || 0).toLocaleString(statsLocale()),
      chunks: Number(mapReloadPreview.partialChunks || 0).toLocaleString(statsLocale()),
      vehicles: Number(mapReloadPreview.vehicles || 0).toLocaleString(statsLocale())
    });
    const answer = await showOptionsDialog({
      title: tr("mapReload.confirmTitle"),
      message,
      confirmText: tr("mapReload.apply"),
      options: []
    });
    if (!answer) return;
    mapReloadBusy = true;
    updateMapReloadButtons();
    sendToCSharp("apply_map_reload", mapReloadSelectionPayload());
  }

  window.openMapReloadTool = function openMapReloadTool() {
    ensureLazySetup("mapReload", setupMapReloadControls);
    showToolsPanel("map-reload-panel");
    mapReloadInfo = null;
    mapReloadBgImage = null;
    mapReloadPreview = null;
    mapReloadBusy = false;
    mapReloadViewCell = null;
    mapReloadZoom = 1;
    mapReloadPan = { x: 0, y: 0 };
    mapReloadPanning = false;
    mapReloadPanStart = null;
    mapReloadWholeCells = new Set();
    mapReloadPartialChunks = new Set();
    document.getElementById("map-reload-loading")?.classList.remove("hidden");
    updateMapReloadButtons();
    drawMapReload();
    sendToCSharp("get_map_reload_info");
  };

  window.closeMapReloadTool = function closeMapReloadTool() {
    mapReloadBgImage = null;
    sendToCSharp("release_map_reload_cache");
    hideToolsPanels();
  };

  function handleCSharpMapReloadInfo(message) {
    renderMapReloadInfo(message.payload || {});
    return;
  }

  function handleCSharpMapReloadPreview(message) {
    const payload = message.payload || {};
    mapReloadPreview = payload;
    const preview = document.getElementById("map-reload-preview");
    if (preview) {
      if (!payload.success) {
        preview.textContent = payload.message || tr("mapReload.previewEmpty");
      } else if (payload.needsSelection) {
        preview.textContent = tr("mapReload.exceptNeedsSelection");
      } else if (!payload.canApply) {
        preview.textContent = payload.files > 0 ? (mapReloadInfo?.serverRunning && mapReloadInfo?.rconConfigured === false ? tr("mapReload.rconRequired") : tr("mapReload.previewEmpty")) : tr("mapReload.previewEmpty");
      } else {
        preview.textContent = fillTemplate("mapReload.preview", {
          files: Number(payload.files || 0).toLocaleString(statsLocale()),
          size: payload.sizeLabel || "0 B",
          chunks: Number(payload.chunks || 0).toLocaleString(statsLocale()),
          iso: Number(payload.isoregions || 0).toLocaleString(statsLocale()),
          cellFiles: Number(payload.cellFiles || 0).toLocaleString(statsLocale()),
          vehicles: Number(payload.vehicles || 0).toLocaleString(statsLocale())
        });
      }
    }
    updateMapReloadButtons();
    return;
  }

  function handleCSharpMapReloadResult(message) {
    const payload = message.payload || {};
    setBackupProgressModal(false, 0, "", 0, 0);
    const cancelBtn = document.getElementById("backup-progress-cancel");
    if (cancelBtn) {
      cancelBtn.disabled = false;
      cancelBtn.textContent = tr("backup.cancel");
    }
    mapReloadBusy = false;
    showToast(payload.message || (payload.success ? tr("mapReload.doneShort") : tr("mapReload.failedShort")), Boolean(payload.success), 10000);
    if (payload.success) sendToCSharp("list_backups");
    sendToCSharp("get_map_reload_info");
    updateMapReloadButtons();
    return;
  }

  function handleCSharpMapReloadBackupDeleted(message) {
    const payload = message.payload || {};
    showToast(payload.message || (payload.success ? tr("mapReload.backupDeletedShort") : tr("mapReload.backupDeleteFailedShort")), Boolean(payload.success), 8000);
    sendToCSharp("get_map_reload_info");
    return;
  }

  let broadcastSlotsState = [];
  const broadcastExpandedSlots = new Set();

  function emptyBroadcastSlot() {
    return {
      message: "",
      mode: "oneTime",
      scheduledTime: "",
      intervalValue: 1,
      intervalUnit: "hours",
      enabled: false,
      nextLabel: ""
    };
  }

  function ensureBroadcastSlots(list) {
    const slots = Array.isArray(list) ? list.slice(0, 5) : [];
    while (slots.length < 5) {
      slots.push(emptyBroadcastSlot());
    }
    return slots;
  }

  function toDatetimeLocalValue(value) {
    if (!value) {
      return "";
    }
    // Accept ISO or already-local "YYYY-MM-DDTHH:mm"
    const d = new Date(value);
    if (Number.isNaN(d.getTime())) {
      return String(value).slice(0, 16);
    }
    const pad = (n) => String(n).padStart(2, "0");
    return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}T${pad(d.getHours())}:${pad(d.getMinutes())}`;
  }

  function summarizeBroadcastMessage(text) {
    const clean = String(text || "").replace(/\s+/g, " ").trim();
    if (!clean) {
      return tr("broadcast.emptyPreview");
    }
    return clean.length > 40 ? `${clean.slice(0, 40)}…` : clean;
  }

  function updateBroadcastSlotSummary(card) {
    if (!card) return;
    const preview = card.querySelector(".broadcast-summary-preview");
    const meta = card.querySelector(".broadcast-summary-meta");
    const message = card.querySelector(".broadcast-message")?.value || "";
    const enabled = Boolean(card.querySelector(".broadcast-enabled")?.checked);
    const nextEl = card.querySelector(".broadcast-next");
    const nextText = (nextEl?.textContent || "").trim();
    if (preview) {
      preview.textContent = summarizeBroadcastMessage(message);
    }
    if (meta) {
      const parts = [enabled ? tr("broadcast.enabledOn") : tr("broadcast.enabledOff")];
      if (enabled && nextText) {
        parts.push(nextText);
      }
      meta.textContent = parts.join(" · ");
    }
  }

  function setBroadcastSlotExpanded(card, expanded) {
    if (!card) return;
    const index = Number(card.dataset.broadcastSlot);
    card.classList.toggle("is-expanded", expanded);
    card.classList.toggle("is-collapsed", !expanded);
    const chevron = card.querySelector(".broadcast-chevron");
    if (chevron) {
      chevron.textContent = expanded ? "▼" : "▶";
    }
    if (Number.isInteger(index)) {
      if (expanded) {
        broadcastExpandedSlots.add(index);
      } else {
        broadcastExpandedSlots.delete(index);
      }
    }
  }

  function collectBroadcastSlotsFromDom() {
    const slots = [];
    for (let i = 0; i < 5; i++) {
      const root = document.querySelector(`[data-broadcast-slot="${i}"]`);
      if (!root) {
        slots.push(emptyBroadcastSlot());
        continue;
      }
      const mode = root.querySelector(".broadcast-mode")?.value || "oneTime";
      slots.push({
        message: root.querySelector(".broadcast-message")?.value || "",
        mode,
        scheduledTime: root.querySelector(".broadcast-scheduled")?.value || "",
        intervalValue: Number(root.querySelector(".broadcast-interval")?.value) || 1,
        intervalUnit: root.querySelector(".broadcast-unit")?.value || "hours",
        enabled: Boolean(root.querySelector(".broadcast-enabled")?.checked)
      });
    }
    return slots;
  }

  function renderBroadcastSlots(payload) {
    const container = document.getElementById("broadcast-slots");
    if (!container) {
      return;
    }

    broadcastSlotsState = ensureBroadcastSlots(payload?.broadcastMessages || payload || []);
    container.innerHTML = "";

    broadcastSlotsState.forEach((slot, index) => {
      const card = document.createElement("div");
      card.className = "broadcast-slot is-collapsed";
      card.dataset.broadcastSlot = String(index);
      const isRecurring = slot.mode === "recurring";
      const msg = document.createElement("textarea");
      msg.className = "broadcast-message";
      msg.rows = 2;
      msg.value = slot.message || "";

      card.innerHTML = `
        <button type="button" class="broadcast-slot-summary" aria-expanded="false">
          <span class="broadcast-chevron" aria-hidden="true">▶</span>
          <span class="broadcast-summary-main">
            <strong>${tr("broadcast.slot")} ${index + 1}</strong>
            <span class="broadcast-summary-preview muted"></span>
          </span>
          <span class="broadcast-summary-meta muted"></span>
        </button>
        <div class="broadcast-slot-body">
          <div class="broadcast-slot-header">
            <label class="checkbox-row">
              <input class="broadcast-enabled" type="checkbox" ${slot.enabled ? "checked" : ""} />
              <span>${tr("broadcast.enabled")}</span>
            </label>
            <button class="btn secondary btn-sm broadcast-send-now" type="button">${tr("broadcast.sendNow")}</button>
          </div>
          <label class="form-field form-field-full">
            <span>${tr("broadcast.message")}</span>
            <div class="broadcast-message-mount"></div>
          </label>
          <div class="form-grid">
            <label class="form-field">
              <span>${tr("broadcast.mode")}</span>
              <select class="broadcast-mode">
                <option value="oneTime"${!isRecurring ? " selected" : ""}>${tr("broadcast.oneTime")}</option>
                <option value="recurring"${isRecurring ? " selected" : ""}>${tr("broadcast.recurring")}</option>
              </select>
            </label>
            <label class="form-field broadcast-onetime-fields${isRecurring ? " hidden" : ""}">
              <span>${tr("broadcast.scheduledTime")}</span>
              <input class="broadcast-scheduled" type="datetime-local" value="${toDatetimeLocalValue(slot.scheduledTime || slot.nextSendAt)}" />
            </label>
            <div class="broadcast-recurring-fields form-field${isRecurring ? "" : " hidden"}" style="display:flex;gap:8px;align-items:flex-end;">
              <label class="form-field" style="flex:1;margin:0">
                <span>${tr("broadcast.every")}</span>
                <input class="broadcast-interval" type="number" min="1" value="${Number(slot.intervalValue) || 1}" />
              </label>
              <label class="form-field" style="flex:1;margin:0">
                <span>${tr("broadcast.unit")}</span>
                <select class="broadcast-unit">
                  <option value="minutes"${slot.intervalUnit === "minutes" ? " selected" : ""}>${tr("broadcast.minutes")}</option>
                  <option value="hours"${slot.intervalUnit !== "minutes" ? " selected" : ""}>${tr("broadcast.hours")}</option>
                </select>
              </label>
            </div>
          </div>
          <div class="muted broadcast-next"></div>
        </div>
      `;
      card.querySelector(".broadcast-message-mount")?.replaceWith(msg);
      const nextEl = card.querySelector(".broadcast-next");
      if (nextEl && slot.enabled && slot.nextLabel) {
        nextEl.textContent = slot.nextLabel;
      }

      const modeSelect = card.querySelector(".broadcast-mode");
      const oneTime = card.querySelector(".broadcast-onetime-fields");
      const recurring = card.querySelector(".broadcast-recurring-fields");
      modeSelect?.addEventListener("change", () => {
        const recurringMode = modeSelect.value === "recurring";
        oneTime?.classList.toggle("hidden", recurringMode);
        recurring?.classList.toggle("hidden", !recurringMode);
      });

      msg.addEventListener("input", () => updateBroadcastSlotSummary(card));
      card.querySelector(".broadcast-enabled")?.addEventListener("change", () => updateBroadcastSlotSummary(card));

      const summaryBtn = card.querySelector(".broadcast-slot-summary");
      summaryBtn?.addEventListener("click", () => {
        const expand = !card.classList.contains("is-expanded");
        setBroadcastSlotExpanded(card, expand);
        summaryBtn.setAttribute("aria-expanded", expand ? "true" : "false");
      });

      card.querySelector(".broadcast-send-now")?.addEventListener("click", (event) => {
        event.preventDefault();
        event.stopPropagation();
        const messageText = (card.querySelector(".broadcast-message")?.value || "").trim();
        if (!messageText) {
          showToast(tr("broadcast.sendNowEmpty"), false);
          return;
        }
        sendToCSharp("send_broadcast_now", { index, message: messageText });
      });

      updateBroadcastSlotSummary(card);
      setBroadcastSlotExpanded(card, broadcastExpandedSlots.has(index));
      if (summaryBtn) {
        summaryBtn.setAttribute("aria-expanded", broadcastExpandedSlots.has(index) ? "true" : "false");
      }

      container.appendChild(card);
    });
  }

  function setupBroadcastControls() {
    document.getElementById("broadcast-save-btn")?.addEventListener("click", () => {
      const broadcastMessages = collectBroadcastSlotsFromDom();
      sendToCSharp("save_broadcast_messages", { broadcastMessages });
      showToast(tr("broadcast.saved"), true);
    });
  }

  window.openBroadcastTool = function openBroadcastTool() {
    showToolsPanel("broadcast-panel");
    sendToCSharp("get_broadcast_messages");
  };

  window.closeBroadcastTool = function closeBroadcastTool() {
    hideToolsPanels();
  };

  window.openCommandsTool = function openCommandsTool() {
    ensureLazySetup("commands", setupCommandControls);
    showToolsPanel("commands-panel");
    sendToCSharp("get_scheduled_commands");
  };

  window.closeCommandsTool = function closeCommandsTool() {
    hideToolsPanels();
  };

  window.openPlayersTool = function openPlayersTool() {
    ensureLazySetup("playersDiscord", setupPlayersAndDiscordControls);
    showToolsPanel("players-panel");
    sendToCSharp("get_player_history");
    sendToCSharp("get_player_list");
    sendToCSharp("get_whitelist");
  };

  window.closePlayersTool = function closePlayersTool() {
    hideToolsPanels();
  };

  window.openDiscordTool = function openDiscordTool() {
    ensureLazySetup("playersDiscord", setupPlayersAndDiscordControls);
    showToolsPanel("discord-panel");
    requestSettings();
  };

  window.closeDiscordTool = function closeDiscordTool() {
    hideToolsPanels();
  };

  let adminCommandsData = [];
  let adminCommandsLoading = false;

  function showAdminCommandsLoadFailed(detail) {
    const list = document.getElementById("admin-cmd-list");
    if (list) {
      list.innerHTML = `<p class="muted">${tr("adminCmd.loadFailed")}${detail ? ` (${escapeHtml(detail)})` : ""}</p>`;
    }
  }

  function loadAdminCommands() {
    if (adminCommandsData.length) {
      renderAdminCommands();
      return;
    }
    if (adminCommandsLoading) return;
    adminCommandsLoading = true;
    const list = document.getElementById("admin-cmd-list");
    if (list && !list.children.length) {
      list.innerHTML = `<p class="muted">${tr("adminCmd.loading")}</p>`;
    }
    // file:// fetch is blocked in WebView2 — load via the C# bridge instead.
    sendToCSharp("get_admin_commands");
  }

  function applyAdminCommandsData(payload) {
    adminCommandsLoading = false;
    if (!payload || payload.success === false) {
      showAdminCommandsLoadFailed(payload?.message || "");
      return;
    }
    try {
      const json = typeof payload.json === "string"
        ? JSON.parse(payload.json)
        : payload.data;
      adminCommandsData = (json && json.commands) || [];
      if (!adminCommandsData.length) {
        showAdminCommandsLoadFailed(tr("adminCmd.emptyList"));
        return;
      }
      renderAdminCommands();
    } catch (err) {
      showAdminCommandsLoadFailed(err?.message || tr("adminCmd.parseError"));
    }
  }

  async function copyAdminCommandText(text) {
    try {
      if (navigator.clipboard && navigator.clipboard.writeText) {
        await navigator.clipboard.writeText(text);
        return true;
      }
    } catch {
      // fall through to textarea fallback (common under file://)
    }
    try {
      const ta = document.createElement("textarea");
      ta.value = text;
      ta.setAttribute("readonly", "");
      ta.style.position = "fixed";
      ta.style.left = "-9999px";
      document.body.appendChild(ta);
      ta.select();
      const ok = document.execCommand("copy");
      document.body.removeChild(ta);
      return ok;
    } catch {
      return false;
    }
  }

  function renderAdminCommands() {
    const list = document.getElementById("admin-cmd-list");
    const countEl = document.getElementById("admin-cmd-count");
    if (!list) return;

    const q = (document.getElementById("admin-cmd-search")?.value || "").trim().toLowerCase();
    const cat = document.getElementById("admin-cmd-category")?.value || "All";

    const filtered = adminCommandsData.filter((cmd) => {
      if (cat !== "All" && cmd.category !== cat) return false;
      if (!q) return true;
      const hay = [
        cmd.name,
        cmd.description,
        cmd.syntax,
        cmd.category,
        ...(cmd.keywords || [])
      ].join(" ").toLowerCase();
      return hay.includes(q);
    });

    if (countEl) {
      countEl.textContent = `${filtered.length} / ${adminCommandsData.length} ${tr("adminCmd.commands")}`;
    }

    list.innerHTML = "";
    filtered.forEach((cmd) => {
      const card = document.createElement("div");
      card.className = "admin-cmd-card";
      card.innerHTML = `
        <div class="admin-cmd-header">
          <strong>/${escapeHtml(cmd.name)}</strong>
          <span class="admin-cmd-tag">${escapeHtml(cmd.category)}</span>
        </div>
        <p class="muted" style="margin:8px 0">${escapeHtml(cmd.description || "")}</p>
        <div class="admin-cmd-syntax">
          <code>${escapeHtml(cmd.syntax || "")}</code>
          <button class="btn secondary btn-sm admin-cmd-copy" type="button">${tr("adminCmd.copy")}</button>
        </div>
        ${cmd.uncertain ? `<div class="muted" style="margin-top:6px">${tr("adminCmd.uncertain")}</div>` : ""}
      `;
      card.querySelector(".admin-cmd-copy")?.addEventListener("click", async () => {
        const ok = await copyAdminCommandText(cmd.syntax || cmd.name);
        showToast(ok ? tr("adminCmd.copied") : tr("adminCmd.copyFailed"), ok);
      });
      list.appendChild(card);
    });

    if (!filtered.length) {
      list.innerHTML = `<p class="muted">${tr("adminCmd.none")}</p>`;
    }
  }

  function setupAdminCommandsControls() {
    document.getElementById("admin-cmd-search")?.addEventListener("input", renderAdminCommands);
    document.getElementById("admin-cmd-category")?.addEventListener("change", renderAdminCommands);
  }

  window.openAdminCommandsTool = function openAdminCommandsTool() {
    ensureLazySetup("adminCommands", setupAdminCommandsControls);
    showToolsPanel("admin-commands-panel");
    loadAdminCommands();
  };

  window.closeAdminCommandsTool = function closeAdminCommandsTool() {
    hideToolsPanels();
  };

  window.runAdminCommandsSelfTest = function runAdminCommandsSelfTest() {
    return new Promise((resolve) => {
      const started = Date.now();
      const finish = (result) => resolve(result);
      adminCommandsData = [];
      adminCommandsLoading = false;

      const prev = window.handleCSharpMessage;
      const timer = setTimeout(() => {
        window.handleCSharpMessage = prev;
        finish({ ok: false, error: "timeout waiting for admin_commands_data" });
      }, 10000);

      window.handleCSharpMessage = function (message) {
        prev(message);
        if (message?.type !== "admin_commands_data") return;
        clearTimeout(timer);
        window.handleCSharpMessage = prev;
        setTimeout(async () => {
          try {
            if (!adminCommandsData.length) {
              finish({
                ok: false,
                error: "no commands loaded",
                message: message.payload?.message || ""
              });
              return;
            }

            const match = (q, cat) => {
              const query = (q || "").trim().toLowerCase();
              return adminCommandsData.filter((cmd) => {
                if (cat !== "All" && cmd.category !== cat) return false;
                if (!query) return true;
                const hay = [
                  cmd.name,
                  cmd.description,
                  cmd.syntax,
                  cmd.category,
                  ...(cmd.keywords || [])
                ].join(" ").toLowerCase();
                return hay.includes(query);
              }).length;
            };

            openAdminCommandsTool();
            const search = document.getElementById("admin-cmd-search");
            const category = document.getElementById("admin-cmd-category");
            if (search) {
              search.value = "regen";
              search.dispatchEvent(new Event("input"));
            }
            const deRegenVisible = document.querySelectorAll(".admin-cmd-card").length;

            if (search) {
              search.value = "kick";
              search.dispatchEvent(new Event("input"));
            }
            const enKickVisible = document.querySelectorAll(".admin-cmd-card").length;

            if (category && search) {
              search.value = "";
              category.value = "World & Weather";
              category.dispatchEvent(new Event("change"));
            }
            const weatherVisible = document.querySelectorAll(".admin-cmd-card").length;

            const copyOk = await copyAdminCommandText("players");
            const deRegen = match("regen", "All");
            const enKick = match("kick", "All");
            const weather = match("", "World & Weather");

            finish({
              ok: adminCommandsData.length > 0
                && deRegen > 0
                && enKick > 0
                && weather > 0
                && deRegenVisible > 0
                && enKickVisible > 0
                && weatherVisible > 0
                && copyOk,
              total: adminCommandsData.length,
              deRegen,
              enKick,
              weather,
              deRegenVisible,
              enKickVisible,
              weatherVisible,
              copyOk,
              ms: Date.now() - started
            });
          } catch (err) {
            finish({ ok: false, error: String(err && err.message ? err.message : err) });
          }
        }, 50);
      };

      sendToCSharp("get_admin_commands");
    });
  };

  function renderLogFileList(payload) {
    const list = document.getElementById("log-file-list");
    const paths = document.getElementById("log-viewer-paths");
    if (paths) {
      const z = payload?.zomboidLogsPath || "–";
      const s = payload?.serverLogsPath || "–";
      paths.textContent = `${tr("logViewer.zomboidPath")}: ${z}  |  ${tr("logViewer.serverPath")}: ${s}`;
    }
    if (!list) return;
    const files = payload?.files || [];
    if (!files.length) {
      list.innerHTML = `<p class="muted">${tr("logViewer.empty")}</p>`;
      return;
    }
    list.innerHTML = "";
    files.forEach((f) => {
      const row = document.createElement("button");
      row.type = "button";
      row.className = "log-file-item";
      if (logAnalyzer.path && f.path === logAnalyzer.path) row.classList.add("active");
      row.innerHTML = `
        <strong>${escapeHtml(f.name || "")}</strong>
        <div class="muted">${escapeHtml(f.source || "")} · ${escapeHtml(f.sizeLabel || "")}</div>
        <div class="muted">${escapeHtml(f.lastWrite || "")}</div>`;
      row.addEventListener("click", () => {
        list.querySelectorAll(".log-file-item").forEach((el) => el.classList.remove("active"));
        row.classList.add("active");
        setLogLoading(true, 0);
        sendToCSharp("analyze_log", { path: f.path });
      });
      list.appendChild(row);
    });
  }

  const LOG_PAGE_SIZE = 150;
  const logAnalyzer = {
    path: "",
    level: "",
    category: "",
    search: "",
    sortBy: "timestamp",
    sortDir: "asc",
    offset: 0,
    total: 0,
    rows: [],
    selectedIndex: -1,
    searchTimer: 0,
    menuRow: null
  };

  function setLogLoading(show, percent) {
    const el = document.getElementById("log-loading");
    const text = document.getElementById("log-loading-text");
    const bar = document.getElementById("log-progress-bar");
    if (!el) return;
    el.classList.toggle("hidden", !show);
    if (text) {
      const pct = typeof percent === "number" ? ` ${percent}%` : "";
      text.textContent = tr("logViewer.loading") + pct;
    }
    if (bar) {
      bar.classList.toggle("indeterminate", !(percent > 0 && percent < 100));
      if (percent > 0 && percent < 100) {
        bar.style.width = `${percent}%`;
      } else {
        bar.style.width = "";
      }
    }
  }

  function queryLogEntries() {
    sendToCSharp("query_log_entries", {
      level: logAnalyzer.level,
      category: logAnalyzer.category,
      search: logAnalyzer.search,
      sortBy: logAnalyzer.sortBy,
      sortDir: logAnalyzer.sortDir,
      offset: logAnalyzer.offset,
      limit: LOG_PAGE_SIZE
    });
  }

  function highlightSearch(text, needle) {
    const raw = String(text ?? "");
    if (!needle) return escapeHtml(raw);
    const lower = raw.toLowerCase();
    const q = needle.toLowerCase();
    let out = "";
    let i = 0;
    while (i < raw.length) {
      const hit = lower.indexOf(q, i);
      if (hit < 0) {
        out += escapeHtml(raw.slice(i));
        break;
      }
      out += escapeHtml(raw.slice(i, hit));
      out += `<mark class="log-search-hit">${escapeHtml(raw.slice(hit, hit + needle.length))}</mark>`;
      i = hit + needle.length;
    }
    return out;
  }

  function renderLogTable(page) {
    const body = document.getElementById("log-table-body");
    const pager = document.getElementById("log-pager");
    if (!body) return;
    const rows = page?.rows || [];
    logAnalyzer.rows = rows;
    logAnalyzer.total = page?.total || 0;
    logAnalyzer.offset = page?.offset || 0;

    if (!rows.length) {
      body.innerHTML = `<tr><td colspan="4" class="muted">${tr("logViewer.noRows")}</td></tr>`;
    } else {
      body.innerHTML = rows.map((row) => {
        const level = (row.level || "").toUpperCase();
        const cls = [
          level === "ERROR" ? "log-row-error" : "",
          level === "WARN" ? "log-row-warn" : "",
          row.index === logAnalyzer.selectedIndex ? "selected" : ""
        ].filter(Boolean).join(" ");
        return `<tr class="${cls}" data-index="${row.index}">
          <td>${escapeHtml(row.timestamp || "")}</td>
          <td>${escapeHtml(row.level || "")}</td>
          <td>${escapeHtml(row.category || "")}</td>
          <td>${highlightSearch(row.preview || row.message || "", logAnalyzer.search)}</td>
        </tr>`;
      }).join("");
    }

    const from = logAnalyzer.total === 0 ? 0 : logAnalyzer.offset + 1;
    const to = Math.min(logAnalyzer.offset + rows.length, logAnalyzer.total);
    const canPrev = logAnalyzer.offset > 0;
    const canNext = logAnalyzer.offset + LOG_PAGE_SIZE < logAnalyzer.total;
    if (pager) {
      pager.innerHTML = `
        <span>${fillTemplate("logViewer.page", { from, to, total: logAnalyzer.total })}</span>
        <div class="log-pager-buttons">
          <button type="button" class="btn secondary btn-sm" id="log-page-prev" ${canPrev ? "" : "disabled"}>${tr("logViewer.prev")}</button>
          <button type="button" class="btn secondary btn-sm" id="log-page-next" ${canNext ? "" : "disabled"}>${tr("logViewer.next")}</button>
        </div>`;
      document.getElementById("log-page-prev")?.addEventListener("click", () => {
        logAnalyzer.offset = Math.max(0, logAnalyzer.offset - LOG_PAGE_SIZE);
        queryLogEntries();
      });
      document.getElementById("log-page-next")?.addEventListener("click", () => {
        logAnalyzer.offset += LOG_PAGE_SIZE;
        queryLogEntries();
      });
    }

    document.querySelectorAll("#log-table th[data-sort]").forEach((th) => {
      th.classList.toggle("sort-asc", th.dataset.sort === logAnalyzer.sortBy && logAnalyzer.sortDir === "asc");
      th.classList.toggle("sort-desc", th.dataset.sort === logAnalyzer.sortBy && logAnalyzer.sortDir === "desc");
    });
  }

  function applyLogAnalyzeReady(payload) {
    setLogLoading(false);
    const meta = document.getElementById("log-content-meta");
    const sysBtn = document.getElementById("log-system-btn");
    const modBtn = document.getElementById("log-mod-btn");
    if (!payload?.success) {
      if (meta) meta.textContent = payload?.message || tr("logViewer.readFailed");
      if (sysBtn) sysBtn.disabled = true;
      if (modBtn) modBtn.disabled = true;
      renderLogTable({ rows: [], total: 0, offset: 0 });
      return;
    }

    logAnalyzer.path = payload.path || "";
    logAnalyzer.offset = 0;
    logAnalyzer.selectedIndex = -1;
    if (sysBtn) sysBtn.disabled = false;
    if (modBtn) modBtn.disabled = false;

    const catSel = document.getElementById("log-category-filter");
    if (catSel) {
      const current = logAnalyzer.category;
      const cats = payload.categories || [];
      catSel.innerHTML = `<option value="">${tr("logViewer.filterAll")}</option>`
        + cats.map((c) => `<option value="${escapeHtml(c)}">${escapeHtml(c)}</option>`).join("");
      if (current && cats.includes(current)) {
        catSel.value = current;
      } else {
        logAnalyzer.category = "";
        catSel.value = "";
      }
    }

    if (meta) {
      const counts = fillTemplate("logViewer.counts", {
        total: payload.entryCount ?? 0,
        errors: payload.errorCount ?? 0,
        warns: payload.warnCount ?? 0
      });
      const trunc = payload.truncated
        ? ` · ${payload.truncationNote || tr("logViewer.truncated")}`
        : "";
      meta.textContent = `${payload.fileName || payload.path || ""} · ${payload.sizeLabel || ""} · ${counts}${trunc}`;
    }

    const list = document.getElementById("log-file-list");
    list?.querySelectorAll(".log-file-item").forEach((el) => {
      const name = el.querySelector("strong")?.textContent || "";
      el.classList.toggle("active", name === payload.fileName);
    });

    const ctx = document.getElementById("log-context-view");
    if (ctx) ctx.textContent = "";
    queryLogEntries();
  }

  function renderLogContext(payload) {
    const view = document.getElementById("log-context-view");
    if (!view) return;
    if (!payload?.success) {
      view.textContent = payload?.message || "";
      return;
    }
    const lines = payload.lines || [];
    view.innerHTML = lines.map((line) => {
      const cls = [
        "log-context-line",
        line.inEntry ? "in-entry" : "",
        line.selected ? "selected" : ""
      ].filter(Boolean).join(" ");
      const num = String(line.number ?? "").padStart(5, " ");
      return `<div class="${cls}">${escapeHtml(num)}  ${escapeHtml(line.text || "")}</div>`;
    }).join("");
    const selected = view.querySelector(".selected");
    selected?.scrollIntoView({ block: "center" });
  }

  function hideLogRowMenu() {
    document.getElementById("log-row-menu")?.classList.add("hidden");
    logAnalyzer.menuRow = null;
  }

  async function copyLogText(text) {
    try {
      if (navigator.clipboard && navigator.clipboard.writeText) {
        await navigator.clipboard.writeText(text);
        showToast(tr("logViewer.copied"), true);
        return;
      }
    } catch {
      // fallback
    }
    showToast(tr("logViewer.copyFailed"), false);
  }

  function renderLogSystemInfo(payload) {
    const body = document.getElementById("log-system-modal-body");
    const modal = document.getElementById("log-system-modal");
    if (!body || !modal) return;
    const specs = payload?.specs || [];
    if (!specs.length) {
      body.innerHTML = `<p class="muted">${escapeHtml(payload?.message || tr("logViewer.noSystem"))}</p>`;
    } else {
      body.innerHTML = specs.map((s) =>
        `<div class="log-info-row"><strong>${escapeHtml(s.label)}</strong><span>${escapeHtml(s.value)}</span></div>`
      ).join("");
    }
    modal.classList.remove("hidden");
  }

  function renderLogModInfo(payload) {
    const body = document.getElementById("log-mod-modal-body");
    const modal = document.getElementById("log-mod-modal");
    if (!body || !modal) return;
    const mods = payload?.mods || [];
    const overrides = payload?.overrides || [];
    if (!mods.length && !overrides.length) {
      body.innerHTML = `<p class="muted">${escapeHtml(payload?.message || tr("logViewer.noMods"))}</p>`;
    } else {
      let html = "";
      if (mods.length) {
        html += `<div class="log-info-section">${tr("logViewer.modsLoaded")} (${mods.length})</div>`;
        html += mods.map((m) => {
          const name = m.displayName && m.displayName !== m.id
            ? `${escapeHtml(m.displayName)} <span class="muted">(${escapeHtml(m.id)})</span>`
            : escapeHtml(m.id || m.displayName || "");
          const ws = m.workshopId
            ? ` <span class="muted">${tr("logViewer.workshop")} ${escapeHtml(m.workshopId)}</span>`
            : "";
          return `<div class="log-info-row"><strong>${name}</strong><span>${ws}</span></div>`;
        }).join("");
      }
      if (overrides.length) {
        html += `<div class="log-info-section">${tr("logViewer.overrides")} (${overrides.length})</div>`;
        html += overrides.map((o) => {
          const name = escapeHtml(o.displayName || o.modId || "");
          return `<div class="log-info-row"><strong>${name}</strong><span>${escapeHtml(o.path || "")}</span></div>`;
        }).join("");
      }
      body.innerHTML = html;
    }
    modal.classList.remove("hidden");
  }

  function wireLogAnalyzerUi() {
    document.getElementById("log-level-filters")?.addEventListener("click", (ev) => {
      const btn = ev.target.closest("[data-level]");
      if (!btn) return;
      logAnalyzer.level = btn.getAttribute("data-level") || "";
      logAnalyzer.offset = 0;
      document.querySelectorAll("#log-level-filters .log-filter-btn").forEach((el) => {
        el.classList.toggle("active", el === btn);
      });
      if (logAnalyzer.path) queryLogEntries();
    });

    document.getElementById("log-category-filter")?.addEventListener("change", (ev) => {
      logAnalyzer.category = ev.target.value || "";
      logAnalyzer.offset = 0;
      if (logAnalyzer.path) queryLogEntries();
    });

    document.getElementById("log-search-input")?.addEventListener("input", (ev) => {
      logAnalyzer.search = ev.target.value || "";
      logAnalyzer.offset = 0;
      clearTimeout(logAnalyzer.searchTimer);
      logAnalyzer.searchTimer = setTimeout(() => {
        if (logAnalyzer.path) queryLogEntries();
      }, 220);
    });

    document.getElementById("log-table")?.querySelector("thead")?.addEventListener("click", (ev) => {
      const th = ev.target.closest("th[data-sort]");
      if (!th) return;
      const key = th.dataset.sort;
      if (logAnalyzer.sortBy === key) {
        logAnalyzer.sortDir = logAnalyzer.sortDir === "asc" ? "desc" : "asc";
      } else {
        logAnalyzer.sortBy = key;
        logAnalyzer.sortDir = key === "timestamp" ? "asc" : "asc";
      }
      logAnalyzer.offset = 0;
      if (logAnalyzer.path) queryLogEntries();
    });

    document.getElementById("log-table-body")?.addEventListener("click", (ev) => {
      const tr = ev.target.closest("tr[data-index]");
      if (!tr) return;
      const index = Number(tr.dataset.index);
      logAnalyzer.selectedIndex = index;
      document.querySelectorAll("#log-table-body tr").forEach((row) => {
        row.classList.toggle("selected", row === tr);
      });
      sendToCSharp("get_log_context", { index });
    });

    document.getElementById("log-table-body")?.addEventListener("contextmenu", (ev) => {
      const tr = ev.target.closest("tr[data-index]");
      if (!tr) return;
      ev.preventDefault();
      const index = Number(tr.dataset.index);
      logAnalyzer.menuRow = logAnalyzer.rows.find((r) => r.index === index) || null;
      const menu = document.getElementById("log-row-menu");
      if (!menu || !logAnalyzer.menuRow) return;
      menu.classList.remove("hidden");
      const x = Math.min(ev.clientX, window.innerWidth - 220);
      const y = Math.min(ev.clientY, window.innerHeight - 90);
      menu.style.left = `${x}px`;
      menu.style.top = `${y}px`;
    });

    document.getElementById("log-row-menu")?.addEventListener("click", (ev) => {
      const btn = ev.target.closest("[data-copy]");
      if (!btn || !logAnalyzer.menuRow) return;
      const mode = btn.getAttribute("data-copy");
      const text = mode === "message" ? (logAnalyzer.menuRow.message || "") : (logAnalyzer.menuRow.raw || "");
      hideLogRowMenu();
      copyLogText(text);
    });

    document.addEventListener("click", (ev) => {
      if (!ev.target.closest("#log-row-menu")) hideLogRowMenu();
    });

    document.getElementById("log-system-btn")?.addEventListener("click", () => {
      sendToCSharp("get_log_system_info");
    });
    document.getElementById("log-mod-btn")?.addEventListener("click", () => {
      sendToCSharp("get_log_mod_info");
    });
    document.getElementById("log-system-modal-close")?.addEventListener("click", () => {
      document.getElementById("log-system-modal")?.classList.add("hidden");
    });
    document.getElementById("log-mod-modal-close")?.addEventListener("click", () => {
      document.getElementById("log-mod-modal")?.classList.add("hidden");
    });
    document.getElementById("log-system-modal")?.addEventListener("click", (ev) => {
      if (ev.target.id === "log-system-modal") ev.currentTarget.classList.add("hidden");
    });
    document.getElementById("log-mod-modal")?.addEventListener("click", (ev) => {
      if (ev.target.id === "log-mod-modal") ev.currentTarget.classList.add("hidden");
    });
  }

  function releaseLogAnalyzerSession() {
    const hadSession = Boolean(logAnalyzer.path) || (logAnalyzer.rows && logAnalyzer.rows.length > 0);
    logAnalyzer.path = "";
    logAnalyzer.rows = [];
    logAnalyzer.total = 0;
    logAnalyzer.offset = 0;
    logAnalyzer.selectedIndex = -1;
    logAnalyzer.menuRow = null;
    clearTimeout(logAnalyzer.searchTimer);

    const body = document.getElementById("log-table-body");
    if (body) body.innerHTML = "";
    const pager = document.getElementById("log-pager");
    if (pager) pager.innerHTML = "";
    const meta = document.getElementById("log-content-meta");
    if (meta) meta.textContent = "";
    const context = document.getElementById("log-context-view");
    if (context) context.textContent = "";
    setLogLoading(false);

    if (hadSession) {
      sendToCSharp("clear_log_session");
    }
  }

  window.openLogViewerTool = function openLogViewerTool() {
    ensureLazySetup("logAnalyzer", wireLogAnalyzerUi);
    showToolsPanel("log-viewer-panel");
    sendToCSharp("list_logs");
  };

  window.closeLogViewerTool = function closeLogViewerTool() {
    hideLogRowMenu();
    releaseLogAnalyzerSession();
    hideToolsPanels();
  };

  function openPlayersModal() {
    const modal = document.getElementById("players-modal");
    modal?.classList.remove("hidden");
    sendToCSharp("get_player_list");
  }

  let cachedPlayers = [];
  let playerListLoaded = false;
  let cachedWhitelistUsers = [];
  const ACCESS_LEVELS = ["admin", "moderator", "overseer", "gm", "observer", "none"];

  function escapeHtml(text) {
    return String(text ?? "")
      .replace(/&/g, "&amp;")
      .replace(/</g, "&lt;")
      .replace(/>/g, "&gt;")
      .replace(/"/g, "&quot;");
  }

  function sameName(a, b) {
    const left = String(a || "").trim().toLowerCase();
    return left !== "" && left === String(b || "").trim().toLowerCase();
  }

  function findWhitelistUser(name) {
    return cachedWhitelistUsers.find((u) => sameName(u.username, name)) || null;
  }

  /** Access level from the world DB, or null when the account is not known there. */
  function currentAccessLevel(name) {
    const user = findWhitelistUser(name);
    if (!user) return null;
    const level = String(user.accessLevel || "").trim().toLowerCase();
    return level === "" || level === "user" || level === "player" ? "none" : level;
  }

  function accessBadgeHtml(level) {
    if (!level || level === "none") return "";
    return `<span class="access-badge is-elevated" title="${escapeHtml(`${tr("whitelist.access")}: ${level}`)}">${escapeHtml(level)}</span>`;
  }

  function accessLevelLabel(level) {
    return level === "none" ? tr("players.levelNone") : level;
  }

  function lookupSteamId(name) {
    return cachedPlayers.find((p) => sameName(p.name, name))?.steamId
      || findWhitelistUser(name)?.steamId
      || "";
  }

  function playerActionMenuHtml(p) {
    const current = currentAccessLevel(p.name);
    const accessOptions = ACCESS_LEVELS.map((level) => {
      const isCurrent = current === level;
      const label = isCurrent
        ? `${accessLevelLabel(level)} (${tr("players.currentMark")})`
        : accessLevelLabel(level);
      return `<option value="access:${level}"${isCurrent ? " disabled" : ""}>${escapeHtml(label)}</option>`;
    }).join("");
    return `<select class="player-action-menu select-sm" aria-label="${escapeHtml(tr("players.actionsMenu"))}">
          <option value="">${tr("players.actionsMenu")}</option>
          <optgroup label="${escapeHtml(tr("players.groupModeration"))}">
            <option value="kick">${tr("players.kick")}</option>
            <option value="ban">${tr("players.ban")}</option>
            ${p.steamId ? `<option value="banid">${tr("players.banId")}</option>` : ""}
          </optgroup>
          <optgroup label="${escapeHtml(tr("players.level"))}">${accessOptions}</optgroup>
          <optgroup label="${escapeHtml(tr("players.groupCheats"))}">
            <option value="god_on">${tr("players.godOn")}</option>
            <option value="god_off">${tr("players.godOff")}</option>
            <option value="inv_on">${tr("players.invOn")}</option>
            <option value="inv_off">${tr("players.invOff")}</option>
          </optgroup>
          <optgroup label="${escapeHtml(tr("players.menuMore"))}">
            <option value="teleport_to">${tr("players.teleport")}…</option>
            <option value="additem">${tr("players.addItem")}…</option>
            <option value="addxp">${tr("players.addXp")}…</option>
          </optgroup>
        </select>`;
  }

  function renderPlayerRows(containerId, players, selectable) {
    const container = document.getElementById(containerId);
    if (!container) {
      return;
    }
    const filter = selectable
      ? (document.getElementById("pm-search")?.value || "").trim().toLowerCase()
      : "";
    const list = (players || []).filter((p) => {
      if (!filter) return true;
      const name = String(p.name || "").toLowerCase();
      const steam = String(p.steamId || "").toLowerCase();
      return name.includes(filter) || steam.includes(filter);
    });
    if (!list.length) {
      container.innerHTML = `<p class="muted">${tr("players.empty")}</p>`;
      return;
    }
    container.innerHTML = "";
    list.forEach((p) => {
      const row = document.createElement("div");
      row.className = selectable ? "player-row" : "player-row is-static";
      row.dataset.player = p.name || "";
      const details = p.steamId ? `Steam: ${escapeHtml(p.steamId)}` : escapeHtml(p.raw || "");
      row.innerHTML = `
        <div class="player-row-main">
          <strong>${escapeHtml(p.name || "–")}</strong>
          ${details ? `<div class="muted">${details}</div>` : ""}
        </div>
        <div class="player-row-side">
          ${accessBadgeHtml(currentAccessLevel(p.name))}
          ${selectable ? playerActionMenuHtml(p) : ""}
        </div>`;
      if (selectable) {
        row.addEventListener("click", (ev) => {
          if (ev.target.closest(".player-action-menu")) return;
          selectPlayer(p.name || "", p.steamId || "");
        });
        row.querySelector(".player-action-menu")?.addEventListener("change", (ev) => {
          const select = ev.target;
          const action = select.value;
          select.value = "";
          if (!action) return;
          runPlayerMenuAction(action, p);
        });
      }
      container.appendChild(row);
    });
    syncSelectedPlayer(false);
  }

  function renderWhitelist(payload) {
    const list = document.getElementById("whitelist-list");
    const meta = document.getElementById("whitelist-meta");
    const note = document.getElementById("whitelist-open-note");
    if (note) {
      note.classList.toggle("hidden", payload?.openJoin !== true);
    }
    if (meta) {
      const world = payload?.worldName || "–";
      const db = payload?.dbPath || "";
      const count = (payload?.users || []).length;
      meta.textContent = db
        ? `${world} · ${count} · ${db}`
        : (payload?.message || tr("whitelist.dbMissing"));
    }
    if (!list) return;
    if (payload?.success === false) {
      list.innerHTML = `<p class="muted">${escapeHtml(payload?.message || tr("whitelist.empty"))}</p>`;
      return;
    }
    const users = payload?.users || [];
    if (!users.length) {
      list.innerHTML = `<p class="muted">${escapeHtml(payload?.message && payload.message !== "OK" ? payload.message : tr("whitelist.empty"))}</p>`;
      return;
    }
    list.innerHTML = users.map((u) => {
      const bits = [];
      if (u.steamId) bits.push(`Steam: ${escapeHtml(u.steamId)}`);
      if (u.banned) bits.push(tr("whitelist.banned"));
      if (u.extra) bits.push(escapeHtml(u.extra));
      return `<div class="player-row" data-player="${escapeHtml(u.username || "")}" data-steamid="${escapeHtml(u.steamId || "")}">
        <div class="player-row-main">
          <strong>${escapeHtml(u.username || "")}</strong>
          <div class="muted">${bits.join(" · ") || "–"}</div>
        </div>
        <div class="player-row-side">
          ${accessBadgeHtml(currentAccessLevel(u.username))}
          <button type="button" class="btn secondary btn-sm" data-wl-remove="${escapeHtml(u.username || "")}">${tr("whitelist.remove")}</button>
        </div>
      </div>`;
    }).join("");
    syncSelectedPlayer(false);
  }

  /** Puts a player into the Actions card and highlights them in both lists. */
  function selectPlayer(name, steamId) {
    const input = document.getElementById("pm-player");
    // A reason typed for one player must not ride along with an action on the next one.
    if (input && !sameName(input.value, name)) {
      const reason = document.getElementById("pm-reason");
      if (reason) reason.value = "";
      setInputValue("pm-ban-duration", "0");
      showBanDurationHint();
    }
    if (input) input.value = name || "";
    const steam = document.getElementById("pm-steamid");
    if (steam) steam.value = steamId || lookupSteamId(name);
    syncSelectedPlayer(true);
  }

  function syncSelectedPlayer(updateLevelSelect) {
    const name = document.getElementById("pm-player")?.value?.trim() || "";
    document.querySelectorAll("#players-list .player-row, #whitelist-list .player-row").forEach((row) => {
      row.classList.toggle("is-selected", sameName(row.dataset.player, name));
    });
    const current = name ? currentAccessLevel(name) : null;
    const label = document.getElementById("pm-current-level");
    if (label) {
      label.textContent = !name
        ? ""
        : current
          ? tr("players.currentLevel").replaceAll("{level}", accessLevelLabel(current))
          : tr("players.levelUnknown");
    }
    const levelSelect = document.getElementById("pm-level");
    if (updateLevelSelect && levelSelect) {
      levelSelect.value = current && ACCESS_LEVELS.includes(current) ? current : "";
    }
  }

  function focusPlayerActionField(fieldId) {
    const card = document.getElementById("pm-actions-card");
    card?.scrollIntoView({ behavior: "smooth", block: "start" });
    const field = document.getElementById(fieldId);
    field?.focus();
    showToast(tr("players.completeBelow"), true);
  }

  let playerHistory = { players: [], punishments: [] };
  let historyView = "players";
  let historyOpenPlayer = "";
  let historySessions = [];
  const MAX_HISTORY_ROWS = 200;

  function handleCSharpPlayerHistory(message) {
    const payload = message.payload || {};
    if (payload.success === false) {
      showToast(payload.message || tr("common.failed"), false);
      return;
    }
    playerHistory = { players: payload.players || [], punishments: payload.punishments || [] };
    renderPlayerHistory();
  }

  function handleCSharpPlayerSessions(message) {
    if (!sameName(message.payload?.name, historyOpenPlayer)) {
      return;
    }
    historySessions = message.payload.sessions || [];
    renderPlayerHistory();
  }

  function formatDuration(minutes) {
    const hours = Math.floor(minutes / 60);
    const rest = `${minutes % 60} ${tr("history.minutes")}`;
    return hours ? `${hours} ${tr("history.hours")} ${rest}` : rest;
  }

  function renderPlayerHistory() {
    const list = document.getElementById("history-list");
    if (!list) {
      return;
    }
    document.querySelectorAll("[data-history-view]").forEach((button) => {
      button.setAttribute("aria-pressed", String(button.dataset.historyView === historyView));
    });
    const needle = (document.getElementById("history-search")?.value || "").trim().toLowerCase();
    const matches = (...values) => values.some((value) => String(value || "").toLowerCase().includes(needle));
    const showPlayers = historyView === "players";
    const rows = showPlayers
      ? playerHistory.players.filter((player) => matches(player.name, player.note))
      : playerHistory.punishments.filter((entry) => matches(entry.player, entry.steamId, entry.reason));

    // A new list must not throw away a note that is being written.
    const openNote = list.querySelector("textarea");
    const typedNote = openNote && openNote.value !== openNote.defaultValue
      ? { player: openNote.dataset.player, text: openNote.value }
      : null;
    list.replaceChildren(...rows.slice(0, MAX_HISTORY_ROWS)
      .map((row) => (showPlayers ? historyPlayerRow(row) : punishmentRow(row))));
    if (!rows.length) {
      list.innerHTML = `<p class="muted">${escapeHtml(tr(showPlayers ? "history.emptyPlayers" : "history.emptyPunishments"))}</p>`;
    }
    const note = list.querySelector("textarea");
    if (typedNote && note?.dataset.player === typedNote.player) {
      note.value = typedNote.text;
    }
  }

  function historyPlayerRow(player) {
    const open = sameName(player.name, historyOpenPlayer);
    const punishments = playerHistory.punishments.filter((entry) => sameName(entry.player, player.name));
    const facts = player.lastSeen
      ? [
          player.online ? "" : `${tr("history.lastSeen")}: ${formatDateTime(player.lastSeen)}`,
          `${tr("history.playtime")}: ${formatDuration(player.playMinutes)}`,
          `${tr("history.visits")}: ${player.sessions}`
        ]
      : [tr("history.never")];
    const entry = document.createElement("div");
    entry.className = "history-entry";
    entry.innerHTML = `
      <button type="button" class="player-row history-row" aria-expanded="${open}">
        <span class="player-row-main">
          <strong>${escapeHtml(player.name)}</strong>
          <span class="muted">${escapeHtml(facts.filter(Boolean).join(" · "))}</span>
          ${player.note && !open ? `<span class="history-note-preview">${escapeHtml(player.note)}</span>` : ""}
        </span>
        <span class="player-row-side">
          ${player.online ? `<span class="access-badge is-online">${escapeHtml(tr("history.online"))}</span>` : ""}
          ${punishments.length ? `<span class="access-badge is-punished">${escapeHtml(tr("history.tabPunishments"))}: ${punishments.length}</span>` : ""}
          ${svgIcon(open ? "chevron-up" : "chevron-down")}
        </span>
      </button>`;
    entry.querySelector(".history-row").addEventListener("click", () => {
      historyOpenPlayer = open ? "" : player.name;
      historySessions = [];
      renderPlayerHistory();
      if (!open) {
        selectPlayer(player.name, "");
        sendToCSharp("get_player_sessions", { name: player.name });
      }
    });
    if (open) {
      entry.append(historyPlayerDetails(player, punishments));
    }
    return entry;
  }

  function historyPlayerDetails(player, punishments) {
    const details = document.createElement("div");
    details.className = "history-details";
    details.innerHTML = `
      <div>
        ${player.firstSeen ? `<p class="muted">${escapeHtml(tr("history.firstSeen"))}: ${escapeHtml(formatDateTime(player.firstSeen))}</p>` : ""}
        ${historySessions.length ? `<h5>${escapeHtml(tr("history.sessions"))}</h5>
          <ul>${historySessions.map((session) => {
            const minutes = Math.round((new Date(session.end) - new Date(session.start)) / 60000);
            return `<li>${escapeHtml(formatDateTime(session.start))} <span class="muted">${escapeHtml(formatDuration(minutes))}</span></li>`;
          }).join("")}</ul>` : ""}
      </div>
      <div>
        <label class="form-field"><span>${escapeHtml(tr("history.note"))}</span><textarea rows="3" maxlength="2000"></textarea></label>
        <button type="button" class="btn btn-sm">${escapeHtml(tr("history.saveNote"))}</button>
      </div>`;
    const note = details.querySelector("textarea");
    note.defaultValue = player.note;
    note.dataset.player = player.name;
    details.querySelector("button").addEventListener("click", () => {
      sendToCSharp("save_player_note", { name: player.name, note: note.value });
    });
    details.append(...punishments.map(punishmentRow));
    return details;
  }

  function punishmentRow(entry) {
    const activeBan = (entry.kind === "ban" || entry.kind === "banid") && !entry.ended;
    const kinds = { warn: "history.kindWarn", kick: "history.kindKick", ban: "history.kindBan", banid: "history.kindBanid" };
    const state = entry.ended
      ? fillTemplate("history.ended", { time: formatDateTime(entry.ended) })
      : entry.expires
        ? fillTemplate("history.activeUntil", { time: formatDateTime(entry.expires) })
        : activeBan ? tr("players.permanent") : "";
    const row = document.createElement("div");
    row.className = "player-row is-static";
    row.innerHTML = `
      <div class="player-row-main">
        <strong>${escapeHtml(entry.player || entry.steamId)}</strong>
        <span class="access-badge${activeBan ? " is-punished" : ""}">${escapeHtml(tr(kinds[entry.kind] || entry.kind))}</span>
        <div>${escapeHtml(entry.reason || tr("history.noReason"))}</div>
        <div class="muted">${escapeHtml([formatDateTime(entry.time), state].filter(Boolean).join(" · "))}</div>
      </div>
      <div class="player-row-side">
        ${activeBan ? `<button type="button" class="btn secondary btn-sm">${escapeHtml(tr("history.lift"))}</button>` : ""}
      </div>`;
    row.querySelector("button")?.addEventListener("click", () => {
      sendToCSharp("player_action", {
        action: entry.kind === "banid" ? "unbanid" : "unban",
        player: entry.player,
        steamId: entry.steamId
      });
    });
    return row;
  }

  function handleCSharpPlayerNoteSaved(message) {
    if (message.payload?.success) {
      // The saved text is no longer an unsaved change that has to be kept.
      const note = document.querySelector("#history-list textarea");
      if (note) note.defaultValue = note.value;
    }
    showToast(message.payload?.message || "", Boolean(message.payload?.success));
  }

  function selectedBanMinutes() {
    return Number(document.getElementById("pm-ban-duration")?.value || 0);
  }

  function banQuestion() {
    const select = document.getElementById("pm-ban-duration");
    return selectedBanMinutes()
      ? fillTemplate("players.confirmBanFor", { duration: select.selectedOptions[0].textContent })
      : tr("players.confirmBan");
  }

  function showBanDurationHint() {
    document.getElementById("pm-ban-duration-hint")?.classList.toggle("hidden", !selectedBanMinutes());
  }

  function runPlayerMenuAction(action, player) {
    const name = player?.name || "";
    const steamId = player?.steamId || "";
    selectPlayer(name, steamId);

    const send = (act, extra = {}) => {
      sendToCSharp("player_action", {
        action: act,
        player: name,
        steamId,
        reason: document.getElementById("pm-reason")?.value?.trim() || "",
        banMinutes: selectedBanMinutes(),
        ...extra
      });
    };

    if (action.startsWith("access:")) {
      const level = action.slice("access:".length);
      if (!ACCESS_LEVELS.includes(level)) return;
      const levelSelect = document.getElementById("pm-level");
      if (levelSelect) levelSelect.value = level;
      send("setaccess", { level });
      return;
    }

    switch (action) {
      case "kick":
        if (confirm(tr("players.confirmKick"))) send("kick");
        return;
      case "ban":
        if (confirm(banQuestion())) send("ban");
        return;
      case "banid":
        if (!steamId) {
          showToast(tr("players.noSteamId"), false);
          return;
        }
        if (confirm(banQuestion())) send("banid");
        return;
      case "god_on":
        send("godmode", { flag: "-true" });
        return;
      case "god_off":
        send("godmode", { flag: "-false" });
        return;
      case "inv_on":
        send("invisible", { flag: "-true" });
        return;
      case "inv_off":
        send("invisible", { flag: "-false" });
        return;
      case "teleport_to":
        focusPlayerActionField("pm-target");
        return;
      case "additem":
        focusPlayerActionField("pm-item");
        return;
      case "addxp":
        focusPlayerActionField("pm-xp");
        return;
      default:
        return;
    }
  }

  function applyDiscordSettings(payload) {
    if (!payload) {
      return;
    }
    setInputValue("discord-webhook-url", payload.discordWebhookUrl || "");
    const enabled = document.getElementById("discord-notify-enabled");
    if (enabled) {
      enabled.checked = Boolean(payload.discordNotifyEnabled);
    }
    const status = document.getElementById("discord-status-enabled");
    if (status) {
      status.checked = Boolean(payload.discordStatusEnabled);
    }
    const selected = new Set((payload.discordCustomHours || []).map((h) => Number(h)));
    document.querySelectorAll("#discord-hours-grid .hour-tile").forEach((tile) => {
      tile.classList.toggle("selected", selected.has(Number(tile.dataset.hour)));
    });
    renderDiscordEventSlots(payload.discordEvents || []);
  }

  const discordExpandedEvents = new Set();

  function discordPreviewSample(eventKey) {
    const now = new Date();
    const pad = (n) => String(n).padStart(2, "0");
    const time = `${pad(now.getHours())}:${pad(now.getMinutes())}`;
    const date = `${now.getFullYear()}-${pad(now.getMonth() + 1)}-${pad(now.getDate())}`;
    const hour = pad(now.getHours());
    const modsSample = eventKey === "mods_updated" || eventKey === "server_restarted"
      ? "Example Mod A, Example Mod B"
      : "";
    return {
      time,
      date,
      datetime: now.toLocaleString(),
      hour,
      minutes: "5",
      player: "Alex",
      count: "3",
      mods: modsSample
    };
  }

  function applyDiscordPlaceholders(template, values) {
    let result = String(template || "");
    Object.keys(values).forEach((key) => {
      result = result.replaceAll(new RegExp(`\\{${key}\\}`, "gi"), values[key] ?? "");
    });
    return result.trim();
  }

  function summarizeDiscordTemplate(text) {
    const clean = String(text || "").replace(/\s+/g, " ").trim();
    if (!clean) return tr("discord.emptyPreview");
    return clean.length > 48 ? `${clean.slice(0, 48)}…` : clean;
  }

  function updateDiscordEventSummary(card) {
    if (!card) return;
    const preview = card.querySelector(".discord-summary-preview");
    const meta = card.querySelector(".discord-summary-meta");
    const live = card.querySelector(".discord-live-preview");
    const template = card.querySelector(".discord-event-template")?.value || "";
    const enabled = Boolean(card.querySelector(".discord-event-enabled")?.checked);
    const eventKey = card.dataset.eventKey || "";
    const rendered = applyDiscordPlaceholders(template, discordPreviewSample(eventKey));
    if (preview) preview.textContent = summarizeDiscordTemplate(rendered || template);
    if (meta) meta.textContent = enabled ? tr("discord.enabledOn") : tr("discord.enabledOff");
    if (live) live.textContent = rendered || tr("discord.emptyPreview");
  }

  function setDiscordEventExpanded(card, expanded) {
    if (!card) return;
    const key = card.dataset.eventKey || "";
    card.classList.toggle("is-expanded", expanded);
    card.classList.toggle("is-collapsed", !expanded);
    const chevron = card.querySelector(".broadcast-chevron");
    if (chevron) chevron.textContent = expanded ? "▼" : "▶";
    if (key) {
      if (expanded) discordExpandedEvents.add(key);
      else discordExpandedEvents.delete(key);
    }
  }

  function collectDiscordEventsFromDom() {
    return Array.from(document.querySelectorAll("#discord-events [data-event-key]")).map((root) => ({
      eventKey: root.dataset.eventKey || "",
      enabled: Boolean(root.querySelector(".discord-event-enabled")?.checked),
      template: root.querySelector(".discord-event-template")?.value || ""
    }));
  }

  function renderDiscordEventSlots(events) {
    const container = document.getElementById("discord-events");
    if (!container) return;
    const list = Array.isArray(events) ? events : [];
    container.innerHTML = "";

    list.forEach((evt) => {
      const card = document.createElement("div");
      card.className = "broadcast-slot discord-event-slot is-collapsed";
      card.dataset.eventKey = evt.eventKey || "";
      const title = evt.displayName || evt.eventKey || "Event";
      const help = evt.placeholderHelp || (evt.placeholders || []).map((p) => `{${p}}`).join(", ");

      const textarea = document.createElement("textarea");
      textarea.className = "discord-event-template";
      textarea.rows = 3;
      textarea.value = evt.template || evt.defaultTemplate || "";

      card.innerHTML = `
        <button type="button" class="broadcast-slot-summary" aria-expanded="false">
          <span class="broadcast-chevron" aria-hidden="true">▶</span>
          <span class="broadcast-summary-main">
            <strong>${escapeHtml(title)}</strong>
            <span class="discord-summary-preview muted"></span>
          </span>
          <span class="discord-summary-meta muted"></span>
        </button>
        <div class="broadcast-slot-body">
          <div class="broadcast-slot-header">
            <label class="checkbox-row">
              <input class="discord-event-enabled" type="checkbox" ${evt.enabled ? "checked" : ""} />
              <span>${tr("discord.eventEnabled")}</span>
            </label>
            <button class="btn secondary btn-sm discord-reset-template" type="button">${tr("discord.resetTemplate")}</button>
          </div>
          <label class="form-field form-field-full">
            <span>${tr("discord.template")}</span>
            <div class="discord-template-mount"></div>
          </label>
          <p class="muted discord-placeholder-help">${tr("discord.placeholders")}: ${escapeHtml(help)}</p>
          <div class="discord-preview-box">
            <div class="muted">${tr("discord.livePreview")}</div>
            <div class="discord-live-preview"></div>
          </div>
        </div>
      `;

      card.querySelector(".discord-template-mount")?.replaceWith(textarea);
      textarea.addEventListener("input", () => updateDiscordEventSummary(card));
      card.querySelector(".discord-event-enabled")?.addEventListener("change", () => updateDiscordEventSummary(card));
      card.querySelector(".discord-reset-template")?.addEventListener("click", (event) => {
        event.preventDefault();
        event.stopPropagation();
        textarea.value = evt.defaultTemplate || "";
        updateDiscordEventSummary(card);
      });

      const summaryBtn = card.querySelector(".broadcast-slot-summary");
      summaryBtn?.addEventListener("click", () => {
        const expand = !card.classList.contains("is-expanded");
        setDiscordEventExpanded(card, expand);
        summaryBtn.setAttribute("aria-expanded", expand ? "true" : "false");
      });

      updateDiscordEventSummary(card);
      const shouldExpand = discordExpandedEvents.has(evt.eventKey);
      setDiscordEventExpanded(card, shouldExpand);
      if (summaryBtn) summaryBtn.setAttribute("aria-expanded", shouldExpand ? "true" : "false");
      container.appendChild(card);
    });
  }

  function setupPlayersAndDiscordControls() {
    document.querySelectorAll("#discord-hours-grid .hour-tile").forEach((tile) => {
      tile.addEventListener("click", () => tile.classList.toggle("selected"));
    });

    const fieldValue = (id) => document.getElementById(id)?.value?.trim() || "";
    const PLAYER_ACTIONS = new Set(["warn", "kick", "ban", "unban", "setaccess", "godmode", "invisible", "teleport_to", "additem", "addxp"]);
    const STEAM_ID_ACTIONS = new Set(["banid", "unbanid"]);

    const sendAction = (action, extra = {}) => {
      const payload = {
        action,
        player: fieldValue("pm-player"),
        reason: fieldValue("pm-reason"),
        banMinutes: selectedBanMinutes(),
        level: document.getElementById("pm-level")?.value || "",
        steamId: fieldValue("pm-steamid"),
        targetPlayer: fieldValue("pm-target"),
        itemId: fieldValue("pm-item"),
        quantity: document.getElementById("pm-qty")?.value || "1",
        skill: document.getElementById("pm-skill")?.value || "",
        xpAmount: document.getElementById("pm-xp")?.value || "",
        ...extra
      };
      if (PLAYER_ACTIONS.has(action) && !payload.player) {
        showToast(tr("players.selectFirst"), false);
        document.getElementById("pm-player")?.focus();
        return false;
      }
      if (STEAM_ID_ACTIONS.has(action) && !payload.steamId) {
        showToast(tr("players.noSteamId"), false);
        document.getElementById("pm-steamid")?.focus();
        return false;
      }
      if (action === "warn" && !payload.reason) {
        showToast(tr("players.warnNeedsReason"), false);
        document.getElementById("pm-reason")?.focus();
        return false;
      }
      if (action === "setaccess" && !payload.level) {
        showToast(tr("players.chooseLevelFirst"), false);
        document.getElementById("pm-level")?.focus();
        return false;
      }
      sendToCSharp("player_action", payload);
      return true;
    };

    document.getElementById("pm-search")?.addEventListener("input", () => {
      renderPlayerRows("players-list", cachedPlayers, true);
    });

    document.getElementById("pm-player")?.addEventListener("input", () => {
      const steam = document.getElementById("pm-steamid");
      if (steam) steam.value = lookupSteamId(fieldValue("pm-player"));
      // Typing keeps the level the user picked; only a click on a player preselects their current level.
      syncSelectedPlayer(false);
    });

    // Ask for confirmation only when the action can actually be sent; otherwise sendAction explains what is missing.
    const confirmThenSend = (action, question, ...requiredFieldIds) => {
      if (requiredFieldIds.every(fieldValue) && !confirm(question)) return;
      sendAction(action);
    };

    document.getElementById("pm-warn")?.addEventListener("click", () => confirmThenSend("warn", tr("players.confirmWarn"), "pm-player", "pm-reason"));
    document.getElementById("pm-kick")?.addEventListener("click", () => confirmThenSend("kick", tr("players.confirmKick"), "pm-player"));
    document.getElementById("pm-ban")?.addEventListener("click", () => confirmThenSend("ban", banQuestion(), "pm-player"));
    document.getElementById("pm-banid")?.addEventListener("click", () => confirmThenSend("banid", banQuestion(), "pm-steamid"));
    document.getElementById("pm-ban-duration")?.addEventListener("change", showBanDurationHint);
    document.getElementById("history-search")?.addEventListener("input", renderPlayerHistory);
    document.querySelectorAll("[data-history-view]").forEach((button) => {
      button.addEventListener("click", () => {
        historyView = button.dataset.historyView;
        renderPlayerHistory();
      });
    });
    document.getElementById("pm-unban")?.addEventListener("click", () => sendAction("unban"));
    document.getElementById("pm-unbanid")?.addEventListener("click", () => sendAction("unbanid"));
    document.getElementById("pm-access")?.addEventListener("click", () => sendAction("setaccess"));
    document.getElementById("pm-god-on")?.addEventListener("click", () => sendAction("godmode", { flag: "-true" }));
    document.getElementById("pm-god-off")?.addEventListener("click", () => sendAction("godmode", { flag: "-false" }));
    document.getElementById("pm-inv-on")?.addEventListener("click", () => sendAction("invisible", { flag: "-true" }));
    document.getElementById("pm-inv-off")?.addEventListener("click", () => sendAction("invisible", { flag: "-false" }));
    document.getElementById("pm-teleport")?.addEventListener("click", () => sendAction("teleport_to"));
    document.getElementById("pm-additem")?.addEventListener("click", () => sendAction("additem"));
    document.getElementById("pm-addxp")?.addEventListener("click", () => sendAction("addxp"));
    document.getElementById("wl-add-btn")?.addEventListener("click", () => {
      const player = document.getElementById("wl-username")?.value?.trim() || "";
      const password = document.getElementById("wl-password")?.value?.trim() || "";
      if (!player || !password) {
        showToast(tr("whitelist.needNamePass"), false);
        return;
      }
      if (password.includes('"')) {
        showToast(tr("whitelist.passwordQuote"), false);
        return;
      }
      sendToCSharp("player_action", { action: "whitelist_add", player, password });
    });
    document.getElementById("whitelist-list")?.addEventListener("click", (ev) => {
      const btn = ev.target.closest("[data-wl-remove]");
      if (!btn) {
        const row = ev.target.closest(".player-row[data-player]");
        if (row) selectPlayer(row.dataset.player || "", row.dataset.steamid || "");
        return;
      }
      const name = btn.getAttribute("data-wl-remove") || "";
      if (!name) return;
      const ok = confirm((tr("whitelist.confirmRemove") || "").replaceAll("{name}", name));
      if (!ok) return;
      sendToCSharp("player_action", { action: "whitelist_remove", player: name });
    });
    document.getElementById("pm-send-msg")?.addEventListener("click", () => {
      const message = document.getElementById("pm-servermsg")?.value?.trim() || "";
      sendToCSharp("player_action", { action: "servermsg", message });
    });

    document.getElementById("discord-save-btn")?.addEventListener("click", () => {
      const hours = Array.from(document.querySelectorAll("#discord-hours-grid .hour-tile.selected"))
        .map((t) => Number(t.dataset.hour))
        .filter((h) => Number.isInteger(h));
      sendToCSharp("save_discord_settings", {
        discordWebhookUrl: document.getElementById("discord-webhook-url")?.value || "",
        discordNotifyEnabled: Boolean(document.getElementById("discord-notify-enabled")?.checked),
        discordStatusEnabled: Boolean(document.getElementById("discord-status-enabled")?.checked),
        discordCustomHours: hours,
        discordEvents: collectDiscordEventsFromDom()
      });
    });

    document.getElementById("discord-test-btn")?.addEventListener("click", () => {
      sendToCSharp("test_discord_webhook", {
        discordWebhookUrl: document.getElementById("discord-webhook-url")?.value || ""
      });
    });
  }

  function renderBackupList(payload) {
    const list = document.getElementById("backup-list");
    if (!list) {
      return;
    }
    const keepInput = document.getElementById("backup-keep-count");
    if (keepInput && payload?.keepCount !== undefined && document.activeElement !== keepInput) {
      keepInput.value = String(payload.keepCount);
    }
    restoreStartAfter = Boolean(payload?.restoreStartAfter);
    const select = document.getElementById("backup-select");
    const previous = select.value;
    const followNewest = !previous || previous === backupEntries[0]?.name;
    backupEntries = payload?.backups || [];
    select.replaceChildren(...backupEntries.map((backup) =>
      new Option([backup.name, backup.sizeLabel].filter(Boolean).join(" · "), backup.name)));
    // Keep an older choice across refreshes; otherwise show the newest backup.
    if (!followNewest && backupEntries.some((backup) => backup.name === previous)) {
      select.value = previous;
    }
    renderBackupSelection();
  }

  let backupEntries = [];

  function renderBackupSelection() {
    const select = document.getElementById("backup-select");
    if (!select) {
      return;
    }
    const backup = backupEntries[select.selectedIndex];
    document.getElementById("backup-empty").classList.toggle("hidden", Boolean(backup));
    document.getElementById("backup-picker").classList.toggle("hidden", !backup);
    if (!backup) {
      return;
    }
    document.getElementById("backup-select-label").textContent =
      fillTemplate("backup.select", { count: backupEntries.length });
    document.getElementById("backup-selected-meta").textContent =
      [backup.createdAt, backup.sizeLabel, backup.isZip ? "zip" : ""].filter(Boolean).join(" · ");
    document.getElementById("backup-selected-path").textContent = backup.path || "";
    // Old folder backups cannot be restored by the manager.
    document.getElementById("backup-restore").classList.toggle("hidden", !backup.isZip);
  }

  document.getElementById("backup-select")?.addEventListener("change", renderBackupSelection);
  document.getElementById("backup-restore")?.addEventListener("click", () => {
    const backup = backupEntries[document.getElementById("backup-select").selectedIndex];
    if (backup?.isZip) {
      requestBackupRestore(backup.name);
    }
  });

  let nextBackupAt = null;

  function renderNextBackup() {
    const label = document.getElementById("backup-next-label");
    if (!label) {
      return;
    }
    label.textContent = nextBackupAt
      ? fillTemplate("backup.next", {
        time: new Date(nextBackupAt).toLocaleString(currentUiLanguage(), {
          weekday: "long", day: "numeric", month: "long", hour: "2-digit", minute: "2-digit", hourCycle: "h23"
        })
      })
      : "";
  }

  let restoreStartAfter = false;

  async function requestBackupRestore(name) {
    const dirty = isConfigDirty("config-categories-container")
      || isConfigDirty("sandbox-categories-container");
    if (dirty && !confirm(tr("config.discardEditsConfirm"))) {
      return;
    }
    const options = await showOptionsDialog({
      title: tr("backup.restoreTitle"),
      message: fillTemplate("backup.restoreConfirm", { name }),
      confirmText: tr("backup.restore"),
      options: [{ id: "startAfter", label: tr("options.startAfter"), checked: restoreStartAfter }]
    });
    if (options) {
      sendToCSharp("restore_backup", { name, startAfter: options.startAfter });
    }
  }

  function svgIcon(name) {
    return `<svg class="icon" aria-hidden="true"><use href="#i-${name}"></use></svg>`;
  }

  function editModListDraft(edit) {
    modListDraft = modListDraft || ZMModManager.createListDraft(lastModListPayload);
    ZMModManager.ensureDraft(modListDraft);
    edit(modListDraft);
    renderModList(lastModListPayload);
    if (lastModHealthReport && !document.getElementById("mod-health-panel")?.classList.contains("hidden")) {
      renderModHealthReport(lastModHealthReport);
    }
  }

  function moveMod(from, to) {
    editModListDraft((draft) => ZMModManager.moveDraftEntry(draft, from, to));
  }

  function hasModListChanges() {
    if (!modListDraft) {
      return false;
    }
    const changes = ZMModManager.draftChanges(modListDraft);
    return changes.removed > 0
      || changes.added > 0
      || changes.removedWorkshops > 0
      || changes.addedWorkshops > 0
      || changes.reordered;
  }

  function renderModDraftBar() {
    const changed = hasModListChanges();
    document.getElementById("mod-draft-bar")?.classList.toggle("hidden", !changed);
    if (!changed) {
      modListDraft = null;
      return;
    }
    const { removed, added, removedWorkshops, addedWorkshops, reordered } = ZMModManager.draftChanges(modListDraft);
    document.getElementById("mod-draft-summary").textContent = [
      added + addedWorkshops > 0
        ? fillTemplate("modList.addedCount", { count: added + addedWorkshops })
        : "",
      removed + removedWorkshops > 0
        ? fillTemplate("modList.removedCount", { count: removed + removedWorkshops })
        : "",
      reordered ? tr("modList.orderChanged") : ""
    ].filter(Boolean).join(" \u00b7 ");
  }

  function saveModListDraft() {
    if (!hasModListChanges()) {
      return;
    }
    document.getElementById("mod-draft-save").disabled = true;
    const addedMods = (modListDraft.addedModIds || []).map((modId) => ({
      modId,
      workshopId: findOptionMetadata(lastModListPayload, modId)?.group?.workshopId || ""
    }));
    const data = {
      path: lastModListPayload.path,
      workshopIds: modListDraft.workshopIds,
      modIds: modListDraft.modIds,
      order: modListDraft.order,
      removeWorkshopIds: ZMModManager.workshopIdsToRemove(
        modListDraft,
        lastModListPayload.mods || [],
        addedMods)
    };
    if ((modListDraft.addedModIds || []).length) {
      data.addedModIds = modListDraft.addedModIds;
    }
    if ((modListDraft.addedWorkshopIds || []).length) {
      data.addedWorkshopIds = modListDraft.addedWorkshopIds;
    }
    sendToCSharp("save_mod_list", data);
  }
  let modCheck = null;

  function handleCSharpModCheck(message) {
    modCheck = message.payload || null;
    renderModCheck();
  }

  function modCheckButton(label, action) {
    const button = document.createElement("button");
    button.type = "button";
    button.className = "btn secondary btn-sm";
    button.textContent = label;
    button.addEventListener("click", action);
    return button;
  }

  /** The fixes write server.ini at once and would drop unsaved changes to the list. */
  function changeCheckedMods(action, data) {
    if (modListDraft) {
      showToast(tr("modCheck.draftFirst"), false);
      return;
    }
    const path = modCheck?.path || lastModListPayload?.path || "";
    sendToCSharp(action, { path, ...data });
  }

  function addMissingMods(mods) {
    changeCheckedMods("add_missing_mods", {
      mods: mods.map((mod) => ({ modId: mod.modId, workshopId: mod.workshopId || "" }))
    });
  }

  function modCheckRow(text, button) {
    const row = document.createElement("div");
    row.className = "mod-check-row";
    const label = document.createElement("span");
    label.textContent = text;
    row.append(label, button);
    return row;
  }

  function missingModRow(mod) {
    const button = mod.installed
      ? modCheckButton(tr("modCheck.add"), () => addMissingMods([mod]))
      : mod.workshopId
        ? modCheckButton(tr("modCheck.download"), () => {
            setInputValue("mod-add-input", mod.workshopId);
            document.getElementById("mod-add-check").click();
            document.getElementById("mod-add-input").scrollIntoView({ behavior: "smooth", block: "center" });
          })
        : modCheckButton(tr("modCheck.search"), () => sendToCSharp("open_url", {
            url: `https://steamcommunity.com/workshop/browse/?appid=108600&searchtext=${encodeURIComponent(mod.modId)}`
          }));
    return modCheckRow(fillTemplate("modCheck.missing", { name: mod.name, mods: mod.requiredBy.join(", ") }), button);
  }

  function renderModCheck() {
    const box = document.getElementById("mod-check");
    box?.classList.toggle("hidden", !modCheck);
    if (!box || !modCheck) {
      return;
    }
    const missing = modCheck.missing || [];
    const duplicates = [...(modCheck.duplicateMods || []), ...(modCheck.duplicateWorkshopIds || [])];
    const rows = missing.map(missingModRow);
    if (duplicates.length) {
      rows.push(modCheckRow(
        fillTemplate("modCheck.duplicates", { ids: duplicates.join(", ") }),
        modCheckButton(tr("modCheck.removeDuplicates"), () => changeCheckedMods("remove_duplicate_mods"))));
    }
    (modCheck.unavailable || []).forEach((mod) => rows.push(modCheckRow(
      fillTemplate("modCheck.unavailable", { name: mod.name || mod.workshopId }),
      modCheckButton(tr("mod.openSteam"), () => sendToCSharp("open_url", { url: mod.steamUrl })))));
    box.classList.toggle("has-problems", rows.length > 0);

    const head = document.createElement("div");
    head.className = "mod-check-head";
    const title = document.createElement("strong");
    title.textContent = tr("modCheck.title");
    const state = document.createElement("span");
    state.className = "muted";
    state.textContent = modCheck.checking
      ? tr("modCheck.checking")
      : modCheck.steamFailed
        ? tr("modCheck.steamFailed")
        : rows.length ? "" : tr("modCheck.ok");
    head.append(title, state);
    const installed = missing.filter((mod) => mod.installed);
    if (installed.length > 1) {
      head.append(modCheckButton(tr("modCheck.addAll"), () => addMissingMods(installed)));
    }
    box.replaceChildren(head, ...rows);
  }

  function collectScheduledCommands() {
    return Array.from(document.querySelectorAll("#commands-list .command-row")).map((row) => ({
      enabled: row.querySelector("[data-command-enabled]").checked,
      trigger: row.querySelector("select").value,
      time: row.querySelector("input[type='time']").value,
      days: collectDays(row),
      intervalMinutes: Number(row.querySelector("input[type='number']").value) || 60,
      command: row.querySelector("input[type='text']").value.trim()
    }));
  }

  function renderScheduledCommands(commands) {
    const list = document.getElementById("commands-list");
    if (!list) {
      return;
    }
    list.replaceChildren(...commands.map(commandRow));
    if (!commands.length) {
      list.innerHTML = `<p class="muted">${escapeHtml(tr("commands.empty"))}</p>`;
    }
  }

  function commandRow(command) {
    const row = document.createElement("div");
    row.className = "command-row";
    row.innerHTML = `
      <div class="command-row-when">
        <label class="checkbox-row"><input type="checkbox" data-command-enabled /><span>${escapeHtml(tr("commands.enabled"))}</span></label>
        <select class="select-sm" aria-label="${escapeHtml(tr("commands.trigger"))}">
          <option value="time">${escapeHtml(tr("commands.triggerTime"))}</option>
          <option value="interval">${escapeHtml(tr("commands.triggerInterval"))}</option>
          <option value="join">${escapeHtml(tr("commands.triggerJoin"))}</option>
          <option value="online">${escapeHtml(tr("commands.triggerOnline"))}</option>
        </select>
        <span class="command-row-time"><input type="time" required aria-label="${escapeHtml(tr("commands.time"))}" /></span>
        <input type="number" min="1" max="1440" step="1" aria-label="${escapeHtml(tr("commands.minutes"))}" />
      </div>
      <div class="command-row-text">
        <input type="text" maxlength="500" autocomplete="off" spellcheck="false" aria-label="${escapeHtml(tr("commands.command"))}" placeholder='servermsg "..."' />
        <button type="button" class="btn secondary btn-sm" data-command-test>${escapeHtml(tr("commands.test"))}</button>
        <button type="button" class="btn secondary btn-sm" data-command-remove>${escapeHtml(tr("commands.remove"))}</button>
      </div>`;
    const trigger = row.querySelector("select");
    const times = row.querySelector(".command-row-time");
    const interval = row.querySelector("input[type='number']");
    const text = row.querySelector("input[type='text']");
    row.querySelector("[data-command-enabled]").checked = command.enabled;
    trigger.value = command.trigger;
    times.querySelector("input").value = command.time;
    times.append(...createDayButtons(command.days));
    interval.value = command.intervalMinutes;
    text.value = command.command;
    const showFields = () => {
      times.classList.toggle("hidden", trigger.value !== "time");
      interval.classList.toggle("hidden", trigger.value !== "interval");
    };
    trigger.addEventListener("change", showFields);
    showFields();
    row.querySelector("[data-command-test]").addEventListener("click", () => {
      const value = text.value.trim();
      if (value && confirm(fillTemplate("commands.confirmTest", { command: value }))) {
        sendToCSharp("test_scheduled_command", { command: value });
      }
    });
    row.querySelector("[data-command-remove]").addEventListener("click", () => {
      row.remove();
      renderScheduledCommands(collectScheduledCommands());
    });
    return row;
  }

  function setupCommandControls() {
    const add = (values) => {
      renderScheduledCommands([
        ...collectScheduledCommands(),
        { enabled: true, trigger: "time", time: "12:00", days: [], intervalMinutes: 60, command: "", ...values }
      ]);
      document.querySelector("#commands-list .command-row:last-child input[type='text']").focus();
    };
    document.getElementById("commands-add").addEventListener("click", () => add({}));
    document.getElementById("commands-add-greeting").addEventListener("click", () => add({
      trigger: "join",
      command: `servermsg "${tr("commands.greeting")}"`
    }));
    document.getElementById("commands-save").addEventListener("click", () => {
      sendToCSharp("save_scheduled_commands", { commands: collectScheduledCommands() });
    });
  }

  function handleCSharpScheduledCommands(message) {
    renderScheduledCommands(message.payload?.commands || []);
    if (message.payload?.message) {
      showToast(message.payload.message, true);
    }
  }

  function handleCSharpScheduledCommandResult(message) {
    const result = document.getElementById("commands-result");
    result.textContent = message.payload?.message || "";
    result.style.color = message.payload?.success ? "var(--success)" : "var(--error)";
  }

  function handleCSharpModListSaved(message) {
    const payload = message.payload || {};
    document.getElementById("mod-draft-save").disabled = false;
    showToast(payload.message || "", Boolean(payload.success));
    if (!payload.success) {
      return;
    }
    modListDraft = null;
    document.getElementById("mod-draft-bar")?.classList.add("hidden");
    if (currentIniPath && !isConfigDirty("config-categories-container")) {
      requestIniLoad(currentIniPath, true);
    }
    const healthPanel = document.getElementById("mod-health-panel");
    if (lastModHealthReport && healthPanel && !healthPanel.classList.contains("hidden")) {
      requestModHealthCheck();
    }
  }

  function modRowTools(position, count, title) {
    const name = escapeHtml(title);
    return `
      <span class="mod-row-tools">
        <button type="button" class="mod-tool" data-mod-move="-1" ${position === 0 ? "disabled" : ""}
                title="${tr("modList.up")}" aria-label="${tr("modList.up")}: ${name}">${svgIcon("chevron-up")}</button>
        <button type="button" class="mod-tool" data-mod-move="1" ${position === count - 1 ? "disabled" : ""}
                title="${tr("modList.down")}" aria-label="${tr("modList.down")}: ${name}">${svgIcon("chevron-down")}</button>
        ${modRemoveButton(title)}
      </span>`;
  }

  function modRemoveButton(title) {
    return `<button type="button" class="mod-tool mod-tool-remove" data-mod-remove
              title="${tr("modList.remove")}" aria-label="${tr("modList.remove")}: ${escapeHtml(title)}">${svgIcon("trash")}</button>`;
  }

  function wireModRemove(element, position) {
    element.querySelector("[data-mod-remove]")?.addEventListener("click", () => {
      editModListDraft((draft) => ZMModManager.removeDraftEntry(draft, position));
    });
  }

  function wireModRow(row, position) {
    wireModRemove(row, position);
    row.querySelectorAll("[data-mod-move]").forEach((button) => {
      button.addEventListener("click", () => {
        const target = position + Number(button.dataset.modMove);
        moveMod(position, target);
        // Keep the keyboard on the moved mod so it can be moved several steps.
        const moved = document.querySelectorAll("#mod-list-container > .mod-row")[target];
        const same = moved?.querySelector(`[data-mod-move="${button.dataset.modMove}"]`);
        (same?.disabled ? moved.querySelector("[data-mod-move]:not(:disabled)") : same)?.focus({ preventScroll: true });
        moved?.scrollIntoView({ block: "nearest" });
      });
    });

    row.draggable = true;
    row.addEventListener("dragstart", (event) => {
      event.dataTransfer.effectAllowed = "move";
      event.dataTransfer.setData("text/plain", String(position));
      draggedModPosition = position;
      row.classList.add("is-dragging");
    });
    row.addEventListener("dragend", () => {
      draggedModPosition = null;
      row.classList.remove("is-dragging");
    });
    const dropsBelow = (event) => {
      const box = row.getBoundingClientRect();
      return event.clientY > box.top + box.height / 2;
    };
    const clearMarks = () => row.classList.remove("drop-above", "drop-below");
    row.addEventListener("dragover", (event) => {
      if (draggedModPosition === null) {
        return;
      }
      event.preventDefault();
      clearMarks();
      row.classList.add(dropsBelow(event) ? "drop-below" : "drop-above");
    });
    row.addEventListener("dragleave", clearMarks);
    row.addEventListener("drop", (event) => {
      clearMarks();
      if (draggedModPosition === null) {
        return;
      }
      event.preventDefault();
      const from = draggedModPosition;
      draggedModPosition = null;
      const gap = position + (dropsBelow(event) ? 1 : 0);
      moveMod(from, gap > from ? gap - 1 : gap);
    });
  }

  let draggedModPosition = null;
  let workshopOnlyOpen = false;
  let multiOptionsOpen = true;

  function findOptionMetadata(payload, modId) {
    const id = String(modId || "").trim().toLowerCase();
    if (!id) {
      return null;
    }
    const groups = Array.isArray(payload?.multiOptionGroups) ? payload.multiOptionGroups : [];
    for (const group of groups) {
      for (const option of group.options || []) {
        if (String(option?.modId || "").trim().toLowerCase() === id) {
          return { group, option };
        }
      }
    }
    return null;
  }

  function multiOptionState(option, payload) {
    const originalEnabled = Boolean(option?.enabled);
    if (!modListDraft) {
      const position = originalEnabled
        ? (Number(option?.index) || (ZMModManager.findOriginalModIndex(payload, option?.modId) + 1))
        : 0;
      return { enabled: originalEnabled, position, originalEnabled };
    }
    const originalIndex = ZMModManager.findOriginalModIndex(payload, option?.modId);
    if (originalIndex >= 0) {
      const position = modListDraft.order.indexOf(originalIndex);
      return { enabled: position >= 0, position: position >= 0 ? position + 1 : 0, originalEnabled };
    }
    const addedIndex = ZMModManager.findAddedModIndex(modListDraft, option?.modId);
    if (addedIndex >= 0) {
      const token = -(addedIndex + 1);
      const position = modListDraft.order.indexOf(token);
      return { enabled: position >= 0, position: position >= 0 ? position + 1 : 0, originalEnabled };
    }
    return { enabled: false, position: 0, originalEnabled };
  }

  function toggleMultiOption(group, option) {
    if (!lastModListPayload || !group || !option) {
      return;
    }
    editModListDraft((draft) => {
      const before = ZMModManager.isOptionEnabledInDraft(draft, lastModListPayload, option.modId);
      ZMModManager.toggleOptionInDraft(draft, lastModListPayload, option.modId);
      if (group.workshopId && !draft.workshopIds.includes(group.workshopId)) {
        const after = ZMModManager.isOptionEnabledInDraft(draft, lastModListPayload, option.modId);
        const workshopIndex = draft.addedWorkshopIds.indexOf(group.workshopId);
        if (!before && after) {
          if (workshopIndex < 0) {
            draft.addedWorkshopIds.push(group.workshopId);
          }
        } else if (before && !after && workshopIndex >= 0) {
          const stillEnabled = (group.options || []).some((entry) =>
            ZMModManager.isOptionEnabledInDraft(draft, lastModListPayload, entry.modId));
          if (!stillEnabled) {
            draft.addedWorkshopIds.splice(workshopIndex, 1);
          }
        }
      }
    });
  }

  function renderMultiOptionGroups(payload) {
    const host = document.getElementById("mod-multi-options");
    if (!host) {
      return;
    }
    const previousScroll = host.querySelector(".mod-multi-options-grid")?.scrollTop || 0;
    host.replaceChildren();
    const groups = Array.isArray(payload?.multiOptionGroups)
      ? payload.multiOptionGroups.filter((group) => group && Array.isArray(group.options) && group.options.length > 1)
      : [];
    if (!groups.length) {
      host.classList.add("hidden");
      return;
    }
    host.classList.remove("hidden");

    let totalOptions = 0;
    let enabledTotal = 0;
    const resolvedGroups = groups.map((group) => {
      const options = group.options.map((option) => {
        const state = multiOptionState(option, payload);
        totalOptions++;
        if (state.enabled) enabledTotal++;
        return {
          option,
          ...state,
          changed: state.enabled !== Boolean(option.enabled)
        };
      });
      return { group, options };
    });

    const details = document.createElement("details");
    details.className = "mod-multi-options-details";
    details.open = multiOptionsOpen;
    details.addEventListener("toggle", () => { multiOptionsOpen = details.open; });
    const summary = document.createElement("summary");
    summary.className = "mod-multi-options-summary";
    const summaryTitle = document.createElement("strong");
    summaryTitle.textContent = fillTemplate("mod.multiOptionsTitle", { count: groups.length });
    const summaryHint = document.createElement("span");
    summaryHint.className = "muted";
    summaryHint.textContent = fillTemplate("mod.multiOptionsHint", {
      options: totalOptions,
      enabled: enabledTotal,
      disabled: totalOptions - enabledTotal
    });
    summary.append(summaryTitle, summaryHint);
    details.appendChild(summary);

    const grid = document.createElement("div");
    grid.className = "mod-multi-options-grid";
    resolvedGroups.forEach(({ group, options }) => {
      const card = document.createElement("section");
      card.className = "mod-multi-option-group";
      const head = document.createElement("div");
      head.className = "mod-multi-option-head";
      const name = document.createElement("strong");
      name.className = "mod-multi-option-name";
      name.textContent = group.name || tr("mod.unknown");
      head.appendChild(name);
      if (group.workshopId) {
        const link = document.createElement("a");
        link.href = "#";
        link.className = "mod-multi-option-link";
        link.textContent = `Workshop ${group.workshopId}`;
        link.addEventListener("click", (event) => {
          event.preventDefault();
          if (group.steamUrl) sendToCSharp("open_url", { url: group.steamUrl });
        });
        head.appendChild(link);
      }
      const count = document.createElement("span");
      count.className = "mod-multi-option-count muted";
      const enabledCount = options.filter((entry) => entry.enabled).length;
      count.textContent = fillTemplate("mod.multiOptionBadge", { enabled: enabledCount, count: options.length });
      head.appendChild(count);
      card.appendChild(head);

      const list = document.createElement("div");
      list.className = "mod-multi-option-list";
      options.forEach(({ option, enabled, position, changed }) => {
        const chip = document.createElement("button");
        chip.type = "button";
        chip.className = `mod-option-chip ${enabled ? "is-enabled" : "is-disabled"}${changed ? " is-pending" : ""}`;
        chip.title = enabled ? tr("mod.multiOptionClickDisable") : tr("mod.multiOptionClickEnable");
        chip.setAttribute("aria-pressed", enabled ? "true" : "false");
        chip.addEventListener("click", () => toggleMultiOption(group, option));
        const mark = document.createElement("span");
        mark.className = "mod-option-mark";
        mark.innerHTML = enabled ? svgIcon("circle-check") : `<span class="mod-option-dot"></span>`;
        const main = document.createElement("div");
        main.className = "mod-option-main";
        const optionName = document.createElement("span");
        optionName.className = "mod-option-name";
        optionName.textContent = option.name || option.modId;
        const code = document.createElement("code");
        code.textContent = option.modId;
        main.append(optionName, code);
        const meta = document.createElement("span");
        meta.className = "mod-option-meta";
        const stateText = enabled
          ? (position ? `#${position} ${tr("mod.multiOptionEnabled")}` : tr("mod.multiOptionEnabled"))
          : tr("mod.multiOptionDisabled");
        meta.textContent = changed
          ? `${stateText} \u00b7 ${tr("mod.multiOptionPending")}`
          : stateText;
        chip.append(mark, main, meta);
        list.appendChild(chip);
      });
      card.appendChild(list);
      grid.appendChild(card);
    });
    details.appendChild(grid);
    host.appendChild(details);
    grid.scrollTop = previousScroll;
  }

  function modOptionBadge(mod, payload) {
    const count = Number(mod?.optionCount || 0);
    if (count <= 1) {
      return "";
    }
    let enabled = Number(mod.enabledOptionCount || 0);
    if (modListDraft) {
      const groups = Array.isArray(payload?.multiOptionGroups) ? payload.multiOptionGroups : [];
      const group = groups.find((entry) => String(entry?.workshopId || "") === String(mod.workshopId || ""));
      if (group && Array.isArray(group.options)) {
        enabled = group.options.filter((option) => multiOptionState(option, payload).enabled).length;
      }
    }
    const text = fillTemplate("mod.multiOptionBadge", { enabled, count });
    return `<span class="mod-pack-badge mod-option-badge" title="${escapeHtml(tr("mod.multiOptionBadgeHint"))}">${escapeHtml(text)}</span>`;
  }

  // Rebuilding the list would jump back to its start.
  function renderModList(payload) {
    const scroll = document.getElementById("mod-list-scroll");
    const top = scroll?.scrollTop || 0;
    renderModListContent(payload);
    if (scroll) {
      scroll.scrollTop = top;
    }
  }

  function renderModListContent(payload) {
    lastModListPayload = payload;
    if (modListDraft && payload?.success !== false && !ZMModManager.draftMatches(modListDraft, payload)) {
      modListDraft = null;
      showToast(tr("modList.draftDropped"), false);
    }
    renderModDraftBar();
    const container = document.getElementById("mod-list-container");
    const stats = document.getElementById("mod-list-stats");
    const source = document.getElementById("mod-list-source");
    if (!container) {
      return;
    }

    if (!payload || payload.success === false) {
      renderMultiOptionGroups(null);
      container.innerHTML = `<p class="muted">${escapeHtml(payload?.message || tr("mod.none"))}</p>`;
      if (stats) {
        stats.textContent = "";
      }
      if (source) {
        source.textContent = "";
      }
      const warnings = document.getElementById("mod-list-warnings");
      if (warnings) {
        warnings.textContent = "";
      }
      return;
    }

    if (source) {
      source.textContent = payload.path ? `${tr("mod.source")}: ${payload.path}` : "";
    }
    if (stats) {
      stats.textContent = [
        `${tr("mod.modIds")}: ${payload.modCount ?? 0}`,
        `${tr("mod.workshopIds")}: ${payload.workshopCount ?? 0}`,
        `${tr("mod.linked")}: ${payload.linkedCount ?? 0}`,
        `${tr("mod.local")}: ${payload.localCount ?? 0}`,
        `${tr("mod.unconfigured")}: ${payload.unconfiguredCount ?? 0}`,
        `${tr("mod.unknownCount")}: ${payload.unknownCount ?? 0}`
      ].join(" · ");
    }

    const warningsEl = document.getElementById("mod-list-warnings");
    if (warningsEl) {
      const warningCount = Number(payload.warningCount ?? 0);
      warningsEl.textContent = warningCount > 0
        ? tr("mod.warningCount").replace("{count}", String(warningCount))
        : "";
      warningsEl.style.color = warningCount > 0 ? "var(--warning)" : "";
    }

    renderMultiOptionGroups(payload);

    const isList = modViewMode === "list";
    container.className = isList ? "mod-tiles list-mode compact" : "mod-tiles tiles-mode";
    container.innerHTML = "";

    const allMods = Array.isArray(payload.mods) ? payload.mods : [];
    const buildAddedModRow = (modId) => {
      const found = findOptionMetadata(payload, modId);
      const group = found?.group;
      const option = found?.option;
      const workshopId = String(group?.workshopId || "");
      const optionCount = Array.isArray(group?.options) ? group.options.length : Number(option?.optionCount || 0);
      return {
        modId,
        name: option?.name || modId,
        workshopId,
        status: workshopId ? "linked" : "local",
        manualMapping: false,
        steamUrl: group?.steamUrl || "",
        optionCount,
        enabledOptionCount: group && Array.isArray(group.options)
          ? group.options.filter((entry) => multiOptionState(entry, payload).enabled).length
          : 0,
        pendingAdded: true
      };
    };
    const mods = modListDraft
      ? modListDraft.order.map((token) => token >= 0
          ? allMods[token]
          : buildAddedModRow((modListDraft.addedModIds || [])[-token - 1])).filter(Boolean)
      : allMods;
    if (!mods.length) {
      const empty = document.createElement("p");
      empty.className = "muted";
      empty.textContent = tr("mod.none");
      container.appendChild(empty);
    }

    mods.forEach((mod, position) => {
      const title = mod.name || mod.modId || mod.workshopId || tr("mod.unknown");
      const modId = String(mod.modId || "");
      const badge = mod.manualMapping
        ? `<span class="mod-pack-badge">${tr("mod.statusManual")}</span>`
        : "";
      const optionBadge = modOptionBadge(mod, payload);
      const pendingAdded = Boolean(mod.pendingAdded);
      const pendingBadge = pendingAdded
        ? `<span class="mod-pack-badge mod-pending-badge">${escapeHtml(tr("mod.multiOptionPendingAdded"))}</span>`
        : "";
      const unconfigured = mod.status === "unconfigured";
      const linkLabel = unconfigured
        ? tr("mod.statusUnconfigured")
        : mod.steamUrl
          ? tr("mod.openSteam")
          : mod.status === "local"
            ? tr("mod.statusLocal")
            : mod.status === "ambiguous"
              ? tr("mod.statusAmbiguous")
              : tr("mod.statusUnknown");
      const steamLink = mod.steamUrl
        ? `<a href="#" class="mod-row-steam steam-link">${tr("mod.openSteam")}</a>`
        : "";
      const statusNote = unconfigured
        ? `<span class="muted">${tr("mod.statusUnconfigured")}</span> `
        : "";

      if (isList) {
        const row = document.createElement("div");
        row.className = "mod-row";
        if (mod.manualMapping) {
          row.classList.add("mod-row-bundle");
        }
        if (pendingAdded) {
          row.classList.add("mod-row-pending");
        }
        const steamCell = `${statusNote}${steamLink || `<span class="muted mod-row-steam">${linkLabel}</span>`}`;
        row.innerHTML = `
          <div class="mod-row-main">
            <span class="mod-row-index">${svgIcon("grip-vertical")}#${position + 1}</span>
            <span class="mod-row-title">${escapeHtml(title)}${badge}${optionBadge}${pendingBadge}</span>
            <span class="mod-row-workshop muted"><code>${escapeHtml(mod.workshopId || "–")}</code></span>
            <span class="mod-row-link">${steamCell}</span>
            ${modRowTools(position, mods.length, title)}
          </div>
          <div class="mod-row-ids muted">${tr("mod.modId")}: <code>${escapeHtml(modId)}</code></div>
        `;
        const link = row.querySelector(".steam-link");
        if (link) {
          link.addEventListener("click", (e) => {
            e.preventDefault();
            sendToCSharp("open_url", { url: mod.steamUrl });
          });
        }
        wireModRow(row, position);
        container.appendChild(row);
        return;
      }

      const card = document.createElement("div");
      card.className = "mod-card";
      if (mod.manualMapping) {
        card.classList.add("mod-card-pack");
      }
      if (pendingAdded) {
        card.classList.add("mod-card-pending");
      }
      const steam = `${statusNote}${mod.steamUrl
        ? `<a href="#" class="steam-link">${tr("mod.openSteam")}</a>`
        : `<span class='muted'>${linkLabel}</span>`}`;
      card.innerHTML = `
        <h4>#${position + 1} ${escapeHtml(title)}${badge}${optionBadge}${pendingBadge}</h4>
        <div class="muted mod-card-meta">${tr("mod.modId")}: <code>${escapeHtml(modId)}</code></div>
        <div class="muted mod-card-meta">${tr("mod.workshopId")}: <code>${escapeHtml(mod.workshopId || "–")}</code></div>
        <div class="mod-card-actions"><span>${steam}</span>${modRemoveButton(title)}</div>
      `;
      const cardLink = card.querySelector(".steam-link");
      if (cardLink) {
        cardLink.addEventListener("click", (e) => {
          e.preventDefault();
          sendToCSharp("open_url", { url: mod.steamUrl });
        });
      }
      wireModRemove(card, position);
      container.appendChild(card);
    });

    const workshopOnly = (Array.isArray(payload.workshopOnly) ? payload.workshopOnly : [])
      .filter((item) => !modListDraft?.removedWorkshopIds.includes(item.workshopId));
    if (workshopOnly.length) {
      const details = document.createElement("details");
      details.className = "mod-workshop-only";
      const summary = document.createElement("summary");
      details.open = workshopOnlyOpen;
      details.addEventListener("toggle", () => { workshopOnlyOpen = details.open; });
      summary.textContent = `${tr("mod.workshopOnly")} (${workshopOnly.length}) — ${tr("mod.workshopOnlyHint")}`;
      details.appendChild(summary);

      workshopOnly.forEach((item) => {
        const row = document.createElement("div");
        row.className = "mod-row mod-row-workshop-only";
        row.innerHTML = `
          <div class="mod-row-main">
            <span class="mod-row-index">–</span>
            <span class="mod-row-title">${escapeHtml(item.name || item.workshopId)}</span>
            <span class="mod-row-workshop muted"><code>${escapeHtml(item.workshopId)}</code></span>
            <span class="mod-row-link"><a href="#" class="mod-row-steam steam-link">${tr("mod.openSteam")}</a></span>
            <span class="mod-row-tools">${modRemoveButton(item.name || item.workshopId)}</span>
          </div>
        `;
        row.querySelector("[data-mod-remove]").addEventListener("click", () => {
          editModListDraft((draft) => draft.removedWorkshopIds.push(item.workshopId));
        });
        row.querySelector(".steam-link")?.addEventListener("click", (e) => {
          e.preventDefault();
          sendToCSharp("open_url", { url: item.steamUrl });
        });
        details.appendChild(row);
      });
      container.appendChild(details);
    }

    const scanRoots = Array.isArray(payload.scanRoots) ? payload.scanRoots : [];
    if (scanRoots.length) {
      const details = document.createElement("details");
      details.className = "mod-scan-roots";
      const summary = document.createElement("summary");
      summary.textContent = tr("mod.scannedFolders").replace(
        "{count}",
        String(scanRoots.length)
      );
      details.appendChild(summary);
      const list = document.createElement("ul");
      for (const root of scanRoots) {
        const item = document.createElement("li");
        item.textContent = String(root);
        list.appendChild(item);
      }
      details.appendChild(list);
      container.appendChild(details);
    }
  }

  function showLanguageModal(openSettingsAfter) {
    const modal = document.getElementById("language-modal");
    if (!modal) {
      if (openSettingsAfter) {
        switchTab("settings");
      }
      return;
    }
    modal.classList.remove("hidden");
    modal.dataset.openSettingsAfter = openSettingsAfter ? "1" : "0";
  }

  function setupLanguageControls() {
    const continueBtn = document.getElementById("language-modal-continue");
    if (continueBtn) {
      continueBtn.addEventListener("click", () => {
        const select = document.getElementById("language-modal-select");
        const lang = select?.value || "en";
        sendToCSharp("set_language", { language: lang });
        applyUiLanguage(lang);
        reloadLocalizedConfigEntries();
        const settingsLang = document.getElementById("settings-ui-language");
        if (settingsLang) {
          settingsLang.value = lang;
        }
        const modal = document.getElementById("language-modal");
        const openSettings = modal?.dataset.openSettingsAfter === "1";
        modal?.classList.add("hidden");
        if (openSettings) {
          switchTab("settings");
          showToast(tr("settings.welcome"), true, 5000);
        }
      });
    }

    const settingsLang = document.getElementById("settings-ui-language");
    if (settingsLang) {
      settingsLang.addEventListener("change", () => {
        sendToCSharp("set_language", { language: settingsLang.value });
        applyUiLanguage(settingsLang.value);
        reloadLocalizedConfigEntries();
        updateInfoBanners({
          zomboidDataPath: document.getElementById("settings-zomboid-path")?.value || "",
          rconHost: document.getElementById("settings-rcon-host")?.value || "",
          rconPort: document.getElementById("settings-rcon-port")?.value || ""
        });
        requestServerStatus({ includePlayers: currentTabName === "server" });
      });
    }
  }

  function setupModListControls() {
    const tilesBtn = document.getElementById("mod-view-tiles");
    const listBtn = document.getElementById("mod-view-list");
    if (tilesBtn) {
      tilesBtn.addEventListener("click", () => {
        modViewMode = "tiles";
        if (lastModListPayload) {
          renderModList(lastModListPayload);
        }
      });
    }
    if (listBtn) {
      listBtn.addEventListener("click", () => {
        modViewMode = "list";
        if (lastModListPayload) {
          renderModList(lastModListPayload);
        }
      });
    }
    document.getElementById("mod-locate-workshop")?.addEventListener("click", () => {
      sendToCSharp("select_workshop_folder");
    });
    document.getElementById("mod-draft-save")?.addEventListener("click", saveModListDraft);
    document.getElementById("mod-draft-discard")?.addEventListener("click", () => {
      modListDraft = null;
      renderModList(lastModListPayload);
    });
    document.getElementById("mod-health-check")?.addEventListener("click", requestModHealthCheck);
    document.getElementById("mod-health-clear")?.addEventListener("click", clearModHealthPanel);
    updateModHealthButton();
    setupModAddControls();
  }

  function applyServerControlState() {
    const status = String(lastServerStatus?.status || "").trim().toLowerCase();
    const rconOff = lastServerStatus?.rconConfigured === false;
    const serverActive = status !== "offline";

    const startBlocked = steamCmdUpdateActive
      || status === "online"
      || status === "starting"
      || status === "unverified";
    const startBtn = document.getElementById("btn-server-start");
    if (startBtn) {
      startBtn.disabled = startBlocked;
      startBtn.classList.toggle("disabled", startBlocked);
      startBtn.setAttribute("aria-disabled", startBlocked ? "true" : "false");
      startBtn.title = steamCmdUpdateActive
        ? tr("steamcmd.busy")
        : status === "online"
          ? tr("server.startBlockedOnline")
          : status === "starting"
            ? tr("server.startBlockedStarting")
            : status === "unverified"
              ? tr("server.startBlockedUnverified")
              : "";
    }

    const stopBtn = document.getElementById("btn-server-stop");
    if (stopBtn) {
      stopBtn.disabled = steamCmdUpdateActive;
      stopBtn.classList.toggle("disabled", steamCmdUpdateActive);
      stopBtn.title = steamCmdUpdateActive
        ? tr("steamcmd.busy")
        : serverActive && rconOff ? tr("server.rconRequired") : "";
    }

    const restartBtn = document.getElementById("btn-server-restart");
    if (restartBtn) {
      restartBtn.disabled = steamCmdUpdateActive;
      restartBtn.classList.toggle("disabled", steamCmdUpdateActive);
      restartBtn.setAttribute("aria-disabled", steamCmdUpdateActive ? "true" : "false");
      restartBtn.title = steamCmdUpdateActive
        ? tr("steamcmd.busy")
        : serverActive && rconOff ? tr("server.rconRequired") : "";
    }

    for (const id of ["mod-restart-now", "mod-restart-schedule"]) {
      const button = document.getElementById(id);
      if (button) {
        button.disabled = steamCmdUpdateActive;
        button.classList.toggle("disabled", steamCmdUpdateActive);
        button.title = steamCmdUpdateActive ? tr("steamcmd.busy") : "";
      }
    }
  }

  function applyServerStatus(payload) {
    if (!payload) {
      return;
    }

    const statusEl = document.getElementById("server-status-text");
    const statusSub = document.getElementById("server-status-sub");
    const statusDot = document.getElementById("dash-status-dot");
    const addressEl = document.getElementById("server-address-text");
    const playersEl = document.getElementById("server-players-text");
    const playersCountEl = document.getElementById("server-players-count");
    const playersBar = document.getElementById("server-players-bar");
    const lastRestartEl = document.getElementById("server-lastrestart-text");
    const sidebarStatus = document.getElementById("sidebar-status");

    const status = String(payload.status || "").trim().toLowerCase();
    lastServerStatus = payload;
    const rconOff = payload.rconConfigured === false;
    const serverActive = status !== "offline";
    const warningEl = document.getElementById("server-control-warning");
    if (warningEl) {
      warningEl.classList.toggle("hidden", !(serverActive && rconOff));
    }
    applyServerControlState();

    const label = status === "online"
      ? tr("server.online")
      : status === "starting"
        ? tr("server.starting")
        : status === "unverified"
          ? tr("server.unverified")
          : status === "offline"
            ? tr("server.offline")
            : (payload.status || "–");

    const sub = status === "online"
      ? tr("server.onlineSub")
      : status === "starting"
        ? tr("server.startingSub")
        : status === "unverified"
          ? tr("server.unverifiedSub")
          : tr("server.offlineSub");

    const statusClass = status === "online"
      ? "is-online"
      : status === "starting"
        ? "is-starting"
        : status === "unverified"
          ? "is-unverified"
          : "is-offline";
    const dotClass = status === "online"
      ? "online"
      : status === "starting"
        ? "starting"
        : status === "unverified"
          ? "unverified"
          : "offline";

    if (statusEl) {
      statusEl.textContent = label;
      statusEl.classList.remove("is-online", "is-starting", "is-unverified", "is-offline");
      statusEl.classList.add(statusClass);
      statusEl.style.color = "";
    }

    if (statusSub) {
      statusSub.textContent = sub;
    }

    if (statusDot) {
      statusDot.classList.remove("online", "offline", "starting", "unverified");
      statusDot.classList.add(dotClass);
    }

    if (addressEl) {
      addressEl.textContent = payload.address
        || (payload.rconAddress ? `RCON ${payload.rconAddress}` : "–");
    }

    if (playersEl) {
      playersEl.textContent = payload.players || "–";
    }

    const count = Number(payload.playerCount);
    const max = Number(payload.maxPlayers);
    if (playersCountEl) {
      const countLabel = Number.isFinite(count) ? String(count) : "0";
      const maxLabel = Number.isFinite(max) && max > 0 ? String(max) : "–";
      setDashValue("server-players-count", countLabel, ` / ${maxLabel}`, "dash-value-sub");
    }
    if (playersBar) {
      const pct = Number.isFinite(max) && max > 0 && Number.isFinite(count)
        ? Math.max(0, Math.min(100, (count / max) * 100))
        : 0;
      playersBar.style.width = `${pct}%`;
    }

    if (lastRestartEl) {
      const lr = String(payload.lastRestart || "");
      lastRestartEl.textContent = (!lr || /no restart/i.test(lr))
        ? tr("server.noRestart")
        : lr;
    }

    const navLabel = status === "online"
      ? tr("nav.online")
      : status === "starting"
        ? tr("nav.starting")
        : status === "unverified"
          ? tr("nav.unverified")
          : tr("nav.offline");

    if (sidebarStatus) {
      const text = sidebarStatus.querySelector(".status-text");
      if (text) {
        text.textContent = navLabel;
      } else {
        sidebarStatus.textContent = navLabel;
      }
    }

    const sidebarDot = document.getElementById("sidebar-status-dot");
    if (sidebarDot) {
      sidebarDot.classList.remove("online", "offline", "starting", "unverified");
      sidebarDot.classList.add(dotClass);
    }
  }

  function setZomboidDataPathDisplay(rawPath, info) {
    const input = document.getElementById("settings-zomboid-path");
    if (!input) {
      return;
    }

    const raw = String(rawPath || "").trim();
    const isAuto = !raw && info?.isAuto !== false;
    input.value = isAuto ? (info?.effectivePath || "") : (rawPath || "");
    input.dataset.auto = isAuto ? "true" : "false";
  }

  function applyZomboidPathInfo(info) {
    if (info) {
      lastZomboidPathInfo = info;
    }

    const rowEl = document.getElementById("settings-zomboid-path-hint-row");
    const hintEl = document.getElementById("settings-zomboid-path-hint");
    const useAutoBtn = document.getElementById("settings-zomboid-use-auto");
    const message = info?.warning || info?.hint || "";
    const showUseAuto = Boolean(info?.showUseAuto);

    if (hintEl) {
      hintEl.textContent = message;
      hintEl.classList.toggle("warning", Boolean(info?.warning));
      hintEl.classList.toggle("hidden", !message);
    }

    if (useAutoBtn) {
      useAutoBtn.classList.toggle("hidden", !showUseAuto);
    }

    if (rowEl) {
      rowEl.classList.toggle("hidden", !message && !showUseAuto);
    }
  }

  function updateInfoBanners(payload) {
    const host = payload?.rconHost || "";
    const port = payload?.rconPort;

    if (payload?.zomboidPathInfo) {
      lastZomboidPathInfo = payload.zomboidPathInfo;
    }

    const zomboidPath = payload?.zomboidPathInfo?.effectivePath
      || lastZomboidPathInfo?.effectivePath
      || payload?.zomboidDataPath
      || "";

    const rconInfo = document.getElementById("rcon-connection-info");
    if (rconInfo) {
      rconInfo.textContent = host
        ? `${host}:${port ?? ""}`
        : tr("config.notConfigured");
    }

    const configInfo = document.getElementById("config-server-path-info");
    if (configInfo) {
      configInfo.textContent = zomboidPath || tr("config.notConfigured");
    }
  }

  function applySettingsData(payload) {
    if (!payload) {
      return;
    }

    pendingZomboidDataPath = null;
    applySelectedHours(payload.selectedHours || []);
    renderRestartTimes(payload.restartTimes);
    applySchedulerButton(Boolean(payload.schedulerActive));
    lastSchedulerStatus = { active: Boolean(payload.schedulerActive), nextRestart: payload.nextRestart };
    renderNextRestart();
    const crashRestart = document.getElementById("crash-restart-enabled");
    if (crashRestart) {
      crashRestart.checked = Boolean(payload.restartAfterCrash);
    }
    applyAppOptions(payload.appOptions);
    applyRestartWarnings(payload);
    applyModUpdateAutoRestart(payload);

    setInputValue("settings-server-path", payload.serverPath || "");
    setZomboidDataPathDisplay(payload.zomboidDataPath || "", payload.zomboidPathInfo);
    applyZomboidPathInfo(payload.zomboidPathInfo);
    setInputValue("settings-start-bat", payload.startBat || "");
    setInputValue("settings-steamcmd-path", payload.steamCmdPath || "");
    const steamBranchSelect = document.getElementById("settings-steam-branch");
    if (steamBranchSelect) {
      const branch = payload.steamUpdateBranch || "";
      steamBranchSelect.value = branch === "public" ? "" : branch;
    }
    setInputValue("settings-rcon-host", payload.rconHost || "127.0.0.1");
    setInputValue("settings-rcon-port", payload.rconPort ?? 27015);
    setInputValue("settings-rcon-password", payload.rconPassword || "");
    setInputValue("ini-file-path", payload.lastIniFilePath || "");

    const langSelect = document.getElementById("settings-ui-language");
    if (langSelect && payload.uiLanguage) {
      langSelect.value = payload.uiLanguage;
      applyUiLanguage(payload.uiLanguage);
    } else if (payload.uiLanguage) {
      applyUiLanguage(payload.uiLanguage);
    }

    updateInfoBanners(payload);
    applyDiscordSettings(payload);

    const intervalEl = document.getElementById("stats-interval");
    if (intervalEl && payload.statsIntervalMinutes) {
      intervalEl.value = String(payload.statsIntervalMinutes);
    }
    const retentionEl = document.getElementById("stats-retention");
    if (retentionEl && payload.statsRetentionDays) {
      retentionEl.value = String(payload.statsRetentionDays);
    }

    if (payload.version) {
      const el = document.getElementById("app-version");
      if (el) {
        el.textContent = fillTemplate("app.version", { version: payload.version });
      }
    }

    const lastIni = payload.lastIniFilePath || "";
    if (lastIni && !hasAutoLoadedIni && !currentIniPath) {
      hasAutoLoadedIni = true;
      currentIniPath = lastIni;
      requestIniLoad(lastIni, true);
    }
  }

  // C# -> WebView message handlers. Registered below; keep handlers side-effect compatible.
  function handleCSharpServerStatus(message) {
    applyServerStatus(message.payload);
    return;
  }

  function handleCSharpSettingsData(message) {
    applySettingsData(message.payload);
    return;
  }

  function handleCSharpConfirmRestoreStop(message) {
    if (confirm(message.payload?.message || tr("common.continuePrompt"))) {
      sendToCSharp("restore_backup", {
        name: message.payload?.name || "",
        stopServer: true,
        startAfter: Boolean(message.payload?.startAfter)
      });
    }
  }

  async function handleCSharpConfirmUpdate(message) {
    const payload = message.payload || {};
    const options = await showOptionsDialog({
      title: tr("steamcmd.updateTitle"),
      message: payload.message || tr("common.continuePrompt"),
      confirmText: tr("steamcmd.updateStart"),
      options: [
        {
          id: "backupFirst",
          label: tr("options.backupFirst"),
          hint: tr("options.backupFirstHint"),
          checked: payload.backupFirst
        },
        { id: "warnPlayers", label: tr("options.warnPlayers"), checked: payload.warnPlayers },
        { id: "startAfter", label: tr("options.startAfter"), checked: payload.startAfter }
      ]
    });
    if (options) {
      switchTab("server");
      sendToCSharp("update_server_confirmed", options);
    }
  }

  function handleCSharpConfirmSteamCmdDownload(message) {
    const msg = (message.payload && message.payload.message) || tr("steamcmd.downloadOffer");
    if (confirm(msg)) {
      sendToCSharp("download_steamcmd", { thenUpdate: true });
    }
    return;
  }

  function handleCSharpSteamcmdUpdateStatus(message) {
    const active = Boolean(message.payload?.active);
    const label = message.payload?.label || "";
    steamCmdUpdateActive = active;
    setSteamCmdProgressModal(active, label);
    applyServerControlState();
    return;
  }

  function handleCSharpToastSuccess(message) {
    const text = (message.payload && message.payload.message) || "";
    showToast(text, true);
    return;
  }

  function handleCSharpModUpdateRestartStatus(message) {
    applyModUpdateRestartStatus(message.payload || {});
    return;
  }

  function handleCSharpModUpdateCheckResult(message) {
    applyModUpdateCheckResult(message.payload || {});
    return;
  }

  function handleCSharpModUpdateAutoRestartSaved(message) {
    showToast(tr("modRestart.saved"), true);
    return;
  }

  function handleCSharpRestartWarningsSaved(message) {
    const payload = message.payload || {};
    const requestId = payload.requestId ? String(payload.requestId) : "";
    if (requestId) {
      if (!restartWarningSaveState.pending
          || restartWarningSaveState.pending !== requestId) {
        return;
      }
      restartWarningSaveState.pending = null;
    }

    const success = payload.success !== false;
    if (!success
        && (Object.prototype.hasOwnProperty.call(payload, "announce10MinBeforeRestart")
            || Object.prototype.hasOwnProperty.call(payload, "announce5MinBeforeRestart"))) {
      applyRestartWarnings(payload);
    }
    showToast(
      payload.message || tr(success ? "common.saved" : "common.saveFailed"),
      success
    );
  }

  function handleCSharpSchedulerStatus(message) {
    const active = typeof message.payload === "boolean"
      ? message.payload
      : Boolean(message.payload && message.payload.active);
    applySchedulerButton(active);
    lastSchedulerStatus = { active, nextRestart: message.payload?.nextRestart };
    renderNextRestart();
    return;
  }

  function handleCSharpRestartTimesSaved(message) {
    renderRestartTimes(message.payload?.times);
  }

  function handleCSharpRconResponse(message) {
    const success = Boolean(message.payload && message.payload.success);
    const response = (message.payload && message.payload.response) || tr("rcon.emptyResponse");
    appendConsoleLine(response, success ? "success" : "error");
    return;
  }

  function handleCSharpAppInfo(message) {
    const version = (message.payload && message.payload.version) || "";
    const el = document.getElementById("app-version");
    if (el && version) {
      el.textContent = fillTemplate("app.version", { version });
    }
    return;
  }

  function handleCSharpUpdateResult(message) {
    const status = (message.payload && message.payload.status) || "";
    const text = (message.payload && message.payload.text) || tr("appUpdate.noInfo");
    const updateBtn = document.querySelector('button[onclick*="check_updates"]');

    if (status === "checking" || status === "downloading" || status === "applying" || status === "busy") {
      if (updateBtn) {
        updateBtn.disabled = true;
      }
      showToast(text, true, status === "downloading" ? 1500 : 4000);
      return;
    }

    if (updateBtn) {
      updateBtn.disabled = false;
    }

    showToast(text, status !== "error", 4500);
    return;
  }

  function handleCSharpLog(message) {
    const text = typeof message.payload === "string"
      ? message.payload
      : (message.payload && message.payload.message) || JSON.stringify(message.payload);
    prependLog(text);
    return;
  }

  function handleCSharpIniFileSelected(message) {
    const path = message.payload?.path || "";
    if (!path || !confirmDiscardConfigEdits("config-categories-container")) {
      return;
    }
    setInputValue("ini-file-path", path);
    currentIniPath = path;
    currentIniEntries = [];
    setConfigFileLabel(path);
    iniRenderedLanguage = "";
    const container = document.getElementById("config-categories-container");
    if (container) {
      container.innerHTML = "";
    }
    requestIniLoad(path, true);
    return;
  }

  function handleCSharpSandboxFileSelected(message) {
    const path = message.payload?.path || "";
    if (path) {
      requestManualSandboxLoad(path);
    }
  }

  function handleCSharpServerFolderSelected(message) {
    const path = message.payload?.path || "";
    const startBat = message.payload?.startBat || "";
    const notice = message.payload?.notice || "";
    const pathInfo = message.payload?.zomboidPathInfo || null;
    setInputValue("settings-server-path", path);
    if (pathInfo && pendingZomboidDataPath === null) {
      setZomboidDataPathDisplay(message.payload?.zomboidDataPath || "", pathInfo);
      applyZomboidPathInfo(pathInfo);
    }
    updateInfoBanners({
      zomboidPathInfo: pendingZomboidDataPath === null ? pathInfo : null,
      zomboidDataPath: document.getElementById("settings-zomboid-path")?.value || "",
      rconHost: document.getElementById("settings-rcon-host")?.value || "",
      rconPort: document.getElementById("settings-rcon-port")?.value || ""
    });
    if (typeof message.payload?.startBat === "string") {
      setInputValue("settings-start-bat", startBat);
    }
    if (notice) {
      showToast(notice, Boolean(startBat));
    }
    return;
  }

  function handleCSharpStartBatSelected(message) {
    const pathInfo = message.payload?.zomboidPathInfo || null;
    setInputValue("settings-start-bat", message.payload?.startBat || "");
    if (message.payload?.serverPath) {
      setInputValue("settings-server-path", message.payload.serverPath);
    }
    if (pathInfo && pendingZomboidDataPath === null) {
      setZomboidDataPathDisplay(message.payload?.zomboidDataPath || "", pathInfo);
      applyZomboidPathInfo(pathInfo);
    }
    updateInfoBanners({
      zomboidPathInfo: pendingZomboidDataPath === null ? pathInfo : null,
      zomboidDataPath: document.getElementById("settings-zomboid-path")?.value || "",
      rconHost: document.getElementById("settings-rcon-host")?.value || "",
      rconPort: document.getElementById("settings-rcon-port")?.value || ""
    });
    showToast(tr("settings.batSelected"), true);
    return;
  }

  function handleCSharpZomboidFolderSelected(message) {
    const path = message.payload?.path || "";
    pendingZomboidDataPath = path || null;
    setZomboidDataPathDisplay(path, { isAuto: false });
    applyZomboidPathInfo({
      effectivePath: path,
      source: "",
      isAuto: false,
      hint: tr("settings.zomboidUnsavedSelection"),
      warning: "",
      suggestedPath: "",
      suggestedSource: "",
      showUseAuto: false
    });
    updateInfoBanners({
      zomboidDataPath: path,
      rconHost: document.getElementById("settings-rcon-host")?.value || "",
      rconPort: document.getElementById("settings-rcon-port")?.value || ""
    });
    return;
  }

  function handleCSharpZomboidPathInfo(message) {
    if (pendingZomboidDataPath !== null) {
      return;
    }

    const info = message.payload?.zomboidPathInfo || null;
    if (typeof message.payload?.zomboidDataPath === "string" || info) {
      setZomboidDataPathDisplay(message.payload?.zomboidDataPath || "", info);
    }
    if (info) {
      applyZomboidPathInfo(info);
      updateInfoBanners({
        zomboidPathInfo: info,
        zomboidDataPath: message.payload?.zomboidDataPath || "",
        rconHost: document.getElementById("settings-rcon-host")?.value || "",
        rconPort: document.getElementById("settings-rcon-port")?.value || ""
      });
    }
    return;
  }

  function handleCSharpSettingsSaved(message) {
    const success = Boolean(message.payload && message.payload.success);
    showToast(success ? tr("settings.saved") : tr("settings.saveFailed"), success);
    return;
  }

  function handleCSharpRconTestResult(message) {
    const result = document.getElementById("rcon-test-result");
    if (!result) {
      return;
    }
    const success = Boolean(message.payload && message.payload.success);
    const text = (message.payload && message.payload.message) || "";
    result.textContent = success
      ? tr("settings.testOk")
      : `${tr("settings.testFail")} ${text}`;
    result.style.color = success ? "var(--success)" : "var(--error)";
    return;
  }

  function handleCSharpFirstStart(message) {
    const needsLanguage = Boolean(message.payload?.needsLanguage);
    const needsSettings = Boolean(message.payload?.needsSettings);

    if (needsLanguage) {
      showLanguageModal(needsSettings);
    } else if (needsSettings) {
      switchTab("settings");
      showToast(tr("settings.welcome"), true, 5000);
    }
    return;
  }

  document.querySelectorAll("a[data-external-link]").forEach((link) => {
    link.addEventListener("click", (event) => {
      event.preventDefault();
      sendToCSharp("open_url", { url: link.href });
    });
  });

  function handleCSharpModListData(message) {
    clearModHealthPanel();
    renderModList(message.payload);
    return;
  }

  let modLoadingTimer = null;

  function handleCSharpModListLoading(message) {
    const modal = document.getElementById("mod-loading-modal");
    clearTimeout(modLoadingTimer);
    if (!message.payload?.active) {
      modal?.classList.add("hidden");
      return;
    }
    // Short lists load at once; only show the card when there is something to wait for.
    modLoadingTimer = setTimeout(() => modal?.classList.remove("hidden"), 200);
  }

  function handleCSharpModListScanStatus(message) {
    const payload = message.payload || {};
    const status = document.getElementById("mod-list-scan-status");
    if (status) {
      status.textContent = payload.message || "";
      status.style.color = payload.searching ? "" : "var(--warning)";
    }
    return;
  }

  function handleCSharpModAddStatus(message) {
    handleModAddStatus(message.payload || {});
    return;
  }

  function handleCSharpModAddResult(message) {
    handleModAddResult(message.payload || {});
    return;
  }

  function handleCSharpLanguageSaved(message) {
    const lang = message.payload?.language;
    if (lang) {
      applyUiLanguage(lang);
    }
    renderSteamCmdInfo();
    // Refresh dynamic labels that i18n must not overwrite.
    updateInfoBanners({
      zomboidDataPath: document.getElementById("settings-zomboid-path")?.value || "",
      rconHost: document.getElementById("settings-rcon-host")?.value || "",
      rconPort: document.getElementById("settings-rcon-port")?.value || ""
    });
    requestServerStatus({ includePlayers: currentTabName === "server" });
    showToast(tr("settings.langSaved"), true);
    return;
  }

  function handleCSharpServerConsole(message) {
    const line = message.payload?.line || message.payload?.message || "";
    if (line) {
      appendServerConsoleLine(line);
    }
    return;
  }

  function handleCSharpServerActionResult(message) {
    const success = Boolean(message.payload?.success);
    const text = message.payload?.message || "";
    if (text) {
      showToast(text, success);
      appendServerConsoleLine(text);
    }
    return;
  }

  function handleCSharpBackupProgress(message) {
    setBackupProgressModal(
      Boolean(message.payload?.active),
      message.payload?.done || 0,
      message.payload?.file || "",
      message.payload?.total || 0,
      message.payload?.percent,
      message.payload?.operation || "backup",
      message.payload?.cancellable !== false
    );
    return;
  }

  function handleCSharpBackupResult(message) {
    setBackupProgressModal(false, 0, "", 0, 0);
    const cancelBtn = document.getElementById("backup-progress-cancel");
    if (cancelBtn) {
      cancelBtn.disabled = false;
      cancelBtn.textContent = tr("backup.cancel");
    }
    const success = Boolean(message.payload?.success);
    const cancelled = Boolean(message.payload?.cancelled);
    const text = message.payload?.message
      || (cancelled ? tr("backup.cancelled") : (success ? tr("backup.created") : tr("backup.failed")));
    const outdatedWarning = Boolean(message.payload?.mayBeOutdated);
    if (message.payload?.operation === "reset") {
      resetMapBusy = false;
      showToast(text, success, 9000);
      sendToCSharp("get_reset_map_info");
      if (success) {
        sendToCSharp("list_backups");
      }
      updateResetMapButtons();
      return;
    }
    if (message.payload?.operation === "restore") {
      showToast(text, success, 9000);
      if (success) {
        // The editors still show the replaced files; unsaved edits were confirmed before the restore.
        if (currentIniPath) {
          requestIniLoad(currentIniPath, true);
        }
        if (currentSandboxPath) {
          requestSandboxLoad(currentSandboxPath, true);
        }
      }
      return;
    }
    showToast(text, success, outdatedWarning ? 9000 : undefined);
    return;
  }

  function handleCSharpBackupList(message) {
    renderBackupList(message.payload);
    return;
  }

  function handleCSharpResetMapInfo(message) {
    renderResetMapInfo(message.payload || {});
    return;
  }

  function handleCSharpBroadcastStatus(message) {
    renderBroadcastSlots(message.payload);
    return;
  }

  function handleCSharpBroadcastSendResult(message) {
    const success = Boolean(message.payload?.success);
    const text = message.payload?.message || (success ? tr("broadcast.sendNowOk") : tr("broadcast.sendNowFail"));
    showToast(text, success);
    return;
  }

  function handleCSharpBackupScheduleStatus(message) {
    applyBackupSchedule(message.payload);
    return;
  }

  function handleCSharpHardwareStats(message) {
    applyHardwareStats(message.payload);
    return;
  }

  function handleCSharpStatsHistory(message) {
    const payload = message.payload || {};
    // A slow response for a range the user already left must not overwrite the current one.
    if (payload.range && payload.range !== statsRange) {
      return;
    }
    setStatsLoading(false);
    applyStatsHistory(payload);
    return;
  }

  function handleCSharpStatsSettingsSaved(message) {
    showToast(tr("stats.saved"), true);
    return;
  }

  function handleCSharpAdminCommandsData(message) {
    applyAdminCommandsData(message.payload || {});
    return;
  }

  function handleCSharpLogList(message) {
    if (message.payload?.success === false) {
      showToast(message.payload?.message || tr("logViewer.empty"), false);
    }
    renderLogFileList(message.payload || {});
    return;
  }

  function handleCSharpLogAnalyzeProgress(message) {
    setLogLoading(true, message.payload?.percent);
    return;
  }

  function handleCSharpLogAnalyzeReady(message) {
    applyLogAnalyzeReady(message.payload || {});
    return;
  }

  function handleCSharpLogEntries(message) {
    if (message.payload?.success === false) {
      showToast(message.payload?.message || tr("logViewer.readFailed"), false);
      renderLogTable({ rows: [], total: 0, offset: 0 });
      return;
    }
    renderLogTable(message.payload?.page || {});
    return;
  }

  function handleCSharpLogContext(message) {
    renderLogContext(message.payload || {});
    return;
  }

  function handleCSharpLogSystemInfo(message) {
    renderLogSystemInfo(message.payload || {});
    return;
  }

  function handleCSharpLogModInfo(message) {
    renderLogModInfo(message.payload || {});
    return;
  }

  function handleCSharpLogFileSelected(message) {
    logAnalyzer.path = message.payload?.path || logAnalyzer.path;
    return;
  }

  function handleCSharpLogContent(message) {
    // Legacy tail view — analyzer uses analyze_log instead.
    return;
  }

  function handleCSharpPlayerList(message) {
    const players = message.payload?.players || [];
    cachedPlayers = players;
    playerListLoaded = true;
    renderPlayerRows("players-list", players, true);
    renderPlayerRows("players-modal-list", players, false);
    const raw = document.getElementById("players-modal-raw");
    if (raw) {
      raw.textContent = message.payload?.raw || message.payload?.message || "";
    }
    if (message.payload?.success === false && message.payload?.message) {
      showToast(message.payload.message, false);
    }
    return;
  }

  function handleCSharpWhitelistData(message) {
    const payload = message.payload || {};
    cachedWhitelistUsers = payload.success === false ? [] : (payload.users || []);
    renderWhitelist(payload);
    // Access badges and the row menus on the online list come from the whitelist DB.
    // Before the first player list arrives there is nothing to update, and rendering
    // an empty list would flash "No players online".
    if (playerListLoaded) renderPlayerRows("players-list", cachedPlayers, true);
    syncSelectedPlayer(false);
    return;
  }

  function handleCSharpPlayerActionResult(message) {
    const result = document.getElementById("pm-result");
    const success = Boolean(message.payload?.success);
    const text = message.payload?.message || "";
    if (result) {
      result.textContent = text;
      result.style.color = success ? "var(--success)" : "var(--error)";
    }
    showToast(text || (success ? tr("common.ok") : tr("common.failed")), success);
    if (success && String(message.payload?.command || "").startsWith("adduser")) {
      const pw = document.getElementById("wl-password");
      if (pw) pw.value = "";
    }
    return;
  }

  function handleCSharpDiscordSettingsSaved(message) {
    showToast(tr("discord.saved"), true);
    return;
  }

  function handleCSharpDiscordTestResult(message) {
    const el = document.getElementById("discord-result");
    const success = Boolean(message.payload?.success);
    const text = message.payload?.message || "";
    if (el) {
      el.textContent = text;
      el.style.color = success ? "var(--success)" : "var(--error)";
    }
    showToast(text, success);
    return;
  }

  function handleCSharpSandboxLoaded(message) {
    const payload = message.payload || {};
    const requestId = payload.requestId ? String(payload.requestId) : "";
    let pending = null;
    if (requestId) {
      if (!sandboxPendingLoad || String(sandboxPendingLoad.requestId) !== requestId) {
        return;
      }
      pending = sandboxPendingLoad;
      sandboxPendingLoad = null;
    } else if (payload.success) {
      // Requestless pushes (profile apply) replace the editor on purpose; a
      // requestless failure must not cancel a load that is still in flight.
      sandboxPendingLoad = null;
    }

    if (!payload.success) {
      showToast(payload.message || tr("sandbox.noFile"), false);
      return;
    }

    const dirty = isConfigDirty("sandbox-categories-container");
    if (pending?.protectDirty) {
      const unchanged = pending.snapshot
        ? configValuesMatch("sandbox-categories-container", pending.snapshot)
        : !dirty;
      if (!unchanged) {
        showToast(tr("config.loadDiscardedDirty"), false);
        return;
      }
    }
    if (!loadPolicy.shouldApplyLoad({ requestId, pending, dirty })) {
      return;
    }

    currentSandboxPath = payload.path || "";
    const label = document.getElementById("sandbox-file-label");
    if (label) {
      label.textContent = currentSandboxPath;
    }
    renderIniForm(payload.entries || [], {
      containerId: "sandbox-categories-container",
      editorCardId: "",
      searchId: "sandbox-search"
    });
    sandboxRenderedLanguage = payload.language || currentUiLanguage();
    return;
  }

  function handleConfigSaveResult(message, containerId, saveState) {
    const payload = message.payload || {};
    const requestId = payload.requestId ? String(payload.requestId) : "";
    const pending = saveState.pending;
    if (!requestId || !pending || String(pending.requestId) !== requestId) {
      return;
    }
    saveState.pending = null;

    const success = Boolean(payload.success);
    const text = payload.message || (success ? tr("common.saved") : tr("common.saveFailed"));
    showToast(text, success);
    if (success) {
      clearSavedModifiedMarkers(containerId, pending.values);
      reloadLocalizedConfigEntries();
    }
  }

  function handleCSharpSandboxSaved(message) {
    handleConfigSaveResult(message, "sandbox-categories-container", sandboxSaveState);
    return;
  }

  function handleCSharpFileDialogError(message) {
    showToast(message.payload?.message || tr("config.error"), false);
    return;
  }

  function handleCSharpConfigProfiles(message) {
    if (message.payload?.success === false) {
      showToast(message.payload?.message || tr("profiles.empty"), false);
    }
    renderConfigProfiles(message.payload || {});
    return;
  }

  function handleCSharpConfigProfileSaved(message) {
    showToast(message.payload?.message || tr("profiles.saved"), Boolean(message.payload?.success));
    return;
  }

  function handleCSharpConfigProfileRenamed(message) {
    showToast(message.payload?.message || tr("profiles.renamed"), Boolean(message.payload?.success));
    return;
  }

  function handleCSharpConfigProfileDeleted(message) {
    showToast(message.payload?.message || tr("profiles.deleted"), Boolean(message.payload?.success));
    return;
  }

  function handleCSharpConfigProfileLoaded(message) {
    handleConfigProfileLoaded(message.payload || {});
    return;
  }

  function handleCSharpIniLoaded(message) {
    const payload = message.payload || {};
    const requestId = payload.requestId ? String(payload.requestId) : "";
    let pending = null;
    if (requestId) {
      if (!iniPendingLoad || String(iniPendingLoad.requestId) !== requestId) {
        return;
      }
      pending = iniPendingLoad;
      iniPendingLoad = null;
    } else if (payload.success !== false) {
      // Requestless pushes (profile apply) replace the editor on purpose; a
      // requestless failure must not cancel a load that is still in flight.
      iniPendingLoad = null;
    }

    if (payload.success === false) {
      showToast(payload.message || tr("config.error"), false);
      return;
    }

    const container = document.getElementById("config-categories-container");
    const dirty = isConfigDirty("config-categories-container");
    if (pending?.protectDirty) {
      const unchanged = pending.snapshot
        ? configValuesMatch("config-categories-container", pending.snapshot)
        : !dirty;
      if (!unchanged) {
        showToast(tr("config.loadDiscardedDirty"), false);
        return;
      }
    }
    if (!loadPolicy.shouldApplyLoad({ requestId, pending, dirty })) {
      return;
    }

    const path = payload.path || "";
    const entries = payload.entries || [];
    currentIniPath = path;
    currentIniStamp = String(payload.stamp || "");
    currentIniEntries = entries;
    setInputValue("ini-file-path", path);
    setConfigFileLabel(path);
    if (container) {
      container.innerHTML = "";
    }
    renderIniForm(entries);
    iniRenderedLanguage = payload.language || currentUiLanguage();
    return;
  }

  function handleCSharpIniSaved(message) {
    if (message.payload?.success && message.payload?.stamp) {
      currentIniStamp = String(message.payload.stamp);
    }
    handleConfigSaveResult(message, "config-categories-container", iniSaveState);
  }

  const messageHandlers = new Map([
    ["server_status", handleCSharpServerStatus],
    ["settings_data", handleCSharpSettingsData],
    ["confirm_update", handleCSharpConfirmUpdate],
    ["confirm_restore_stop", handleCSharpConfirmRestoreStop],
    ["confirm_steamcmd_download", handleCSharpConfirmSteamCmdDownload],
    ["steamcmd_update_status", handleCSharpSteamcmdUpdateStatus],
    ["steamcmd_download_status", handleCSharpSteamcmdDownloadStatus],
    ["steamcmd_info", handleCSharpSteamcmdInfo],
    ["steamcmd_path_saved", handleCSharpSteamcmdPathSaved],
    ["toast_success", handleCSharpToastSuccess],
    ["mod_update_restart_status", handleCSharpModUpdateRestartStatus],
    ["mod_update_check_result", handleCSharpModUpdateCheckResult],
    ["mod_update_auto_restart_saved", handleCSharpModUpdateAutoRestartSaved],
    ["restart_warnings_saved", handleCSharpRestartWarningsSaved],
    ["scheduler_status", handleCSharpSchedulerStatus],
    ["restart_times_saved", handleCSharpRestartTimesSaved],
    ["rcon_response", handleCSharpRconResponse],
    ["app_info", handleCSharpAppInfo],
    ["update_result", handleCSharpUpdateResult],
    ["log", handleCSharpLog],
    ["ini_file_selected", handleCSharpIniFileSelected],
    ["sandbox_file_selected", handleCSharpSandboxFileSelected],
    ["server_folder_selected", handleCSharpServerFolderSelected],
    ["start_bat_selected", handleCSharpStartBatSelected],
    ["zomboid_folder_selected", handleCSharpZomboidFolderSelected],
    ["zomboid_path_info", handleCSharpZomboidPathInfo],
    ["settings_saved", handleCSharpSettingsSaved],
    ["rcon_test_result", handleCSharpRconTestResult],
    ["first_start", handleCSharpFirstStart],
    ["mod_list_data", handleCSharpModListData],
    ["mod_list_saved", handleCSharpModListSaved],
    ["app_options", handleCSharpAppOptions],
    ["low_disk", handleCSharpLowDisk],
    ["crash_report", handleCSharpCrashReport],
    ["mod_check", handleCSharpModCheck],
    ["scheduled_commands", handleCSharpScheduledCommands],
    ["scheduled_command_result", handleCSharpScheduledCommandResult],
    ["mod_list_loading", handleCSharpModListLoading],
    ["mod_list_scan_status", handleCSharpModListScanStatus],
    ["mod_health_result", handleCSharpModHealthResult],
    ["mod_add_status", handleCSharpModAddStatus],
    ["mod_add_result", handleCSharpModAddResult],
    ["language_saved", handleCSharpLanguageSaved],
    ["server_console", handleCSharpServerConsole],
    ["server_action_result", handleCSharpServerActionResult],
    ["backup_progress", handleCSharpBackupProgress],
    ["backup_result", handleCSharpBackupResult],
    ["backup_list", handleCSharpBackupList],
    ["reset_map_info", handleCSharpResetMapInfo],
    ["map_reload_info", handleCSharpMapReloadInfo],
    ["map_reload_preview", handleCSharpMapReloadPreview],
    ["map_reload_result", handleCSharpMapReloadResult],
    ["map_reload_backup_deleted", handleCSharpMapReloadBackupDeleted],
    ["broadcast_status", handleCSharpBroadcastStatus],
    ["broadcast_send_result", handleCSharpBroadcastSendResult],
    ["backup_schedule_status", handleCSharpBackupScheduleStatus],
    ["hardware_stats", handleCSharpHardwareStats],
    ["stats_history", handleCSharpStatsHistory],
    ["stats_settings_saved", handleCSharpStatsSettingsSaved],
    ["admin_commands_data", handleCSharpAdminCommandsData],
    ["log_list", handleCSharpLogList],
    ["log_analyze_progress", handleCSharpLogAnalyzeProgress],
    ["log_analyze_ready", handleCSharpLogAnalyzeReady],
    ["log_entries", handleCSharpLogEntries],
    ["log_context", handleCSharpLogContext],
    ["log_system_info", handleCSharpLogSystemInfo],
    ["log_mod_info", handleCSharpLogModInfo],
    ["log_file_selected", handleCSharpLogFileSelected],
    ["log_content", handleCSharpLogContent],
    ["player_list", handleCSharpPlayerList],
    ["player_history", handleCSharpPlayerHistory],
    ["player_sessions", handleCSharpPlayerSessions],
    ["player_note_saved", handleCSharpPlayerNoteSaved],
    ["whitelist_data", handleCSharpWhitelistData],
    ["player_action_result", handleCSharpPlayerActionResult],
    ["discord_settings_saved", handleCSharpDiscordSettingsSaved],
    ["discord_test_result", handleCSharpDiscordTestResult],
    ["sandbox_loaded", handleCSharpSandboxLoaded],
    ["sandbox_saved", handleCSharpSandboxSaved],
    ["file_dialog_error", handleCSharpFileDialogError],
    ["config_profiles", handleCSharpConfigProfiles],
    ["config_profile_saved", handleCSharpConfigProfileSaved],
    ["config_profile_renamed", handleCSharpConfigProfileRenamed],
    ["config_profile_deleted", handleCSharpConfigProfileDeleted],
    ["config_profile_loaded", handleCSharpConfigProfileLoaded],
    ["ini_loaded", handleCSharpIniLoaded],
    ["ini_saved", handleCSharpIniSaved],
  ]);

  window.handleCSharpMessage = function handleCSharpMessage(message) {
    console.log(message);

    if (!message || !message.type) {
      return;
    }

    const handler = messageHandlers.get(message.type);
    if (handler) {
      handler(message);
    }
  };

  function setupCSharpBridge() {
    if (!(window.chrome && window.chrome.webview)) {
      console.warn("WebView2 bridge not available yet.");
      return;
    }

    window.chrome.webview.addEventListener("message", (event) => {
      let message = event.data;
      try {
        if (typeof message === "string") {
          message = JSON.parse(message);
        }
      } catch (error) {
        console.error("Failed to parse message from C#:", error, event.data);
        return;
      }

      window.handleCSharpMessage(message);
    });
  }

  /** Run Tools-panel wiring once, on first open — keeps DOMContentLoaded thin. */
  const lazySetupDone = Object.create(null);
  function ensureLazySetup(key, fn) {
    if (lazySetupDone[key]) return;
    lazySetupDone[key] = true;
    fn();
  }

  document.addEventListener("DOMContentLoaded", () => {
    setupTabNavigation();
    setupRestartControls();
    setupRconControls();
    setupSettingsControls();
    setupConfigControls();
    setupLanguageControls();
    setupBroadcastControls();
    setupBackupScheduleControls();
    setupBackupProgressControls();
    setupStatsControls();
    setupAppOptions();
    setupCrashReport();
    setupCSharpBridge();
    applyConfigEditorMode("ini");
    requestSettings();
    sendToCSharp("get_crash_report");
    // Deferred until first open of the matching Tools panel:
    // setupAdminCommandsControls, wireLogAnalyzerUi, setupModListControls,
    // setupPlayersAndDiscordControls (players/whitelist + Discord).
  });
})();
