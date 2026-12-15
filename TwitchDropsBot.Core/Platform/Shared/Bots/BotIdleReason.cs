using TwitchDropsBot.Core.Platform.Shared.Services;

namespace TwitchDropsBot.Core.Platform.Shared.Bots;

public enum BotIdleReason
{
    None,
    CycleFinished,
    NothingToWatch,
    StreamOffline,
    DropSessionChanged,
    Switching,
    Error,
    AuthRequired,
    Paused,
    OutsideSchedule,
    NoLiveChannel,
    NotEnoughTime,
    InvalidToken
}

public static class BotIdleReasonText
{
    public static string Describe(BotIdleReason reason) => reason switch
    {
        BotIdleReason.None => string.Empty,
        BotIdleReason.CycleFinished => "Cycle finished",
        BotIdleReason.NothingToWatch => "Nothing to watch",
        BotIdleReason.StreamOffline => "Stream offline",
        BotIdleReason.DropSessionChanged => "Drop session changed",
        BotIdleReason.Switching => "Switching",
        BotIdleReason.Error => "Error",
        BotIdleReason.AuthRequired => "Auth required",
        BotIdleReason.Paused => "Paused",
        BotIdleReason.OutsideSchedule => "Outside schedule",
        BotIdleReason.NoLiveChannel => "No live channel",
        BotIdleReason.NotEnoughTime => "Not enough time",
        BotIdleReason.InvalidToken => "Invalid token",
        _ => reason.ToString()
    };

    public static BotIdleReason FromPauseReason(string? pauseReason)
    {
        return string.Equals(pauseReason, FarmSchedule.OutsideWindowReason, StringComparison.OrdinalIgnoreCase)
            ? BotIdleReason.OutsideSchedule
            : BotIdleReason.Paused;
    }
}
