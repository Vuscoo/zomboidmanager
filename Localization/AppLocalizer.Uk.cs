using System.Collections.Frozen;

namespace ZomboidManager;

public static partial class AppLocalizer
{
    private static FrozenDictionary<string, string> BuildUk() =>
        new Dictionary<string, string>
        {
            ["steamcmd.downloadOffer"] = "Для цієї дії потрібен SteamCMD. Завантажити зараз?",
            ["steamcmd.downloading"] = "Завантаження SteamCMD… {0}%",
            ["steamcmd.extracting"] = "Розпакування SteamCMD…",
            ["steamcmd.bootstrapping"] = "Ініціалізація SteamCMD (перший запуск)…",
            ["steamcmd.selfUpdate"] = "SteamCMD оновлюється…",
            ["steamcmd.installed"] = "SteamCMD готовий.",
            ["steamcmd.installFailed"] = "Не вдалося встановити SteamCMD: {0}",
            ["steamcmd.downloadBusy"] = "Завантаження SteamCMD уже виконується.",
            ["steamcmd.installBlocked"] =
                "Не можна встановити SteamCMD, поки виконується оновлення сервера, завантаження Workshop або операція із сервером.",
            ["steamcmd.installCancelled"] = "Встановлення SteamCMD скасовано.",
            ["steamcmd.searching"] = "Пошук SteamCMD…",
            ["steamcmd.notInstalled"] = "SteamCMD не встановлено. Скористайтеся кнопкою «Завантажити SteamCMD» у розділі «Налаштування → Шляхи».",
            ["steamcmd.alreadyRunning"] = "Оновлення сервера вже виконується.",
            ["steamcmd.blockedByMaintenance"] =
                "Не можна оновити сервер, поки виконується запуск, зупинка або рестарт.",
            ["steamcmd.confirm"] =
                "Перевірити наявність оновлень і оновити сервер до останньої версії гілки B42 Stable. За потреби сервер буде зупинено. Продовжити?",
            ["steamcmd.checking"] = "Перевірка оновлення B42 Stable…",
            ["steamcmd.serverPathMissing"] = "Шлях до сервера не налаштовано.",
            ["steamcmd.stoppingServer"] = "Зупинка сервера для оновлення…",
            ["steamcmd.stopFailed"] = "Не вдалося безпечно зупинити сервер; оновлення скасовано.",
            ["close.stopFailed"] = "Не вдалося виконати дію «Зупинити сервер і закрити»: {0}",
            ["steamcmd.stopUnverified"] = "Не вдалося підтвердити зупинку сервера; оновлення скасовано.",
            ["steamcmd.running"] = "Виконується оновлення сервера через SteamCMD…",
            ["steamcmd.couldNotStart"] = "Не вдалося запустити SteamCMD.",
            ["steamcmd.finished"] = "Оновлення B42 Stable завершено.",
            ["steamcmd.finishedStartServer"] = " Запустіть сервер один раз, щоб перевірити версію в логу.",
            ["steamcmd.finishedVersion"] = " Версія: {0}.",
            ["steamcmd.errorCode"] = "Помилка SteamCMD (код {0}).",
            ["steamcmd.failed"] = "Оновлення не вдалося: {0}",
            ["steamcmd.toastUpToDate"] = "Сервер уже оновлено до останньої версії.",
            ["steamcmd.toastSuccess"] = "Сервер успішно оновлено!",
            ["steamcmd.statusInProgress"] = "Оновлення виконується…",
            ["steamcmd.statusChecking"] = "Перевірка оновлень…",
            ["steamcmd.statusStopping"] = "Зупинка сервера…",
            ["steamcmd.statusRunning"] = "Виконується оновлення через SteamCMD…",
            ["steamcmd.checkUnclear"] = "Не вдалося перевірити стан оновлення — оновлення буде виконано.",
            ["steamcmd.upToDate"] =
                "B42 Stable — остання версія (Steam: уже встановлено). Запустіть сервер один раз, щоб побачити версію в логу.",
            ["steamcmd.upToDateVersion"] = "B42 Stable — остання версія ({0}).",
            ["steamcmd.updateStarting"] = "Оновлення B42 Stable буде запущено (версія {0})…",
            ["steamcmd.updateStartingNoVersion"] = "Оновлення B42 Stable буде запущено…",
            ["steamcmd.branchMismatch"] = "Встановлена гілка — beta {0}, цільова — {1}.",
            ["steamcmd.branch.b42Stable"] = "B42 Stable",
            ["steamcmd.branch.build41"] = "Build 41",
            ["steamcmd.branch.b42Unstable"] = "B42 Unstable (42.19)",
            ["steamcmd.branch.beta"] = "beta {0}",

            ["settings.saved"] = "Налаштування збережено!",
            ["settings.zomboidAutoDetected"] = "Автоматично: {0} (джерело: {1})",
            ["settings.zomboidAutoPending"] = "Автоматично: {0} (джерело: {1}; папку ще не створено)",
            ["settings.zomboidAutoNotFound"] = "Автоматично: папку даних ще не знайдено.",
            ["settings.zomboidExplicitMissing"] = "Налаштована папка даних недоступна: {0}",
            ["settings.zomboidExplicitMissingSuggestion"] =
                "Налаштована папка даних недоступна: {0}. Виявлено: {1} ({2})",
            ["settings.zomboidInstallFolder"] =
                "Налаштована папка схожа на папку встановлення сервера. Виявлено папку даних: {0} ({1})",
            ["settings.zomboidInstallFolderNoSuggestion"] =
                "Налаштована папка схожа на папку встановлення сервера; папку даних автоматично не знайдено.",
            ["settings.zomboidAmbiguousAuto"] =
                "Знайдено кілька можливих папок даних. Виберіть потрібну за допомогою кнопки «Огляд».",
            ["settings.zomboidAutoEnabled"] = "Папка даних Zomboid: автоматичне визначення ввімкнено.",
            ["settings.steamCmdPathSaved"] = "Шлях до SteamCMD збережено: {0}",
            ["settings.steamCmdPathSaveFailed"] = "Не вдалося зберегти шлях до SteamCMD: {0}",
            ["settings.zomboidManualOverride"] =
                "Папка даних задана вручну. Використайте автоматичне визначення з папки сервера.",
            ["settings.zomboidMatchesAuto"] =
                "Ця папка відповідає папці даних, визначеній автоматично.",
            ["settings.zomboidSource.actualCachedir"] = "командний рядок сервера",
            ["settings.zomboidSource.startBat"] = "start BAT",
            ["settings.zomboidSource.explicit"] = "вибір вручну",
            ["settings.zomboidSource.userPath"] = "шлях користувача Zomboid",
            ["settings.zomboidSource.ini"] = "завантажений INI",
            ["settings.zomboidSource.portable"] = "папка сервера",
            ["settings.zomboidSource.sibling"] = "сусідня папка Zomboid",
            ["settings.zomboidSource.userProfile"] = "профіль користувача",
            ["settings.zomboidSource.none"] = "невідомо",
            ["hours.saved"] = "Збережено час рестартів: {0}",
            ["hours.none"] = "(немає)",

            ["server.alreadyOnline"] =
                "Сервер, схоже, уже онлайн (виявлено процес Java). Спочатку натисніть «Зупинити», потім «Запустити».",
            ["server.starting"] = "Запуск: {0}",
            ["server.consoleOpened"] = "Консоль сервера відкрито (PID {0}).",
            ["server.startFailed"] = "Не вдалося запустити: {0}",
            ["server.stoppingRcon"] = "Зупинка через RCON quit…",
            ["server.stopCompleted"] = "Зупинку завершено.",
            ["server.startBatMissing"] =
                "Файл запуску не знайдено. Налаштуйте папку сервера та Start .bat у вкладці «Налаштування».",
            ["server.alreadyOnlineShort"] = "Сервер уже онлайн. Спочатку натисніть «Зупинити», потім «Запустити».",
            ["server.startRequested"] = "Запуск сервера запитано — має відкритися вікно консолі.",
            ["server.startedMarkerTimeout"] =
                "Час очікування *** SERVER STARTED *** (20 хв) вичерпано — сервер, можливо, не завершив запуск.",
            ["server.startedMarkerWatchFailed"] = "Не вдалося стежити за запуском сервера: {0}",
            ["server.readinessUnverified"] =
                "Готовність сервера не підтверджено. Перевірені логи: {0}",
            ["server.readinessUnverifiedNoLogs"] =
                "Готовність сервера не підтверджено; файлів логу не знайдено.",
            ["server.processExited"] = "[процес сервера завершився]",
            ["server.consoleExited"] = "[консоль сервера закрито; процес Java все ще працює]",
            ["server.noRestartYet"] = "У цьому сеансі рестартів ще не було",

            ["rcon.noResponse"] = "Сервер не відповідає.",
            ["rcon.connectionOk"] = "Підключення успішне",
            ["rcon.noCommand"] = "Команду не введено.",
            ["rcon.emptyResponse"] = "(порожня відповідь)",
            ["rcon.noRconResponse"] = "Немає відповіді RCON.",
            ["rcon.prefix"] = "RCON: {0}",
            ["rcon.response"] = "Відповідь RCON: {0}",

            ["config.noIniLoaded"] =
                "INI не завантажено. Спочатку завантажте server.ini на вкладці «Конфігурація».",
            ["config.iniSaved"] = "Конфігурацію збережено!",
            ["config.iniChangedOnDisk"] =
                "server.ini змінено поза редактором (наприклад, через менеджер модів). Нічого не збережено. Перезавантажте файл і повторно застосуйте зміни.",
            ["config.error"] = "Помилка: {0}",
            ["config.dialogError"] = "Помилка діалогу: {0}",
            ["config.sandboxSaved"] = "SandboxVars збережено.",
            ["config.sandboxNotFound"] =
                "SandboxVars.lua не знайдено. Вкажіть шлях до даних Zomboid і спочатку завантажте server.ini.",
            ["config.profileSaved"] = "Профіль «{0}» збережено.",
            ["config.profileApplied"] = "Профіль «{0}» застосовано.",
            ["config.profileRenamed"] = "Профіль перейменовано на «{0}».",
            ["config.profileDeleted"] = "Профіль видалено.",
            ["config.noBatFound"] = "Файлів .bat не знайдено — виберіть файл запуску вручну.",
            ["config.startBatAuto"] = "Файл запуску визначено автоматично: {0}",
            ["config.multipleBat"] = "Знайдено кілька файлів .bat — виберіть файл запуску вручну.",

            ["dialog.sandboxVars"] = "Виберіть SandboxVars.lua",
            ["dialog.serverIni"] = "Виберіть конфігурацію сервера Project Zomboid",
            ["dialog.serverFolder"] = "Виберіть папку сервера Project Zomboid (папку з StartServer64.bat)",
            ["dialog.zomboidData"] =
                "Виберіть папку даних Zomboid (папку з підпапкою «Server», наприклад …\\Zomboid)",
            ["dialog.logFile"] = "Відкрити файл логу",
            ["dialog.startBat"] = "Виберіть файл .bat для запуску сервера",
            ["dialog.luaFiles"] = "Файли Lua",
            ["dialog.iniFiles"] = "Файли INI",
            ["dialog.batFiles"] = "Пакетні файли",
            ["dialog.logFiles"] = "Файли логів",
            ["dialog.allFiles"] = "Усі файли",

            ["backup.cancelRequested"] = "Запит на скасування резервного копіювання надіслано.",
            ["backup.restoreRunning"] = "Триває відновлення резервної копії. Дочекайтеся завершення.",
            ["backup.restoreNotFound"] = "Резервну копію не знайдено: {0}",
            ["backup.restoreServerRunning"] = "Зупиніть сервер перед відновленням резервної копії. Нічого не змінено.",
            ["backup.restoreStopPrompt"] = "Сервер ще працює. Зберегти світ, зупинити сервер і відновити {0}?\n\nПідключених гравців буде від’єднано.",
            ["backup.restoreStoppingServer"] = "Збереження світу та зупинка сервера…",
            ["backup.restoreStopFailed"] = "Не вдалося зупинити сервер, тому нічого не відновлено: {0}",
            ["backup.restoreDone"] = "Резервну копію {0} відновлено ({1} файлів). Попередній стан збережено як {2}.",
            ["backup.restoreDoneNoSafety"] = "Резервну копію {0} відновлено ({1} файлів).",
            ["backup.restoreCancelled"] = "Відновлення скасовано. Нічого не змінено.",
            ["backup.restoreInvalid"] = "Резервна копія пошкоджена або недійсна, нічого не змінено: {0}",
            ["backup.restoreNoDataFolder"] = "Папку даних Zomboid не налаштовано або не знайдено.",
            ["backup.restoreNoSpace"] = "Недостатньо місця на диску для відновлення (потрібно / вільно): {0}",
            ["backup.restoreSafetyFailed"] = "Не вдалося спершу зберегти поточний стан, тому нічого не змінено: {0}",
            ["backup.restoreFailed"] = "Не вдалося відновити, попередні файли збережено: {0}",
            ["backup.restoreRollbackFailed"] = "Не вдалося відновити, і деякі файли не повернуто на місце. Не запускайте сервер. Попередні файли містяться в {0} та в резервній копії {1}.",
            ["backup.savingWorld"] = "Спершу зберігається світ…",
            ["backup.notSavedNoRcon"] = "Сервер працював без RCON, тому світ не вдалося спершу зберегти; останній прогрес може бути відсутній.",
            ["backup.notSavedUnconfirmed"] = "Сервер не підтвердив збереження, тому останній прогрес може бути відсутній ({0}).",
            ["backup.pruned"] = "Видалено старих резервних копій: {0} ({1})",
            ["backup.pruneFailed"] = "Не вдалося видалити старі резервні копії: {0}",
            ["backup.keepSaved"] = "Старі резервні копії видаляються автоматично, зберігаються найновіші {0}.",
            ["backup.keepAllSaved"] = "Усі резервні копії зберігаються.",
            ["backup.scheduleSaved"] = "Розклад резервного копіювання збережено.",
            ["backup.alreadyRunning"] = "Резервне копіювання вже виконується.",
            ["backup.scheduledTriggered"] = "Запущено резервне копіювання за розкладом.",
            ["backup.oneTimeDisabled"] = "Одноразовий розклад резервного копіювання вимкнено після виконання.",
            ["backup.completed"] = "Резервне копіювання за розкладом завершено: {0}",
            ["backup.resultCreated"] = "Резервну копію створено ({0} файлів → {1}).",
            ["backup.cancelled"] = "Резервне копіювання за розкладом скасовано.",
            ["backup.cancelledMessage"] = "Резервне копіювання скасовано.",
            ["backup.failed"] = "Не вдалося виконати резервне копіювання за розкладом: {0}",

            ["broadcast.saved"] = "Оголошення збережено.",
            ["broadcast.invalidSlot"] = "Недійсний слот повідомлення.",
            ["broadcast.emptyMessage"] = "Текст повідомлення порожній.",
            ["broadcast.serverOffline"] = "Сервер офлайн — повідомлення не надіслано.",
            ["broadcast.sentNow"] = "Повідомлення зі слота {0} надіслано зараз.",
            ["broadcast.rconFailed"] = "Не вдалося надіслати через RCON.",
            ["broadcast.logSendNowCommand"] = "Негайне надсилання повідомлення зі слота {0}: {1}",
            ["broadcast.logSentNowUnchanged"] = "Повідомлення зі слота {0} надіслано зараз (розклад не змінено).",
            ["broadcast.logSendNowFailed"] = "Не вдалося негайно надіслати повідомлення зі слота {0}: {1}",
            ["broadcast.logSkippedOffline"] = "Повідомлення зі слота {0} пропущено (сервер офлайн).",
            ["broadcast.logFailedRcon"] = "Не вдалося надіслати повідомлення зі слота {0} (RCON): {1}",
            ["broadcast.logSent"] = "Повідомлення зі слота {0} надіслано.",
            ["broadcast.logFailed"] = "Не вдалося надіслати повідомлення зі слота {0}: {1}",

            ["mods.autoRestartSaved"] = "Налаштування автоматичного рестарту після оновлення модів збережено.",
            ["modRestart.defaultWarning"] =
                "Мод оновлено. Сервер перезапуститься через {minutes} хв, щоб застосувати оновлення.",
            ["modRestart.warningWaitingEmpty"] =
                "Мод оновлено. Сервер перезапуститься, коли спорожніє (не пізніше ніж через {0} хв).",
            ["modRestart.restartingNow"] = "Перезапускаю зараз.",
            ["mods.noWorkshopIds"] = "Ідентифікатори Workshop не налаштовано (спочатку завантажте server.ini у «Конфігурації»).",
            ["mods.noUpdates"] = "Оновлень модів не виявлено.",
            ["mods.updated"] = "Моди оновлено: {0}",
            ["mods.checkFailed"] = "Не вдалося перевірити оновлення модів: {0}",
            ["mods.restartDeferredMaintenance"] =
                "Знайдено оновлення модів ({0}). Рестарт відкладено до запуску або рестарту сервера.",
            ["mods.restartDeferredOffline"] =
                "Знайдено оновлення модів ({0}). Сервер офлайн; рестарт буде відкладено до запуску сервера.",
            ["mods.restartDeferredRcon"] =
                "Знайдено оновлення модів ({0}). RCON не налаштовано; автоматичний рестарт відбудеться після налаштування RCON.",
            ["mods.manualCheck"] = "Ручна перевірка оновлень модів у Workshop…",
            ["mods.scheduledCheck"] = "Запланована перевірка оновлень модів у Workshop…",
            ["mods.workshopUpdatesDetected"] = "Виявлено оновлення Workshop: {0}",
            ["mods.restartAbortedNoBat"] = "Рестарт після оновлення модів скасовано: файл запуску не знайдено.",
            ["mods.restartAbortedInProgress"] = "Рестарт після оновлення модів скасовано: інший рестарт уже виконується.",
            ["mods.pendingRestartCancelled"] = "Очікуваний рестарт після оновлення модів скасовано.",
            ["mods.noPendingRestart"] = "Немає очікуваного рестарту після оновлення модів, який можна скасувати.",
            ["mods.autoRestartFailed"] =
                "Оновлення модів виявлено, але автоматичний рестарт не вдався; потрібне ручне втручання: {0}",
            ["mods.autoRestartFailedDiscord"] =
                "🔔 **Ігровий сервер** — Не вдалося перезапустити сервер після оновлення модів: {0}",

            ["modAdd.busy"] = "Інша перевірка модів уже виконується.",
            ["modAdd.invalidId"] = "Введіть числовий Workshop ID або URL Steam Workshop.",
            ["modAdd.noIni"] = "Спочатку завантажте server.ini у «Конфігурації».",
            ["modAdd.failed"] = "Помилка менеджера модів: {0}",
            ["modAdd.steamCmdMissing"] =
                "SteamCMD не встановлено. Завантажте його у вкладці «Налаштування» або скористайтеся кнопкою «Завантажити SteamCMD».",
            ["modAdd.stopForDownload"] =
                "Сервер працює, тому SteamCMD не запущено. Зупиніть сервер, щоб завантажити відсутні метадані.",
            ["modAdd.downloadDone"] = "Елемент Workshop завантажено.",
            ["modAdd.downloadCancelled"] = "Завантаження Workshop скасовано.",
            ["modAdd.downloadFailed"] = "Не вдалося завантажити елемент Workshop: {0}",
            ["modAdd.downloadStillRunning"] =
                "SteamCMD не завершив роботу. Закрийте його вручну перед запуском сервера або додаванням іншого моду.",
            ["modAdd.steamSuggestionWarning"] =
                "З опису Steam прочитано значення Mod ID. Перевірте їх перед застосуванням.",
            ["modAdd.needsManualModIds"] = "Значення Mod ID не знайдено. Введіть їх вручну.",
            ["modAdd.scanWarnings"] =
                "Не вдалося прочитати метадані деяких встановлених модів. Докладніше див. у логу.",
            ["mods.selectWorkshopFolder"] =
                "Виберіть папку вмісту Workshop сервера (steamapps\\workshop\\content\\108600 або workshop\\content\\108600) або її батьківську папку.",
            ["mods.workshopFolderInvalid"] = "Вибрана папка Workshop не існує.",
            ["mod.searchingWorkshopFolder"] = "Пошук папки вмісту Workshop сервера на локальних дисках…",
            ["mod.workshopFolderNotFound"] =
                "Папку вмісту Workshop сервера не знайдено автоматично. Один раз скористайтеся командою «Знайти папку Workshop».",
            ["modAdd.blockedMaintenance"] = "Операція із сервером виконується. Дочекайтеся її завершення.",
            ["modAdd.blockedServerRunning"] = "Зупиніть сервер перед завантаженням моду або записом server.ini.",
            ["modAdd.stopUnverified"] =
                "Не вдалося підтвердити, що сервер зупинено. Перевірте процес сервера й спробуйте ще раз.",
            ["modAdd.previewExpired"] =
                "Попередній перегляд більше не дійсний: змінилися server.ini, шлях до нього або Workshop ID. Перевірте мод ще раз.",
            ["modAdd.saved"] = "Мод додано до server.ini.",
            ["modAdd.alreadyConfigured"] = "Елемент Workshop і пов’язані з ним Mod ID уже налаштовано.",

            ["crash.enabled"] = "Сервер автоматично перезапускатиметься після збою.",
            ["crash.disabled"] = "Сервер більше не перезапускатиметься автоматично після збою.",
            ["crash.deliberate"] = "Роботу сервера завершено у звичайний спосіб.",
            ["crash.detected"] = "Сервер несподівано завершив роботу (код виходу {0}).",
            ["crash.restarting"] = "Виявлено збій: сервер запуститься знову через {0} с.",
            ["crash.restartSkipped"] = "Автоматичний рестарт після збою пропущено: сервер уже працює або триває інша дія із сервером.",
            ["crash.limitReached"] = "Після {0} автоматичних рестартів за {1} хв сервер знову аварійно завершив роботу. Він залишиться вимкненим, доки ви його не запустите.",
            ["steamcmd.backupBusy"] = "Резервне копіювання вже триває. Запустіть оновлення ще раз, коли воно завершиться.",
            ["steamcmd.statusBackup"] = "Створення резервної копії перед оновленням…",
            ["steamcmd.backupFailed"] = "Резервну копію не створено, тому сервер не оновлено.",
            ["steamcmd.statusWarned"] = "Гравців попереджено, сервер зупиниться за хвилину…",
            ["steamcmd.playerWarning"] = "Сервер зупиниться через 1 хвилину для оновлення!",
            ["app.alreadyOpen"] = "Zomboid Manager уже відкрито. Друге вікно виконувало б заплановані рестарти та резервне копіювання двічі.\n\nУсе одно відкрити?",
            ["restart.waitingForBackup"] = "Триває резервне копіювання. Рестарт продовжиться після його завершення…",
            ["scheduler.started"] = "Планувальник запущено.",
            ["scheduler.stopped"] = "Планувальник зупинено.",
            ["scheduler.restartHour"] = "Рестарт на {0} запущено.",
            ["scheduler.preAnnounce"] = "Попередження перед рестартом ({0} хв) для майбутнього рестарту о {1}.",
            ["scheduler.scheduledRestart"] = "Запланований рестарт запущено ({0}).",
            ["scheduler.preAnnounceResponse"] = "Відповідь на попередження перед рестартом ({0} хв): {1}",
            ["scheduler.preAnnounceFailed"] = "Не вдалося надіслати попередження перед рестартом ({0} хв): {1}",

            ["restart.routineStarted"] = "Процедуру рестарту запущено.",
            ["restart.startFile"] = "Файл запуску: {0}",
            ["restart.waiting55"] = "Очікування 55 секунд…",
            ["restart.waiting5"] = "Очікування 5 секунд…",
            ["restart.javaKill"] =
                "Резервний варіант: процес Java сервера Project Zomboid усе ще працює — застосовується примусова зупинка через KillServerTree.",
            ["restart.cleanShutdown"] = "Процесів Java сервера Project Zomboid більше немає — роботу сервера завершено коректно.",
            ["restart.startingServer"] = "Запуск сервера: {0}",
            ["restart.serverStarted"] = "Сервер запущено (PID {0}).",
            ["restart.error"] = "Помилка процедури рестарту: {0}",
            ["restart.inProgress"] = "Рестарт уже виконується.",
            ["restart.cannotSchedule"] = "Неможливо запланувати: рестарт уже виконується.",
            ["restart.skipped"] = "Рестарт пропущено — сервер уже офлайн.",
            ["restart.startAborted"] = "Запуск сервера скасовано: файл запуску не знайдено за шляхом {0}",
            ["restart.routineFinished"] = "Процедуру рестарту завершено.",
            ["restart.modUpdateCheckSkipped"] = "Перевірку оновлень модів пропущено: {0}",
            ["restart.discordModUpdateNote"] = "Примітка Discord про оновлення модів: {0}",
            ["restart.skippedInProgress"] = "Рестарт пропущено (інший рестарт уже виконується).",
            ["restart.waitingCleanShutdown"] = "Очікування завершення роботи сервера (до {0} с)…",
            ["restart.warningRconUnavailable"] = "RCON недоступний ({0}) — попередження за 1 хвилину пропущено.",
            ["restart.quitRconFailed"] =
                "Не вдалося виконати RCON quit ({0}) — очікуємо завершення роботи сервера перед примусовою зупинкою.",
            ["restart.saveFailedAbort"] =
                "Не вдалося виконати RCON save ({0}) — рестарт скасовано, щоб уникнути втрати даних.",
            ["restart.stopUnverified"] =
                "Не вдалося підтвердити зупинку сервера — рестарт скасовано, щоб не запустити два сервери.",
            ["server.rconRequiredRestart"] =
                "RCON не налаштовано. Рестарт заблоковано, щоб уникнути втрати даних; введіть save і quit у консолі сервера.",
            ["server.rconRequiredStop"] =
                "RCON не налаштовано. Зупинку заблоковано, щоб уникнути втрати даних; введіть save і quit у консолі сервера.",
            ["server.rconStopFailed"] =
                "Не вдалося виконати RCON quit ({0}); сервер не зупиняли примусово, щоб уникнути втрати даних.",
            ["server.rconSaveFailed"] =
                "Не вдалося виконати RCON save ({0}); зупинку скасовано, щоб уникнути втрати даних.",
            ["server.stopUnverified"] = "Не вдалося підтвердити, що сервер зупинено; можливо, він усе ще працює.",
            ["restart.warning10"] = "Сервер перезапуститься через 10 хвилин, знайдіть безпечне місце!",
            ["restart.warning5"] = "Сервер перезапуститься через 5 хвилин, краще припиніть бійку!",
            ["restart.warning1"] = "Рестарт сервера через 1 хвилину!",
            ["restart.warningOther"] = "Сервер перезапуститься через {0} хв!",

            ["config.brokenTitle"] = "Файл налаштувань пошкоджено",
            ["config.brokenBody"] =
                "Не вдалося прочитати config.json, тому його скинуто до стандартних значень.\n\nРезервна копія:\n{0}\n\nПеревірте налаштування ще раз (шляхи, RCON, Discord, розклади).",
            ["config.brokenNoBackup"] = "(не вдалося створити резервну копію)",
            ["config.brokenDetail"] = "Подробиці: {0}",
            ["config.brokenLog"] = "ПОПЕРЕДЖЕННЯ: config.json було пошкоджено — скинуто до стандартних значень. Резервна копія: {0}",

            ["close.title"] = "Zomboid Manager",
            ["close.heading"] = "Сервер усе ще працює",
            ["close.body"] =
                "Схоже, сервер Project Zomboid усе ще працює. Що зробити із сервером під час закриття менеджера?",
            ["close.stopAndClose"] = "Зупинити сервер і закрити",
            ["close.leaveRunning"] = "Залишити працювати у фоновому режимі",
            ["close.updateInProgress"] =
                "Виконується оновлення сервера через SteamCMD. Дочекайтеся його завершення перед закриттям Zomboid Manager.",
            ["close.steamCmdInstallInProgress"] =
                "Встановлюється SteamCMD. Дочекайтеся завершення перед закриттям Zomboid Manager.",
            ["close.steamCmdInstallCancelPrompt"] =
                "Встановлюється SteamCMD. Скасувати встановлення й закрити Zomboid Manager?",
            ["close.maintenanceInProgress"] =
                "Виконується операція із сервером. Дочекайтеся її завершення перед закриттям Zomboid Manager.",

            ["appUpdate.inProgress"] = "Оновлення вже виконується.",
            ["appUpdate.checking"] = "Перевірка оновлень…",
            ["appUpdate.downloading"] = "Оновлення до {0}…",
            ["appUpdate.downloadingProgress"] = "Оновлення до {0}… {1}%",
            ["appUpdate.restarting"] = "Рестарт із переходом на версію {0}…",
            ["appUpdate.failed"] = "Не вдалося оновити: {0}",
            ["appUpdate.couldNotOpenLink"] = "Не вдалося відкрити посилання: {0}",
            ["appUpdate.startupTitle"] = "Доступне оновлення",
            ["appUpdate.startupPrompt"] = "Доступне оновлення ({0}). Оновити зараз?",

            ["discord.workshopReadFailed"] = "Не вдалося прочитати Workshop ID з INI: {0}",
            ["discord.notifyFailed"] = "Не вдалося надіслати сповіщення в Discord: {0}",
            ["discord.notifyError"] = "Помилка сповіщення Discord: {0}",
            ["discord.hourlyPosted"] = "Користувацьку погодинну подію Discord опубліковано ({0}:00).",
            ["discord.testMessage"] = "🔔 Тестове повідомлення Zomboid Manager — webhook працює.",

            ["player.invalidAction"] = "Недійсна дія гравця або відсутні поля.",

            ["logs.noLogLoaded"] = "Лог не завантажено.",
            ["logs.pathOutside"] = "Шлях розташовано за межами налаштованих папок логів.",
            ["logs.adminCommandsMissing"] = "admin_commands.json не знайдено.",
            ["logs.adminCommandsInvalid"] = "У admin_commands.json немає масиву commands.",

            ["stats.hardwareFailed"] = "Не вдалося отримати статистику обладнання: {0}",

            ["modMapping.notInList"] =
                "Mod ID «{0}» зіставлено з Workshop {1}, але його немає в налаштованому списку Mods=.",

            ["player.warnMessage"] = "Попередження для {0}: {1}",
            ["player.banExpired"] = "Тимчасовий бан {0} закінчився і його знято.",
            ["player.noteSaved"] = "Нотатку збережено.",
            ["discordStatus.updated"] = "Оновлено {0}",
            ["discordStatus.state"] = "Статус",
            ["discordStatus.players"] = "Гравці",
            ["discordStatus.nextRestart"] = "Наступний перезапуск",
            ["discordStatus.online"] = "Онлайн",
            ["discordStatus.starting"] = "Запускається",
            ["discordStatus.unverified"] = "Невідомо",
            ["discordStatus.offline"] = "Офлайн",
            ["discordStatus.failed"] = "Не вдалося оновити повідомлення статусу в Discord: {0}",
            ["commands.saved"] = "Команди збережено.",
            ["commands.failed"] = "Запланована команда не виконалася: {0} ({1})",
            ["cpu.applied"] = "Налаштування CPU застосовано до сервера.",
            ["cpu.failed"] = "Не вдалося застосувати налаштування CPU: {0}",
            ["tray.open"] = "Відкрити Zomboid Manager",
            ["tray.exit"] = "Вийти",
            ["tray.hintTitle"] = "Zomboid Manager продовжує працювати",
            ["tray.hintBody"] = "Розклади та резервні копії залишаються активними. За допомогою значка біля годинника можна відкрити вікно або вийти з програми.",
            ["notify.onlineTitle"] = "Сервер онлайн",
            ["notify.onlineBody"] = "Сервер готовий, гравці можуть приєднуватися.",
            ["notify.crashTitle"] = "Збій сервера",
            ["disk.lowTitle"] = "Мало місця на диску",
            ["disk.low"] = "На цих дисках закінчується місце: {0}. Резервні копії та збереження можуть не вдатися.",
            ["settings.optionFailed"] = "Не вдалося зберегти налаштування: {0}",
            ["modList.saved"] = "Список модів збережено.",
            ["modList.saveFailed"] = "Не вдалося зберегти список модів: {0}",

            ["process.batLaunched"] = "Файл .bat сервера запущено в окремому вікні консолі.",
            ["process.batFile"] = "Файл: {0}",
            ["process.noJava"] = "Запущених процесів Java не знайдено.",
            ["process.terminatedJava"] = "Процес Java завершено (PID {0})",
            ["process.closedConsole"] = "Закрито вікно консолі, що залишилося відкритим (PID {0})",
            ["process.embeddedPid"] = "Вбудований процес запущено, PID {0}",
        }.ToFrozenDictionary();
}
