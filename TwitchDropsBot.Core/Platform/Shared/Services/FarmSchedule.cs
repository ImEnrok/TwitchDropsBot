using System.Globalization;

namespace TwitchDropsBot.Core.Platform.Shared.Services;

/// <summary>
/// Pure helpers for the optional daily farming window.
/// The start bound is inclusive and the end bound is exclusive. A window whose start is after
/// its end wraps over midnight (for example 22:00-08:00), and start == end means all day.
/// Invalid time strings disable the schedule.
/// </summary>
public static class FarmSchedule
{
    public const string PausedReason = "Paused";
    public const string OutsideWindowReason = "Outside farming window";

    private static readonly string[] TimeFormats = { "HH:mm", "H:mm" };

    public static bool TryParseTime(string? value, out TimeOnly time)
    {
        time = default;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        return TimeOnly.TryParseExact(
            value.Trim(),
            TimeFormats,
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out time);
    }

    public static bool IsWithinWindow(TimeOnly now, string? start, string? end)
    {
        if (!TryParseWindow(start, end, out var startTime, out var endTime))
        {
            return false;
        }

        return IsWithinWindow(now, startTime, endTime);
    }

    public static bool IsWithinWindow(TimeOnly now, TimeOnly start, TimeOnly end)
    {
        if (start == end)
        {
            return true;
        }

        if (start < end)
        {
            return now >= start && now < end;
        }

        return now >= start || now < end;
    }

    public static TimeSpan? TimeUntilWindowEnd(TimeOnly now, string? start, string? end)
    {
        if (!TryParseWindow(start, end, out var startTime, out var endTime))
        {
            return null;
        }

        if (startTime == endTime || !IsWithinWindow(now, startTime, endTime))
        {
            return null;
        }

        var nowOffset = now.ToTimeSpan();
        var startOffset = startTime.ToTimeSpan();
        var endOffset = endTime.ToTimeSpan();

        if (startTime < endTime)
        {
            return endOffset - nowOffset;
        }

        return now >= startTime
            ? TimeSpan.FromDays(1) - nowOffset + endOffset
            : endOffset - nowOffset;
    }

    public static TimeSpan? TimeUntilWindowStart(TimeOnly now, string? start, string? end)
    {
        if (!TryParseWindow(start, end, out var startTime, out var endTime))
        {
            return null;
        }

        if (startTime == endTime || IsWithinWindow(now, startTime, endTime))
        {
            return null;
        }

        var nowOffset = now.ToTimeSpan();
        var startOffset = startTime.ToTimeSpan();

        if (startTime < endTime && now >= endTime)
        {
            return TimeSpan.FromDays(1) - nowOffset + startOffset;
        }

        return startOffset - nowOffset;
    }

    public static string? GetPauseReason(TimeOnly now, bool scheduleEnabled, string? start, string? end,
        bool manuallyPaused = false)
    {
        if (manuallyPaused)
        {
            return PausedReason;
        }

        if (!scheduleEnabled || !TryParseWindow(start, end, out var startTime, out var endTime))
        {
            return null;
        }

        return IsWithinWindow(now, startTime, endTime) ? null : OutsideWindowReason;
    }

    private static bool TryParseWindow(string? start, string? end, out TimeOnly startTime, out TimeOnly endTime)
    {
        endTime = default;
        return TryParseTime(start, out startTime) && TryParseTime(end, out endTime);
    }
}
