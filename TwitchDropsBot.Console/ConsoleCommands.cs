using System.Text.Json;
using TwitchDropsBot.Core.Platform.Shared.Settings;

namespace TwitchDropsBot.Console;

public static class ConsoleCommands
{
    public static int ListAccounts(string configFilePath)
    {
        var settings = new SettingsManager(configFilePath).Read();

        foreach (var user in settings.TwitchSettings.TwitchUsers)
            WriteAccount("twitch", user.Login, user.Id, user.Enabled);

        foreach (var user in settings.KickSettings.KickUsers)
            WriteAccount("kick", user.Login, user.Id, user.Enabled);

        return 0;
    }

    public static int RunDoctor(string configFilePath, string logDirectory)
    {
        var ok = true;
        System.Console.WriteLine("TwitchDropsBot doctor");

        BotSettings? settings = null;
        try
        {
            if (!File.Exists(configFilePath))
                throw new FileNotFoundException("config.json not found.", configFilePath);

            var json = File.ReadAllText(configFilePath);
            using var document = JsonDocument.Parse(json);
            settings = JsonSerializer.Deserialize<BotSettings>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });

            if (settings is null)
                throw new JsonException("Configuration is empty.");

            var accounts = AccountDeduplicator.Flatten(settings);
            System.Console.WriteLine($"[OK] Config readable: {configFilePath} ({accounts.Count} account(s))");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException or ArgumentException)
        {
            ok = false;
            System.Console.WriteLine($"[FAIL] Config not readable: {configFilePath} ({ex.Message})");
            if (File.Exists(configFilePath + ".bak"))
                System.Console.WriteLine("       A backup exists at config.json.bak and can be restored automatically on startup.");
        }

        if (settings is not null)
        {
            var accounts = AccountDeduplicator.Flatten(settings);
            var duplicates = AccountDeduplicator.FindDuplicates(accounts);
            if (duplicates.Count == 0)
            {
                System.Console.WriteLine("[OK] No duplicate accounts");
            }
            else
            {
                ok = false;
                foreach (var duplicate in duplicates)
                    System.Console.WriteLine($"[FAIL] {duplicate}");
            }

            if (!accounts.Any(account => account.Enabled))
                System.Console.WriteLine("[WARN] No enabled accounts configured");
        }

        try
        {
            Directory.CreateDirectory(logDirectory);
            var probePath = Path.Combine(logDirectory, $".doctor-{Guid.NewGuid():N}.tmp");
            File.WriteAllText(probePath, "ok");
            File.Delete(probePath);
            System.Console.WriteLine($"[OK] Logs directory writable: {logDirectory}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            ok = false;
            System.Console.WriteLine($"[FAIL] Logs directory not writable: {logDirectory} ({ex.Message})");
        }

        System.Console.WriteLine(ok ? "Result: OK" : "Result: FAILED");
        return ok ? 0 : 1;
    }

    private static void WriteAccount(string platform, string? login, string? id, bool enabled)
    {
        var safeLogin = SanitizeColumn(login);
        var safeId = SanitizeColumn(id);
        System.Console.WriteLine($"{platform}\t{safeLogin}\t{safeId}\t{(enabled ? "enabled" : "disabled")}");
    }

    private static string SanitizeColumn(string? value)
    {
        return (value ?? string.Empty).Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
    }
}
