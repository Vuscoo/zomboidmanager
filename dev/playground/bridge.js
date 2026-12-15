(function () {
  "use strict";

  if (window.chrome && window.chrome.webview) {
    console.warn("[playground] WebView2 bridge already present; mock bridge disabled.");
    return;
  }

  const scenarios = window.ZMPlaygroundScenarios;
  if (!scenarios) {
    console.error("[playground] scenarios.js must load before bridge.js.");
    return;
  }

  const boot = window.__ZM_PLAYGROUND_BOOT__ || {};
  const fixtures = scenarios.fixtures;

  let selectedScenario = "online";
  let scenario = scenarios.create(selectedScenario);
  let serverStatus = clone(scenario.status);
  let schedulerActive = false;
  let transitionMs = 1200;
  let scenarioToken = 0;
  let hardwareTimer = null;
  let transitionTimer = null;

  const recentActions = [];
  const unmockedNames = [];

  let panel = null;
  let panelHidden = false;
  let scenarioSelect = null;
  let unmockedCountEl = null;
  let actionsListEl = null;

  function clone(value) {
    return JSON.parse(JSON.stringify(value));
  }

  function push(type, payload) {
    if (typeof window.handleCSharpMessage !== "function") {
      console.warn("[playground] handleCSharpMessage is not ready, message dropped:", type);
      return;
    }
    window.handleCSharpMessage({ type, payload });
  }

  function recordAction(action, mocked) {
    recentActions.push({ action, mocked });
    if (recentActions.length > 12) {
      recentActions.shift();
    }
    if (!mocked && !unmockedNames.includes(action)) {
      unmockedNames.push(action);
      console.warn("[playground] Unmocked host action:", action);
    }
    renderPanelActions();
  }

  function hardwarePayload() {
    const hardware = scenario.hardware;
    const jitter = (base, spread, min, max) => {
      const value = base + (Math.random() * 2 - 1) * spread;
      return Math.max(min, Math.min(max, Math.round(value * 10) / 10));
    };
    return {
      hardware: {
        cpuName: hardware.cpuName,
        cpuUsage: jitter(hardware.cpuUsage, 6, 1, 100),
        ramUsedGb: jitter(hardware.ramUsedGb, 0.4, 0.1, hardware.ramTotalGb),
        ramTotalGb: hardware.ramTotalGb,
        diskRoot: hardware.diskRoot,
        diskUsedGb: hardware.diskUsedGb,
        diskTotalGb: hardware.diskTotalGb
      },
      ports: [
        { name: "Game", value: "16261" },
        { name: "RCON", value: "27015" }
      ]
    };
  }

  function startHardwareMonitor() {
    if (hardwareTimer !== null) {
      return;
    }
    push("hardware_stats", hardwarePayload());
    hardwareTimer = window.setInterval(() => {
      push("hardware_stats", hardwarePayload());
    }, 1000);
  }

  function stopHardwareMonitor() {
    if (hardwareTimer !== null) {
      window.clearInterval(hardwareTimer);
      hardwareTimer = null;
    }
  }

  function buildHistory(range) {
    const spans = {
      "24h": { durationMs: 24 * 60 * 60 * 1000, stepMs: 10 * 60 * 1000 },
      "7d": { durationMs: 7 * 24 * 60 * 60 * 1000, stepMs: 60 * 60 * 1000 },
      "30d": { durationMs: 30 * 24 * 60 * 60 * 1000, stepMs: 6 * 60 * 60 * 1000 }
    };
    const span = spans[range] || spans["24h"];
    const now = Date.now();
    const online = scenario.status.status === "online";
    const basePlayers = scenario.players.length;
    const sampleCount = Math.round(span.durationMs / span.stepMs);
    const samples = [];

    for (let i = sampleCount; i >= 0; i -= 1) {
      const wave = Math.sin(i / 6) * 10;
      samples.push({
        t: now - i * span.stepMs,
        players: online ? Math.max(0, basePlayers + Math.round(Math.sin(i / 4))) : null,
        cpu: Math.max(2, Math.min(98, scenario.hardware.cpuUsage + wave + (Math.random() * 6 - 3))),
        ram: Math.max(5, Math.min(98, 42 + wave * 0.6 + (Math.random() * 4 - 2))),
        diskFreeGb: Math.round(scenario.hardware.diskTotalGb - scenario.hardware.diskUsedGb)
      });
    }

    const expectedHours = Math.round(span.durationMs / (60 * 60 * 1000));
    const percent = online ? 99.2 : 0.4;

    return {
      range: range || "24h",
      intervalMinutes: Math.round(span.stepMs / 60000),
      retentionDays: 30,
      sampleCount: samples.length,
      fromTs: samples[0].t,
      toTs: samples[samples.length - 1].t,
      uptime: {
        hasData: true,
        percent,
        actualHours: Math.round((expectedHours * percent) / 100),
        expectedHours,
        unexpectedDowntimeMinutes: online ? 12 : Math.round(expectedHours * 60 * 0.9),
        plannedDowntimeMinutes: 0
      },
      samples,
      restarts: online
        ? [{ reason: "scheduled", t: now - 6 * 60 * 60 * 1000, at: "Today 03:00" }]
        : []
    };
  }

  function scheduleOnline() {
    const token = scenarioToken;
    window.clearTimeout(transitionTimer);
    transitionTimer = window.setTimeout(() => {
      if (token !== scenarioToken) {
        return;
      }
      const count = scenario.players.length;
      serverStatus = Object.assign({}, serverStatus, {
        status: "online",
        players: `${count} / ${serverStatus.maxPlayers || 32}`,
        playerCount: count,
        rconConfigured: scenario.status.rconConfigured
      });
      push("server_status", clone(serverStatus));
      push("server_console", { line: "SERVER STARTED" });
      push("toast_success", { message: "Mock server is online" });
    }, transitionMs);
  }

  function handleStartServer() {
    if (serverStatus.status !== "offline") {
      push("server_action_result", { success: false, message: "Server is already running (mock)." });
      return;
    }
    push("server_console", { line: "Launching StartServer64.bat (mock)…" });
    push("server_action_result", { success: true, message: "Starting server (mock)…" });
    serverStatus = Object.assign({}, serverStatus, { status: "starting", players: "0 / 32", playerCount: 0 });
    push("server_status", clone(serverStatus));
    scheduleOnline();
  }

  function handleStopServer() {
    if (serverStatus.status === "offline") {
      push("server_action_result", { success: false, message: "Server is already offline (mock)." });
      return;
    }
    window.clearTimeout(transitionTimer);
    push("server_console", { line: "Saving world and stopping server (mock)…" });
    push("server_action_result", { success: true, message: "Server stopped (mock)." });
    serverStatus = Object.assign({}, serverStatus, { status: "offline", players: "0 / 32", playerCount: 0 });
    push("server_status", clone(serverStatus));
  }

  function handleManualRestart() {
    if (serverStatus.status === "offline") {
      push("server_action_result", { success: false, message: "Server is offline (mock)." });
      return;
    }
    push("server_console", { line: "Restarting server (mock)…" });
    push("server_action_result", { success: true, message: "Restarting server (mock)…" });
    serverStatus = Object.assign({}, serverStatus, { status: "starting", players: "0 / 32", playerCount: 0 });
    push("server_status", clone(serverStatus));
    scheduleOnline();
  }

  function handleUpdateServer() {
    const token = scenarioToken;
    push("steamcmd_update_status", { active: true, label: "Updating server via SteamCMD (mock)…" });
    window.setTimeout(() => {
      if (token !== scenarioToken) {
        return;
      }
      push("steamcmd_update_status", { active: false, label: "" });
      push("toast_success", { message: "Server files updated (mock)." });
    }, 2500);
  }

  function handleToggleScheduler() {
    schedulerActive = !schedulerActive;
    push("scheduler_status", { active: schedulerActive });
    push("toast_success", { message: schedulerActive ? "Scheduler enabled (mock)." : "Scheduler disabled (mock)." });
  }

  const handlers = new Map([
    ["get_settings", () => push("settings_data", clone(scenario.settings))],
    ["get_server_status", () => push("server_status", clone(serverStatus))],
    ["start_hardware_monitor", startHardwareMonitor],
    ["stop_hardware_monitor", stopHardwareMonitor],
    ["get_stats_history", (data) => push("stats_history", buildHistory(data && data.range))],
    ["list_config_profiles", () => push("config_profiles", { profiles: clone(fixtures.configProfiles) })],
    ["list_backups", () => push("backup_list", { backups: clone(fixtures.backups) })],
    ["restore_backup", (data) => push("backup_result", {
      operation: "restore",
      success: true,
      message: `Backup ${(data && data.name) || ""} restored.`
    })],
    ["get_backup_schedule", () => push("backup_schedule_status", { backupSchedule: clone(fixtures.backupSchedule) })],
    ["save_backup_schedule", (data) => {
      push("backup_schedule_status", {
        backupSchedule: clone((data && data.backupSchedule) || fixtures.backupSchedule)
      });
    }],
    ["get_broadcast_messages", () => push("broadcast_status", { broadcastMessages: clone(fixtures.broadcastMessages) })],
    ["save_broadcast_messages", (data) => {
      push("broadcast_status", {
        broadcastMessages: clone((data && data.broadcastMessages) || fixtures.broadcastMessages)
      });
    }],
    ["send_broadcast_now", () => push("broadcast_send_result", { success: true, message: "Broadcast sent (mock)." })],
    ["get_mod_list", () => push("mod_list_data", clone(fixtures.mods))],
    ["get_player_list", () => push("player_list", { players: clone(scenario.players) })],
    ["get_admin_commands", () => push("admin_commands_data", { data: clone(fixtures.adminCommands) })],
    ["list_logs", () => push("log_list", clone(fixtures.logFiles))],
    ["set_language", (data) => {
      const language = (data && data.language) || scenario.settings.uiLanguage;
      scenario.settings.uiLanguage = language;
      push("language_saved", { language });
    }],
    ["save_settings", () => push("settings_saved", { success: true })],
    ["save_stats_settings", () => push("stats_settings_saved", {})],
    ["save_restart_warnings", (data) => {
      push("restart_warnings_saved", {
        requestId: data && data.requestId,
        success: true
      });
    }],
    ["save_mod_update_auto_restart", () => push("mod_update_auto_restart_saved", {})],
    ["toggle_scheduler", handleToggleScheduler],
    ["send_rcon_command", (data) => {
      push("rcon_response", {
        success: true,
        response: `(mock) command accepted: ${(data && data.command) || ""}`
      });
    }],
    ["mod_update_check_now", () => push("mod_update_check_result", {
      success: true,
      message: "All mods are up to date (mock)."
    })],
    ["open_url", () => {}],
    ["start_server", handleStartServer],
    ["stop_server", handleStopServer],
    ["manual_restart", handleManualRestart],
    ["update_server", handleUpdateServer],
    ["download_steamcmd", () => {
      push("steamcmd_info", clone(fixtures.steamCmd));
      push("toast_success", { message: "SteamCMD installed (mock)." });
    }],
    ["use_detected_steamcmd_path", () => push("steamcmd_info", clone(fixtures.steamCmd))]
  ]);

  function onAction(action, data) {
    const handler = handlers.get(action);
    recordAction(action, Boolean(handler));
    if (!handler) {
      return;
    }
    try {
      handler(data || {});
    } catch (error) {
      console.error(`[playground] Mock handler failed for "${action}"`, error);
    }
  }

  function setScenario(name) {
    const known = scenarios.list.some((entry) => entry.id === name);
    selectedScenario = known ? name : "online";
    scenario = scenarios.create(selectedScenario);
    serverStatus = clone(scenario.status);
    schedulerActive = Boolean(scenario.settings.schedulerActive);
    scenarioToken += 1;
    window.clearTimeout(transitionTimer);
    if (scenarioSelect) {
      scenarioSelect.value = selectedScenario;
    }
    push("settings_data", clone(scenario.settings));
    push("server_status", clone(serverStatus));
    push("steamcmd_info", clone(fixtures.steamCmd));
  }

  function renderPanelActions() {
    if (!actionsListEl) {
      return;
    }
    if (unmockedCountEl) {
      unmockedCountEl.textContent = String(unmockedNames.length);
    }
    actionsListEl.textContent = "";
    recentActions
      .slice()
      .reverse()
      .slice(0, 8)
      .forEach((entry) => {
        const item = document.createElement("li");
        item.className = entry.mocked ? "zmp-ok" : "zmp-miss";
        const name = document.createElement("span");
        name.textContent = entry.action;
        const badge = document.createElement("span");
        badge.className = "zmp-badge";
        badge.textContent = entry.mocked ? "ok" : "unmocked";
        item.appendChild(name);
        item.appendChild(badge);
        actionsListEl.appendChild(item);
      });
  }

  function buildPanel() {
    if (panel || !document.body) {
      return;
    }

    panel = document.createElement("div");
    panel.id = "zm-playground-panel";

    const head = document.createElement("div");
    head.className = "zmp-head";
    const title = document.createElement("span");
    title.className = "zmp-title";
    title.textContent = "UI Playground";
    const hideButton = document.createElement("button");
    hideButton.id = "zmp-hide";
    hideButton.type = "button";
    hideButton.title = "Hide panel";
    hideButton.textContent = "×";
    hideButton.addEventListener("click", () => {
      panelHidden = true;
      panel.classList.add("zmp-hidden");
      reopenButton.classList.remove("zmp-hidden");
    });
    head.appendChild(title);
    head.appendChild(hideButton);

    const scenarioRow = document.createElement("label");
    scenarioRow.className = "zmp-row";
    const scenarioLabel = document.createElement("span");
    scenarioLabel.textContent = "Scenario";
    scenarioSelect = document.createElement("select");
    scenarioSelect.id = "zmp-scenario";
    scenarios.list.forEach((entry) => {
      const option = document.createElement("option");
      option.value = entry.id;
      option.textContent = entry.label;
      scenarioSelect.appendChild(option);
    });
    scenarioSelect.value = selectedScenario;
    scenarioSelect.addEventListener("change", () => setScenario(scenarioSelect.value));
    scenarioRow.appendChild(scenarioLabel);
    scenarioRow.appendChild(scenarioSelect);

    const meta = document.createElement("div");
    meta.className = "zmp-meta";
    meta.textContent = `mock host · v${boot.version || "dev"}`;

    const unmockedRow = document.createElement("div");
    unmockedRow.className = "zmp-meta";
    unmockedRow.appendChild(document.createTextNode("Unmocked actions: "));
    unmockedCountEl = document.createElement("span");
    unmockedCountEl.id = "zmp-unmocked-count";
    unmockedCountEl.textContent = "0";
    unmockedRow.appendChild(unmockedCountEl);

    actionsListEl = document.createElement("ul");
    actionsListEl.id = "zmp-actions";

    panel.appendChild(head);
    panel.appendChild(scenarioRow);
    panel.appendChild(meta);
    panel.appendChild(unmockedRow);
    panel.appendChild(actionsListEl);
    document.body.appendChild(panel);

    const reopenButton = document.createElement("button");
    reopenButton.id = "zm-playground-reopen";
    reopenButton.type = "button";
    reopenButton.title = "Show playground panel";
    reopenButton.textContent = "UI";
    reopenButton.classList.add("zmp-hidden");
    reopenButton.addEventListener("click", () => {
      panelHidden = false;
      panel.classList.remove("zmp-hidden");
      reopenButton.classList.add("zmp-hidden");
    });
    document.body.appendChild(reopenButton);

    renderPanelActions();
  }

  document.addEventListener("DOMContentLoaded", () => {
    buildPanel();
    push("first_start", { needsLanguage: false, needsSettings: false });
    push("app_info", { version: boot.version || "dev" });
    push("steamcmd_info", clone(fixtures.steamCmd));
  });

  const webview = {
    addEventListener: () => {},
    postMessage: (raw) => {
      let message;
      try {
        message = typeof raw === "string" ? JSON.parse(raw) : raw;
      } catch (error) {
        console.error("[playground] Failed to parse message sent to host:", error, raw);
        return;
      }
      onAction(message && message.action, (message && message.data) || {});
    }
  };

  try {
    window.chrome = window.chrome || {};
    window.chrome.webview = webview;
  } catch {
    Object.defineProperty(window, "chrome", {
      configurable: true,
      value: { webview }
    });
  }

  window.__ZM_PLAYGROUND__ = {
    setScenario,
    getScenario: () => selectedScenario,
    setTransitionMs: (value) => {
      const next = Number(value);
      if (Number.isFinite(next) && next >= 0) {
        transitionMs = next;
      }
    },
    unmockedActions: () => unmockedNames.slice(),
    actions: () => recentActions.slice(),
    isPanelHidden: () => panelHidden
  };
})();
