using System.Globalization;
using System.Text;
using TwitchDropsBot.Core.Platform.Shared.Bots;
using TwitchDropsBot.Core.Platform.Shared.Settings;

namespace TwitchDropsBot.WinForms
{
    /// <summary>
    /// Lightweight in-app localization for WinForms screens.
    /// Technical values (log text, config keys, URLs, directory names) are never translated.
    /// </summary>
    public static class LocalizationService
    {
        public const string English = "en";
        public const string Russian = "ru";

        private static readonly Dictionary<string, string> EnglishStrings = new(StringComparer.Ordinal)
        {
            // Application and dialogs
            ["app.alreadyRunning"] = "TwitchDropsBot is already running.",
            ["app.title"] = "TwitchDropsBot",
            ["app.update.available"] = "Update available: {0}",
            ["app.update.title"] = "Update available",
            ["app.update.restart"] = "Restart the application to apply the update.",

            // Status counters and tray status lines
            ["status.counts"] = "Watching: {0} | Seeking: {1} | Paused: {2} | Idle: {3} | Error: {4} | Auth: {5}",
            ["status.tray.prefix"] = "TDropBot: ",
            ["status.tray.noAccounts"] = "no accounts",
            ["status.tray.watching"] = "{0} watching",
            ["status.tray.seeking"] = "{0} seeking",
            ["status.tray.paused"] = "{0} paused",
            ["status.tray.idle"] = "{0} idle",
            ["status.tray.error"] = "{0} err",
            ["status.tray.auth"] = "{0} auth",
            ["status.tray.allIdle"] = "idle",
            ["status.watching"] = "Watching: {0} / {1}",
            ["status.seeking"] = "Seeking",
            ["status.seeking.withMessage"] = "Seeking: {0}",
            ["status.paused"] = "Paused",
            ["status.paused.withMessage"] = "Paused: {0}",
            ["status.authRequired"] = "Auth required",
            ["status.authRequired.withMessage"] = "Auth required: {0}",
            ["status.error"] = "Error",
            ["status.error.withMessage"] = "Error: {0}",
            ["status.idle"] = "Idle",
            ["status.idle.withDetail"] = "Idle: {0}",
            ["status.lastError"] = "Last error ({0}): {1}",
            ["status.accountLine"] = "{0} - {1}",
            ["status.accountFallback"] = "account",
            ["idle.None"] = "",
            ["idle.CycleFinished"] = "Cycle finished",
            ["idle.NothingToWatch"] = "Nothing to watch",
            ["idle.StreamOffline"] = "Stream offline",
            ["idle.DropSessionChanged"] = "Drop session changed",
            ["idle.Switching"] = "Switching",
            ["idle.Error"] = "Error",
            ["idle.AuthRequired"] = "Auth required",
            ["idle.Paused"] = "Paused",
            ["idle.OutsideSchedule"] = "Outside schedule",
            ["idle.NoLiveChannel"] = "No live channel",
            ["idle.NotEnoughTime"] = "Not enough time",
            ["idle.InvalidToken"] = "Invalid token",

            // Main window
            ["main.group.settings"] = "Settings",
            ["main.check.onlyConnected"] = "Only connected accounts",
            ["main.check.minimizeInTray"] = "Put in tray on minimize",
            ["main.check.onlyFavourite"] = "Only favourites games",
            ["main.check.startup"] = "Launch on startup",
            ["main.button.up"] = "Up",
            ["main.button.down"] = "Down",
            ["main.button.add"] = "Add",
            ["main.button.delete"] = "Delete",
            ["main.button.addNewAccount"] = "Add new account",
            ["main.button.putInTray"] = "Put In tray",
            ["main.button.settings"] = "Settings...",
            ["main.button.openLogs"] = "Open logs folder",
            ["main.button.openConfig"] = "Open config folder",
            ["main.button.toggleAccount"] = "Disable account",
            ["main.button.enableAccount"] = "Enable account",
            ["main.button.relogin"] = "Re-login",
            ["main.button.removeAccount"] = "Remove account",
            ["main.button.enable"] = "Enable...",
            ["main.tooltip.toggleAccount"] = "Stop and disable the selected account, or re-enable it.",
            ["main.tooltip.relogin"] = "Sign in again for the selected account.",
            ["main.tooltip.removeAccount"] = "Remove the selected account from config.json.",
            ["main.tooltip.enableDisabled"] = "Enable a disabled account.",
            ["main.placeholder.tab"] = "No accounts",
            ["main.placeholder.text"] = "No enabled accounts.\r\nUse \"Add new account\" to sign in or \"Enable...\" to re-enable a disabled account.",
            ["main.status.noAccounts"] = "No accounts",
            ["main.status.settingsSaved"] = "Settings saved",
            ["main.status.signedInAs"] = "Signed in as {0}",
            ["main.status.unableDetermineAccount"] = "Unable to determine the signed-in account",
            ["main.status.accountNotFound"] = "Account was not found in configuration",
            ["main.status.accountDisabled"] = "Disabled account {0}",
            ["main.status.accountEnabled"] = "Enabled account {0}",
            ["main.status.unableEnableAccount"] = "Unable to enable account",
            ["main.status.accountAlreadyActive"] = "Account {0} is already active",
            ["main.status.accountRemoved"] = "Removed account {0}",
            ["main.status.accountActionFailed"] = "Account action failed. Check logs for details.",
            ["main.menu.noDisabledAccounts"] = "No disabled accounts",
            ["main.menu.enableAccount"] = "Enable {0}",
            ["main.dialog.settingsError"] = "Unable to open settings.",
            ["main.dialog.openFolderError"] = "Unable to open folder: {0}",
            ["main.remove.confirm.title"] = "Remove account",
            ["main.remove.confirm.text"] = "Remove account \"{0}\"?\r\n\r\nThis removes the saved login and token from config.json. Log files on disk are not deleted.",
            ["main.remove.failed"] = "The account was stopped but its configuration entry could not be removed.",
            ["main.tray.open"] = "Open",
            ["main.tray.noAccounts"] = "No accounts",
            ["main.tray.pause10"] = "Pause 10 minutes",
            ["main.tray.pause1h"] = "Pause 1 hour",
            ["main.tray.pause8h"] = "Pause 8 hours",
            ["main.tray.resumeAll"] = "Resume all",
            ["main.tray.refreshCurrent"] = "Refresh current inventory",
            ["main.tray.refreshAll"] = "Refresh all inventories",
            ["main.tray.exit"] = "Exit",
            ["main.tray.balloonText"] = "The application has been put in the tray",

            // Inventory tab
            ["tab.game"] = "Game : {0}",
            ["tab.drop"] = "Drop : {0}",
            ["tab.na"] = "N/A",
            ["tab.minutesRemaining"] = "Minutes remaining : {0}",
            ["tab.status.watching"] = "Watching: {0} / {1}",
            ["tab.status.seekingDrop"] = "Seeking drop...",
            ["tab.status.seeking"] = "Seeking: {0}",
            ["tab.status.seekingChecking"] = "Seeking: checking {0}",
            ["tab.status.paused"] = "Paused",
            ["tab.status.pausedWith"] = "Paused: {0}",
            ["tab.status.authRequired"] = "Auth required",
            ["tab.status.authRequiredWith"] = "Auth required: {0}",
            ["tab.status.error"] = "Error",
            ["tab.status.errorWith"] = "Error: {0}",
            ["tab.status.idle"] = "Idle",
            ["tab.tabTitle.watching"] = " [Watching]",
            ["tab.tabTitle.seeking"] = " [Seeking]",
            ["tab.tabTitle.paused"] = " [Paused]",
            ["tab.tabTitle.error"] = " [Error]",
            ["tab.tabTitle.auth"] = " [Auth]",
            ["tab.tooltip.lastErrorAt"] = "Last error ({0}): {1}",
            ["tab.tooltip.lastError"] = "Last error: {0}",
            ["tab.tooltip.nextCycle"] = "Next cycle: {0}",
            ["tab.search.placeholder"] = "Search inventory",
            ["tab.filter.all"] = "All",
            ["tab.filter.inProgress"] = "In progress",
            ["tab.filter.readyToClaim"] = "Ready to claim",
            ["tab.filter.claimed"] = "Claimed",
            ["tab.filter.earned"] = "Earned",
            ["tab.group.bot"] = "Bot",
            ["tab.button.reload"] = "Reload",
            ["tab.inventory.group"] = "Inventory",
            ["tab.button.expandAll"] = "Expand all",
            ["tab.button.collapseAll"] = "Collapse all",
            ["tab.button.refresh"] = "Refresh",
            ["tab.button.history"] = "History",
            ["tab.inventory.notLoaded"] = "Not loaded",
            ["tab.inventory.refreshing"] = "Refreshing...",
            ["tab.inventory.updated"] = "Updated {0}",
            ["tab.inventory.refreshFailed"] = "Refresh failed: {0}",
            ["tab.inventory.noItemsYet"] = "No inventory items yet",
            ["tab.inventory.noMatches"] = "No inventory items match the current search or filter",
            ["tab.inventory.unavailable"] = "Inventory unavailable",
            ["tab.inventory.unknownError"] = "Unknown error",
            ["tab.inventory.historyFailed"] = "Unable to open reward history: {0}",
            ["tab.section.inProgress"] = "In progress",
            ["tab.section.earned"] = "Earned",
            ["tab.section.gameEvents"] = "Game events",
            ["tab.section.title"] = "{0} ({1})",
            ["tab.count.campaign.one"] = "{0} campaign",
            ["tab.count.campaign.other"] = "{0} campaigns",
            ["tab.count.drop.one"] = "{0} drop",
            ["tab.count.drop.other"] = "{0} drops",
            ["tab.node.unknownGame"] = "Unknown game",
            ["tab.node.unknownCampaign"] = "Unknown campaign",
            ["tab.campaign.ends"] = "{0}  (ends {1})",
            ["tab.tooltip.game"] = "Game: {0}",
            ["tab.tooltip.campaign"] = "Campaign: {0}",
            ["tab.tooltip.ends"] = "Ends: {0}",
            ["tab.tooltip.progress"] = "Progress: {0}",
            ["tab.tooltip.status"] = "Status: {0}",
            ["tab.tooltip.drops"] = "Drops: {0}",
            ["tab.tooltip.lastAwarded"] = "Last awarded: {0}",
            ["tab.tooltip.account"] = "Account: {0}",
            ["tab.tooltip.linked"] = "linked",
            ["tab.tooltip.notLinked"] = "not linked",
            ["tab.tooltip.linkRequired"] = "Account link required",
            ["tab.tooltip.linkAccount"] = "Link account: {0}",
            ["tab.tooltip.details"] = "Details: {0}",
            ["tab.progress.minutes"] = "{0}/{1} min",
            ["tab.progress.minutesOnly"] = "{0} min",
            ["tab.progress.na"] = "n/a",
            ["tab.date.unknown"] = "unknown",
            ["inventory.status.claimed"] = "Claimed",
            ["inventory.status.readyToClaim"] = "Ready to claim",
            ["inventory.status.inProgress"] = "In progress",
            ["inventory.status.campaignInProgress"] = "Campaign in progress",
            ["inventory.status.connected"] = "Connected",
            ["inventory.status.notConnected"] = "Not connected",

            // Settings dialog
            ["settings.title"] = "Settings",
            ["settings.button.cancel"] = "Cancel",
            ["settings.button.save"] = "Save",
            ["settings.section.notifications"] = "Notifications",
            ["settings.label.webhook"] = "Discord webhook URL",
            ["settings.label.telegramToken"] = "Telegram bot token",
            ["settings.label.telegramChatId"] = "Telegram chat ID",
            ["settings.label.genericWebhook"] = "Generic webhook URL",
            ["settings.check.condensed"] = "Condensed notifications",
            ["settings.button.testNotifications"] = "Test notifications",
            ["settings.section.general"] = "General",
            ["settings.label.waitingSeconds"] = "Waiting seconds (30-3600)",
            ["settings.label.attemptToWatch"] = "Attempt to watch (1-20)",
            ["settings.label.logLevel"] = "Log level (0-2)",
            ["settings.check.showDebugLogs"] = "Show debug messages in the account log tab",
            ["settings.hint.showDebugLogs"] = "Debug messages (DBG) are hidden in the account log tab by default. Log files still keep full details.",
            ["settings.label.theme"] = "Theme",
            ["settings.label.language"] = "Language",
            ["settings.theme.system"] = "System",
            ["settings.theme.light"] = "Light",
            ["settings.theme.dark"] = "Dark",
            ["settings.language.english"] = "English",
            ["settings.language.russian"] = "Русский",
            ["settings.check.minimizeInTray"] = "Put in tray on minimize",
            ["settings.check.closeToTray"] = "Close to tray",
            ["settings.check.onlyFavourite"] = "Only favourite games",
            ["settings.check.onlyConnected"] = "Only connected accounts",
            ["settings.check.checkForUpdates"] = "Check for updates on startup",
            ["settings.section.hotkeys"] = "Hotkeys",
            ["settings.hint.hotkeys"] = "Hotkeys are disabled by default. Click \"Activate hotkeys\" to turn them on. They work while the bot window is active.",
            ["settings.button.activateHotkeys"] = "Activate hotkeys",
            ["settings.button.deactivateHotkeys"] = "Deactivate hotkeys",
            ["settings.hotkeys.status.active"] = "Hotkeys are active.",
            ["settings.hotkeys.status.inactive"] = "Hotkeys are disabled.",
            ["settings.hotkeys.refresh"] = "Refresh active inventory",
            ["settings.hotkeys.search"] = "Focus inventory search",
            ["settings.hotkeys.tabs"] = "Switch to account tab 1-9",
            ["settings.hotkeys.minimize"] = "Minimize window to tray",
            ["settings.section.schedule"] = "Schedule",
            ["settings.check.scheduleEnabled"] = "Enable daily schedule",
            ["settings.label.startTime"] = "Start time",
            ["settings.label.endTime"] = "End time",
            ["settings.hint.schedule"] = "Use 24-hour HH:mm format, for example 08:00 and 23:00.",
            ["settings.section.avoidedGames"] = "Avoided games",
            ["settings.button.add"] = "Add",
            ["settings.button.removeSelected"] = "Remove selected",
            ["settings.hint.avoidedGames"] = "Games listed here are skipped when choosing drops.",
            ["settings.section.accounts"] = "Account channel preferences",
            ["settings.label.account"] = "Account",
            ["settings.label.noAccounts"] = "No accounts configured.",
            ["settings.label.preferredChannels"] = "Preferred channels",
            ["settings.label.manualChannel"] = "Manual channel",
            ["settings.hint.accounts"] = "Preferred channels can be separated by commas or new lines. Manual channel overrides automatic channel selection.",
            ["settings.button.removeAccount"] = "Remove selected account...",
            ["settings.hint.removeAccount"] = "Removes the selected account and its saved token from config.json after confirmation. Log files are not deleted.",
            ["settings.section.backup"] = "Backup and restore",
            ["settings.button.exportProfile"] = "Export profile (no secrets)",
            ["settings.button.importProfile"] = "Import profile",
            ["settings.button.fullBackup"] = "Full backup (includes tokens)",
            ["settings.button.restoreFullBackup"] = "Restore full backup",
            ["settings.hint.backup"] = "Profile export contains preferences only: no tokens, secret IDs or webhook URLs. A full backup contains all settings including secrets, so keep the file private.",
            ["settings.section.updates"] = "Updates",
            ["settings.update.currentVersion"] = "Current version: {0}",
            ["settings.update.check"] = "Check for updates",
            ["settings.update.checking"] = "Checking for updates...",
            ["settings.update.upToDate"] = "You are up to date.",
            ["settings.update.available"] = "Update available: {0}",
            ["settings.update.notes"] = "Release notes:",
            ["settings.update.downloadAndInstall"] = "Download and install",
            ["settings.update.openReleasePage"] = "Open release page",
            ["settings.update.confirmTitle"] = "Install update",
            ["settings.update.confirmText"] = "The app will close and restart to apply the update.\r\n\r\nYour config.json and logs are not touched. Continue?",
            ["settings.update.downloading"] = "Downloading and verifying update...",
            ["settings.update.starting"] = "Starting installer...",
            ["settings.update.noAsset"] = "This release has no Windows package available.",
            ["settings.update.checkFailed"] = "Unable to check for updates. Details were written to the log.",
            ["settings.update.installFailed"] = "Unable to install the update. Details were written to the log.",
            ["settings.update.checksumWarningTitle"] = "Update not verified",
            ["settings.update.checksumWarning"] = "This release does not publish a checksum file, so the package was downloaded without verification.\r\n\r\nInstall it anyway? The download folder will be removed if you choose No.",
            ["settings.update.cancelled"] = "Update cancelled. The downloaded package was removed.",
            ["settings.update.openFailed"] = "Unable to open the release page.",
            ["settings.dialog.exportProfile"] = "Export profile",
            ["settings.dialog.exportProfileDone"] = "Profile exported without tokens, secret IDs or webhook URLs.",
            ["settings.dialog.importProfile"] = "Import profile",
            ["settings.dialog.importProfileConfirm"] = "Import profile?\r\n\r\nNon-secret settings in this dialog will be overwritten from the profile and unsaved changes will be discarded. Existing tokens and secrets are kept for matching accounts. New accounts are added disabled and local accounts not in the profile are kept.\r\n\r\nRestart the app after importing to apply all settings. Continue?",
            ["settings.dialog.importProfileDone"] = "Profile imported ({0} Twitch account(s), {1} Kick account(s)). New accounts stay disabled until their secrets are configured.\r\n\r\nRestart the app to apply all settings.",
            ["settings.dialog.fullBackup"] = "Full backup",
            ["settings.dialog.fullBackupWarning"] = "A full backup contains tokens, secret IDs and webhook URLs in readable form.\r\n\r\nKeep the backup file private and delete it when it is no longer needed. Continue?",
            ["settings.dialog.fullBackupDone"] = "Full backup exported. The file contains secrets; store it securely.",
            ["settings.dialog.restoreFullBackup"] = "Restore full backup",
            ["settings.dialog.restoreFullBackupConfirm"] = "Restore full backup?\r\n\r\nThis replaces ALL current settings, including tokens, secret IDs and webhook URLs, with the contents of the backup file. Unsaved changes in this dialog will be discarded.\r\n\r\nRestart the app after restoring to apply all settings. Continue?",
            ["settings.dialog.restoreFullBackupDone"] = "Full backup restored. Restart the app to apply all settings.",
            ["settings.dialog.backupFailed"] = "The operation failed. Details were written to the log.",
            ["settings.validation.title"] = "Invalid settings",
            ["settings.validation.missing"] = "Settings are missing.",
            ["settings.validation.webhook"] = "Discord webhook URL must be a valid http:// or https:// URL.",
            ["settings.validation.genericWebhook"] = "Generic webhook URL must be a valid http:// or https:// URL.",
            ["settings.validation.waitingSeconds"] = "Waiting time must be between 30 and 3600 seconds.",
            ["settings.validation.attemptToWatch"] = "Attempt to watch must be between 1 and 20.",
            ["settings.validation.logLevel"] = "Log level must be between 0 and 2.",
            ["settings.validation.scheduleStart"] = "Schedule start must use HH:mm format (00:00-23:59).",
            ["settings.validation.scheduleEnd"] = "Schedule end must use HH:mm format (00:00-23:59).",
            ["settings.save.error"] = "Unable to save settings. Details were written to the log.",
            ["settings.test.title"] = "Test notification",
            ["settings.test.titleFailed"] = "Test notification failed",
            ["settings.test.sent"] = "Test notification sent to: {0}.",
            ["settings.test.failed"] = "Test notification failed for: {0}.",
            ["settings.test.noChannels"] = "No notification channels configured.",
            ["settings.test.channelOk"] = "{0}: OK",
            ["settings.test.channelFailed"] = "{0}: failed - {1}",
            ["settings.test.error"] = "Unable to send test notification. Details were written to the log.",

            // Device login dialog
            ["auth.title"] = "Twitch sign in",
            ["auth.cancel"] = "Cancel",
            ["auth.code.initial"] = "Code",
            ["auth.code.enter"] = "Please enter the code: {0}",
            ["auth.status.waiting"] = "Waiting for user to authenticate...",
            ["auth.status.codeNotReady"] = "Please wait until the code is ready.",
            ["auth.status.openFailed"] = "Unable to open the activation page in your browser.",
            ["auth.status.success"] = "Signed in successfully.",
            ["auth.error.generic"] = "An error occurred while signing in. Please try again.",
            ["auth.error.noDeviceCode"] = "Twitch did not return a device code. Please try again.",
            ["auth.error.expired"] = "The login code expired. Please close this window and try again.",
            ["auth.error.denied"] = "Sign in was denied on Twitch. Please try again.",
            ["auth.error.failed"] = "Twitch login failed. Please close this window and try again.",
            ["auth.error.noToken"] = "Twitch did not return an access token. Please try again.",
            ["auth.error.noUser"] = "Twitch did not return account details. Please try again.",

            // Reward history dialog
            ["history.title"] = "Reward history",
            ["history.titleWithLogin"] = "Reward history - {0}",
            ["history.column.time"] = "Time",
            ["history.column.game"] = "Game",
            ["history.column.campaign"] = "Campaign",
            ["history.column.item"] = "Item",
            ["history.column.source"] = "Source",
            ["history.column.code"] = "Code",
            ["history.button.close"] = "Close",
            ["history.button.refresh"] = "Refresh",
            ["history.button.exportCsv"] = "Export CSV",
            ["history.button.copyCode"] = "Copy code",
            ["history.empty"] = "No reward history entries yet.",
            ["history.count.one"] = "{0} entry",
            ["history.count.other"] = "{0} entries",
            ["history.loadFailed"] = "Unable to load reward history.",
            ["history.copied"] = "Reward code copied to clipboard.",
            ["history.copyFailed"] = "Unable to copy the reward code to the clipboard. Please try again.",
            ["history.export.title"] = "Export reward history",
            ["history.exported.one"] = "Exported {0} entry.",
            ["history.exported.other"] = "Exported {0} entries.",
            ["history.exportFailed"] = "Unable to export reward history. {0}",
        };

        private static readonly Dictionary<string, string> RussianStrings = new(StringComparer.Ordinal)
        {
            // Application and dialogs
            ["app.alreadyRunning"] = "TwitchDropsBot уже запущен.",
            ["app.title"] = "TwitchDropsBot",
            ["app.update.available"] = "Доступно обновление: {0}",
            ["app.update.title"] = "Доступно обновление",
            ["app.update.restart"] = "Перезапустите приложение, чтобы применить обновление.",

            // Status counters and tray status lines
            ["status.counts"] = "Смотрит: {0} | Поиск: {1} | Пауза: {2} | Ожидание: {3} | Ошибка: {4} | Авторизация: {5}",
            ["status.tray.prefix"] = "TDropBot: ",
            ["status.tray.noAccounts"] = "нет аккаунтов",
            ["status.tray.watching"] = "смотрит: {0}",
            ["status.tray.seeking"] = "ищет: {0}",
            ["status.tray.paused"] = "пауза: {0}",
            ["status.tray.idle"] = "ожидание: {0}",
            ["status.tray.error"] = "ошибок: {0}",
            ["status.tray.auth"] = "авторизация: {0}",
            ["status.tray.allIdle"] = "ожидание",
            ["status.watching"] = "Смотрит: {0} / {1}",
            ["status.seeking"] = "Поиск",
            ["status.seeking.withMessage"] = "Поиск: {0}",
            ["status.paused"] = "Пауза",
            ["status.paused.withMessage"] = "Пауза: {0}",
            ["status.authRequired"] = "Требуется авторизация",
            ["status.authRequired.withMessage"] = "Требуется авторизация: {0}",
            ["status.error"] = "Ошибка",
            ["status.error.withMessage"] = "Ошибка: {0}",
            ["status.idle"] = "Ожидание",
            ["status.idle.withDetail"] = "Ожидание: {0}",
            ["status.lastError"] = "Последняя ошибка ({0}): {1}",
            ["status.accountLine"] = "{0} - {1}",
            ["status.accountFallback"] = "аккаунт",
            ["idle.None"] = "",
            ["idle.CycleFinished"] = "Цикл завершён",
            ["idle.NothingToWatch"] = "Нечего смотреть",
            ["idle.StreamOffline"] = "Стрим не в сети",
            ["idle.DropSessionChanged"] = "Сессия дропа изменилась",
            ["idle.Switching"] = "Переключение",
            ["idle.Error"] = "Ошибка",
            ["idle.AuthRequired"] = "Требуется авторизация",
            ["idle.Paused"] = "Пауза",
            ["idle.OutsideSchedule"] = "Вне расписания",
            ["idle.NoLiveChannel"] = "Нет живого канала",
            ["idle.NotEnoughTime"] = "Недостаточно времени",
            ["idle.InvalidToken"] = "Недопустимый токен",

            // Main window
            ["main.group.settings"] = "Настройки",
            ["main.check.onlyConnected"] = "Только подключённые аккаунты",
            ["main.check.minimizeInTray"] = "Сворачивать в трей",
            ["main.check.onlyFavourite"] = "Только избранные игры",
            ["main.check.startup"] = "Запускать при старте системы",
            ["main.button.up"] = "Вверх",
            ["main.button.down"] = "Вниз",
            ["main.button.add"] = "Добавить",
            ["main.button.delete"] = "Удалить",
            ["main.button.addNewAccount"] = "Добавить аккаунт",
            ["main.button.putInTray"] = "Свернуть в трей",
            ["main.button.settings"] = "Настройки...",
            ["main.button.openLogs"] = "Открыть папку логов",
            ["main.button.openConfig"] = "Открыть папку конфигурации",
            ["main.button.toggleAccount"] = "Отключить аккаунт",
            ["main.button.enableAccount"] = "Включить аккаунт",
            ["main.button.relogin"] = "Войти заново",
            ["main.button.removeAccount"] = "Удалить аккаунт",
            ["main.button.enable"] = "Включить...",
            ["main.tooltip.toggleAccount"] = "Остановить и отключить выбранный аккаунт или включить его снова.",
            ["main.tooltip.relogin"] = "Повторно войти в выбранный аккаунт.",
            ["main.tooltip.removeAccount"] = "Удалить выбранный аккаунт из config.json.",
            ["main.tooltip.enableDisabled"] = "Включить отключённый аккаунт.",
            ["main.placeholder.tab"] = "Нет аккаунтов",
            ["main.placeholder.text"] = "Нет включённых аккаунтов.\r\nНажмите \"Добавить аккаунт\", чтобы войти, или \"Включить...\", чтобы включить отключённый аккаунт.",
            ["main.status.noAccounts"] = "Нет аккаунтов",
            ["main.status.settingsSaved"] = "Настройки сохранены",
            ["main.status.signedInAs"] = "Выполнен вход: {0}",
            ["main.status.unableDetermineAccount"] = "Не удалось определить аккаунт",
            ["main.status.accountNotFound"] = "Аккаунт не найден в конфигурации",
            ["main.status.accountDisabled"] = "Аккаунт отключён: {0}",
            ["main.status.accountEnabled"] = "Аккаунт включён: {0}",
            ["main.status.unableEnableAccount"] = "Не удалось включить аккаунт",
            ["main.status.accountAlreadyActive"] = "Аккаунт {0} уже активен",
            ["main.status.accountRemoved"] = "Аккаунт удалён: {0}",
            ["main.status.accountActionFailed"] = "Не удалось выполнить действие с аккаунтом. Подробности в логе.",
            ["main.menu.noDisabledAccounts"] = "Нет отключённых аккаунтов",
            ["main.menu.enableAccount"] = "Включить {0}",
            ["main.dialog.settingsError"] = "Не удалось открыть настройки.",
            ["main.dialog.openFolderError"] = "Не удалось открыть папку: {0}",
            ["main.remove.confirm.title"] = "Удаление аккаунта",
            ["main.remove.confirm.text"] = "Удалить аккаунт \"{0}\"?\r\n\r\nСохранённые данные входа и токен будут удалены из config.json. Файлы логов на диске не удаляются.",
            ["main.remove.failed"] = "Аккаунт остановлен, но его запись в конфигурации удалить не удалось.",
            ["main.tray.open"] = "Открыть",
            ["main.tray.noAccounts"] = "Нет аккаунтов",
            ["main.tray.pause10"] = "Пауза на 10 минут",
            ["main.tray.pause1h"] = "Пауза на 1 час",
            ["main.tray.pause8h"] = "Пауза на 8 часов",
            ["main.tray.resumeAll"] = "Возобновить все",
            ["main.tray.refreshCurrent"] = "Обновить текущий инвентарь",
            ["main.tray.refreshAll"] = "Обновить все инвентари",
            ["main.tray.exit"] = "Выход",
            ["main.tray.balloonText"] = "Приложение свёрнуто в трей",

            // Inventory tab
            ["tab.game"] = "Игра : {0}",
            ["tab.drop"] = "Дроп : {0}",
            ["tab.na"] = "Н/Д",
            ["tab.minutesRemaining"] = "Осталось минут : {0}",
            ["tab.status.watching"] = "Смотрит: {0} / {1}",
            ["tab.status.seekingDrop"] = "Поиск дропа...",
            ["tab.status.seeking"] = "Поиск: {0}",
            ["tab.status.seekingChecking"] = "Поиск: проверка {0}",
            ["tab.status.paused"] = "Пауза",
            ["tab.status.pausedWith"] = "Пауза: {0}",
            ["tab.status.authRequired"] = "Требуется авторизация",
            ["tab.status.authRequiredWith"] = "Требуется авторизация: {0}",
            ["tab.status.error"] = "Ошибка",
            ["tab.status.errorWith"] = "Ошибка: {0}",
            ["tab.status.idle"] = "Ожидание",
            ["tab.tabTitle.watching"] = " [Смотрит]",
            ["tab.tabTitle.seeking"] = " [Поиск]",
            ["tab.tabTitle.paused"] = " [Пауза]",
            ["tab.tabTitle.error"] = " [Ошибка]",
            ["tab.tabTitle.auth"] = " [Авторизация]",
            ["tab.tooltip.lastErrorAt"] = "Последняя ошибка ({0}): {1}",
            ["tab.tooltip.lastError"] = "Последняя ошибка: {0}",
            ["tab.tooltip.nextCycle"] = "Следующий цикл: {0}",
            ["tab.search.placeholder"] = "Поиск по инвентарю",
            ["tab.filter.all"] = "Все",
            ["tab.filter.inProgress"] = "В процессе",
            ["tab.filter.readyToClaim"] = "Готово к получению",
            ["tab.filter.claimed"] = "Получено",
            ["tab.filter.earned"] = "Награды",
            ["tab.group.bot"] = "Бот",
            ["tab.button.reload"] = "Перезагрузить",
            ["tab.inventory.group"] = "Инвентарь",
            ["tab.button.expandAll"] = "Развернуть всё",
            ["tab.button.collapseAll"] = "Свернуть всё",
            ["tab.button.refresh"] = "Обновить",
            ["tab.button.history"] = "История",
            ["tab.inventory.notLoaded"] = "Не загружено",
            ["tab.inventory.refreshing"] = "Обновление...",
            ["tab.inventory.updated"] = "Обновлено {0}",
            ["tab.inventory.refreshFailed"] = "Ошибка обновления: {0}",
            ["tab.inventory.noItemsYet"] = "В инвентаре пока нет предметов",
            ["tab.inventory.noMatches"] = "Нет предметов по текущему поиску или фильтру",
            ["tab.inventory.unavailable"] = "Инвентарь недоступен",
            ["tab.inventory.unknownError"] = "Неизвестная ошибка",
            ["tab.inventory.historyFailed"] = "Не удалось открыть историю наград: {0}",
            ["tab.section.inProgress"] = "В процессе",
            ["tab.section.earned"] = "Награды",
            ["tab.section.gameEvents"] = "Игровые события",
            ["tab.section.title"] = "{0} ({1})",
            ["tab.count.campaign.one"] = "кампаний: {0}",
            ["tab.count.campaign.other"] = "кампаний: {0}",
            ["tab.count.drop.one"] = "дропов: {0}",
            ["tab.count.drop.other"] = "дропов: {0}",
            ["tab.node.unknownGame"] = "Неизвестная игра",
            ["tab.node.unknownCampaign"] = "Неизвестная кампания",
            ["tab.campaign.ends"] = "{0}  (до {1})",
            ["tab.tooltip.game"] = "Игра: {0}",
            ["tab.tooltip.campaign"] = "Кампания: {0}",
            ["tab.tooltip.ends"] = "Окончание: {0}",
            ["tab.tooltip.progress"] = "Прогресс: {0}",
            ["tab.tooltip.status"] = "Статус: {0}",
            ["tab.tooltip.drops"] = "Дропы: {0}",
            ["tab.tooltip.lastAwarded"] = "Последнее получение: {0}",
            ["tab.tooltip.account"] = "Аккаунт: {0}",
            ["tab.tooltip.linked"] = "привязан",
            ["tab.tooltip.notLinked"] = "не привязан",
            ["tab.tooltip.linkRequired"] = "Требуется привязка аккаунта",
            ["tab.tooltip.linkAccount"] = "Привязать аккаунт: {0}",
            ["tab.tooltip.details"] = "Подробности: {0}",
            ["tab.progress.minutes"] = "{0}/{1} мин",
            ["tab.progress.minutesOnly"] = "{0} мин",
            ["tab.progress.na"] = "н/д",
            ["tab.date.unknown"] = "неизвестно",
            ["inventory.status.claimed"] = "Получено",
            ["inventory.status.readyToClaim"] = "Готово к получению",
            ["inventory.status.inProgress"] = "В процессе",
            ["inventory.status.campaignInProgress"] = "Кампания в процессе",
            ["inventory.status.connected"] = "Подключено",
            ["inventory.status.notConnected"] = "Не подключено",

            // Settings dialog
            ["settings.title"] = "Настройки",
            ["settings.button.cancel"] = "Отмена",
            ["settings.button.save"] = "Сохранить",
            ["settings.section.notifications"] = "Уведомления",
            ["settings.label.webhook"] = "URL вебхука Discord",
            ["settings.label.telegramToken"] = "Токен бота Telegram",
            ["settings.label.telegramChatId"] = "ID чата Telegram",
            ["settings.label.genericWebhook"] = "Универсальный URL вебхука",
            ["settings.check.condensed"] = "Краткие уведомления",
            ["settings.button.testNotifications"] = "Проверить уведомления",
            ["settings.section.general"] = "Общие",
            ["settings.label.waitingSeconds"] = "Ожидание, секунд (30-3600)",
            ["settings.label.attemptToWatch"] = "Попыток смотреть (1-20)",
            ["settings.label.logLevel"] = "Уровень логирования (0-2)",
            ["settings.check.showDebugLogs"] = "Показывать отладочные сообщения в логе аккаунта",
            ["settings.hint.showDebugLogs"] = "Отладочные сообщения (DBG) по умолчанию скрыты в окне лога аккаунта. Файлы логов по-прежнему содержат полные детали.",
            ["settings.label.theme"] = "Тема",
            ["settings.label.language"] = "Язык",
            ["settings.theme.system"] = "Системная",
            ["settings.theme.light"] = "Светлая",
            ["settings.theme.dark"] = "Тёмная",
            ["settings.language.english"] = "English",
            ["settings.language.russian"] = "Русский",
            ["settings.check.minimizeInTray"] = "Сворачивать в трей",
            ["settings.check.closeToTray"] = "Закрывать в трей",
            ["settings.check.onlyFavourite"] = "Только избранные игры",
            ["settings.check.onlyConnected"] = "Только подключённые аккаунты",
            ["settings.check.checkForUpdates"] = "Проверять обновления при запуске",
            ["settings.section.hotkeys"] = "Горячие клавиши",
            ["settings.hint.hotkeys"] = "Горячие клавиши по умолчанию отключены. Нажмите «Активировать горячие клавиши», чтобы они заработали. Они работают, когда окно бота активно.",
            ["settings.button.activateHotkeys"] = "Активировать горячие клавиши",
            ["settings.button.deactivateHotkeys"] = "Отключить горячие клавиши",
            ["settings.hotkeys.status.active"] = "Горячие клавиши активированы.",
            ["settings.hotkeys.status.inactive"] = "Горячие клавиши отключены.",
            ["settings.hotkeys.refresh"] = "Обновить активный инвентарь",
            ["settings.hotkeys.search"] = "Перейти к поиску в инвентаре",
            ["settings.hotkeys.tabs"] = "Переключиться на вкладку аккаунта 1-9",
            ["settings.hotkeys.minimize"] = "Свернуть окно в трей",
            ["settings.section.schedule"] = "Расписание",
            ["settings.check.scheduleEnabled"] = "Включить ежедневное расписание",
            ["settings.label.startTime"] = "Время начала",
            ["settings.label.endTime"] = "Время окончания",
            ["settings.hint.schedule"] = "Используйте 24-часовой формат HH:mm, например 08:00 и 23:00.",
            ["settings.section.avoidedGames"] = "Исключённые игры",
            ["settings.button.add"] = "Добавить",
            ["settings.button.removeSelected"] = "Удалить выбранное",
            ["settings.hint.avoidedGames"] = "Игры из этого списка пропускаются при выборе дропов.",
            ["settings.section.accounts"] = "Каналы аккаунтов",
            ["settings.label.account"] = "Аккаунт",
            ["settings.label.noAccounts"] = "Аккаунты не настроены.",
            ["settings.label.preferredChannels"] = "Предпочитаемые каналы",
            ["settings.label.manualChannel"] = "Канал вручную",
            ["settings.hint.accounts"] = "Предпочитаемые каналы можно разделять запятыми или переносами строк. Канал вручную имеет приоритет над автоматическим выбором.",
            ["settings.button.removeAccount"] = "Удалить выбранный аккаунт...",
            ["settings.hint.removeAccount"] = "Удаляет выбранный аккаунт и сохранённый токен из config.json после подтверждения. Файлы логов не удаляются.",
            ["settings.section.backup"] = "Резервное копирование",
            ["settings.button.exportProfile"] = "Экспорт профиля (без секретов)",
            ["settings.button.importProfile"] = "Импорт профиля",
            ["settings.button.fullBackup"] = "Полная резервная копия (включая токены)",
            ["settings.button.restoreFullBackup"] = "Восстановить полную копию",
            ["settings.hint.backup"] = "Экспорт профиля содержит только настройки: без токенов, секретных ID и URL вебхуков. Полная резервная копия содержит все настройки, включая секреты, поэтому храните файл в надёжном месте.",
            ["settings.section.updates"] = "Обновления",
            ["settings.update.currentVersion"] = "Текущая версия: {0}",
            ["settings.update.check"] = "Проверить обновления",
            ["settings.update.checking"] = "Проверка обновлений...",
            ["settings.update.upToDate"] = "У вас последняя версия.",
            ["settings.update.available"] = "Доступно обновление: {0}",
            ["settings.update.notes"] = "Что нового:",
            ["settings.update.downloadAndInstall"] = "Скачать и установить",
            ["settings.update.openReleasePage"] = "Открыть страницу релиза",
            ["settings.update.confirmTitle"] = "Установка обновления",
            ["settings.update.confirmText"] = "Приложение закроется и перезапустится, чтобы применить обновление.\r\n\r\nФайлы config.json и логи не затрагиваются. Продолжить?",
            ["settings.update.downloading"] = "Скачивание и проверка обновления...",
            ["settings.update.starting"] = "Запуск установщика...",
            ["settings.update.noAsset"] = "В этом релизе нет сборки для Windows.",
            ["settings.update.checkFailed"] = "Не удалось проверить обновления. Подробности записаны в лог.",
            ["settings.update.installFailed"] = "Не удалось установить обновление. Подробности записаны в лог.",
            ["settings.update.checksumWarningTitle"] = "Обновление не проверено",
            ["settings.update.checksumWarning"] = "В этом релизе не опубликован файл контрольной суммы, поэтому пакет скачан без проверки.\r\n\r\nВсё равно установить? При выборе «Нет» папка загрузки будет удалена.",
            ["settings.update.cancelled"] = "Обновление отменено. Скачанный пакет удалён.",
            ["settings.update.openFailed"] = "Не удалось открыть страницу релиза.",
            ["settings.dialog.exportProfile"] = "Экспорт профиля",
            ["settings.dialog.exportProfileDone"] = "Профиль экспортирован без токенов, секретных ID и URL вебхуков.",
            ["settings.dialog.importProfile"] = "Импорт профиля",
            ["settings.dialog.importProfileConfirm"] = "Импортировать профиль?\r\n\r\nНесекретные настройки в этом окне будут перезаписаны из профиля, а несохранённые изменения отброшены. Существующие токены и секреты сохраняются для совпадающих аккаунтов. Новые аккаунты добавляются отключёнными, а локальные аккаунты, которых нет в профиле, сохраняются.\r\n\r\nПосле импорта перезапустите приложение, чтобы применить все настройки. Продолжить?",
            ["settings.dialog.importProfileDone"] = "Профиль импортирован (Twitch: {0}, Kick: {1}). Новые аккаунты остаются отключёнными, пока для них не заданы секреты.\r\n\r\nПерезапустите приложение, чтобы применить все настройки.",
            ["settings.dialog.fullBackup"] = "Полная резервная копия",
            ["settings.dialog.fullBackupWarning"] = "Полная резервная копия содержит токены, секретные ID и URL вебхуков в читаемом виде.\r\n\r\nХраните файл копии в надёжном месте и удалите его, когда он больше не нужен. Продолжить?",
            ["settings.dialog.fullBackupDone"] = "Полная резервная копия экспортирована. Файл содержит секреты; храните его в надёжном месте.",
            ["settings.dialog.restoreFullBackup"] = "Восстановление полной копии",
            ["settings.dialog.restoreFullBackupConfirm"] = "Восстановить полную резервную копию?\r\n\r\nВсе текущие настройки, включая токены, секретные ID и URL вебхуков, будут заменены содержимым файла копии. Несохранённые изменения в этом окне будут отброшены.\r\n\r\nПосле восстановления перезапустите приложение, чтобы применить все настройки. Продолжить?",
            ["settings.dialog.restoreFullBackupDone"] = "Полная резервная копия восстановлена. Перезапустите приложение, чтобы применить все настройки.",
            ["settings.dialog.backupFailed"] = "Операция не выполнена. Подробности записаны в лог.",
            ["settings.validation.title"] = "Некорректные настройки",
            ["settings.validation.missing"] = "Настройки отсутствуют.",
            ["settings.validation.webhook"] = "URL вебхука Discord должен быть корректным адресом http:// или https://.",
            ["settings.validation.genericWebhook"] = "Универсальный URL вебхука должен быть корректным адресом http:// или https://.",
            ["settings.validation.waitingSeconds"] = "Время ожидания должно быть от 30 до 3600 секунд.",
            ["settings.validation.attemptToWatch"] = "Число попыток смотреть должно быть от 1 до 20.",
            ["settings.validation.logLevel"] = "Уровень логирования должен быть от 0 до 2.",
            ["settings.validation.scheduleStart"] = "Время начала расписания должно быть в формате HH:mm (00:00-23:59).",
            ["settings.validation.scheduleEnd"] = "Время окончания расписания должно быть в формате HH:mm (00:00-23:59).",
            ["settings.save.error"] = "Не удалось сохранить настройки. Подробности записаны в лог.",
            ["settings.test.title"] = "Тест уведомления",
            ["settings.test.titleFailed"] = "Тест уведомления не выполнен",
            ["settings.test.sent"] = "Тестовое уведомление отправлено: {0}.",
            ["settings.test.failed"] = "Не удалось отправить тестовое уведомление: {0}.",
            ["settings.test.noChannels"] = "Каналы уведомлений не настроены.",
            ["settings.test.channelOk"] = "{0}: OK",
            ["settings.test.channelFailed"] = "{0}: ошибка - {1}",
            ["settings.test.error"] = "Не удалось отправить тестовое уведомление. Подробности записаны в лог.",

            // Device login dialog
            ["auth.title"] = "Вход в Twitch",
            ["auth.cancel"] = "Отмена",
            ["auth.code.initial"] = "Код",
            ["auth.code.enter"] = "Введите код: {0}",
            ["auth.status.waiting"] = "Ожидание подтверждения входа...",
            ["auth.status.codeNotReady"] = "Подождите, пока код будет готов.",
            ["auth.status.openFailed"] = "Не удалось открыть страницу активации в браузере.",
            ["auth.status.success"] = "Вход выполнен успешно.",
            ["auth.error.generic"] = "Произошла ошибка при входе. Попробуйте ещё раз.",
            ["auth.error.noDeviceCode"] = "Twitch не вернул код устройства. Попробуйте ещё раз.",
            ["auth.error.expired"] = "Срок действия кода входа истёк. Закройте окно и попробуйте снова.",
            ["auth.error.denied"] = "Вход был отклонён на Twitch. Попробуйте ещё раз.",
            ["auth.error.failed"] = "Не удалось войти в Twitch. Закройте окно и попробуйте снова.",
            ["auth.error.noToken"] = "Twitch не вернул токен доступа. Попробуйте ещё раз.",
            ["auth.error.noUser"] = "Twitch не вернул данные аккаунта. Попробуйте ещё раз.",

            // Reward history dialog
            ["history.title"] = "История наград",
            ["history.titleWithLogin"] = "История наград - {0}",
            ["history.column.time"] = "Время",
            ["history.column.game"] = "Игра",
            ["history.column.campaign"] = "Кампания",
            ["history.column.item"] = "Предмет",
            ["history.column.source"] = "Источник",
            ["history.column.code"] = "Код",
            ["history.button.close"] = "Закрыть",
            ["history.button.refresh"] = "Обновить",
            ["history.button.exportCsv"] = "Экспорт CSV",
            ["history.button.copyCode"] = "Копировать код",
            ["history.empty"] = "Записей в истории наград пока нет.",
            ["history.count.one"] = "записей: {0}",
            ["history.count.other"] = "записей: {0}",
            ["history.loadFailed"] = "Не удалось загрузить историю наград.",
            ["history.copied"] = "Код награды скопирован в буфер обмена.",
            ["history.copyFailed"] = "Не удалось скопировать код награды в буфер обмена. Попробуйте ещё раз.",
            ["history.export.title"] = "Экспорт истории наград",
            ["history.exported.one"] = "Экспортировано записей: {0}.",
            ["history.exported.other"] = "Экспортировано записей: {0}.",
            ["history.exportFailed"] = "Не удалось экспортировать историю наград. {0}",
        };

        public static string CurrentLanguage { get; private set; } = English;

        public static bool IsRussian => string.Equals(CurrentLanguage, Russian, StringComparison.Ordinal);

        public static void SetLanguage(string? language)
        {
            CurrentLanguage = ResolveLanguage(language);
        }

        /// <summary>
        /// Resolves an explicit UI language ("ru" or "en") or a system mode ("system",
        /// "auto" or empty). System mode uses Russian only when Windows UI language is Russian,
        /// and English for every other system language.
        /// </summary>
        public static string ResolveLanguage(string? language)
        {
            var raw = (language ?? string.Empty).Trim().ToLowerInvariant();
            if (raw is "system" or "auto" or "os" or "")
            {
                try
                {
                    var uiCulture = CultureInfo.InstalledUICulture;
                    if (uiCulture != null && string.Equals(uiCulture.TwoLetterISOLanguageName, "ru", StringComparison.OrdinalIgnoreCase))
                        return Russian;
                    var current = CultureInfo.CurrentUICulture;
                    if (current != null && string.Equals(current.TwoLetterISOLanguageName, "ru", StringComparison.OrdinalIgnoreCase))
                        return Russian;
                }
                catch
                {
                }
                return English;
            }
            return SettingsDraftMapper.NormalizeLanguage(language);
        }

        public static string T(string key, params object[] args)
        {
            if (string.IsNullOrEmpty(key))
            {
                return string.Empty;
            }

            var dictionary = IsRussian ? RussianStrings : EnglishStrings;
            if (!dictionary.TryGetValue(key, out var template))
            {
                if (!EnglishStrings.TryGetValue(key, out template))
                {
                    template = key;
                }
            }

            if (args is null || args.Length == 0)
            {
                return template;
            }

            try
            {
                return string.Format(CultureInfo.CurrentCulture, template, args);
            }
            catch (FormatException)
            {
                return template;
            }
        }

        public static string IdleReason(BotIdleReason reason)
        {
            var key = "idle." + reason;
            var value = T(key);
            return string.Equals(value, key, StringComparison.Ordinal) ? reason.ToString() : value;
        }

        public static string FormatStatusCounts(IEnumerable<BotStatus>? statuses)
        {
            var list = statuses?.ToList() ?? new List<BotStatus>();
            return T(
                "status.counts",
                list.Count(s => s == BotStatus.Watching),
                list.Count(s => s == BotStatus.Seeking),
                list.Count(s => s == BotStatus.Paused),
                list.Count(s => s == BotStatus.Idle),
                list.Count(s => s == BotStatus.Error),
                list.Count(s => s == BotStatus.AuthRequired));
        }

        public static string FormatTrayTooltip(IEnumerable<BotStatus>? statuses)
        {
            var list = statuses?.ToList() ?? new List<BotStatus>();
            var prefix = T("status.tray.prefix");
            if (list.Count == 0)
            {
                return Truncate(prefix + T("status.tray.noAccounts"), UiStatusFormatter.TrayTooltipMaxLength);
            }

            var parts = new List<string>();
            AddTrayPart(parts, list.Count(s => s == BotStatus.Watching), "status.tray.watching");
            AddTrayPart(parts, list.Count(s => s == BotStatus.Seeking), "status.tray.seeking");
            AddTrayPart(parts, list.Count(s => s == BotStatus.Paused), "status.tray.paused");
            AddTrayPart(parts, list.Count(s => s == BotStatus.Idle), "status.tray.idle");
            AddTrayPart(parts, list.Count(s => s == BotStatus.Error), "status.tray.error");
            AddTrayPart(parts, list.Count(s => s == BotStatus.AuthRequired), "status.tray.auth");
            if (parts.Count == 0)
            {
                parts.Add(T("status.tray.allIdle"));
            }

            var full = prefix + string.Join(", ", parts);
            if (full.Length <= UiStatusFormatter.TrayTooltipMaxLength)
            {
                return full;
            }

            var compact = prefix + string.Join(",", parts);
            return Truncate(compact, UiStatusFormatter.TrayTooltipMaxLength);
        }

        public static string FormatAccountLine(
            string? login,
            BotStatus status,
            string? game,
            string? drop,
            string? statusMessage,
            BotIdleReason idleReason,
            string? lastError)
        {
            var name = string.IsNullOrWhiteSpace(login) ? T("status.accountFallback") : Clean(login);
            var message = Clean(statusMessage);
            var error = Clean(lastError);

            string detail;
            switch (status)
            {
                case BotStatus.Watching:
                    var gameText = string.IsNullOrEmpty(Clean(game)) ? T("tab.na") : Clean(game);
                    var dropText = string.IsNullOrEmpty(Clean(drop)) ? T("tab.na") : Clean(drop);
                    detail = T("status.watching", gameText, dropText);
                    break;
                case BotStatus.Seeking:
                    detail = string.IsNullOrEmpty(message) ? T("status.seeking") : T("status.seeking.withMessage", message);
                    break;
                case BotStatus.Paused:
                    detail = string.IsNullOrEmpty(message) ? T("status.paused") : T("status.paused.withMessage", message);
                    break;
                case BotStatus.AuthRequired:
                    detail = string.IsNullOrEmpty(message) ? T("status.authRequired") : T("status.authRequired.withMessage", message);
                    break;
                case BotStatus.Error:
                    var errorText = !string.IsNullOrEmpty(error) ? error : message;
                    detail = string.IsNullOrEmpty(errorText) ? T("status.error") : T("status.error.withMessage", errorText);
                    break;
                default:
                    var reasonText = IdleReason(idleReason);
                    if (!string.IsNullOrEmpty(reasonText))
                    {
                        if (idleReason == BotIdleReason.Error && !string.IsNullOrEmpty(error))
                            detail = T("status.idle.withDetail", error);
                        else
                            detail = T("status.idle.withDetail", reasonText);
                    }
                    else
                    {
                        var idleDetail = !string.IsNullOrEmpty(error) ? error : message;
                        detail = string.IsNullOrEmpty(idleDetail) ? T("status.idle") : T("status.idle.withDetail", idleDetail);
                    }
                    break;
            }

            return T("status.accountLine", name, detail);
        }

        public static string FormatLastError(string? login, string? error)
        {
            if (string.IsNullOrWhiteSpace(error))
            {
                return string.Empty;
            }

            var name = string.IsNullOrWhiteSpace(login) ? T("status.accountFallback") : Clean(login);
            return T("status.lastError", name, Clean(error));
        }

        public static string CampaignCount(int count)
        {
            return T(count == 1 ? "tab.count.campaign.one" : "tab.count.campaign.other", count);
        }

        public static string DropCount(int count)
        {
            return T(count == 1 ? "tab.count.drop.one" : "tab.count.drop.other", count);
        }

        public static string InventoryStatus(string? statusText)
        {
            if (string.IsNullOrWhiteSpace(statusText))
            {
                return string.Empty;
            }

            var text = statusText.Trim();
            if (text.StartsWith("Not connected", StringComparison.Ordinal))
            {
                return T("inventory.status.notConnected") + text["Not connected".Length..];
            }

            if (text.StartsWith("Connected", StringComparison.Ordinal))
            {
                return T("inventory.status.connected") + text["Connected".Length..];
            }

            return text switch
            {
                "Claimed" => T("inventory.status.claimed"),
                "Ready to claim" => T("inventory.status.readyToClaim"),
                "In progress" => T("inventory.status.inProgress"),
                "Campaign in progress" => T("inventory.status.campaignInProgress"),
                _ => text
            };
        }

        public static string ValidationMessage(SettingsValidationError error)
        {
            if (error is null)
            {
                return string.Empty;
            }

            var key = error.Field switch
            {
                "" => "settings.validation.missing",
                SettingsFields.WebhookURL => "settings.validation.webhook",
                SettingsFields.GenericWebhookUrl => "settings.validation.genericWebhook",
                SettingsFields.WaitingSeconds => "settings.validation.waitingSeconds",
                SettingsFields.AttemptToWatch => "settings.validation.attemptToWatch",
                SettingsFields.LogLevel => "settings.validation.logLevel",
                SettingsFields.ScheduleStart => "settings.validation.scheduleStart",
                SettingsFields.ScheduleEnd => "settings.validation.scheduleEnd",
                _ => null
            };

            if (key is null)
            {
                return error.Message;
            }

            var localized = T(key);
            return string.Equals(localized, key, StringComparison.Ordinal) ? error.Message : localized;
        }

        private static void AddTrayPart(List<string> parts, int count, string key)
        {
            if (count > 0)
            {
                parts.Add(T(key, count));
            }
        }

        private static string Clean(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            var builder = new StringBuilder(value.Length);
            var lastWasSpace = false;
            foreach (var ch in value.Trim())
            {
                if (char.IsControl(ch) || char.IsWhiteSpace(ch))
                {
                    if (!lastWasSpace)
                    {
                        builder.Append(' ');
                        lastWasSpace = true;
                    }
                }
                else
                {
                    builder.Append(ch);
                    lastWasSpace = false;
                }
            }

            return builder.ToString().Trim();
        }

        private static string Truncate(string value, int maxLength)
        {
            if (value.Length <= maxLength)
            {
                return value;
            }

            if (maxLength <= 3)
            {
                return value[..maxLength];
            }

            return value[..(maxLength - 3)] + "...";
        }
    }
}
