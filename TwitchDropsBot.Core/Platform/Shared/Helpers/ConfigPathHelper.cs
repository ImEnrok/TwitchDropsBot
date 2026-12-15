namespace TwitchDropsBot.Core.Platform.Shared.Helpers;

public static class ConfigPathHelper
{
    public const string ConfigDirectoryEnvVar = "CONFIG_DIR";
    public const string LogsDirectoryEnvVar = "LOGS_DIR";
    public const string InsideDockerEnvVar = "INSIDE_DOCKER";

    public static string GetConfigDirectory()
    {
        var directory = ResolveConfigDirectory(
            Environment.GetEnvironmentVariable(ConfigDirectoryEnvVar),
            Environment.GetEnvironmentVariable(InsideDockerEnvVar),
            AppContext.BaseDirectory);

        Directory.CreateDirectory(directory);
        return directory;
    }

    public static string ResolveConfigDirectory(string? configDirOverride, string? insideDockerValue, string baseDirectory)
    {
        if (!string.IsNullOrWhiteSpace(configDirOverride))
            return configDirOverride.Trim();

        var isInsideDocker = string.Equals(insideDockerValue?.Trim(), "true", StringComparison.OrdinalIgnoreCase);
        return isInsideDocker
            ? Path.Combine(baseDirectory, "Configuration")
            : baseDirectory;
    }

    public static string GetConfigFilePath(string fileName)
    {
        var directory = GetConfigDirectory();
        var path = Path.Combine(directory, fileName);
        
        if (!File.Exists(path))
        {
            File.WriteAllText(path, "{}");
        }

        return path;
    }

    public static string GetUiStateFilePath()
    {
        var directory = GetConfigDirectory();
        return Path.Combine(directory, "ui-state.json");
    }

    public static string GetLogsDirectory()
    {
        var directory = ResolveLogsDirectory(
            Environment.GetEnvironmentVariable(LogsDirectoryEnvVar),
            AppContext.BaseDirectory);

        Directory.CreateDirectory(directory);
        return directory;
    }

    public static string ResolveLogsDirectory(string? logsDirOverride, string baseDirectory)
    {
        if (!string.IsNullOrWhiteSpace(logsDirOverride))
            return logsDirOverride.Trim();

        return Path.Combine(baseDirectory, "logs");
    }
}