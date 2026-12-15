using TwitchDropsBot.Core.Platform.Shared.Bots;

namespace TwitchDropsBot.Core.Tests;

public class UiStatusFormatterTests
{
    [Fact]
    public void TrayTooltip_Empty_ReportsNoAccounts()
    {
        var text = UiStatusFormatter.FormatTrayTooltip(Array.Empty<BotStatus>());

        Assert.Equal("TDropBot: no accounts", text);
        Assert.True(text.Length <= UiStatusFormatter.TrayTooltipMaxLength);
    }

    [Fact]
    public void TrayTooltip_CountsWatchingIdleError()
    {
        var text = UiStatusFormatter.FormatTrayTooltip(new[]
        {
            BotStatus.Watching,
            BotStatus.Watching,
            BotStatus.Idle,
            BotStatus.Error
        });

        Assert.Equal("TDropBot: 2 watching, 1 idle, 1 err", text);
    }

    [Fact]
    public void TrayTooltip_AllCategoriesInOrder()
    {
        var text = UiStatusFormatter.FormatTrayTooltip(new[]
        {
            BotStatus.AuthRequired,
            BotStatus.Error,
            BotStatus.Idle,
            BotStatus.Paused,
            BotStatus.Seeking,
            BotStatus.Watching
        });

        Assert.Equal("TDropBot: 1 watching,1 seeking,1 paused,1 idle,1 err,1 auth", text);
        Assert.True(text.Length <= UiStatusFormatter.TrayTooltipMaxLength);
    }

    [Fact]
    public void TrayTooltip_NeverExceedsMaxLength()
    {
        var statuses = new List<BotStatus>();
        for (var i = 0; i < 100000; i++)
        {
            statuses.Add(BotStatus.Watching);
            statuses.Add(BotStatus.Seeking);
            statuses.Add(BotStatus.Paused);
            statuses.Add(BotStatus.Idle);
            statuses.Add(BotStatus.Error);
            statuses.Add(BotStatus.AuthRequired);
        }

        var text = UiStatusFormatter.FormatTrayTooltip(statuses);

        Assert.True(text.Length <= UiStatusFormatter.TrayTooltipMaxLength, $"Length was {text.Length}: {text}");
        Assert.StartsWith("TDropBot:", text);
    }

    [Fact]
    public void Counts_FormatsAllCategories()
    {
        var text = UiStatusFormatter.FormatCounts(new[]
        {
            BotStatus.Watching,
            BotStatus.Watching,
            BotStatus.Seeking,
            BotStatus.Paused,
            BotStatus.Paused,
            BotStatus.Paused,
            BotStatus.Idle,
            BotStatus.Error,
            BotStatus.AuthRequired
        });

        Assert.Equal("Watching: 2 | Seeking: 1 | Paused: 3 | Idle: 1 | Error: 1 | Auth: 1", text);
    }

    [Fact]
    public void Counts_Empty_ShowsZeros()
    {
        Assert.Equal(
            "Watching: 0 | Seeking: 0 | Paused: 0 | Idle: 0 | Error: 0 | Auth: 0",
            UiStatusFormatter.FormatCounts(Array.Empty<BotStatus>()));
    }

    [Fact]
    public void AccountLine_Watching_ShowsGameAndDrop()
    {
        var line = UiStatusFormatter.FormatAccountLine(
            "alice",
            BotStatus.Watching,
            "Game",
            "Drop",
            null,
            BotIdleReason.None,
            null);

        Assert.Equal("alice - Watching: Game / Drop", line);
    }

    [Fact]
    public void AccountLine_Watching_MissingGameAndDrop_UseNA()
    {
        var line = UiStatusFormatter.FormatAccountLine(
            "alice",
            BotStatus.Watching,
            null,
            " ",
            null,
            BotIdleReason.None,
            null);

        Assert.Equal("alice - Watching: N/A / N/A", line);
    }

    [Fact]
    public void AccountLine_Idle_UsesReasonText()
    {
        var line = UiStatusFormatter.FormatAccountLine(
            "alice",
            BotStatus.Idle,
            null,
            null,
            null,
            BotIdleReason.NothingToWatch,
            null);

        Assert.Equal("alice - Idle: Nothing to watch", line);
    }

    [Fact]
    public void AccountLine_IdleErrorReason_UsesLastError()
    {
        var line = UiStatusFormatter.FormatAccountLine(
            "alice",
            BotStatus.Idle,
            null,
            null,
            "status message",
            BotIdleReason.Error,
            "boom");

        Assert.Equal("alice - Idle: boom", line);
    }

    [Fact]
    public void AccountLine_IdleWithoutReason_UsesMessageOrDetail()
    {
        Assert.Equal(
            "alice - Idle: waiting",
            UiStatusFormatter.FormatAccountLine("alice", BotStatus.Idle, null, null, "waiting", BotIdleReason.None, null));
        Assert.Equal(
            "alice - Idle",
            UiStatusFormatter.FormatAccountLine("alice", BotStatus.Idle, null, null, null, BotIdleReason.None, null));
    }

    [Fact]
    public void AccountLine_SeekingPausedAuth_ShowMessageWhenPresent()
    {
        Assert.Equal(
            "alice - Seeking: checking campaign",
            UiStatusFormatter.FormatAccountLine("alice", BotStatus.Seeking, null, null, "checking campaign", BotIdleReason.None, null));
        Assert.Equal(
            "alice - Seeking",
            UiStatusFormatter.FormatAccountLine("alice", BotStatus.Seeking, null, null, null, BotIdleReason.None, null));
        Assert.Equal(
            "alice - Paused: Paused by user",
            UiStatusFormatter.FormatAccountLine("alice", BotStatus.Paused, null, null, "Paused by user", BotIdleReason.Paused, null));
        Assert.Equal(
            "alice - Paused",
            UiStatusFormatter.FormatAccountLine("alice", BotStatus.Paused, null, null, null, BotIdleReason.Paused, null));
        Assert.Equal(
            "alice - Auth required: token expired",
            UiStatusFormatter.FormatAccountLine("alice", BotStatus.AuthRequired, null, null, "token expired", BotIdleReason.AuthRequired, null));
        Assert.Equal(
            "alice - Auth required",
            UiStatusFormatter.FormatAccountLine("alice", BotStatus.AuthRequired, null, null, null, BotIdleReason.AuthRequired, null));
    }

    [Fact]
    public void AccountLine_Error_UsesLastErrorThenMessageThenPlain()
    {
        Assert.Equal(
            "alice - Error: timeout",
            UiStatusFormatter.FormatAccountLine("alice", BotStatus.Error, null, null, "msg", BotIdleReason.Error, "timeout"));
        Assert.Equal(
            "alice - Error: msg",
            UiStatusFormatter.FormatAccountLine("alice", BotStatus.Error, null, null, "msg", BotIdleReason.Error, null));
        Assert.Equal(
            "alice - Error",
            UiStatusFormatter.FormatAccountLine("alice", BotStatus.Error, null, null, null, BotIdleReason.Error, null));
    }

    [Fact]
    public void AccountLine_SanitizesNewlinesAndWhitespace()
    {
        var line = UiStatusFormatter.FormatAccountLine(
            "alice",
            BotStatus.Seeking,
            null,
            null,
            "line1\r\nline2\tline3",
            BotIdleReason.None,
            null);

        Assert.Equal("alice - Seeking: line1 line2 line3", line);
    }

    [Fact]
    public void AccountLine_BlankLogin_FallsBackToAccount()
    {
        var line = UiStatusFormatter.FormatAccountLine(
            " ",
            BotStatus.Paused,
            null,
            null,
            null,
            BotIdleReason.Paused,
            null);

        Assert.Equal("account - Paused", line);
    }

    [Fact]
    public void FormatLastError_FormatsAndSanitizes()
    {
        Assert.Equal("Last error (alice): boom", UiStatusFormatter.FormatLastError("alice", "boom"));
        Assert.Equal("Last error (alice): line1 line2", UiStatusFormatter.FormatLastError("alice", "line1\r\nline2"));
        Assert.Equal("", UiStatusFormatter.FormatLastError("alice", null));
        Assert.Equal("", UiStatusFormatter.FormatLastError("alice", "   "));
    }
}
