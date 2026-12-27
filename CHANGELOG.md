# Changelog

## v1.2.14 (unreleased)

### Improved
- **Load order results first and one-click fix** — Mod Health Check now shows **Load order** above **Malformed mods and config**, and each load-order finding has a **Fix → Move above** button on the right that stages the reorder in the mod-list draft, highlighted yellow until **Save settings** is pressed.

## v1.2.13 (unreleased)

### Improved
- **Smarter unsupported Mod ID suggestions** — Mod Health Check now scans the affected mod's Lua files for `ModStorage` / `getModStorage` / `getFileReader` / `getFileWriter` usage. When none is found, the suggestion says the warning is safe to ignore as long as the mod does not use ModStorage; when usage is found, it flags the broken storage feature as a real problem.

## v1.2.12 (unreleased)

### Improved
- **Mod health check fixes use the mod-list draft** — choosing which conflicting mod to keep now stages the change instead of saving immediately, so choosing a resolution no longer fails while the server is running. The edited conflict card and resolve dropdown are highlighted yellow with a **Pending save** badge, edited state appears in the **Save settings** bar above the health results, and a failed save keeps the yellow draft.

## v1.2.11 (unreleased)

### New
- **Resolve conflict option in Mod health check** — conflict findings now have a **Resolve** dropdown on the right where you can choose which of the conflicting mods to keep enabled. The other conflicting Mod IDs are removed from `Mods=` through the guarded INI patcher, and the health report refreshes afterwards.

## v1.2.10 (unreleased)

### Improved
- **Enable or disable multi-option mods with a click** — option entries in the multi-option summary can now be toggled directly. Pending changes are highlighted in yellow, newly enabled mods appear in the mods list with a **Pending add** badge, and nothing is written until **Save mod list** is pressed.

## v1.2.9 (unreleased)

### New
- **Multi-option mods summary** — the Mod Manager now breaks out Workshop packages that contain more than one Mod ID option in an expanded list above the mods list. Every option is shown with its name, Mod ID, load position and whether it is enabled, and rows belonging to those packages get an option-count badge.

## v1.2.8 (unreleased)

### New
- **Mod health check** — the Mod Manager now has a **Check mod health** button that checks the enabled `Mods=` and `WorkshopItems=` lists against the installed mod metadata. Results are grouped into missing required libraries, conflict groups, malformed mods and config, load order, and version/build compatibility. Each issue includes a repair suggestion and Workshop links where available.

## v1.2.7 (unreleased)

### Improved
- **Saved-chunk indicators in Map Reloader** — chunks that already have saved data are tinted and outlined green in the chunk view, and cells containing any saved chunks get a green tint and outline in the world view. The preview tooltip shows the saved count/status, and a compact legend under the toolbar explains the green, purple and orange colors.
- **Clearer empty-selection preview** — when a selection has no saved chunks yet, the preview now says it is already fresh and will generate on first visit instead of implying the reset failed.

## v1.2.6 (unreleased)

### Improved
- **Sharper Map Reloader background** — the world map is now cached at up to 8192×6655 pixels (about 8 MB, near the source map's native 10234×8314) instead of 1600 pixels, and loaded from a local file URL instead of an embedded base64 payload.
- **Map cache cleanup** — only one active background image is kept; stale copies are removed automatically, the cache is deleted when leaving the Map Reloader, and any leftover cache is cleared on manager startup.

## v1.2.5 (unreleased)

### New
- **Map Reloader vehicle regeneration** — vehicles in reloaded chunks are now removed from `vehicles.db` as part of the patch, so those chunks spawn fresh vehicles when regenerated. The preview, confirmation and result show the vehicle count. Untouched chunks keep their vehicles.
- **Map Reloader select-all and zoom** — added **Select all**, **Deselect all**, whole-cell shortcuts in chunk view, plus **Zoom in/out/reset** buttons, mouse-wheel zoom and right-drag pan on the world map.

## v1.2.4 (unreleased)

### New
- **Map Reloader** — Tools now includes a map selector for Build 42 saves. Pick whole cells in the world view, then double-click a cell to paint individual 8×8-tile chunks. Choose **Reload selected sections** or **Reload everything except selected sections**. Before patching, the manager creates a full save backup (with a delete button and confirmation in the tool), saves and stops the server, moves the selected chunk data out of the save, and restarts the server so only those sections regenerate. Cell-level zombie/animal population is reset only for fully selected cells.
- **Mod map placement view** — the Map Reloader overlays map mod terrain cells on the world map, lists each map's cell range and base-map overlap, and flags cell-level conflicts between map mods.

## v1.2.3 (unreleased)

### Improved
- **More consistent look** — colors, font sizes, corners, and shadows now follow one shared standard on every tab. Text on green buttons and messages is dark and easier to read, very small text is slightly larger, and the window title bar has the same color as the app

## v1.2.2 — 2026-12-19

Know who plays on your server, find the cause of a crash, and let the manager work in the background.

### New
- **Player history** — Player Management shows who played when, the total playtime, and the last visit, and you can write your own note for every player. It is recorded every 30 seconds while the manager is running and RCON is connected, and stays on your PC
- **Warnings, kicks, and bans with history** — every warning, kick, and ban made in Player Management is listed with reason and date. Bans can be limited to 1 hour up to 30 days; the manager lifts them by itself when the time is over, or at the next opportunity if it was closed or the server was offline. Warnings are shown in the game chat, so all players can see them
- **Live server status in Discord** — one message shows online or offline, the number of players, and the next scheduled restart, and updates itself. It uses the existing webhook, no bot needed. Off by default, in Discord Events
- **Mod check** — the Mod Manager reports required mods that are missing, entries that are listed twice, and mods that were deleted from the Workshop or hidden. Missing mods that are already on your PC are added with one click, also all at once; the others can be searched and downloaded
- **Crash report** — after a crash, the Server tab shows the last errors from the log, known causes such as too little memory or a port in use, and the mods that are named in the errors
- **Scheduled commands** — run any RCON command at a fixed time, every few minutes, after the server has started, or when a player joins, for example to greet them by name. Up to 20 commands, in Tools
- **CPU priority and cores** — Windows can prefer the server over other programs, and you can choose which CPU cores it may use. Applies at once and again after every server start, in Settings
- **Keeps running next to the clock** — closing the window now hides it in the notification area, so scheduled restarts, backups, messages, and the crash restart stay active. Open it again or exit with the icon. Can be switched off in Settings; then the X ends the app as before
- **Start with Windows** — the manager can start hidden when you sign in to Windows and, if you want, start the server too. Both are off by default, in Settings
- **Sounds** — a short bell when the server is really online and a low warning tone after a crash. Each one can be switched off in Settings
- **Windows notifications** — "Server is online", "Server crashed", and low disk space are shown by Windows, also while the window is hidden. Can be switched off in Settings
- **Low disk space warning** — a notice in the app when a drive with the server, saves, or backups has less than 10 GB free. The limit can be changed or switched off in Settings
- **Remove and sort mods** — the Mod Manager can remove mods and change the load order by dragging or with the arrow buttons. Nothing is written until you press Save mod list; the server must be stopped and the previous `server.ini` is kept as `.bak`. A Workshop item is removed together with its last mod
- **Discord messages for players** — new events report who joined and who left, with the number of players online. Off by default, in Discord Events; needs RCON

### Improved
- **Opening the app twice** — starting the manager while it is already open brings the existing window to the front instead of asking about a second one

### Fixed
- **Mod IDs from the Workshop description** — the manager did not read the description that Steam sends, so it could not suggest Mod IDs for mods that are not installed yet. It does now
## Custom fork v1.2.3 (unreleased)

### New
- **Updated mods in Statistics** — every mod-update restart in the restart history now lists the Workshop items that were updated, each as a link to its Steam Workshop page so patch notes are one click away. Older restarts recorded before this update show that the mod names were not recorded.

## Custom fork v1.2.2 (unreleased)

### New
- **Reset & regenerate map** — the Tools tab has a Reset Map tool that deletes the current world save and lets the server generate a fresh world on the next start with the current mods and settings. Choose a completely fresh start (new characters) or keep characters from `players.db`. The server is saved and stopped first when needed; a safety backup is offered before anything is deleted, and the server can start again automatically. Server configuration, player accounts, whitelist and bans stay.

## v1.2.1 — 2026-12-15

This release adds crash recovery, backup restore, and flexible restart times. It also contains everything listed under v1.1.1 and v1.2.0 below, developed together with [catgirl3d](https://github.com/catgirl3d).

### Highlights since v1.1.0
- **Restart after a crash** — the manager can bring a crashed server back by itself and tell your Discord
- **Backups you can restore** — pick a backup, press Restore, and get the world, configuration, and player accounts back
- **Free restart times** — any time such as 04:30, daily or only on chosen weekdays
- **Mod Manager** — add mods by Workshop URL or ID, with SteamCMD download when needed
- **SteamCMD setup** — found automatically or downloaded from inside the app
- **Safer stop and restart** — the server saves and confirms it before it is stopped. Stopping or restarting a running server now requires RCON
- **Reliable server status** — online is confirmed by RCON or the current server log, including portable servers and servers started before the manager
- **Player management** — working XP and ban commands, and access levels that can be removed again
- **Config editor** — unsaved edits and changes made outside the app are protected
- **New look** — redesigned tabs, SVG icons, dark title bar, and a Ukrainian translation

### New
- **Restart after a crash** — the manager can start the server again by itself when it crashes. After 3 restarts within 60 minutes it stops trying. Stopping the server yourself does not count as a crash. Works while the manager is open; off by default, in the Restarts tab
- **Free restart times** — besides the full hours you can add any time, such as 04:30, daily or only on chosen weekdays. The Restarts tab also shows the next restart
- **Restore backups** — the Backup Manager can bring back the world and server configuration from any of its zips. If the server is running, the manager offers to save and stop it first. The current state is saved as a new `_before-restore` backup, and if anything goes wrong the previous files are put back. The server can be started again afterwards
- **Player accounts in backups** — new backups include the server's account database (player accounts, access levels, whitelist, and bans), and Restore brings it back. Older backups without it leave the current accounts untouched
- **Delete old backups automatically** — choose in the Backup Manager how many backups to keep. After each successful backup the oldest ones of the same server are deleted; renamed zips, `_before-restore` copies, and old folder backups always stay. Off by default
- **Options for server updates** — before a SteamCMD update you can choose to create a backup first, warn players one minute before, and start the server afterwards. If the backup fails, the update does not start
- **More Discord messages** — new events announce a server update, a crash with automatic restart, and a server that keeps crashing. Text and on/off switch are in Discord Events

### Improved
- **Backups of a running server** — the manager now tells the server to save over RCON before copying files, for manual and scheduled backups. If saving is not possible or not confirmed, the backup is still created and the message says that recent progress may be missing
- **Backup list as a dropdown** — the Backup Manager no longer grows with every backup; pick one from the list to see its details. The next scheduled backup is shown in the selected language
- **Second window** — opening the manager twice now asks first, because both windows would run scheduled restarts and backups
- **Loading mods** — large mod lists no longer freeze the window; a small card shows that the mods are still loading
- **Mod update restart progress** — the Restarts tab shows the live state of a pending mod-update restart: countdown, waiting for an empty server, shutting down, and starting
- **More complete German UI** — server.ini and SandboxVars labels, file dialogs, restart warnings, and backup messages now follow the selected language
- **Official updates and links** — in-app updates come from the official Vuscoo repository, and the Discord and Donate buttons are available in Help. If you use a fork build (v1.1.1 or v1.2.0), install this EXE manually once

### Fixed
- **"The server could not be verified as stopped"** — Stop, Restart, SteamCMD update, and close waited only a few fixed seconds, which is too short for servers with many mods. They now wait until the server process has really ended: up to 90 seconds for a clean shutdown, and up to 30 more if it has to be terminated
- **SteamCMD update of a stopped server** — the update no longer aborts because a server that is not running cannot be saved
- **Multiple servers on one machine** — Stop, Restart, and close only end the server configured in the manager. A second Project Zomboid server in another folder keeps running and no longer counts as this server's online status
- **Server in a drive root** — a server installed directly in a drive root is recognized without claiming other programs on that drive
- **Windows 11 without WMIC** — Microsoft has removed the `wmic` tool from supported Windows 11 versions, so the manager now queries Windows (WMI) directly. Without the tool, leftover server consoles stayed open and an unrelated Java program could block Start. Folder names with non-Latin letters are now read correctly too
- **Mod update auto-restart** — a read-only folder or full disk no longer causes a restart loop every 15 minutes, checks made while the server is still starting wait for it, and "Mods updated" is no longer sent to Discord after unrelated restarts or repeated after a failed attempt. Repeated checks no longer repeat the same toast and log entry
- **Restart during a backup** — a scheduled restart now waits until a running backup is finished, for example when both are set to 03:00
- **Backups created in the same second** — a second backup no longer overwrites the first one
- **Scheduled messages while the server is off** — a due in-game message checked the server every 5 seconds and filled the log. It is now retried once a minute and logged once
- **Statistics** — CPU usage was recorded as 0 % until the Server tab had been opened, and the uptime was too high after the manager had been closed by a crash or power loss
- **App update with special characters in the folder name** — the in-app update no longer fails when the Windows user name or folder contains letters such as ä, ö, ü, or ß. If the new file cannot be copied, the previous version starts again
- **Steam links in the Mod Manager** — the links in the mod list were dark blue on a dark background and are readable now
- **Error log size** — `error.log` no longer grows without limit
- **.NET security update** — the app now ships with .NET 10.0.16, which fixes two denial-of-service vulnerabilities in JSON processing (CVE-2026-128145, CVE-2026-136570)

## v1.2.0 — 2026-12-06

### New
- **Ukrainian UI** — the app can now be switched to Ukrainian in Settings and the first-run language modal. The web UI, backend messages, labels in the server INI editor, and SandboxVars categories are translated; restart nouns use «рестарт» while actions keep «перезапустити».
- **SteamCMD setup** — SteamCMD no longer has to be installed by hand: the app searches the configured path, the server folder (including portable copies), the app-managed folder, common locations, and `PATH`, and offers Download SteamCMD in Settings → Paths, Server update, and Mod Manager with progress and Cancel.
- **SteamCMD install safety** — the downloaded `steamcmd.exe` must carry a valid Valve signature; a failed download or extraction leaves an existing copy in place, and installs are blocked while a server update, Workshop download, or other server operation is running.

### Improved
- **Secondary tabs** — Statistics, Restarts, Config, RCON, Tools, Settings, and Help now follow the Server dashboard's hero-and-card layout, with a KPI strip and restart log in Statistics, a responsive tool grid, unified Settings/RCON cards, and corrected success-button contrast.
- **Aligned fields, compact settings** — text inputs and dropdowns share one height across the app, dashboard cards switch to two columns sooner, and Settings keeps the language switcher in the header with full-width folder and SteamCMD fields under **Files & folders**
- **Dark title bar** — the native window frame now matches the dark theme, including the caption, border, and title text on Windows 11.
- **Help tab** — the app version now comes from the running build instead of a hardcoded `1.1.0`, the upstream Discord/Donate buttons and community footer are gone, and the Discord Events description mentions mod updates.

### Fixed
- **App icon** — the window, taskbar, and shortcut icon now show the full artwork instead of a small logo surrounded by large transparent margins, with proper 16–256 px images for every size

## v1.1.1 — 2026-12-05

### New
- **Mod Manager truth & add flow** — Workshop IDs are now resolved from installed `mod.info`/`workshop.txt` metadata instead of pairing the two `server.ini` lists by position. Paste a Workshop URL or ID to detect its Mod IDs, preview the result, and append only missing entries to `WorkshopItems=` and `Mods=`; SteamCMD downloads the item when it is not installed yet, and the INI gets a `.bak` backup. The server must be stopped for downloads and INI writes

### Improved
- **Consistent icons** — navigation, buttons, headings, and tool cards use crisp SVG icons instead of platform emoji, so the UI looks the same on every Windows build
- **Styled dropdowns** — every dropdown now matches the app's dark theme instead of the white system list: rounded menu, hover highlight, accent checkmark on the current value, group headers, and dimmed unavailable entries. Dropdowns are as tall as text fields, open downward unless there is no room, and long values no longer run under the arrow
- **Restart warning feedback** — toggling the 10- and 5-minute restart warnings now writes immediately and confirms the save, or shows why it failed and restores the previous toggles

### Fixed
- **Player access level** — the Actions menu on a player row lists every access level with the current one marked, so choosing `none` removes admin rights; it no longer silently re-grants the `admin` default from the Actions card. Online and whitelist rows show each account's level
- **Player Management layout** — actions are grouped by purpose with their own inputs; clicking a player in the online list or the whitelist selects them and fills the SteamID, so Unban SteamID works for offline accounts. Row-menu actions that need details (teleport, item, XP) focus the field instead of failing, and the duplicate whitelist buttons are gone from the Actions card
- **Give XP** — sends Project Zomboid's `addxp "Player" Perk=amount` format with the game's perk IDs (Carpentry is `Woodwork`, First Aid is `Doctor`) instead of a command the server rejects; the skill list now includes the Build 42 skills such as Blacksmithing, Butchering, and Animal Care
- **Ban commands** — Ban and Ban SteamID no longer append a `true` argument that the game's `banuser` and `banid` commands do not define
- **Player command safety** — quotes in player names, reasons, and server messages no longer break RCON commands, access levels are checked against the known list, a whitelist password containing double quotes is refused instead of silently changed, and the password is no longer echoed to the console
- **Tool panel layout** — the Discord master switch sits beside its label, and tool panel headers keep their buttons on the right instead of wrapping them under the description
- **SteamCMD update lock** — Start, Stop, Restart, and mod-update restarts are blocked while a SteamCMD update is writing server files, with the affected buttons disabled; an update also refuses to start while a stop, restart, or mod-update restart is running
- **Close during maintenance** — the manager cannot close while a SteamCMD update, stop, restart, or mod-update restart is in progress, so a pending restart cannot start the server after the window closes and SteamCMD does not keep writing files in the background
- **Deferred mod restarts** — a mod update found while another server operation is running is no longer lost; the restart waits until the server is started or restarted, auto-restart waits while the server is offline or RCON is not configured, and identical failures are reported once. Cancelling the pending auto-restart skips the update it was scheduled for until a later update arrives
- **INI save over outside changes** — the server INI editor no longer overwrites `server.ini` changes made outside it, for example by the Mod Manager or the server itself; Save refuses and asks to reload the file first, and a clean editor reloads automatically after the Mod Manager adds a mod
- **Config save feedback** — two quick saves now track their own responses, so a late reply cannot clear newer unsaved edits; file-dialog errors no longer appear as a failed configuration save, SandboxVars Save waits until a pending load finishes like the INI editor, and app settings are replaced atomically so a failed settings save leaves the previous file intact
- **RCON hostnames** — the RCON host setting now accepts `localhost` and DNS names in addition to literal IP addresses, and host lookup respects the RCON timeout
- **Config reload safety** — Reload, Load, and Browse for the server INI and SandboxVars ask before discarding unsaved edits, and loading a profile warns when the editor has unsaved edits; a load response no longer overwrites edits made while it was loading, including edits made after confirming a discard, and a field edited back to its loaded value no longer counts as unsaved. A SandboxVars Browse error is now reported as a dialog error and no longer cancels a load that is still running
- **Collapsed config categories** — a collapsed category stays collapsed when another INI or SandboxVars file is loaded, instead of the state moving to whichever category takes its position
- **Server start detection** — the manager follows the running server’s actual `-cachedir` and confirms readiness by RCON or the current launch’s log marker; a portable server is no longer stuck on “Server is starting”
- **Process inspection resilience** — an access-denied or WMI process lookup no longer marks a running server offline, and a stale launcher no longer blocks a restart after Java has stopped
- **Reconnect to a running server** — reopening the manager with RCON disabled reads the current server session log, so the server no longer stays “unverified” until the next restart
- **Fast start failures** — if the launcher exits before Java starts, the dashboard goes offline immediately and the crash is recorded instead of waiting a minute in “starting”
- **Launcher diagnostics** — a non-zero start script exit is written to `error.log` with the exit code, launch id, PID, and BAT path; the server console also shows the exit code
- **RCON settings** — changed host, port, or password now apply to an active launch without restarting the manager
- **Safe stop without RCON** — without RCON, Stop, Restart, Stop & Close, and Steam updates are blocked with save/quit instructions; the manager never force-kills a running server without a clean save
- **Save confirmation** — Stop, Stop & Close, and Steam updates now save before quitting; stop/restart/close/update abort when RCON does not explicitly confirm the save. For these actions, automatic taskkill is only a last resort after save and quit
- **Post-kill verification** — after a forced kill the manager verifies that Java is gone and aborts instead of starting a second server, closing the manager, or continuing an update
- **Restart status** — “Restart routine finished” is logged only after RCON or the log confirms the new server is ready, not when its process starts
- **Rotated logs** — start detection reads dated log folders and handles log lines that are still being written
- **UI refresh** — a rebuilt EXE with the same version reloads the embedded UI instead of serving stale files
- **RCON-optional setups** — status falls back to the server log when RCON is disabled or unavailable instead of waiting for a marker in the wrong folder
- **Unverified status** — if the process is running but readiness cannot be confirmed, the dashboard and sidebar say so instead of staying orange forever
- **Data folder auto-detection** — when the Zomboid data folder is empty, Log Viewer, backups, and Settings use the selected/BAT `-cachedir`, `<ServerPath>\Zomboid`, or a neighboring `Zomboid` folder for a nested `server` install; Settings shows the detected path directly in the field and names its source
- **Explicit data path** — a configured Zomboid data folder is still kept when temporarily unavailable; if it points to the server install folder, Settings shows the detected data folder and a **Use auto** action instead of forcing manual typing, and the action is hidden when the manual folder already matches auto-detection
- **Server address** — the dashboard shows the game address from `server_browser_announced_ip` or `PublicIP` using `DefaultPort` (no `UDPPort` fallback) and brackets IPv6 hosts; otherwise it labels the RCON endpoint explicitly
- **Start button** — disabled and visibly greyed out (`aria-disabled`) while the server is online, starting, or its readiness is unverified; enabled again in `offline`
- **Stale updates** — late status and process-exit events from a previous launch no longer trigger false Discord notices or crash records
- **Discord restart notice** — sent only once per confirmed launch, never on a stale or unverified signal

## v1.1.0

### New
- **Server update (SteamCMD)** — update the Project Zomboid dedicated server from a new Tools tile; checks Steam first and skips the download when already up to date
- **Steam branch setting** — choose B42 Stable (`public`, default), Build 41 (`legacy41`), or legacy B42 beta (`42.19`) under Settings → Paths
- **SteamCMD path** — configure where SteamCMD lives under Settings → Paths
- **Manual Mod Mapping** — optional mapping when one Workshop item contains several Mod IDs: define a friendly name and group them in the mod list; mod-update notifications (including Discord) use that name and the full Mod ID list instead of a single guessed entry
- **Bilingual UI (English & German only)** — all user-visible text in the web UI and backend logs/toasts follows the language chosen in Settings; French, Spanish, and other partial translations were removed to keep EN/DE complete
- **Startup update check** — after launch, prompts Yes/No when a newer app version is available on GitHub (same update path as Help → Update)
- **Discord message style** — server/restart/mod-update notifications use a simple single-line format (`emoji **Game Server** – …`)

### Improved
- **Update pre-check** — compares against the correct Steam branch (B42 Stable uses `public`, not the old `42.19` beta) so false “update available” prompts are avoided
- **Installed version detection** — reads game version from recent server logs only (ignores stale log lines older than the installed `projectzomboid.jar`)
- **Cleaner update console** — SteamCMD noise is filtered; progress appears as compact percentage lines
- **Update flow** — server is not stopped until an update is actually needed; confirmation dialog before download
- **UI cleanup** — removed unused Network & Access “Server admins” block and redundant tip/hint texts (Config, Settings, Restart Warnings)
- **Mod Update Auto-Restart** — more compact card; warn minutes and restart delay share one value; cancel sends a Discord skip notice
- **Discord restart message** — “Server is restarting” notes that load can take up to 10 minutes
- **Server tab dashboard** — status/players cards, live CPU/memory/disk meters, cleaner console; orange “Server is starting” until the server is fully up

### Fixed
- **SandboxVars.lua** — settings stored as Lua tables (common with mod option blocks) no longer show only `{` in the Config editor; they appear as readable multi-line text and are saved back without corrupting the file
- **Wrong update target** — server update no longer pointed at the `42.19` unstable branch when B42 Stable (`42.20.x`) was intended
- **Mixed-language UI** — hardcoded German backend strings and untranslated UI fragments replaced with centralized localization (`AppLocalizer` + `i18n.js`)
- **Discord “server online”** — sent only after `SERVER STARTED` in the log, not when the process launches
- **Server Online status** — UI (and sidebar) show Online only after `SERVER STARTED`, same as Discord
- **Stop/kill safety** — only Project Zomboid Java processes are terminated (command line / path fingerprint); other Java apps are left alone
- **Close while server running** — confirmation dialog: stop & close, leave running in background, or cancel
- **Broken config.json** — damaged settings are backed up as `config.json.broken.<timestamp>` with a clear warning instead of a silent reset
- **Wait-for-empty warnings** — chat warning no longer promises a fixed “in X minutes” countdown when waiting for an empty server
- **Orphan console cleanup** — only manager-launched or fingerprint-matched StartServer consoles are closed
- **Scheduled restart while offline** — skipped with a clear log line instead of a pointless RCON failure
- **Start/Stop races** — rapid Start/Stop/Restart and mod-update flows no longer overlap; stale process-exit events cannot clear a newer boot watch
- **Warn-minutes `0`** — value `0` is preserved in the UI (no longer forced back to `5`)

## v1.0.9 — Big Update

This release adds four major tools — **Log Analyzer**, **Config Profiles**, **Whitelist Manager**, and a **Statistics** dashboard — and makes the app feel faster and lighter in daily use: quicker backups, smoother Server-tab updates, faster startup, and less background work when you are not looking at a feature.

### Log Analyzer
Browse server logs in a readable table instead of a wall of raw text. Logs are loaded from your configured server `logs` folder and `Zomboid\Logs`.

- Filter by level (All / LOG / WARN / ERROR) and by category
- Search the message text; matching rows are highlighted
- ERROR and WARN rows are tinted so problems stand out
- Click a row to see the surrounding raw lines (including stack traces)
- **System Info** and **Mod Info** panels pull useful header details out of the log
- Right-click a row to copy the full line or just the message
- Large files load in the background with progress and paging so the UI stays responsive
- Closing the analyzer (or switching to another tool) frees the loaded log from memory

### Config Profiles
Save and switch complete server setups from the Config tab — each profile stores the active **server.ini** and matching **SandboxVars.lua**.

- **Save Current as Profile** — name it and keep a full copy under your app data folder
- See when a profile was created and when it was last applied
- **Load Profile** — confirms first, backs up what you have now, applies the profile, reloads the editors, then offers a restart (or apply on the next restart)
- Rename or delete profiles anytime (delete asks for confirmation)

### Whitelist Manager
A dedicated **Whitelist** section in Player Management for closed servers (`Open=false`).

- Lists accounts from the world database: username, access level, SteamID, banned flag
- **Add User** — username + password via RCON (`adduser`)
- **Remove** — with confirmation via RCON
- If the server is open (`Open=true`), an info note explains that the whitelist is not enforced — nothing in Config is changed automatically

### Statistics
A new **Statistics** tab tracks how your server behaved over time (separate from the live hardware meters on the Server tab).

- While the dedicated server is running, the app quietly records player count, CPU, RAM, and free disk space (every 1–5 minutes, default 2)
- Charts for players and for CPU/RAM, with **24h / 7 days / 30 days** ranges
- Restart history with reason: scheduled, manual, mod-update, or unexpected exit
- Uptime % for the selected range, plus planned vs unexpected downtime
- History is kept for a configurable number of days (default 30) and cleaned up automatically
- Stops when you close the app; overhead stays low

### Smoother & faster
Everyday use should feel lighter — especially with the Server tab open, during long sessions, and when making backups.

**Backups**
- Saves are packed into a single **zip** (configs + Multiplayer world) instead of copying endless loose files
- Progress appears in a small corner panel — you can keep using other tabs while a backup runs
- You can **cancel** a running backup; incomplete files are cleaned up
- Manual **Backup Now** and scheduled backups use the same fast path
- In testing, a large synthetic save finished in about **7 seconds** (previously reported as **20+ minutes** with the old copy approach)

**Server tab & live status**
- Hardware meters and server status only poll while the **Server** tab is open
- Coming back to Server refreshes status right away
- Hardware details that rarely change (CPU name, totals, ports) are cached instead of re-read constantly
- Live CPU/RAM updates about every 3 seconds; free disk space less often

**RCON & consoles**
- RCON keeps one shared connection for commands, broadcasts, player actions, and status checks (reconnects automatically if needed)
- Server and RCON consoles keep the last **500** lines so long sessions do not grow without limit

**Background work & startup**
- Restart schedule, backup schedule, chat broadcaster, and Discord hourly messages share one lightweight timer — same schedules as before, less idle overhead
- Settings are written to disk in short batches when many small changes happen quickly; a full **Save settings** and closing the app still write immediately
- The app postpones non-essential background work until the UI is ready, and Tools panels wire themselves the first time you open them — so the main window becomes usable sooner
- CPU usage metering starts when you first open the Server tab, not at launch

## v1.0.8

### New
- **Mod Update Auto-Restart** — optional automatic clean restart when Steam Workshop mods update (warn players, optional wait-until-empty with max wait, save → quit → start)
- Manual controls: Check for Mod Updates Now, Restart Now, Schedule Restart In…, Cancel Pending Restart, with live status on the Restarts tab

### Notes
- Polls Workshop about every 15 minutes while Auto-Restart is enabled (plus on-demand Check Now)
- When Auto-Restart is off, mod updates still only notify Discord (v1.0.7 behavior)
- Settings saved under `ModUpdateAutoRestart` in `config.json`

## v1.0.7

### New
- **Mod update detection** — on restart, checks Steam Workshop `time_updated` for configured Workshop IDs and can notify Discord when mods changed (state stored in `%LocalAppData%\ZomboidManager\mod_update_state.json`)
- **Discord Event templates** — five configurable notification events with enable toggles, editable message templates, placeholders, live preview, and collapsible accordion UI (saved as `DiscordEvents` in `config.json`)
- **Broadcaster Send Now** — manually send any of the five broadcast slots via RCON without changing its schedule

### Improved
- **Admin Command Reference** — fixed loading under WebView2 `file://` (data loaded via the app bridge); expanded Build 42 command dataset from the official wiki
- **Server Broadcaster** — collapsible message slots (summary line when collapsed); send path centralized for easier future chat-command swaps (`servermsg` remains the vanilla mechanism)
- **Discord restart messages** — “Server started after restart (PID …)” renamed to **Server restarted**; PID removed from Discord-facing text (still logged in the app console)

### Discord events (configurable)
- Restart routine started
- Scheduled restart triggered
- Server restarted
- Mods updated (only when Workshop timestamps changed)
- Custom hourly message (hours picker unchanged)

### Placeholders
- Common: `{time}`, `{date}`, `{datetime}`
- Scheduled / custom hourly: `{hour}`
- Server restarted / Mods updated: `{mods}`

### Notes
- Vanilla Project Zomboid has no RCON command for normal global chat lines; the Broadcaster still uses `servermsg` (red admin banner). True chat feed needs a server-side mod.
- Master Discord webhook switch must be on; disabled event toggles send nothing for that event

## v1.0.6

### New
- **Restart Warnings** — custom shutdown message plus optional 10- and 5-minute chat announcements before scheduled restarts (existing 1-minute warning unchanged)
- **Server Broadcaster** — schedule up to 5 one-time or recurring chat messages via RCON
- **Automatic Backups** — weekly or one-time backup scheduling (manual Backup Now unchanged)
- **Log Viewer** — browse important logs from your server `logs` folder and `Zomboid\Logs`
- **Admin Command Reference** — searchable Build 42 admin commands (English/German keywords)
- **Server Hardware panel** — live CPU, RAM, and disk usage, plus configured ports

### Improved
- **Player Management** — search, per-player action menu, godmode/invisible, teleport, give item/XP, ban by SteamID
- **Settings** — smarter startup `.bat` auto-detect and Browse button for the start file
- **Config editor** — “Mods & Workshop” only shows Workshop/Mod IDs; SandboxVars.lua gets its own categories
- **Consoles** — timestamps on Server Control and RCON output; slightly more compact server console
- **App icon** — correct icon in the window title bar and Windows taskbar

### Notes
- Configure server folder + Zomboid data path in Settings so Log Viewer and backups work
- Pre-restart announcements only run while the restart scheduler is active
