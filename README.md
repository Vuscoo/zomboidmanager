<p align="center">
  <img src=".github/assets/logo.svg" alt="Zomboid Manager" width="560">
</p>

<p align="center">
  <b>Run your Project Zomboid dedicated server from one Windows app.</b><br>
  Crash recovery, scheduled restarts, backups you can restore, mods, config, player history, and Discord. Free and open source.
</p>

<p align="center">
  <a href="https://github.com/Vuscoo/zomboidmanager/releases/latest"><img src="https://img.shields.io/github/v/release/Vuscoo/zomboidmanager?label=Download&color=7c5cff" alt="Latest release" /></a>
  <a href="CHANGELOG.md"><img src="https://img.shields.io/badge/Changelog-view-7c5cff" alt="Changelog" /></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-46c882" alt="MIT License" /></a>
  <a href="https://discord.gg/2YJTzATKGn"><img src="https://img.shields.io/badge/Discord-join-5865F2?logo=discord&logoColor=white" alt="Discord" /></a>
  <a href="https://linktr.ee/vusco"><img src="https://img.shields.io/badge/Donate-linktree-ff5e5b" alt="Donate" /></a>
</p>

![Server dashboard with status, players, hardware usage, and console](.github/assets/01-server.png)

## Why Zomboid Manager?

- **It keeps the server running.** If the server crashes, the manager can start it again, tell your Discord, and show you what went wrong. It keeps working next to the clock when you close the window.
- **It protects your world.** Scheduled backups include the world, configuration, and player accounts, and you can restore them from inside the app.
- **It saves you the file digging.** Edit `server.ini` and `SandboxVars.lua` in a searchable editor, and add mods by pasting a Workshop link. The mod check finds missing dependencies and deleted mods.
- **It knows your players.** See who played when, keep notes, and hand out bans that end by themselves.
- **It stays on your PC.** One EXE, no installer, no account, no public web panel.

## Getting started

1. Download **`ZomboidManager.exe`** from the [latest release](https://github.com/Vuscoo/zomboidmanager/releases/latest) and run it. There is no installer.
2. Open **Settings** and choose your server folder. The start `.bat` and the Zomboid data folder are detected automatically when possible.
3. Enter the RCON port and password from your `server.ini`.
4. Press **Start** on the **Server** tab.

**You need:**

- Windows 10 or 11 (x64)
- A Project Zomboid dedicated server with its start file, for example `StartServer64.bat`
- [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/), which is usually already installed
- RCON enabled in `server.ini` to stop or restart a running server, manage players, and send messages. Starting the server, configuration, backups, logs, and statistics work without it

.NET does not have to be installed. If SteamCMD is missing, the app offers to download it when you need it.

> [!IMPORTANT]
> Keep RCON on `127.0.0.1` or inside your own network. Never expose it to the public internet.

## Features

### Server and restarts

- Start, stop, and restart with live status, players, CPU, memory, and disk usage
- The world is saved, and the save confirmed, before the server is stopped
- Restart on full hours or at any time such as 04:30, daily or only on chosen weekdays
- In-game warnings 10, 5, and 1 minute before a restart
- Optional restart after a crash, limited to 3 restarts within 60 minutes (off by default)
- Crash report with the last errors, known causes, and the mods named in them
- Optional restart when Workshop mods were updated, right away or once the server is empty
- Keeps running next to the clock after closing, and can start with Windows together with the server
- CPU priority and CPU cores for the server
- Sounds and Windows notifications when the server is online or has crashed, and a warning when disk space runs low

![Restart schedule with a free restart time on Fridays](.github/assets/02-restarts.png)

### Backups

- Backups as dated zip files: world, server configuration, player accounts, and whitelist
- Manual, weekly, or one-time backups, also while the server is running
- Restore from inside the app. Your current state is saved first
- Old backups can be deleted automatically

![Backup Manager with the backup list and schedule](.github/assets/05-backups.png)

### World and map

- **Map Reloader**: regenerate only the cells or chunks you select, or everything except them. A full backup is always created first
- Reset the whole map for a fresh start, with an optional backup and the choice to keep all characters

![Map Reloader with three selected cells in Muldraugh](.github/assets/06-map-reloader.png)

![Reset & Regenerate Map with the choice to keep characters](.github/assets/09-reset-map.png)

### Mods and configuration

- Add mods by Workshop link or ID. The app finds the Mod IDs and downloads the mod with SteamCMD when needed
- Remove mods and change the load order by dragging
- Check for missing dependencies, conflicts, wrong load order, duplicate entries, and mods deleted from the Workshop
- Edit `server.ini` and `SandboxVars.lua` by category, with search
- Save complete setups as profiles and switch between them
- Update the dedicated server with SteamCMD, with an optional backup and player warning first

![Mod Manager with the mod list](.github/assets/03-mod-manager.png)

![Mod health check with a missing mod, a conflict, and a wrong load order](.github/assets/07-mod-health.png)

![Sandbox settings in the config editor](.github/assets/04-config.png)

### Players and messages

- Kick, ban, teleport, give items or XP, and set access levels
- Warnings and temporary bans that end by themselves, with a list of all punishments
- Player history with playtime, last visit, and your own notes
- Manage the whitelist
- Up to 5 scheduled in-game messages, and RCON commands at fixed times or when a player joins
- Full RCON console and a searchable reference of Build 42 admin commands
- Discord messages for restarts, crashes, server updates, mod updates, and players who join or leave, with your own texts
- Live server status in Discord as one message that updates itself

### Logs and statistics

- Server logs as a searchable table with highlighted errors and warnings
- Charts for players, CPU, and memory over 24 hours, 7 days, or 30 days
- Uptime and restart history, including the reason for each restart
- Mod-update restarts list the updated mods with links to their Steam Workshop pages for patch notes

![Statistics with uptime, players, CPU, and memory](.github/assets/08-statistics.png)

The app is available in English, German, and Ukrainian and can update itself.

## Good to know

- Schedules, crash restarts, and messages only work while the manager is running. By default it keeps running next to the clock when you close the window.
- Settings are stored in `%LocalAppData%\ZomboidManager\`, so updates do not delete them. Backups are stored in a `Backups` folder next to the EXE.
- The EXE is not code-signed, so Windows may show a SmartScreen warning at the first start.
- Coming from the fork builds v1.1.1 or v1.2.0? Download this version manually once. After that, updates work from inside the app.

The screenshots show demo data.

## Help and feedback

- Questions and chat: [Discord](https://discord.gg/2YJTzATKGn)
- Bugs and ideas: [open an issue](https://github.com/Vuscoo/zomboidmanager/issues)
- Support the project: [linktr.ee/vusco](https://linktr.ee/vusco)

Want to build it yourself? See [BUILD.md](BUILD.md).

## Credits

Created and maintained by Vusco as a personal hobby project, built with AI-assisted development. [catgirl3d](https://github.com/catgirl3d) is a major contributor to the app.

## License

[MIT License](LICENSE), Copyright (c) 2026 Vusco.

This is an unofficial community tool and not affiliated with The Indie Stone. Project Zomboid is © The Indie Stone. Use it at your own risk and always keep your own copies of important worlds.
