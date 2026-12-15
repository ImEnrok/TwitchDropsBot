namespace TwitchDropsBot.Core.Platform.Shared.Settings;

public sealed record LaunchArguments(bool StartMinimized)
{
    public const string MinimizedFlag = "--minimized";

    public static LaunchArguments Parse(IEnumerable<string>? args)
    {
        var startMinimized = args?.Any(arg =>
            string.Equals(arg?.Trim(), MinimizedFlag, StringComparison.OrdinalIgnoreCase)) == true;
        return new LaunchArguments(startMinimized);
    }
}

public static class StartupRegistration
{
    public const string RegistryValueName = "TwitchDropsBot";

    public static string BuildCommand(string executablePath)
    {
        if (string.IsNullOrWhiteSpace(executablePath))
            throw new ArgumentException("Executable path is required.", nameof(executablePath));

        var path = executablePath.Trim();
        if (path.Length >= 2 && path[0] == '"' && path[^1] == '"')
            path = path[1..^1];

        return $"\"{path}\" {LaunchArguments.MinimizedFlag}";
    }
}
