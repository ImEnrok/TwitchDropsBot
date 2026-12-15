using TwitchDropsBot.Core.Platform.Shared.Services;

namespace TwitchDropsBot.Core.Tests;

public class FarmScheduleTests
{
    [Theory]
    [InlineData("00:00", 0, 0)]
    [InlineData("09:30", 9, 30)]
    [InlineData("23:59", 23, 59)]
    [InlineData(" 8:05 ", 8, 5)]
    [InlineData("08:00", 8, 0)]
    public void TryParseTime_ValidValues_ReturnsTrue(string value, int hour, int minute)
    {
        Assert.True(FarmSchedule.TryParseTime(value, out var time));
        Assert.Equal(new TimeOnly(hour, minute), time);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("abc")]
    [InlineData("24:00")]
    [InlineData("25:00")]
    [InlineData("12:60")]
    [InlineData("12:5")]
    [InlineData("8")]
    [InlineData("08:00:00")]
    public void TryParseTime_InvalidValues_ReturnsFalseWithDefault(string? value)
    {
        Assert.False(FarmSchedule.TryParseTime(value, out var time));
        Assert.Equal(default, time);
    }

    [Theory]
    [InlineData("09:00", true)]
    [InlineData("09:30", true)]
    [InlineData("12:00", true)]
    [InlineData("16:59", true)]
    [InlineData("17:00", false)]
    [InlineData("08:59", false)]
    [InlineData("23:00", false)]
    [InlineData("00:00", false)]
    public void IsWithinWindow_SameDay_RespectsStartInclusiveEndExclusive(string now, bool expected)
    {
        Assert.Equal(expected, FarmSchedule.IsWithinWindow(TimeOnly.Parse(now), "09:00", "17:00"));
    }

    [Theory]
    [InlineData("22:00", true)]
    [InlineData("23:30", true)]
    [InlineData("23:59", true)]
    [InlineData("00:00", true)]
    [InlineData("03:00", true)]
    [InlineData("07:59", true)]
    [InlineData("08:00", false)]
    [InlineData("12:00", false)]
    [InlineData("21:59", false)]
    public void IsWithinWindow_Overnight_HandlesCrossMidnight(string now, bool expected)
    {
        Assert.Equal(expected, FarmSchedule.IsWithinWindow(TimeOnly.Parse(now), "22:00", "08:00"));
    }

    [Theory]
    [InlineData("00:00")]
    [InlineData("03:00")]
    [InlineData("08:00")]
    [InlineData("15:30")]
    [InlineData("23:59")]
    public void IsWithinWindow_StartEqualsEnd_MeansAllDay(string now)
    {
        Assert.True(FarmSchedule.IsWithinWindow(TimeOnly.Parse(now), "08:00", "08:00"));
        Assert.True(FarmSchedule.IsWithinWindow(TimeOnly.Parse(now), "00:00", "00:00"));
    }

    [Theory]
    [InlineData("09:00")]
    [InlineData(" 9:00 ")]
    public void IsWithinWindow_StringStartWithWhitespaceOrSingleDigitHour_IsParsed(string start)
    {
        Assert.True(FarmSchedule.IsWithinWindow(new TimeOnly(10, 0), start, "17:00"));
    }

    [Theory]
    [InlineData("bad", "17:00")]
    [InlineData("09:00", "25:00")]
    [InlineData(null, "17:00")]
    [InlineData("09:00", "")]
    [InlineData("", "")]
    public void IsWithinWindow_InvalidStrings_ReturnsFalse(string? start, string? end)
    {
        Assert.False(FarmSchedule.IsWithinWindow(new TimeOnly(12, 0), start, end));
    }

    [Fact]
    public void TimeUntilWindowEnd_SameDay_ReturnsRemainingTime()
    {
        Assert.Equal(TimeSpan.FromHours(5), FarmSchedule.TimeUntilWindowEnd(new TimeOnly(12, 0), "09:00", "17:00"));
        Assert.Equal(TimeSpan.FromMinutes(1), FarmSchedule.TimeUntilWindowEnd(new TimeOnly(16, 59), "09:00", "17:00"));
        Assert.Null(FarmSchedule.TimeUntilWindowEnd(new TimeOnly(17, 0), "09:00", "17:00"));
        Assert.Null(FarmSchedule.TimeUntilWindowEnd(new TimeOnly(8, 0), "09:00", "17:00"));
    }

    [Fact]
    public void TimeUntilWindowEnd_Overnight_ReturnsTimeUntilMorningEnd()
    {
        Assert.Equal(TimeSpan.FromHours(9), FarmSchedule.TimeUntilWindowEnd(new TimeOnly(23, 0), "22:00", "08:00"));
        Assert.Equal(TimeSpan.FromHours(7), FarmSchedule.TimeUntilWindowEnd(new TimeOnly(1, 0), "22:00", "08:00"));
        Assert.Null(FarmSchedule.TimeUntilWindowEnd(new TimeOnly(8, 0), "22:00", "08:00"));
        Assert.Null(FarmSchedule.TimeUntilWindowEnd(new TimeOnly(12, 0), "22:00", "08:00"));
    }

    [Fact]
    public void TimeUntilWindowEnd_AllDayOrInvalid_ReturnsNull()
    {
        Assert.Null(FarmSchedule.TimeUntilWindowEnd(new TimeOnly(12, 0), "08:00", "08:00"));
        Assert.Null(FarmSchedule.TimeUntilWindowEnd(new TimeOnly(12, 0), "bad", "17:00"));
    }

    [Fact]
    public void TimeUntilWindowStart_Outside_ReturnsTimeUntilNextStart()
    {
        Assert.Equal(TimeSpan.FromHours(2), FarmSchedule.TimeUntilWindowStart(new TimeOnly(7, 0), "09:00", "17:00"));
        Assert.Equal(TimeSpan.FromHours(15), FarmSchedule.TimeUntilWindowStart(new TimeOnly(18, 0), "09:00", "17:00"));
        Assert.Null(FarmSchedule.TimeUntilWindowStart(new TimeOnly(12, 0), "09:00", "17:00"));
    }

    [Fact]
    public void TimeUntilWindowStart_Overnight_ReturnsTimeUntilEveningStart()
    {
        Assert.Equal(TimeSpan.FromHours(10), FarmSchedule.TimeUntilWindowStart(new TimeOnly(12, 0), "22:00", "08:00"));
        Assert.Equal(TimeSpan.FromHours(14), FarmSchedule.TimeUntilWindowStart(new TimeOnly(8, 0), "22:00", "08:00"));
        Assert.Null(FarmSchedule.TimeUntilWindowStart(new TimeOnly(23, 0), "22:00", "08:00"));
        Assert.Null(FarmSchedule.TimeUntilWindowStart(new TimeOnly(1, 0), "22:00", "08:00"));
    }

    [Fact]
    public void TimeUntilWindowStart_AllDayOrInvalid_ReturnsNull()
    {
        Assert.Null(FarmSchedule.TimeUntilWindowStart(new TimeOnly(12, 0), "08:00", "08:00"));
        Assert.Null(FarmSchedule.TimeUntilWindowStart(new TimeOnly(12, 0), "09:00", "bad"));
    }

    [Fact]
    public void GetPauseReason_ManualPause_TakesPriority()
    {
        Assert.Equal("Paused", FarmSchedule.GetPauseReason(new TimeOnly(12, 0), true, "09:00", "17:00", manuallyPaused: true));
        Assert.Equal("Paused", FarmSchedule.GetPauseReason(new TimeOnly(20, 0), true, "09:00", "17:00", manuallyPaused: true));
        Assert.Equal("Paused", FarmSchedule.GetPauseReason(new TimeOnly(12, 0), false, "bad", "bad", manuallyPaused: true));
    }

    [Fact]
    public void GetPauseReason_ScheduleDisabled_ReturnsNull()
    {
        Assert.Null(FarmSchedule.GetPauseReason(new TimeOnly(20, 0), false, "09:00", "17:00"));
    }

    [Fact]
    public void GetPauseReason_ScheduleEnabled_ReturnsReasonOnlyOutsideWindow()
    {
        Assert.Null(FarmSchedule.GetPauseReason(new TimeOnly(12, 0), true, "09:00", "17:00"));
        Assert.Equal("Outside farming window",
            FarmSchedule.GetPauseReason(new TimeOnly(20, 0), true, "09:00", "17:00"));
        Assert.Null(FarmSchedule.GetPauseReason(new TimeOnly(1, 0), true, "22:00", "08:00"));
        Assert.Equal("Outside farming window",
            FarmSchedule.GetPauseReason(new TimeOnly(12, 0), true, "22:00", "08:00"));
    }

    [Fact]
    public void GetPauseReason_InvalidSchedule_IsTreatedAsDisabled()
    {
        Assert.Null(FarmSchedule.GetPauseReason(new TimeOnly(12, 0), true, "bad", "17:00"));
        Assert.Null(FarmSchedule.GetPauseReason(new TimeOnly(12, 0), true, null, null));
    }
}
