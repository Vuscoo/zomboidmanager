(function () {
  "use strict";

  function baseSettings() {
    return {
      serverPath: "C:\\ZomboidServer\\Server",
      zomboidDataPath: "",
      zomboidPathInfo: { effectivePath: "C:\\Users\\Player\\Zomboid", isAuto: true },
      startBat: "C:\\ZomboidServer\\Server\\StartServer64.bat",
      steamCmdPath: "",
      steamUpdateBranch: "public",
      rconHost: "127.0.0.1",
      rconPort: 27015,
      rconPassword: "[redacted]",
      lastIniFilePath: "",
      uiLanguage: "en",
      statsIntervalMinutes: 5,
      statsRetentionDays: 30,
      selectedHours: [0, 3, 6, 9, 12, 15, 18, 21],
      schedulerActive: false,
      announce10MinBeforeRestart: true,
      announce5MinBeforeRestart: true,
      modUpdateAutoRestart: {
        enabled: false,
        warningMessage: "",
        warnMinutesBefore: 10,
        waitForEmpty: true,
        maxWaitMinutes: 30
      },
      discordWebhookUrl: "",
      discordNotifyEnabled: false,
      discordCustomHours: [],
      discordEvents: []
    };
  }

  const HARDWARE = {
    cpuName: "AMD Ryzen 7 7800X3D",
    cpuUsage: 18,
    ramUsedGb: 6.4,
    ramTotalGb: 32,
    diskRoot: "C:",
    diskUsedGb: 210,
    diskTotalGb: 950
  };

  const ONLINE_PLAYERS = [
    { name: "Alice", steamId: "76561198000000001", raw: "Alice" },
    { name: "Bob", steamId: "76561198000000002", raw: "Bob" }
  ];

  const STATUSES = {
    online: {
      status: "online",
      rconConfigured: true,
      address: "192.168.1.20:16261",
      rconAddress: "127.0.0.1:27015",
      players: "2 / 32",
      playerCount: 2,
      maxPlayers: 32,
      lastRestart: "2026-12-06 03:00"
    },
    offline: {
      status: "offline",
      rconConfigured: true,
      address: "127.0.0.1:16261",
      rconAddress: "127.0.0.1:27015",
      players: "0 / 32",
      playerCount: 0,
      maxPlayers: 32,
      lastRestart: "2026-12-06 03:00"
    },
    starting: {
      status: "starting",
      rconConfigured: true,
      address: "127.0.0.1:16261",
      rconAddress: "127.0.0.1:27015",
      players: "0 / 32",
      playerCount: 0,
      maxPlayers: 32,
      lastRestart: "2026-12-06 03:00"
    },
    "no-rcon": {
      status: "online",
      rconConfigured: false,
      address: "127.0.0.1:16261",
      rconAddress: "",
      players: "2 / 32",
      playerCount: 2,
      maxPlayers: 32,
      lastRestart: "2026-12-06 03:00"
    },
    unverified: {
      status: "unverified",
      rconConfigured: true,
      address: "127.0.0.1:16261",
      rconAddress: "127.0.0.1:27015",
      players: "–",
      playerCount: 0,
      maxPlayers: 32,
      lastRestart: "2026-12-06 03:00"
    }
  };

  function clone(value) {
    return JSON.parse(JSON.stringify(value));
  }

  function create(id) {
    const status = STATUSES[id] || STATUSES.online;
    const players = status.status === "online" ? ONLINE_PLAYERS : [];
    return {
      id: STATUSES[id] ? id : "online",
      settings: baseSettings(),
      status: clone(status),
      hardware: clone(HARDWARE),
      players: clone(players)
    };
  }

  const fixtures = {
    steamCmd: {
      found: true,
      effectivePath: "C:\\SteamCMD\\steamcmd.exe",
      usingFallback: false
    },
    configProfiles: [
      {
        id: "default",
        name: "Default",
        created: "2026-11-20",
        lastApplied: "2026-12-06 18:40",
        iniFileName: "servertest.ini",
        sandboxFileName: "servertest_SandboxVars.lua"
      },
      {
        id: "hardcore",
        name: "Hardcore",
        created: "2026-12-01",
        lastApplied: "",
        iniFileName: "servertest.ini",
        sandboxFileName: "servertest_SandboxVars.lua"
      }
    ],
    backupSchedule: {
      enabled: true,
      mode: "recurring",
      days: [1, 3, 5],
      time: "03:00",
      oneTimeDateTime: "",
      nextLabel: "Next: Mon 03:00"
    },
    backups: [
      {
        name: "2026-12-06_03-00.zip",
        createdAt: "2026-12-06T03:00:00",
        sizeLabel: "82 MB",
        isZip: true,
        path: "C:\\ZomboidServer\\Backups\\2026-12-06_03-00.zip"
      },
      {
        name: "2026-12-04_03-00.zip",
        createdAt: "2026-12-04T03:00:00",
        sizeLabel: "81 MB",
        isZip: true,
        path: "C:\\ZomboidServer\\Backups\\2026-12-04_03-00.zip"
      }
    ],
    broadcastMessages: [
      {
        message: "Server restarts in 10 minutes",
        mode: "recurring",
        intervalValue: 6,
        intervalUnit: "hours",
        enabled: true,
        nextLabel: "Next: 15:00"
      },
      {
        message: "Welcome! Read the rules in #server-info",
        mode: "oneTime",
        scheduledTime: "",
        enabled: false,
        nextLabel: ""
      }
    ],
    mods: {
      success: true,
      path: "C:\\ZomboidServer\\Server\\servertest.ini",
      modCount: 3,
      workshopCount: 3,
      linkedCount: 2,
      localCount: 0,
      unconfiguredCount: 1,
      unknownCount: 0,
      warningCount: 0,
      mods: [
        {
          index: 1,
          name: "Brita's Weapon Pack",
          modId: "Brita",
          workshopId: "2204899372",
          status: "linked",
          steamUrl: "https://steamcommunity.com/sharedfiles/filedetails/?id=2204899372"
        },
        {
          index: 2,
          name: "Filibuster Rhymes' Used Cars",
          modId: "FRUsedCars",
          workshopId: "2603153255",
          status: "linked",
          steamUrl: "https://steamcommunity.com/sharedfiles/filedetails/?id=2603153255"
        },
        {
          index: 3,
          name: "Hydrocraft",
          modId: "Hydrocraft",
          workshopId: "",
          status: "unconfigured",
          steamUrl: ""
        }
      ],
      workshopOnly: [
        { name: "Mod Options", workshopId: "2178594372", steamUrl: "" }
      ],
      scanRoots: ["C:\\ZomboidServer\\Server\\steamapps\\workshop\\content\\108600"]
    },
    adminCommands: {
      commands: [
        {
          name: "kick",
          category: "Players",
          description: "Kick a player from the server",
          syntax: "kick <username>",
          keywords: ["remove"],
          uncertain: false
        },
        {
          name: "ban",
          category: "Players",
          description: "Ban a player",
          syntax: "ban <username>",
          keywords: ["block"],
          uncertain: false
        },
        {
          name: "teleport",
          category: "Movement",
          description: "Teleport to coordinates",
          syntax: "teleport <x>,<y>,<z>",
          keywords: ["tp"],
          uncertain: false
        },
        {
          name: "additem",
          category: "Items",
          description: "Give an item to a player",
          syntax: "additem <username> <item>",
          keywords: ["give"],
          uncertain: false
        }
      ]
    },
    logFiles: {
      zomboidLogsPath: "C:\\ZomboidServer\\Server\\Zomboid\\Logs",
      serverLogsPath: "C:\\ZomboidServer\\Server",
      files: [
        {
          path: "C:\\ZomboidServer\\Server\\Zomboid\\Logs\\DebugLog-server.txt",
          name: "DebugLog-server.txt",
          source: "Zomboid",
          sizeLabel: "12 KB",
          lastWrite: "2026-12-07 03:00"
        },
        {
          path: "C:\\ZomboidServer\\Server\\Zomboid\\console.txt",
          name: "console.txt",
          source: "Zomboid",
          sizeLabel: "4 KB",
          lastWrite: "2026-12-07 03:00"
        }
      ]
    }
  };

  window.ZMPlaygroundScenarios = {
    list: [
      { id: "online", label: "Online · 2/32" },
      { id: "offline", label: "Offline" },
      { id: "starting", label: "Starting" },
      { id: "no-rcon", label: "Online · RCON disabled" },
      { id: "unverified", label: "Unverified · RCON timeout" }
    ],
    create,
    fixtures
  };
})();
