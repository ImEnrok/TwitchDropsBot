namespace TwitchDropsBot.Console;

public sealed class ConsoleOptions
{
    public const string Usage =
        "Usage: TwitchDropsBot.Console [options]\n" +
        "  --add-account              Add one or more accounts (interactive unless --platform is given)\n" +
        "  --platform <twitch|kick>   Platform for --add-account (one-shot, no prompts or loops)\n" +
        "  --list-accounts            Print configured accounts (platform, login, id, enabled) and exit\n" +
        "  --status-json <path>       Write account status JSON atomically every 15s and on change\n" +
        "  --doctor                   Run configuration and log directory diagnostics, then exit\n" +
        "  --help                     Show this help";

    public bool ListAccounts { get; init; }
    public bool Doctor { get; init; }
    public bool AddAccount { get; init; }
    public bool ShowHelp { get; init; }
    public string? Platform { get; init; }
    public string? StatusJsonPath { get; init; }

    public static ConsoleOptions Parse(string[] args)
    {
        var listAccounts = false;
        var doctor = false;
        var addAccount = false;
        var showHelp = false;
        string? platform = null;
        string? statusJsonPath = null;

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (string.IsNullOrWhiteSpace(arg))
                continue;

            switch (arg.Trim().ToLowerInvariant())
            {
                case "--list-accounts":
                    listAccounts = true;
                    break;
                case "--doctor":
                    doctor = true;
                    break;
                case "--add-account":
                    addAccount = true;
                    break;
                case "--help":
                case "-h":
                case "/?":
                    showHelp = true;
                    break;
                case "--platform":
                    platform = NormalizePlatform(ReadValue(args, ref i, "--platform"));
                    break;
                case "--status-json":
                    statusJsonPath = ReadValue(args, ref i, "--status-json");
                    break;
                default:
                    if (arg.StartsWith("--platform=", StringComparison.OrdinalIgnoreCase))
                    {
                        platform = NormalizePlatform(arg["--platform=".Length..]);
                    }
                    else if (arg.StartsWith("--status-json=", StringComparison.OrdinalIgnoreCase))
                    {
                        statusJsonPath = arg["--status-json=".Length..];
                    }
                    break;
            }
        }

        if (statusJsonPath is not null && string.IsNullOrWhiteSpace(statusJsonPath))
            throw new ArgumentException("--status-json requires a non-empty file path.");

        return new ConsoleOptions
        {
            ListAccounts = listAccounts,
            Doctor = doctor,
            AddAccount = addAccount,
            ShowHelp = showHelp,
            Platform = platform,
            StatusJsonPath = statusJsonPath?.Trim()
        };
    }

    private static string ReadValue(string[] args, ref int index, string option)
    {
        if (index + 1 >= args.Length)
            throw new ArgumentException($"{option} requires a value.");

        index++;
        return args[index];
    }

    private static string NormalizePlatform(string? value)
    {
        var normalized = value?.Trim().ToLowerInvariant();
        if (normalized is not ("twitch" or "kick"))
            throw new ArgumentException($"Unsupported platform '{value}'. Use 'twitch' or 'kick'.");

        return normalized;
    }
}
