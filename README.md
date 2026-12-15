<p align="center">
  <img src="docs/images/logo.svg" alt="Zomboid Manager" width="560">
</p>

# Zomboid Manager

Zomboid Manager is a Windows app for running a Project Zomboid dedicated server. It handles start/stop and scheduled restarts, server.ini and SandboxVars.lua editing, RCON, backups, players, mods, and Discord notifications - all from one window, without a remote shell or web panel. 

<p align="center">
  <a href="https://github.com/Vuscoo/zomboidmanager/releases"><img src="https://img.shields.io/github/v/release/Vuscoo/zomboidmanager?label=Download&color=7c5cff" alt="Latest release" /></a>
  <a href="https://discord.gg/2YJTzATKGn"><img src="https://img.shields.io/badge/Discord-join-5865F2?logo=discord&logoColor=white" alt="Discord" /></a>
  <a href="https://linktr.ee/vusco"><img src="https://img.shields.io/badge/Donate-linktree-ff5e5b" alt="Donate" /></a>
  <a href="CHANGELOG.md"><img src="https://img.shields.io/badge/Changelog-view-7c5cff" alt="Changelog" /></a>
</p>

https://github.com/user-attachments/assets/d56770f2-6d71-4295-ab10-fcc8029d1ee5

## Features

### Server Control
- Start / Stop / Restart with live status, address, players, and last restart time
- Online is confirmed by RCON or the current launch's `SERVER STARTED` log marker; a running server that cannot be confirmed is shown as unverified
- Server dashboard: status/players cards, live CPU / memory / disk meters, configured ports, recent manager console
- Show Players for a quick connected-player list
- Closing the app while the server runs asks whether to stop it or leave it in the background; closing is blocked while a stop, restart, or SteamCMD update is in progress

### Restarts & Automation
- Hourly restart schedule (pick any hours of the day)
- Optional 10- and 5-minute in-game restart warnings (1-minute warning always kept)
- **Mod Update Auto-Restart** — when Steam Workshop mods update, optionally warn players, wait until the server is empty, then cleanly save → quit → start (warn minutes and schedule delay share one value; cancel can notify Discord)
- Manual controls: Check for Mod Updates Now, Restart Now, Schedule Restart In…, Cancel Pending Mod Update

### Config Management
- Edit `server.ini` / `servertest.ini` with categories and search
- Dedicated SandboxVars.lua categories (including Lua-table mod option blocks)
- Clean Mods & Workshop section (Workshop IDs + Mod IDs)
- **Manual Mod Mapping** — optional friendly names when one Workshop item contains several Mod IDs
- **Config Profiles** — save named snapshots of the active server.ini + SandboxVars.lua, then load / rename / delete them (load backs up what you have first and offers a restart)

### RCON & Players
- Full RCON console + quick actions (list players, save world, server message, quit)
- Player management: search, kick / ban / unban (including SteamID), access levels (including removing admin rights), godmode / invisible, teleport, items / XP; selecting a player or whitelist row fills the player and SteamID
- **Whitelist Manager** — accounts from the world database (username, access level, SteamID, banned); add / remove via RCON; info note if the server is open (`Open=true`)

### Tools
- Hub for backups, broadcasts, players, Discord, logs, mods, SteamCMD server update, and admin commands
- **Backup Manager** — dated zip of server configs, Multiplayer world, and player accounts / whitelist; Backup Now or weekly / one-time schedules; one-click restore that saves the current state first; optional automatic deletion of old backups; progress in a corner panel (cancel supported)
- **Log Analyzer** — readable table from the server `logs` folder and `Zomboid\Logs`; filter by level / category, search, ERROR/WARN tinting, row context, System Info / Mod Info panels
- **Server update (SteamCMD)** — check/update the dedicated server to the configured Steam branch (B42 Stable by default); SteamCMD is found automatically, or downloaded from Settings → Paths, Server update, or Mod Manager when missing
- **Server Broadcaster** — up to 5 scheduled in-game announcements via RCON (vanilla `servermsg` banner) plus Send Now
- **Admin Command Reference** — searchable Build 42 admin commands (English / German keywords)
- **Mod Manager** — browse configured Workshop/Mod IDs with installed metadata and Steam links; add a mod by Workshop URL or ID, preview detected Mod IDs, download it with SteamCMD when missing, and append only missing entries to `WorkshopItems=` and `Mods=` (the server must be stopped for downloads and INI writes)

### Notifications
- Discord webhook with a master switch and configurable events (enable toggle, editable template, placeholders, live preview)
- Events include the 5-minute restart warning, server restarting, server back online after confirmed readiness, and Workshop mods updated

### Statistics
- Dedicated Statistics tab (separate from the live hardware meters on Server)
- Records player count, CPU, RAM, and free disk while the dedicated server is running
- Charts for players and CPU/RAM with **24h / 7 days / 30 days** ranges
- Restart history with reason: scheduled, manual, mod-update, or unexpected exit
- Uptime % plus planned vs unexpected downtime; history kept for a configurable number of days (default 30)

### App
- Trilingual UI (English, German & Ukrainian)
- Help & Info tab: version and in-app / startup update checks, Discord, donate
- Single-file distribution — settings live in `%LocalAppData%\ZomboidManager\`
- Open source on this repository; prebuilt EXE releases are available under [Releases](https://github.com/Vuscoo/zomboidmanager/releases)

---

## Requirements

- Windows 10 / 11 (x64)
- [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/) (usually preinstalled)
- Your Project Zomboid dedicated server folder + start `.bat` (e.g. `StartServer64.bat`)
- RCON enabled in `server.ini` for console, player management, whitelist changes, broadcasts, restart warnings, and the mod-update restart flow. Start, configuration, local whitelist viewing, backups, logs, and hardware statistics work without it; stopping or restarting a running server requires RCON
- Release builds are **self-contained**. You do **not** need to install the .NET runtime to run the downloaded EXE.

---

## Getting started

1. Download **`ZomboidManager.exe`** from [Releases](https://github.com/Vuscoo/zomboidmanager/releases)
2. Run the EXE (no installer)
3. Open **Settings** → set Server folder and RCON details. The startup `.bat` and Zomboid data folder are auto-detected from the server folder when possible (or pick them with Browse); leave the data folder empty for Auto mode
4. Use **Server**, **Statistics**, **Restarts**, **Config**, **RCON**, and **Tools**

SteamCMD is optional to install yourself: the app finds an existing copy, and the server update and Mod Manager flows offer to download it when missing.

Settings are stored under `%LocalAppData%\ZomboidManager\` so updates do not wipe your configuration.

---

## Support

- Discord: https://discord.gg/2YJTzATKGn
- Donate: https://linktr.ee/vusco
- Found a bug or have an idea? [Open an issue](https://github.com/Vuscoo/zomboidmanager/issues)

Keep RCON on `127.0.0.1` or your LAN. **Do not** expose it to the public internet.

## Credits

Created by Vusco as a personal hobby project, built with AI-assisted development. Many features and fixes since v1.1.0 were contributed by [catgirl3d](https://github.com/catgirl3d), including safer stop/restart, the Mod Manager add flow, SteamCMD setup, the Ukrainian translation, the UI overhaul, and the test suite.

## License

Licensed under the [MIT License](LICENSE). Copyright (c) 2026 Vusco.

Not affiliated with The Indie Stone. Project Zomboid is © The Indie Stone.  

Use at your own risk and always keep world backups.
