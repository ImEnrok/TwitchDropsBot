using System.Text;

namespace TwitchDropsBot.Core.Platform.Shared.Bots;

public static class UiStatusFormatter
{
    public const int TrayTooltipMaxLength = 63;
    public const string TrayPrefix = "TDropBot: ";

    public static string FormatTrayTooltip(IEnumerable<BotStatus>? statuses)
    {
        var list = statuses?.ToList() ?? new List<BotStatus>();
        if (list.Count == 0)
            return Truncate(TrayPrefix + "no accounts", TrayTooltipMaxLength);

        var watching = list.Count(s => s == BotStatus.Watching);
        var seeking = list.Count(s => s == BotStatus.Seeking);
        var paused = list.Count(s => s == BotStatus.Paused);
        var idle = list.Count(s => s == BotStatus.Idle);
        var error = list.Count(s => s == BotStatus.Error);
        var auth = list.Count(s => s == BotStatus.AuthRequired);

        var parts = new List<string>();
        if (watching > 0) parts.Add($"{watching} watching");
        if (seeking > 0) parts.Add($"{seeking} seeking");
        if (paused > 0) parts.Add($"{paused} paused");
        if (idle > 0) parts.Add($"{idle} idle");
        if (error > 0) parts.Add($"{error} err");
        if (auth > 0) parts.Add($"{auth} auth");
        if (parts.Count == 0)
            parts.Add("idle");

        var full = TrayPrefix + string.Join(", ", parts);
        if (full.Length <= TrayTooltipMaxLength)
            return full;

        var compact = TrayPrefix + string.Join(",", parts);
        return Truncate(compact, TrayTooltipMaxLength);
    }

    public static string FormatCounts(IEnumerable<BotStatus>? statuses)
    {
        var list = statuses?.ToList() ?? new List<BotStatus>();
        var watching = list.Count(s => s == BotStatus.Watching);
        var seeking = list.Count(s => s == BotStatus.Seeking);
        var paused = list.Count(s => s == BotStatus.Paused);
        var idle = list.Count(s => s == BotStatus.Idle);
        var error = list.Count(s => s == BotStatus.Error);
        var auth = list.Count(s => s == BotStatus.AuthRequired);
        return $"Watching: {watching} | Seeking: {seeking} | Paused: {paused} | Idle: {idle} | Error: {error} | Auth: {auth}";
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
        var name = string.IsNullOrWhiteSpace(login) ? "account" : Clean(login);
        var message = Clean(statusMessage);
        var error = Clean(lastError);

        string detail;
        switch (status)
        {
            case BotStatus.Watching:
                var gameText = string.IsNullOrEmpty(Clean(game)) ? "N/A" : Clean(game);
                var dropText = string.IsNullOrEmpty(Clean(drop)) ? "N/A" : Clean(drop);
                detail = $"Watching: {gameText} / {dropText}";
                break;
            case BotStatus.Seeking:
                detail = string.IsNullOrEmpty(message) ? "Seeking" : $"Seeking: {message}";
                break;
            case BotStatus.Paused:
                detail = string.IsNullOrEmpty(message) ? "Paused" : $"Paused: {message}";
                break;
            case BotStatus.AuthRequired:
                detail = string.IsNullOrEmpty(message) ? "Auth required" : $"Auth required: {message}";
                break;
            case BotStatus.Error:
                var errorText = !string.IsNullOrEmpty(error) ? error : message;
                detail = string.IsNullOrEmpty(errorText) ? "Error" : $"Error: {errorText}";
                break;
            default:
                var reasonText = BotIdleReasonText.Describe(idleReason);
                if (!string.IsNullOrEmpty(reasonText))
                {
                    if (idleReason == BotIdleReason.Error && !string.IsNullOrEmpty(error))
                        detail = $"Idle: {error}";
                    else
                        detail = $"Idle: {reasonText}";
                }
                else
                {
                    var idleDetail = !string.IsNullOrEmpty(error) ? error : message;
                    detail = string.IsNullOrEmpty(idleDetail) ? "Idle" : $"Idle: {idleDetail}";
                }
                break;
        }

        return $"{name} - {detail}";
    }

    public static string FormatLastError(string? login, string? error)
    {
        if (string.IsNullOrWhiteSpace(error))
            return string.Empty;

        var name = string.IsNullOrWhiteSpace(login) ? "account" : Clean(login);
        return $"Last error ({name}): {Clean(error)}";
    }

    private static string Clean(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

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
            return value;
        if (maxLength <= 3)
            return value[..maxLength];
        return value[..(maxLength - 3)] + "...";
    }
}
