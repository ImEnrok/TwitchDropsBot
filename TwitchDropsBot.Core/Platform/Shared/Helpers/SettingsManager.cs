using System.Text;
using System.Text.Json;
using TwitchDropsBot.Core.Platform.Shared.Settings;

public class SettingsManager
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private readonly string _filePath;
    private readonly object _lock = new();

    public SettingsManager(string filePath)
    {
        _filePath = filePath;

        var dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            Directory.CreateDirectory(dir);

        if (!File.Exists(_filePath))
            Save(new BotSettings());
    }

    private string BackupPath => _filePath + ".bak";

    public BotSettings Read()
    {
        lock (_lock)
        {
            if (!File.Exists(_filePath))
                return new BotSettings();

            if (TryReadFile(_filePath, out var settings, out _) && settings != null)
                return settings;

            if (TryReadFile(BackupPath, out var backupSettings, out var backupJson) && backupSettings != null)
            {
                try
                {
                    WriteAtomically(_filePath, backupJson!, createBackup: false);
                }
                catch
                {
                    // Restoring the main file is best effort; still return the valid backup settings.
                }

                return backupSettings;
            }

            return new BotSettings();
        }
    }

    public void Save(BotSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        lock (_lock)
        {
            var json = JsonSerializer.Serialize(settings, JsonOptions);
            WriteAtomically(_filePath, json, createBackup: true);
        }
    }

    /// <summary>
    /// Atomically reads, mutates and saves the settings under the manager lock so concurrent account changes do not race.
    /// </summary>
    public BotSettings Update(Action<BotSettings> mutate)
    {
        ArgumentNullException.ThrowIfNull(mutate);

        lock (_lock)
        {
            var settings = Read();
            mutate(settings);
            Save(settings);
            return settings;
        }
    }

    private static bool TryReadFile(string path, out BotSettings? settings, out string? json)
    {
        settings = null;
        json = null;

        try
        {
            if (!File.Exists(path))
                return false;

            var content = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(content))
                return false;

            var parsed = JsonSerializer.Deserialize<BotSettings>(content, JsonOptions);
            if (parsed == null)
                return false;

            settings = parsed;
            json = content;
            return true;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return false;
        }
    }

    private static void WriteAtomically(string targetPath, string content, bool createBackup)
    {
        var directory = Path.GetDirectoryName(targetPath);
        if (string.IsNullOrEmpty(directory))
            directory = Directory.GetCurrentDirectory();
        Directory.CreateDirectory(directory);

        var backupPath = targetPath + ".bak";
        var tempPath = Path.Combine(
            directory,
            "." + Path.GetFileName(targetPath) + "." + Guid.NewGuid().ToString("N") + ".tmp");

        try
        {
            var bytes = Utf8NoBom.GetBytes(content);
            using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(flushToDisk: true);
            }

            if (File.Exists(targetPath))
            {
                try
                {
                    File.Replace(tempPath, targetPath, createBackup ? backupPath : null, ignoreMetadataErrors: true);
                }
                catch (Exception ex) when (ex is IOException or PlatformNotSupportedException or UnauthorizedAccessException)
                {
                    if (createBackup)
                    {
                        try
                        {
                            File.Copy(targetPath, backupPath, overwrite: true);
                        }
                        catch (Exception copyEx) when (copyEx is IOException or UnauthorizedAccessException)
                        {
                            // Backup is best effort when atomic replace is not supported.
                        }
                    }

                    File.Move(tempPath, targetPath, overwrite: true);
                }
            }
            else
            {
                File.Move(tempPath, targetPath, overwrite: true);
            }
        }
        finally
        {
            try
            {
                if (File.Exists(tempPath))
                    File.Delete(tempPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Best effort temp cleanup.
            }
        }
    }
}
