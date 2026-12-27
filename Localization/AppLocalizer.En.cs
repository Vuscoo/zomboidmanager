using System.Collections.Frozen;

namespace ZomboidManager;

public static partial class AppLocalizer
{
    private static FrozenDictionary<string, string> BuildEn() =>
        new Dictionary<string, string>
        {
            // SteamCMD update
            ["steamcmd.downloadOffer"] = "SteamCMD is required for this action. Download it now?",
            ["steamcmd.downloading"] = "Downloading SteamCMD… {0}%",
            ["steamcmd.extracting"] = "Extracting SteamCMD…",
            ["steamcmd.bootstrapping"] = "Initializing SteamCMD (first launch)…",
            ["steamcmd.selfUpdate"] = "SteamCMD is updating itself…",
            ["steamcmd.installed"] = "SteamCMD is ready.",
            ["steamcmd.installFailed"] = "SteamCMD installation failed: {0}",
            ["steamcmd.downloadBusy"] = "A SteamCMD download is already running.",
            ["steamcmd.installBlocked"] =
                "SteamCMD cannot be installed while a server update, Workshop download, or server operation is running.",
            ["steamcmd.installCancelled"] = "SteamCMD installation cancelled.",
            ["steamcmd.searching"] = "Looking for SteamCMD…",
            ["steamcmd.notInstalled"] = "SteamCMD is not installed. Use Download SteamCMD in Settings → Paths.",
            ["steamcmd.alreadyRunning"] = "A server update is already running.",
            ["steamcmd.blockedByMaintenance"] =
                "Cannot update the server while a start, stop, or restart is in progress.",
            ["steamcmd.confirm"] =
                "Check and update to the latest B42 Stable branch. If needed, the server will be stopped. Continue?",
            ["steamcmd.checking"] = "Checking B42 Stable update…",
            ["steamcmd.serverPathMissing"] = "Server path not configured.",
            ["steamcmd.stoppingServer"] = "Stopping server for update…",
            ["steamcmd.stopFailed"] = "Server could not be stopped safely; update aborted.",
            ["close.stopFailed"] = "Stop & Close failed: {0}",
            ["steamcmd.stopUnverified"] = "Could not verify that the server stopped; update aborted.",
            ["steamcmd.running"] = "SteamCMD update running…",
            ["steamcmd.couldNotStart"] = "SteamCMD could not be started.",
            ["steamcmd.finished"] = "B42 Stable update finished.",
            ["steamcmd.finishedStartServer"] = " Start the server once to verify the version in the log.",
            ["steamcmd.finishedVersion"] = " Version: {0}.",
            ["steamcmd.errorCode"] = "SteamCMD error (code {0}).",
            ["steamcmd.failed"] = "Update failed: {0}",
            ["steamcmd.toastUpToDate"] = "Server is already up to date.",
            ["steamcmd.toastSuccess"] = "Server updated successfully!",
            ["steamcmd.statusInProgress"] = "Update in progress…",
            ["steamcmd.statusChecking"] = "Checking for updates…",
            ["steamcmd.statusStopping"] = "Stopping server…",
            ["steamcmd.statusRunning"] = "Running SteamCMD update…",
            ["steamcmd.checkUnclear"] = "Could not verify update status — update will run.",
            ["steamcmd.upToDate"] =
                "B42 Stable is up to date (Steam: already installed). Start the server once to see the version in the log.",
            ["steamcmd.upToDateVersion"] = "B42 Stable is up to date (version {0}).",
            ["steamcmd.updateStarting"] = "B42 Stable update will start (version {0})…",
            ["steamcmd.updateStartingNoVersion"] = "B42 Stable update will start…",
            ["steamcmd.branchMismatch"] = "Installed branch is beta {0}, target is {1}.",
            ["steamcmd.branch.b42Stable"] = "B42 Stable",
            ["steamcmd.branch.build41"] = "Build 41",
            ["steamcmd.branch.b42Unstable"] = "B42 Unstable (42.19)",
            ["steamcmd.branch.beta"] = "beta {0}",

            // Settings / general
            ["settings.saved"] = "Settings saved.",
            ["settings.zomboidAutoDetected"] = "Auto: {0} (from {1})",
            ["settings.zomboidAutoPending"] = "Auto: {0} (from {1}; folder not created yet)",
            ["settings.zomboidAutoNotFound"] = "Auto: data folder not detected yet.",
            ["settings.zomboidExplicitMissing"] = "Configured data folder is not available: {0}",
            ["settings.zomboidExplicitMissingSuggestion"] =
                "Configured data folder is not available: {0}. Detected: {1} ({2})",
            ["settings.zomboidInstallFolder"] =
                "The configured folder looks like the server install folder. Detected data folder: {0} ({1})",
            ["settings.zomboidInstallFolderNoSuggestion"] =
                "The configured folder looks like the server install folder; no data folder was detected automatically.",
            ["settings.zomboidAmbiguousAuto"] =
                "Several possible data folders were found. Select the correct one with Browse.",
            ["settings.zomboidAutoEnabled"] = "Zomboid data folder: automatic detection enabled.",
            ["settings.steamCmdPathSaved"] = "SteamCMD path saved: {0}",
            ["settings.steamCmdPathSaveFailed"] = "The SteamCMD path could not be saved: {0}",
            ["settings.zomboidManualOverride"] =
                "Manual data folder. Use auto to detect it from the server folder.",
            ["settings.zomboidMatchesAuto"] =
                "This folder matches the auto-detected data folder.",
            ["settings.zomboidSource.actualCachedir"] = "server command line",
            ["settings.zomboidSource.startBat"] = "start BAT",
            ["settings.zomboidSource.explicit"] = "manual selection",
            ["settings.zomboidSource.userPath"] = "Zomboid user path",
            ["settings.zomboidSource.ini"] = "loaded INI",
            ["settings.zomboidSource.portable"] = "server folder",
            ["settings.zomboidSource.sibling"] = "nearby Zomboid folder",
            ["settings.zomboidSource.userProfile"] = "user profile",
            ["settings.zomboidSource.none"] = "unknown",
            ["hours.saved"] = "Restart times saved: {0}",
            ["hours.none"] = "(none)",

            // Server control
            ["server.alreadyOnline"] = "Server already appears online (Java process detected). Press Stop first, then Start.",
            ["server.starting"] = "Starting: {0}",
            ["server.consoleOpened"] = "Server console opened (PID {0}).",
            ["server.startFailed"] = "Start failed: {0}",
            ["server.stoppingRcon"] = "Stopping via RCON quit...",
            ["server.stopCompleted"] = "Stop completed.",
            ["server.startBatMissing"] = "Start file not found. Configure Server folder + Start .bat in Settings.",
            ["server.alreadyOnlineShort"] = "Server already online. Press Stop first, then Start.",
            ["server.startRequested"] = "Server start requested — console window should open.",
            ["server.startedMarkerTimeout"] =
                "Timed out waiting for *** SERVER STARTED *** (20 min) — server may have failed to finish booting.",
            ["server.startedMarkerWatchFailed"] = "Server-start watch failed: {0}",
            ["server.readinessUnverified"] =
                "Server readiness was not confirmed. Checked logs: {0}",
            ["server.readinessUnverifiedNoLogs"] =
                "Server readiness was not confirmed; no log files were found.",
            ["server.processExited"] = "[server process exited]",
            ["server.consoleExited"] = "[server console closed; Java process is still running]",
            ["server.noRestartYet"] = "No restart in this session yet",

            // RCON
            ["rcon.noResponse"] = "No response from server.",
            ["rcon.connectionOk"] = "Connection successful",
            ["rcon.noCommand"] = "No command entered.",
            ["rcon.emptyResponse"] = "(empty response)",
            ["rcon.noRconResponse"] = "No RCON response.",
            ["rcon.prefix"] = "RCON: {0}",
            ["rcon.response"] = "RCON response: {0}",

            // Config / INI
            ["config.noIniLoaded"] = "No INI loaded. Please load a server.ini in the Config tab first.",
            ["config.iniSaved"] = "Configuration saved!",
            ["config.iniChangedOnDisk"] =
                "server.ini was changed outside the editor (for example by the Mod Manager). Nothing was saved. Reload the file, then apply your changes again.",
            ["config.error"] = "Error: {0}",
            ["config.dialogError"] = "Dialog error: {0}",
            ["config.sandboxSaved"] = "SandboxVars saved.",
            ["config.sandboxNotFound"] =
                "SandboxVars.lua not found. Set Zomboid data path and load a server.ini first.",
            ["config.profileSaved"] = "Profile '{0}' saved.",
            ["config.profileApplied"] = "Profile '{0}' applied.",
            ["config.profileRenamed"] = "Profile renamed to '{0}'.",
            ["config.profileDeleted"] = "Profile deleted.",
            ["config.noBatFound"] = "No .bat files found — please select the startup file manually.",
            ["config.startBatAuto"] = "Startup file auto-detected: {0}",
            ["config.multipleBat"] = "Multiple .bat files found — please select the startup file manually.",

            // File dialogs
            ["dialog.sandboxVars"] = "Select SandboxVars.lua",
            ["dialog.serverIni"] = "Select Project Zomboid server configuration",
            ["dialog.serverFolder"] = "Select Project Zomboid server folder (folder with StartServer64.bat)",
            ["dialog.zomboidData"] = "Select Zomboid data folder (folder with 'Server' subfolder, e.g. …\\Zomboid)",
            ["dialog.logFile"] = "Open log file",
            ["dialog.startBat"] = "Select server startup .bat file",
            ["dialog.luaFiles"] = "Lua files",
            ["dialog.iniFiles"] = "INI files",
            ["dialog.batFiles"] = "Batch files",
            ["dialog.logFiles"] = "Log files",
            ["dialog.allFiles"] = "All files",

            // Backup
            ["backup.cancelRequested"] = "Backup cancel requested.",
            ["backup.restoreRunning"] = "A backup is being restored. Wait for it to finish.",
            ["backup.restoreNotFound"] = "Backup not found: {0}",
            ["backup.restoreServerRunning"] = "Stop the server before restoring a backup. Nothing was changed.",
            ["backup.restoreStopPrompt"] = "The server is still running. Save, stop it, and restore {0}?\n\nConnected players are disconnected.",
            ["backup.restoreStoppingServer"] = "Saving and stopping the server…",
            ["backup.restoreStopFailed"] = "The server could not be stopped, so nothing was restored: {0}",
            ["backup.restoreDone"] = "Backup {0} restored ({1} files). The previous state was saved as {2}.",
            ["backup.restoreDoneNoSafety"] = "Backup {0} restored ({1} files).",
            ["backup.restoreCancelled"] = "Restore cancelled. Nothing was changed.",
            ["backup.restoreInvalid"] = "This backup is damaged or not valid, nothing was changed: {0}",
            ["backup.restoreNoDataFolder"] = "The Zomboid data folder is not configured or missing.",
            ["backup.restoreNoSpace"] = "Not enough free disk space to restore (needed / free): {0}",
            ["backup.restoreSafetyFailed"] = "The current state could not be saved first, so nothing was changed: {0}",
            ["backup.restoreFailed"] = "Restore failed, the previous files were kept: {0}",
            ["backup.restoreRollbackFailed"] = "Restore failed and some files could not be put back. Do not start the server. The previous files are in {0} and in the backup {1}.",
            ["backup.savingWorld"] = "Saving the world first…",
            ["backup.notSavedNoRcon"] = "The server was running without RCON, so the world could not be saved first; recent progress may be missing.",
            ["backup.notSavedUnconfirmed"] = "The server did not confirm saving first, so recent progress may be missing ({0}).",
            ["backup.pruned"] = "Deleted {0} old backup(s): {1}",
            ["backup.pruneFailed"] = "Old backups could not be deleted: {0}",
            ["backup.keepSaved"] = "Old backups are deleted automatically, the newest {0} are kept.",
            ["backup.keepAllSaved"] = "All backups are kept.",
            ["backup.scheduleSaved"] = "Backup schedule saved.",
            ["backup.alreadyRunning"] = "A backup is already in progress.",
            ["backup.scheduledTriggered"] = "Scheduled backup triggered.",
            ["backup.oneTimeDisabled"] = "One-time backup schedule disabled after run.",
            ["backup.completed"] = "Scheduled backup completed: {0}",
            ["backup.resultCreated"] = "Backup created ({0} files → {1}).",
            ["backup.cancelled"] = "Scheduled backup cancelled.",
            ["backup.cancelledMessage"] = "Backup cancelled.",
            ["backup.failed"] = "Scheduled backup failed: {0}",

            // Broadcast
            ["broadcast.saved"] = "Broadcast messages saved.",
            ["broadcast.invalidSlot"] = "Invalid broadcast slot.",
            ["broadcast.emptyMessage"] = "Message text is empty.",
            ["broadcast.serverOffline"] = "Server offline — message not sent.",
            ["broadcast.sentNow"] = "Slot {0} sent now.",
            ["broadcast.rconFailed"] = "RCON send failed.",
            ["broadcast.logSendNowCommand"] = "Broadcast slot {0} send-now: {1}",
            ["broadcast.logSentNowUnchanged"] = "Broadcast slot {0} sent now (schedule unchanged).",
            ["broadcast.logSendNowFailed"] = "Broadcast slot {0} send-now failed: {1}",
            ["broadcast.logSkippedOffline"] = "Broadcast slot {0} skipped (server offline).",
            ["broadcast.logFailedRcon"] = "Broadcast slot {0} failed (RCON): {1}",
            ["broadcast.logSent"] = "Broadcast slot {0} sent.",
            ["broadcast.logFailed"] = "Broadcast slot {0} failed: {1}",

            // Mod updates
            ["mods.autoRestartSaved"] = "Mod Update Auto-Restart settings saved.",
            ["modRestart.defaultWarning"] =
                "A mod has been updated. The server will restart in {minutes} minutes to apply the update.",
            ["modRestart.warningWaitingEmpty"] =
                "A mod has been updated. The server will restart when empty (at latest in {0} minutes).",
            ["modRestart.restartingNow"] = "Restarting now",
            ["mods.noWorkshopIds"] = "No Workshop IDs configured (load a server.ini in Config first).",
            ["mods.noUpdates"] = "No mod updates detected.",
            ["mods.updated"] = "Mods updated: {0}",
            ["mods.checkFailed"] = "Mod update check failed: {0}",
            ["mods.restartDeferredMaintenance"] =
                "Mod updates found ({0}). The restart is pending until the server is started or restarted.",
            ["mods.restartDeferredOffline"] =
                "Mod updates found ({0}). The server is offline; the restart will wait until the server is started.",
            ["mods.restartDeferredRcon"] =
                "Mod updates found ({0}). RCON is not configured; auto-restart will wait until RCON is set up.",
            ["mods.manualCheck"] = "Manual Workshop mod update check…",
            ["mods.scheduledCheck"] = "Scheduled Workshop mod update check…",
            ["mods.workshopUpdatesDetected"] = "Workshop updates detected: {0}",
            ["mods.restartAbortedNoBat"] = "Mod-update restart aborted: start file not found.",
            ["mods.restartAbortedInProgress"] = "Mod-update restart aborted: another restart is in progress.",
            ["mods.pendingRestartCancelled"] = "Mod-update pending restart cancelled.",
            ["mods.noPendingRestart"] = "No cancellable mod-update restart pending.",
            ["mods.autoRestartFailed"] =
                "Mod update was detected but automatic restart failed and needs manual attention: {0}",
            ["mods.autoRestartFailedDiscord"] =
                "🔔 **Game Server** – Mod update restart failed: {0}",

            // Mod Manager: add Workshop mod
            ["modAdd.busy"] = "Another mod check is already running.",
            ["modAdd.invalidId"] = "Enter a numeric Workshop ID or a Steam Workshop URL.",
            ["modAdd.noIni"] = "Load a server.ini in Config first.",
            ["modAdd.failed"] = "Mod Manager error: {0}",
            ["modAdd.steamCmdMissing"] =
                "SteamCMD is not installed. Download it in Settings or use the Download SteamCMD button.",
            ["modAdd.stopForDownload"] =
                "The server is running, so SteamCMD was not started. Stop the server to download missing metadata.",
            ["modAdd.downloadDone"] = "Workshop item downloaded.",
            ["modAdd.downloadCancelled"] = "Workshop download cancelled.",
            ["modAdd.downloadFailed"] = "Workshop download failed: {0}",
            ["modAdd.downloadStillRunning"] =
                "SteamCMD did not stop. Close it manually before starting the server or adding another mod.",
            ["modAdd.steamSuggestionWarning"] =
                "Mod IDs were read from the Steam description. Verify them before applying.",
            ["modAdd.needsManualModIds"] = "No Mod IDs were found. Enter them manually.",
            ["modAdd.scanWarnings"] =
                "Some installed mod metadata could not be read. See the log for details.",
            ["mods.selectWorkshopFolder"] =
                "Select the server's Workshop content folder (steamapps\\workshop\\content\\108600 or workshop\\content\\108600), or its parent folder.",
            ["mods.workshopFolderInvalid"] =
                "The selected Workshop folder does not exist.",
            ["mod.searchingWorkshopFolder"] =
                "Searching the local drives for the server's Workshop content folder…",
            ["mod.workshopFolderNotFound"] =
                "The server's Workshop content folder was not found automatically. Use Locate Workshop folder once.",
            ["modAdd.blockedMaintenance"] =
                "A server operation is in progress. Wait for it to finish.",
            ["modAdd.blockedServerRunning"] =
                "Stop the server before downloading or writing server.ini.",
            ["modAdd.stopUnverified"] =
                "Could not verify that the server is stopped. Check the server process and try again.",
            ["modAdd.previewExpired"] =
                "The preview is no longer valid because the server.ini or its target changed. Check the mod again.",
            ["modAdd.saved"] = "Mod added to server.ini.",
            ["modAdd.alreadyConfigured"] =
                "The Workshop item and its Mod IDs were already configured.",

            // Scheduler
            ["crash.enabled"] = "The server is restarted automatically after a crash.",
            ["crash.disabled"] = "The server is no longer restarted automatically after a crash.",
            ["crash.deliberate"] = "The server was shut down normally.",
            ["crash.detected"] = "The server ended unexpectedly (exit code {0}).",
            ["crash.restarting"] = "Crash detected: the server starts again in {0} seconds.",
            ["crash.restartSkipped"] = "Automatic restart after the crash was skipped because the server is already running or another server action is in progress.",
            ["crash.limitReached"] = "The server crashed again after {0} automatic restarts within {1} minutes. It stays off until you start it.",
            ["steamcmd.backupBusy"] = "A backup is already running. Start the update again when it is finished.",
            ["steamcmd.statusBackup"] = "Creating a backup before the update…",
            ["steamcmd.backupFailed"] = "The backup was not created, so the server was not updated.",
            ["steamcmd.statusWarned"] = "Players were warned, the server stops in one minute…",
            ["steamcmd.playerWarning"] = "The server stops in 1 minute for an update!",
            ["app.alreadyOpen"] = "Zomboid Manager is already open. A second window would run scheduled restarts and backups twice.\n\nOpen it anyway?",
            ["restart.waitingForBackup"] = "A backup is running. The restart continues when it is finished…",
            ["scheduler.started"] = "Scheduler started.",
            ["scheduler.stopped"] = "Scheduler stopped.",
            ["scheduler.restartHour"] = "Restart triggered for {0}.",
            ["scheduler.preAnnounce"] = "Pre-restart announcement ({0} min) for upcoming restart at {1}.",
            ["scheduler.scheduledRestart"] = "Scheduled restart triggered ({0}).",
            ["scheduler.preAnnounceResponse"] = "Pre-restart announcement ({0} min) response: {1}",
            ["scheduler.preAnnounceFailed"] = "Pre-restart announcement ({0} min) failed: {1}",

            // Restart routine
            ["restart.routineStarted"] = "Restart routine started.",
            ["restart.startFile"] = "Start file: {0}",
            ["restart.waiting55"] = "Waiting 55 seconds...",
            ["restart.waiting5"] = "Waiting 5 seconds...",
            ["restart.javaKill"] = "Fallback: Project Zomboid Java still running — forcing KillServerTree.",
            ["restart.cleanShutdown"] = "No Project Zomboid Java left — clean shutdown succeeded.",
            ["restart.startingServer"] = "Starting server: {0}",
            ["restart.serverStarted"] = "Server started (PID {0}).",
            ["restart.error"] = "Error in restart routine: {0}",
            ["restart.inProgress"] = "Restart already in progress.",
            ["restart.cannotSchedule"] = "Cannot schedule: a restart is already in progress.",
            ["restart.skipped"] = "Restart skipped — server already offline.",
            ["restart.startAborted"] = "Server start aborted: start file not found at {0}",
            ["restart.routineFinished"] = "Restart routine finished.",
            ["restart.modUpdateCheckSkipped"] = "Mod update check skipped: {0}",
            ["restart.discordModUpdateNote"] = "Discord mod update note: {0}",
            ["restart.skippedInProgress"] = "Restart skipped (a restart is already in progress).",
            ["restart.waitingCleanShutdown"] = "Waiting for the server to shut down (up to {0} seconds)…",
            ["restart.warningRconUnavailable"] = "RCON is unavailable ({0}) — skipping the 1-minute warning.",
            ["restart.quitRconFailed"] = "RCON quit failed ({0}) — waiting for shutdown before force-stop.",
            ["restart.saveFailedAbort"] = "RCON save failed ({0}) — restart aborted to avoid data loss.",
            ["restart.stopUnverified"] = "Could not verify that the server stopped — restart aborted to avoid two servers.",
            ["server.rconRequiredRestart"] = "RCON is not configured. Restart is blocked to avoid data loss; type save and quit in the server console.",
            ["server.rconRequiredStop"] = "RCON is not configured. Stop is blocked to avoid data loss; type save and quit in the server console.",
            ["server.rconStopFailed"] = "RCON quit failed ({0}); the server was not force-stopped to avoid data loss.",
            ["server.rconSaveFailed"] = "RCON save failed ({0}); stop aborted to avoid data loss.",
            ["server.stopUnverified"] = "The server could not be verified as stopped; it may still be running.",
            ["restart.warning10"] = "Server is restarting in 10 minutes, please find a safe place!",
            ["restart.warning5"] = "Server is restarting in 5 minutes, better stop fighting!",
            ["restart.warning1"] = "Server restart in 1 minute!",
            ["restart.warningOther"] = "Server restarting in {0} minutes!",

            ["config.brokenTitle"] = "Settings file damaged",
            ["config.brokenBody"] =
                "Your config.json could not be read and was reset to defaults.\n\nBackup:\n{0}\n\nPlease re-check Settings (paths, RCON, Discord, schedules).",
            ["config.brokenNoBackup"] = "(backup could not be created)",
            ["config.brokenDetail"] = "Details: {0}",
            ["config.brokenLog"] = "WARNING: config.json was damaged — reset to defaults. Backup: {0}",

            ["close.title"] = "Zomboid Manager",
            ["close.heading"] = "Server is still running",
            ["close.body"] =
                "The Project Zomboid server appears to be running. What should happen when you close the manager?",
            ["close.stopAndClose"] = "Stop server & close",
            ["close.leaveRunning"] = "Leave running in background",
            ["close.updateInProgress"] =
                "A SteamCMD update is running. Wait for it to finish before closing Zomboid Manager.",
            ["close.steamCmdInstallInProgress"] =
                "SteamCMD is being installed. Wait for it to finish before closing Zomboid Manager.",
            ["close.steamCmdInstallCancelPrompt"] =
                "SteamCMD is being installed. Cancel the installation and close Zomboid Manager?",
            ["close.maintenanceInProgress"] =
                "A server operation is in progress. Wait for it to finish before closing Zomboid Manager.",

            // App self-update
            ["appUpdate.inProgress"] = "An update is already in progress.",
            ["appUpdate.checking"] = "Checking for updates…",
            ["appUpdate.downloading"] = "Updating to {0}…",
            ["appUpdate.downloadingProgress"] = "Updating to {0}… {1}%",
            ["appUpdate.restarting"] = "Restarting into {0}…",
            ["appUpdate.failed"] = "Update failed: {0}",
            ["appUpdate.couldNotOpenLink"] = "Could not open link: {0}",
            ["appUpdate.startupTitle"] = "Update Available",
            ["appUpdate.startupPrompt"] = "A new update is available ({0}). Do you want to update now?",

            // Discord
            ["discord.workshopReadFailed"] = "Could not read Workshop IDs from ini: {0}",
            ["discord.notifyFailed"] = "Discord notify failed: {0}",
            ["discord.notifyError"] = "Discord notify error: {0}",
            ["discord.hourlyPosted"] = "Discord custom hourly event posted ({0}:00).",
            ["discord.testMessage"] = "🔔 Zomboid Manager test message — webhook is working.",

            // Players / whitelist
            ["player.invalidAction"] = "Invalid player action or missing fields.",

            // Log analyzer
            ["logs.noLogLoaded"] = "No log loaded.",
            ["logs.pathOutside"] = "Path is outside configured log folders.",
            ["logs.adminCommandsMissing"] = "admin_commands.json not found.",
            ["logs.adminCommandsInvalid"] = "admin_commands.json has no commands array.",

            // Stats
            ["stats.hardwareFailed"] = "Hardware stats failed: {0}",

            // Manual mod mapping
            ["modMapping.notInList"] =
                "Mod ID '{0}' is mapped to Workshop {1} but is not in the configured Mods= list.",

            // Server process manager (forwarded)
            ["player.warnMessage"] = "Warning for {0}: {1}",
            ["player.banExpired"] = "The temporary ban of {0} is over and was lifted.",
            ["player.noteSaved"] = "Note saved.",
            ["discordStatus.updated"] = "Updated {0}",
            ["discordStatus.state"] = "Status",
            ["discordStatus.players"] = "Players",
            ["discordStatus.nextRestart"] = "Next restart",
            ["discordStatus.online"] = "Online",
            ["discordStatus.starting"] = "Starting",
            ["discordStatus.unverified"] = "Unknown",
            ["discordStatus.offline"] = "Offline",
            ["discordStatus.failed"] = "The Discord status message could not be updated: {0}",
            ["commands.saved"] = "Commands saved.",
            ["commands.failed"] = "Scheduled command failed: {0} ({1})",
            ["cpu.applied"] = "CPU settings were applied to the server.",
            ["cpu.failed"] = "CPU settings could not be applied: {0}",
            ["tray.open"] = "Open Zomboid Manager",
            ["tray.exit"] = "Exit",
            ["tray.hintTitle"] = "Zomboid Manager keeps running",
            ["tray.hintBody"] = "Schedules and backups stay active. Use the icon next to the clock to open the window or exit the app.",
            ["notify.onlineTitle"] = "Server is online",
            ["notify.onlineBody"] = "The server is ready, players can join.",
            ["notify.crashTitle"] = "Server crashed",
            ["disk.lowTitle"] = "Low disk space",
            ["disk.low"] = "These drives are running out of space: {0}. Backups and saves may fail.",
            ["settings.optionFailed"] = "The setting could not be saved: {0}",
            ["modList.saved"] = "Mod list saved.",
            ["modList.saveFailed"] = "The mod list could not be saved: {0}",

            ["process.batLaunched"] = "Server .bat launched in a separate console window.",
            ["process.batFile"] = "File: {0}",
            ["process.noJava"] = "No running Java processes found.",
            ["process.terminatedJava"] = "Terminated Java process (PID {0})",
            ["process.closedConsole"] = "Closed leftover console (PID {0})",
            ["process.embeddedPid"] = "Started embedded process PID {0}",
            ["reset.progressWait"] = "Stopping the server and deleting the world save.",
            // Map reset
            ["reset.inProgress"] = "A map reset is in progress. Wait for it to finish.",
            ["reset.busy"] = "Another backup or map reset is already in progress.",
            ["reset.badMode"] = "Unknown reset mode: {0}",
            ["reset.notFound"] = "No world save folder was found for {0}. Nothing was changed.",
            ["reset.stopFailed"] = "The server could not be stopped, so the map was not reset: {0}",
            ["reset.stoppingServer"] = "Saving and stopping the server.",
            ["reset.creatingBackup"] = "Creating a safety backup before resetting the map.",
            ["reset.backupFailed"] = "The safety backup failed, so the map was not reset: {0}",
            ["reset.deletingWorld"] = "Deleting the world save. The server will generate a fresh map on the next start.",
            ["reset.cancelled"] = "Map reset cancelled. Nothing was changed.",
            ["reset.done"] = "Map {0} was reset ({1} files removed). A fresh world will be generated when the server starts.",
            ["reset.doneWithBackup"] = "Map {0} was reset ({1} files removed). A fresh world will be generated when the server starts. Safety backup: {2}.",
            ["reset.doneKeepPlayers"] = "Map {0} was reset ({1} files removed); player characters were kept. A fresh world will be generated when the server starts.",
            ["reset.doneKeepPlayersWithBackup"] = "Map {0} was reset ({1} files removed); player characters were kept. A fresh world will be generated when the server starts. Safety backup: {2}.",
            ["reset.failed"] = "Map reset failed, the previous world was kept: {0}",
            ["reset.rollbackFailed"] = "Map reset failed and the previous save could not be put back. Do not start the server. The old save may be in {0}.",
            ["reset.leftover"] = "Old save cleanup left files in {0}; delete them manually.",
            ["reset.serverRunning"] = "The server is running again, so the world was not reset. Stop it and try again.",
            // Map reloader
            ["mapReload.inProgress"] = "A map reload is in progress. Wait for it to finish.",
            ["mapReload.busy"] = "Another backup or map operation is already in progress.",
            ["mapReload.badRequest"] = "Invalid map selection.",
            ["mapReload.noWorld"] = "No world save folder was found for {0}.",
            ["mapReload.nothingToReset"] = "There is nothing to reset in the selected sections. Nothing was changed.",
            ["mapReload.progressWait"] = "Preparing the map patch.",
            ["mapReload.stoppingServer"] = "Saving and stopping the server.",
            ["mapReload.stopFailed"] = "The server could not be stopped, so the map was not changed: {0}",
            ["mapReload.creatingBackup"] = "Creating a full save backup before patching the map.",
            ["mapReload.movingFiles"] = "Moving the selected map sections out of the save.",
            ["mapReload.cancelled"] = "Map reload cancelled. Nothing was changed.",
            ["mapReload.backupFailed"] = "The map backup failed, so nothing was changed: {0}",
            ["mapReload.failed"] = "Map reload failed, the previous map was kept: {0}",
            ["mapReload.done"] = "Map reload applied: {0} files in {1} cells ({2} chunks, {3} vehicles) were moved out and will regenerate. Full backup: {4}.",
            ["mapReload.serverRunning"] = "The server is running again, so the map was not changed. Stop it and try again.",
            ["mapReload.vehicleDeleteFailed"] = "The vehicle database could not be updated, so the map was restored: {0}",
            ["mapReload.backupNotFound"] = "Map backup not found.",
            ["mapReload.backupDeleted"] = "Map backup deleted: {0}",
            ["mapReload.backupDeleteFailed"] = "Map backup could not be deleted: {0}",
        }.ToFrozenDictionary();
}
