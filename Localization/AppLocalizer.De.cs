using System.Collections.Frozen;

namespace ZomboidManager;

public static partial class AppLocalizer
{
    private static FrozenDictionary<string, string> BuildDe() =>
        new Dictionary<string, string>
        {
            ["steamcmd.downloadOffer"] = "Für diese Aktion wird SteamCMD benötigt. Jetzt herunterladen?",
            ["steamcmd.downloading"] = "SteamCMD wird heruntergeladen… {0}%",
            ["steamcmd.extracting"] = "SteamCMD wird entpackt…",
            ["steamcmd.bootstrapping"] = "SteamCMD wird initialisiert (erster Start)…",
            ["steamcmd.selfUpdate"] = "SteamCMD aktualisiert sich selbst…",
            ["steamcmd.installed"] = "SteamCMD ist bereit.",
            ["steamcmd.installFailed"] = "SteamCMD-Installation fehlgeschlagen: {0}",
            ["steamcmd.downloadBusy"] = "Ein SteamCMD-Download läuft bereits.",
            ["steamcmd.installBlocked"] =
                "SteamCMD kann nicht installiert werden, solange ein Server-Update, ein Workshop-Download oder eine Server-Aktion läuft.",
            ["steamcmd.installCancelled"] = "SteamCMD-Installation abgebrochen.",
            ["steamcmd.searching"] = "SteamCMD wird gesucht…",
            ["steamcmd.notInstalled"] = "SteamCMD ist nicht installiert. In den Einstellungen unter Pfade herunterladen.",
            ["steamcmd.alreadyRunning"] = "Ein Server-Update läuft bereits.",
            ["steamcmd.blockedByMaintenance"] =
                "Update nicht möglich, während Start, Stopp oder Neustart läuft.",
            ["steamcmd.confirm"] =
                "Prüfung und Update auf dem neuesten B42-Stable-Branch. Bei Bedarf wird der Server gestoppt. Fortfahren?",
            ["steamcmd.checking"] = "Prüfe B42 Stable Update…",
            ["steamcmd.serverPathMissing"] = "Server-Pfad nicht konfiguriert.",
            ["steamcmd.stoppingServer"] = "Server wird für das Update gestoppt…",
            ["steamcmd.stopFailed"] = "Server konnte nicht sicher gestoppt werden; Update abgebrochen.",
            ["close.stopFailed"] = "Stop & Close fehlgeschlagen: {0}",
            ["steamcmd.stopUnverified"] = "Server-Stopp konnte nicht bestätigt werden; Update abgebrochen.",
            ["steamcmd.running"] = "SteamCMD Update läuft…",
            ["steamcmd.couldNotStart"] = "SteamCMD konnte nicht gestartet werden.",
            ["steamcmd.finished"] = "B42 Stable Update abgeschlossen.",
            ["steamcmd.finishedStartServer"] = " Starte den Server einmal, um die Version im Log zu prüfen.",
            ["steamcmd.finishedVersion"] = " Version: {0}.",
            ["steamcmd.errorCode"] = "SteamCMD Fehler (Code {0}).",
            ["steamcmd.failed"] = "Update fehlgeschlagen: {0}",
            ["steamcmd.toastUpToDate"] = "Server ist bereits auf dem neuesten Stand.",
            ["steamcmd.toastSuccess"] = "Server erfolgreich aktualisiert!",
            ["steamcmd.statusInProgress"] = "Update läuft…",
            ["steamcmd.statusChecking"] = "Update-Prüfung…",
            ["steamcmd.statusStopping"] = "Server wird gestoppt…",
            ["steamcmd.statusRunning"] = "SteamCMD Update läuft…",
            ["steamcmd.checkUnclear"] = "Update-Status unklar — Update wird ausgeführt.",
            ["steamcmd.upToDate"] =
                "B42 Stable ist aktuell (Steam: bereits installiert). Starte den Server einmal, um die Version im Log zu sehen.",
            ["steamcmd.upToDateVersion"] = "B42 Stable ist aktuell (Version {0}).",
            ["steamcmd.updateStarting"] = "B42 Stable Update wird gestartet (Version {0})…",
            ["steamcmd.updateStartingNoVersion"] = "B42 Stable Update wird gestartet…",
            ["steamcmd.branchMismatch"] = "Installierter Branch ist beta {0}, Ziel ist {1}.",
            ["steamcmd.branch.b42Stable"] = "B42 Stable",
            ["steamcmd.branch.build41"] = "Build 41",
            ["steamcmd.branch.b42Unstable"] = "B42 Unstable (42.19)",
            ["steamcmd.branch.beta"] = "beta {0}",

            ["settings.saved"] = "Einstellungen gespeichert.",
            ["settings.zomboidAutoDetected"] = "Auto: {0} (aus {1})",
            ["settings.zomboidAutoPending"] = "Auto: {0} (aus {1}; Ordner noch nicht erstellt)",
            ["settings.zomboidAutoNotFound"] = "Auto: Daten-Ordner noch nicht erkannt.",
            ["settings.zomboidExplicitMissing"] = "Konfigurierter Daten-Ordner ist nicht verfügbar: {0}",
            ["settings.zomboidExplicitMissingSuggestion"] =
                "Konfigurierter Daten-Ordner ist nicht verfügbar: {0}. Erkannt: {1} ({2})",
            ["settings.zomboidInstallFolder"] =
                "Der konfigurierte Ordner sieht wie der Server-Installationsordner aus. Erkannter Daten-Ordner: {0} ({1})",
            ["settings.zomboidInstallFolderNoSuggestion"] =
                "Der konfigurierte Ordner sieht wie der Server-Installationsordner aus; kein Daten-Ordner automatisch erkannt.",
            ["settings.zomboidAmbiguousAuto"] =
                "Mehrere mögliche Daten-Ordner gefunden. Bitte den richtigen über Durchsuchen auswählen.",
            ["settings.zomboidAutoEnabled"] = "Zomboid Daten-Ordner: automatische Erkennung aktiviert.",
            ["settings.steamCmdPathSaved"] = "SteamCMD-Pfad gespeichert: {0}",
            ["settings.steamCmdPathSaveFailed"] = "SteamCMD-Pfad konnte nicht gespeichert werden: {0}",
            ["settings.zomboidManualOverride"] =
                "Manueller Daten-Ordner. Auto erkennt ihn aus dem Server-Ordner.",
            ["settings.zomboidMatchesAuto"] =
                "Dieser Ordner entspricht dem automatisch erkannten Daten-Ordner.",
            ["settings.zomboidSource.actualCachedir"] = "Server-Kommandozeile",
            ["settings.zomboidSource.startBat"] = "Start-BAT",
            ["settings.zomboidSource.explicit"] = "manuelle Auswahl",
            ["settings.zomboidSource.userPath"] = "Zomboid-Benutzerpfad",
            ["settings.zomboidSource.ini"] = "geladene INI",
            ["settings.zomboidSource.portable"] = "Server-Ordner",
            ["settings.zomboidSource.sibling"] = "benachbarter Zomboid-Ordner",
            ["settings.zomboidSource.userProfile"] = "Benutzerprofil",
            ["settings.zomboidSource.none"] = "unbekannt",
            ["hours.saved"] = "Neustartzeiten gespeichert: {0}",
            ["hours.none"] = "(keine)",

            ["server.alreadyOnline"] =
                "Server scheint bereits online (Java-Prozess erkannt). Zuerst Stop, dann Start.",
            ["server.starting"] = "Starte: {0}",
            ["server.consoleOpened"] = "Server-Konsole geöffnet (PID {0}).",
            ["server.startFailed"] = "Start fehlgeschlagen: {0}",
            ["server.stoppingRcon"] = "Stoppe per RCON quit...",
            ["server.stopCompleted"] = "Stop abgeschlossen.",
            ["server.startBatMissing"] =
                "Start-Datei nicht gefunden. Server-Ordner + Start-.bat in Einstellungen konfigurieren.",
            ["server.alreadyOnlineShort"] = "Server bereits online. Zuerst Stop, dann Start.",
            ["server.startRequested"] = "Server-Start angefordert — Konsolenfenster sollte sich öffnen.",
            ["server.startedMarkerTimeout"] =
                "Timeout beim Warten auf *** SERVER STARTED *** (20 Min.) — Server-Start möglicherweise fehlgeschlagen.",
            ["server.startedMarkerWatchFailed"] = "Server-Start-Überwachung fehlgeschlagen: {0}",
            ["server.readinessUnverified"] =
                "Server-Bereitschaft nicht bestätigt. Geprüfte Logs: {0}",
            ["server.readinessUnverifiedNoLogs"] =
                "Server-Bereitschaft nicht bestätigt; keine Logdateien gefunden.",
            ["server.processExited"] = "[Server-Prozess beendet]",
            ["server.consoleExited"] = "[Server-Konsole geschlossen; Java-Prozess läuft weiter]",
            ["server.noRestartYet"] = "Noch kein Neustart in dieser Sitzung",

            ["rcon.noResponse"] = "Keine Antwort vom Server.",
            ["rcon.connectionOk"] = "Verbindung erfolgreich",
            ["rcon.noCommand"] = "Kein Befehl eingegeben.",
            ["rcon.emptyResponse"] = "(leere Antwort)",
            ["rcon.noRconResponse"] = "Keine RCON-Antwort.",
            ["rcon.prefix"] = "RCON: {0}",
            ["rcon.response"] = "RCON-Antwort: {0}",

            ["config.noIniLoaded"] =
                "Keine INI geladen. Bitte zuerst im Config-Tab eine server.ini laden.",
            ["config.iniSaved"] = "Konfiguration gespeichert!",
            ["config.iniChangedOnDisk"] =
                "server.ini wurde außerhalb des Editors geändert (z. B. durch den Mod-Manager). Es wurde nichts gespeichert. Lade die Datei neu und übernimm deine Änderungen erneut.",
            ["config.error"] = "Fehler: {0}",
            ["config.dialogError"] = "Dialogfehler: {0}",
            ["config.sandboxSaved"] = "SandboxVars gespeichert.",
            ["config.sandboxNotFound"] =
                "SandboxVars.lua nicht gefunden. Zomboid-Datenpfad setzen und server.ini laden.",
            ["config.profileSaved"] = "Profil '{0}' gespeichert.",
            ["config.profileApplied"] = "Profil '{0}' angewendet.",
            ["config.profileRenamed"] = "Profil umbenannt in '{0}'.",
            ["config.profileDeleted"] = "Profil gelöscht.",
            ["config.noBatFound"] = "Keine .bat-Dateien gefunden — Start-Datei bitte manuell wählen.",
            ["config.startBatAuto"] = "Start-Datei automatisch erkannt: {0}",
            ["config.multipleBat"] = "Mehrere .bat-Dateien gefunden — Start-Datei bitte manuell wählen.",

            ["dialog.sandboxVars"] = "SandboxVars.lua auswählen",
            ["dialog.serverIni"] = "Project Zomboid Server-Konfiguration auswählen",
            ["dialog.serverFolder"] =
                "Project Zomboid Server-Ordner auswählen (Ordner mit StartServer64.bat)",
            ["dialog.zomboidData"] =
                "Zomboid Daten-Ordner auswählen (Ordner mit 'Server' Unterordner, z. B. …\\Zomboid)",
            ["dialog.logFile"] = "Log-Datei öffnen",
            ["dialog.startBat"] = "Server-Start-.bat auswählen",
            ["dialog.luaFiles"] = "Lua-Dateien",
            ["dialog.iniFiles"] = "INI-Dateien",
            ["dialog.batFiles"] = "Batch-Dateien",
            ["dialog.logFiles"] = "Log-Dateien",
            ["dialog.allFiles"] = "Alle Dateien",

            ["backup.cancelRequested"] = "Backup-Abbruch angefordert.",
            ["backup.restoreRunning"] = "Ein Backup wird gerade wiederhergestellt. Bitte warte, bis es fertig ist.",
            ["backup.restoreNotFound"] = "Backup nicht gefunden: {0}",
            ["backup.restoreServerRunning"] = "Stoppe den Server, bevor du ein Backup wiederherstellst. Es wurde nichts geändert.",
            ["backup.restoreStopPrompt"] = "Der Server läuft noch. Speichern, stoppen und {0} wiederherstellen?\n\nVerbundene Spieler werden getrennt.",
            ["backup.restoreStoppingServer"] = "Server wird gespeichert und gestoppt…",
            ["backup.restoreStopFailed"] = "Der Server konnte nicht gestoppt werden, deshalb wurde nichts wiederhergestellt: {0}",
            ["backup.restoreDone"] = "Backup {0} wiederhergestellt ({1} Dateien). Der vorherige Stand wurde als {2} gesichert.",
            ["backup.restoreDoneNoSafety"] = "Backup {0} wiederhergestellt ({1} Dateien).",
            ["backup.restoreCancelled"] = "Wiederherstellung abgebrochen. Es wurde nichts geändert.",
            ["backup.restoreInvalid"] = "Dieses Backup ist beschädigt oder ungültig, es wurde nichts geändert: {0}",
            ["backup.restoreNoDataFolder"] = "Der Zomboid-Datenordner ist nicht eingestellt oder fehlt.",
            ["backup.restoreNoSpace"] = "Nicht genug freier Speicherplatz für die Wiederherstellung (benötigt / frei): {0}",
            ["backup.restoreSafetyFailed"] = "Der aktuelle Stand konnte vorher nicht gesichert werden, deshalb wurde nichts geändert: {0}",
            ["backup.restoreFailed"] = "Wiederherstellung fehlgeschlagen, die bisherigen Dateien wurden behalten: {0}",
            ["backup.restoreRollbackFailed"] = "Wiederherstellung fehlgeschlagen und einige Dateien konnten nicht zurückgelegt werden. Starte den Server nicht. Die bisherigen Dateien liegen in {0} und im Backup {1}.",
            ["backup.savingWorld"] = "Welt wird vorher gespeichert…",
            ["backup.notSavedNoRcon"] = "Der Server lief ohne RCON, deshalb konnte die Welt vorher nicht gespeichert werden. Der neueste Fortschritt fehlt eventuell.",
            ["backup.notSavedUnconfirmed"] = "Der Server hat das Speichern vorher nicht bestätigt, der neueste Fortschritt fehlt eventuell ({0}).",
            ["backup.pruned"] = "{0} alte(s) Backup(s) gelöscht: {1}",
            ["backup.pruneFailed"] = "Alte Backups konnten nicht gelöscht werden: {0}",
            ["backup.keepSaved"] = "Alte Backups werden automatisch gelöscht, die neuesten {0} bleiben erhalten.",
            ["backup.keepAllSaved"] = "Alle Backups werden behalten.",
            ["backup.scheduleSaved"] = "Backup-Plan gespeichert.",
            ["backup.alreadyRunning"] = "Ein Backup läuft bereits.",
            ["backup.scheduledTriggered"] = "Geplantes Backup gestartet.",
            ["backup.oneTimeDisabled"] = "Einmal-Backup-Plan nach Ausführung deaktiviert.",
            ["backup.completed"] = "Geplantes Backup abgeschlossen: {0}",
            ["backup.resultCreated"] = "Backup erstellt ({0} Dateien → {1}).",
            ["backup.cancelled"] = "Geplantes Backup abgebrochen.",
            ["backup.cancelledMessage"] = "Backup abgebrochen.",
            ["backup.failed"] = "Geplantes Backup fehlgeschlagen: {0}",

            ["broadcast.saved"] = "Broadcast-Nachrichten gespeichert.",
            ["broadcast.invalidSlot"] = "Ungültiger Broadcast-Slot.",
            ["broadcast.emptyMessage"] = "Nachrichtentext ist leer.",
            ["broadcast.serverOffline"] = "Server offline — Nachricht nicht gesendet.",
            ["broadcast.sentNow"] = "Slot {0} jetzt gesendet.",
            ["broadcast.rconFailed"] = "RCON-Senden fehlgeschlagen.",
            ["broadcast.logSendNowCommand"] = "Broadcast-Slot {0} sofort senden: {1}",
            ["broadcast.logSentNowUnchanged"] = "Broadcast-Slot {0} jetzt gesendet (Plan unverändert).",
            ["broadcast.logSendNowFailed"] = "Broadcast-Slot {0} sofort senden fehlgeschlagen: {1}",
            ["broadcast.logSkippedOffline"] = "Broadcast-Slot {0} übersprungen (Server offline).",
            ["broadcast.logFailedRcon"] = "Broadcast-Slot {0} fehlgeschlagen (RCON): {1}",
            ["broadcast.logSent"] = "Broadcast-Slot {0} gesendet.",
            ["broadcast.logFailed"] = "Broadcast-Slot {0} fehlgeschlagen: {1}",

            ["mods.autoRestartSaved"] = "Mod-Update-Auto-Restart Einstellungen gespeichert.",
            ["modRestart.defaultWarning"] =
                "Ein Mod wurde aktualisiert. Der Server startet in {minutes} Minuten neu, um das Update anzuwenden.",
            ["modRestart.warningWaitingEmpty"] =
                "Ein Mod wurde aktualisiert. Der Server startet neu, sobald er leer ist (spätestens in {0} Minuten).",
            ["modRestart.restartingNow"] = "Neustart läuft jetzt.",
            ["mods.noWorkshopIds"] =
                "Keine Workshop-IDs konfiguriert (zuerst server.ini im Config-Tab laden).",
            ["mods.noUpdates"] = "Keine Mod-Updates gefunden.",
            ["mods.updated"] = "Mods aktualisiert: {0}",
            ["mods.checkFailed"] = "Mod-Update-Prüfung fehlgeschlagen: {0}",
            ["mods.restartDeferredMaintenance"] =
                "Mod-Updates gefunden ({0}). Der Neustart bleibt ausstehend, bis der Server gestartet oder neu gestartet wird.",
            ["mods.restartDeferredOffline"] =
                "Mod-Updates gefunden ({0}). Der Server ist offline; der Neustart wartet, bis der Server gestartet wird.",
            ["mods.restartDeferredRcon"] =
                "Mod-Updates gefunden ({0}). RCON ist nicht konfiguriert; der Auto-Neustart wartet, bis RCON eingerichtet ist.",
            ["mods.manualCheck"] = "Manuelle Workshop-Mod-Update-Prüfung…",
            ["mods.scheduledCheck"] = "Geplante Workshop-Mod-Update-Prüfung…",
            ["mods.workshopUpdatesDetected"] = "Workshop-Updates erkannt: {0}",
            ["mods.restartAbortedNoBat"] = "Mod-Update-Restart abgebrochen: Start-Datei nicht gefunden.",
            ["mods.restartAbortedInProgress"] = "Mod-Update-Restart abgebrochen: ein anderer Restart läuft bereits.",
            ["mods.pendingRestartCancelled"] = "Ausstehender Mod-Update-Restart abgebrochen.",
            ["mods.noPendingRestart"] = "Kein abbrechbarer Mod-Update-Restart ausstehend.",
            ["mods.autoRestartFailed"] =
                "Mod-Update erkannt, aber automatischer Restart fehlgeschlagen — manuelle Prüfung nötig: {0}",
            ["mods.autoRestartFailedDiscord"] =
                "🔔 **Game Server** – Mod-Update-Restart fehlgeschlagen: {0}",

            ["modAdd.busy"] = "Es läuft bereits eine Mod-Prüfung.",
            ["modAdd.invalidId"] = "Numerische Workshop-ID oder Steam-Workshop-URL eingeben.",
            ["modAdd.noIni"] = "Zuerst eine server.ini im Config-Tab laden.",
            ["modAdd.failed"] = "Mod-Manager-Fehler: {0}",
            ["modAdd.steamCmdMissing"] =
                "SteamCMD ist nicht installiert. In den Einstellungen oder über die Schaltfläche SteamCMD herunterladen installieren.",
            ["modAdd.stopForDownload"] =
                "Der Server läuft, daher wurde SteamCMD nicht gestartet. Server stoppen, um fehlende Metadaten zu laden.",
            ["modAdd.downloadDone"] = "Workshop-Item heruntergeladen.",
            ["modAdd.downloadCancelled"] = "Workshop-Download abgebrochen.",
            ["modAdd.downloadFailed"] = "Workshop-Download fehlgeschlagen: {0}",
            ["modAdd.downloadStillRunning"] =
                "SteamCMD wurde nicht beendet. Vor dem Serverstart oder dem nächsten Mod bitte manuell schließen.",
            ["modAdd.steamSuggestionWarning"] =
                "Mod-IDs wurden aus der Steam-Beschreibung gelesen. Vor dem Übernehmen prüfen.",
            ["modAdd.needsManualModIds"] = "Keine Mod-IDs gefunden. Bitte manuell eingeben.",
            ["modAdd.scanWarnings"] =
                "Einige Mod-Metadaten konnten nicht gelesen werden. Details im Log.",
            ["mods.selectWorkshopFolder"] =
                "Den Workshop-Ordner des Servers auswählen (steamapps\\workshop\\content\\108600 oder workshop\\content\\108600) oder dessen übergeordneten Ordner.",
            ["mods.workshopFolderInvalid"] =
                "Der ausgewählte Workshop-Ordner existiert nicht.",
            ["mod.searchingWorkshopFolder"] =
                "Lokale Laufwerke werden nach dem Workshop-Ordner des Servers durchsucht…",
            ["mod.workshopFolderNotFound"] =
                "Der Workshop-Ordner des Servers wurde nicht automatisch gefunden. Einmal „Workshop-Ordner auswählen“ verwenden.",
            ["modAdd.blockedMaintenance"] = "Eine Server-Operation läuft. Bitte abwarten.",
            ["modAdd.blockedServerRunning"] =
                "Server stoppen, bevor heruntergeladen oder server.ini geschrieben wird.",
            ["modAdd.stopUnverified"] =
                "Der Serverstatus konnte nicht geprüft werden. Serverprozess kontrollieren und erneut versuchen.",
            ["modAdd.previewExpired"] =
                "Die Vorschau ist nicht mehr gültig, weil sich server.ini oder das Ziel geändert hat. Mod erneut prüfen.",
            ["modAdd.saved"] = "Mod wurde in server.ini eingetragen.",
            ["modAdd.alreadyConfigured"] =
                "Workshop-Item und Mod-IDs waren bereits eingetragen.",

            ["crash.enabled"] = "Der Server wird nach einem Absturz automatisch neu gestartet.",
            ["crash.disabled"] = "Der Server wird nach einem Absturz nicht mehr automatisch neu gestartet.",
            ["crash.deliberate"] = "Der Server wurde normal beendet.",
            ["crash.detected"] = "Der Server wurde unerwartet beendet (Exit-Code {0}).",
            ["crash.restarting"] = "Absturz erkannt: Der Server startet in {0} Sekunden neu.",
            ["crash.restartSkipped"] = "Der automatische Neustart nach dem Absturz wurde übersprungen, weil der Server schon läuft oder gerade eine andere Server-Aktion aktiv ist.",
            ["crash.limitReached"] = "Der Server ist nach {0} automatischen Neustarts innerhalb von {1} Minuten erneut abgestürzt. Er bleibt aus, bis du ihn startest.",
            ["steamcmd.backupBusy"] = "Es läuft bereits ein Backup. Starte das Update noch einmal, wenn es fertig ist.",
            ["steamcmd.statusBackup"] = "Backup vor dem Update wird erstellt…",
            ["steamcmd.backupFailed"] = "Das Backup wurde nicht erstellt, deshalb wurde der Server nicht aktualisiert.",
            ["steamcmd.statusWarned"] = "Spieler wurden gewarnt, der Server stoppt in einer Minute…",
            ["steamcmd.playerWarning"] = "Der Server stoppt in 1 Minute für ein Update!",
            ["app.alreadyOpen"] = "Zomboid Manager ist bereits geöffnet. Ein zweites Fenster würde geplante Neustarts und Backups doppelt ausführen.\n\nTrotzdem öffnen?",
            ["restart.waitingForBackup"] = "Es läuft gerade ein Backup. Der Neustart geht weiter, sobald es fertig ist…",
            ["scheduler.started"] = "Scheduler gestartet.",
            ["scheduler.stopped"] = "Scheduler gestoppt.",
            ["scheduler.restartHour"] = "Restart für {0} Uhr ausgelöst.",
            ["scheduler.preAnnounce"] = "Vorab-Ankündigung ({0} Min.) für Restart um {1}.",
            ["scheduler.scheduledRestart"] = "Geplanter Restart ausgelöst ({0} Uhr).",
            ["scheduler.preAnnounceResponse"] = "Vorab-Ankündigung ({0} Min.) Antwort: {1}",
            ["scheduler.preAnnounceFailed"] = "Vorab-Ankündigung ({0} Min.) fehlgeschlagen: {1}",

            ["restart.routineStarted"] = "Restart-Routine gestartet.",
            ["restart.startFile"] = "Start-Datei: {0}",
            ["restart.waiting55"] = "Warte 55 Sekunden...",
            ["restart.waiting5"] = "Warte 5 Sekunden...",
            ["restart.javaKill"] = "Fallback: Project-Zomboid-Java läuft noch — erzwinge KillServerTree.",
            ["restart.cleanShutdown"] = "Kein Project-Zomboid-Java mehr — sauberer Shutdown.",
            ["restart.startingServer"] = "Starte Server: {0}",
            ["restart.serverStarted"] = "Server gestartet (PID {0}).",
            ["restart.error"] = "Fehler in Restart-Routine: {0}",
            ["restart.inProgress"] = "Restart läuft bereits.",
            ["restart.cannotSchedule"] = "Nicht planbar: Restart läuft bereits.",
            ["restart.skipped"] = "Restart übersprungen — Server bereits offline.",
            ["restart.startAborted"] = "Server-Start abgebrochen: Start-Datei nicht gefunden unter {0}",
            ["restart.routineFinished"] = "Restart-Routine abgeschlossen.",
            ["restart.modUpdateCheckSkipped"] = "Mod-Update-Prüfung übersprungen: {0}",
            ["restart.discordModUpdateNote"] = "Discord Mod-Update-Hinweis: {0}",
            ["restart.skippedInProgress"] = "Restart übersprungen (ein Restart läuft bereits).",
            ["restart.waitingCleanShutdown"] = "Warte, bis der Server heruntergefahren ist (bis zu {0} Sekunden)…",
            ["restart.warningRconUnavailable"] = "RCON ist nicht erreichbar ({0}) — 1-Minuten-Warnung wird übersprungen.",
            ["restart.quitRconFailed"] = "RCON-Quit fehlgeschlagen ({0}) — warte auf Shutdown, dann Force-Stop.",
            ["restart.saveFailedAbort"] = "RCON-Speichern fehlgeschlagen ({0}) — Restart abgebrochen, um Datenverlust zu vermeiden.",
            ["restart.stopUnverified"] = "Server-Stopp konnte nicht bestätigt werden — Restart abgebrochen, um zwei Server zu vermeiden.",
            ["server.rconRequiredRestart"] = "RCON ist nicht konfiguriert. Restart ist zum Schutz vor Datenverlust blockiert; tippe save und quit in der Serverkonsole.",
            ["server.rconRequiredStop"] = "RCON ist nicht konfiguriert. Stop ist zum Schutz vor Datenverlust blockiert; tippe save und quit in der Serverkonsole.",
            ["server.rconStopFailed"] = "RCON-Quit fehlgeschlagen ({0}); der Server wurde zum Schutz vor Datenverlust nicht erzwungen beendet.",
            ["server.rconSaveFailed"] = "RCON-Speichern fehlgeschlagen ({0}); Stop abgebrochen, um Datenverlust zu vermeiden.",
            ["server.stopUnverified"] = "Der Server-Stopp konnte nicht bestätigt werden; er läuft möglicherweise noch.",
            ["restart.warning10"] = "Server startet in 10 Minuten neu, suche dir einen sicheren Ort!",
            ["restart.warning5"] = "Server startet in 5 Minuten neu, beende den Kampf!",
            ["restart.warning1"] = "Serverneustart in einer Minute!",
            ["restart.warningOther"] = "Server startet in {0} Minuten neu!",

            ["config.brokenTitle"] = "Einstellungsdatei beschädigt",
            ["config.brokenBody"] =
                "config.json konnte nicht gelesen werden und wurde auf Standardwerte zurückgesetzt.\n\nBackup:\n{0}\n\nBitte prüfe die Einstellungen (Pfade, RCON, Discord, Zeitpläne).",
            ["config.brokenNoBackup"] = "(Backup konnte nicht erstellt werden)",
            ["config.brokenDetail"] = "Details: {0}",
            ["config.brokenLog"] = "WARNUNG: config.json war beschädigt — auf Standardwerte zurückgesetzt. Backup: {0}",

            ["close.title"] = "Zomboid Manager",
            ["close.heading"] = "Server läuft noch",
            ["close.body"] =
                "Der Project-Zomboid-Server scheint noch zu laufen. Was soll beim Schließen des Managers passieren?",
            ["close.stopAndClose"] = "Server stoppen & schließen",
            ["close.leaveRunning"] = "Im Hintergrund weiterlaufen lassen",
            ["close.updateInProgress"] =
                "Ein SteamCMD-Update läuft. Warte, bis es abgeschlossen ist, bevor Zomboid Manager geschlossen wird.",
            ["close.steamCmdInstallInProgress"] =
                "SteamCMD wird installiert. Warte, bis die Installation abgeschlossen ist, bevor Zomboid Manager geschlossen wird.",
            ["close.steamCmdInstallCancelPrompt"] =
                "SteamCMD wird installiert. Installation abbrechen und Zomboid Manager schließen?",
            ["close.maintenanceInProgress"] =
                "Eine Server-Aktion läuft. Bitte warte, bis sie abgeschlossen ist, bevor du Zomboid Manager schließt.",

            ["appUpdate.inProgress"] = "Ein Update läuft bereits.",
            ["appUpdate.checking"] = "Suche Updates…",
            ["appUpdate.downloading"] = "Update auf {0}…",
            ["appUpdate.downloadingProgress"] = "Update auf {0}… {1}%",
            ["appUpdate.restarting"] = "Neustart in {0}…",
            ["appUpdate.failed"] = "Update fehlgeschlagen: {0}",
            ["appUpdate.couldNotOpenLink"] = "Link konnte nicht geöffnet werden: {0}",
            ["appUpdate.startupTitle"] = "Update verfügbar",
            ["appUpdate.startupPrompt"] = "Ein neues Update ist verfügbar ({0}). Möchtest du jetzt aktualisieren?",

            ["discord.workshopReadFailed"] = "Workshop-IDs aus INI konnten nicht gelesen werden: {0}",
            ["discord.notifyFailed"] = "Discord-Benachrichtigung fehlgeschlagen: {0}",
            ["discord.notifyError"] = "Fehler bei der Discord-Benachrichtigung: {0}",
            ["discord.hourlyPosted"] = "Discord Stunden-Event gepostet ({0}:00).",
            ["discord.testMessage"] = "🔔 Zomboid Manager Test — Webhook funktioniert.",

            ["player.invalidAction"] = "Ungültige Spieler-Aktion oder fehlende Felder.",

            ["logs.noLogLoaded"] = "Kein Log geladen.",
            ["logs.pathOutside"] = "Pfad liegt außerhalb der konfigurierten Log-Ordner.",
            ["logs.adminCommandsMissing"] = "admin_commands.json nicht gefunden.",
            ["logs.adminCommandsInvalid"] = "admin_commands.json enthält kein Array namens commands.",

            ["stats.hardwareFailed"] = "Hardware-Statistik fehlgeschlagen: {0}",

            ["modMapping.notInList"] =
                "Mod-ID '{0}' ist der Workshop-ID {1} zugeordnet, aber nicht in der Mods=-Liste.",

            ["tray.open"] = "Zomboid Manager öffnen",
            ["tray.exit"] = "Beenden",
            ["tray.hintTitle"] = "Zomboid Manager läuft weiter",
            ["tray.hintBody"] = "Zeitpläne und Backups bleiben aktiv. Über das Symbol neben der Uhr kannst du das Fenster öffnen oder das Programm beenden.",
            ["notify.onlineTitle"] = "Server ist online",
            ["notify.onlineBody"] = "Der Server ist bereit, Spieler können beitreten.",
            ["notify.crashTitle"] = "Server abgestürzt",
            ["disk.lowTitle"] = "Wenig Speicherplatz",
            ["disk.low"] = "Auf diesen Laufwerken ist nur noch wenig Platz frei: {0}. Backups und Spielstände können dadurch fehlschlagen.",
            ["settings.optionFailed"] = "Einstellung konnte nicht gespeichert werden: {0}",
            ["modList.saved"] = "Mod-Liste gespeichert.",
            ["modList.saveFailed"] = "Mod-Liste konnte nicht gespeichert werden: {0}",

            ["process.batLaunched"] = "Server-.bat in separatem Konsolenfenster gestartet.",
            ["process.batFile"] = "Datei: {0}",
            ["process.noJava"] = "Keine laufenden Java-Prozesse gefunden.",
            ["process.terminatedJava"] = "Java-Prozess beendet (PID {0})",
            ["process.closedConsole"] = "Übriges Konsolenfenster geschlossen (PID {0})",
            ["process.embeddedPid"] = "Eingebetteter Prozess gestartet PID {0}",
        }.ToFrozenDictionary();
}
