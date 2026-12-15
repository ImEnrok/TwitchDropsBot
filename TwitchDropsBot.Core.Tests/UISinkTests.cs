using Serilog;
using Serilog.Events;
using Serilog.Parsing;
using TwitchDropsBot.Core.Platform.Shared.Serilog;

namespace TwitchDropsBot.Core.Tests;

public class UISinkTests
{
    private static LogEvent CreateLogEvent(LogEventLevel level = LogEventLevel.Information)
    {
        var template = new MessageTemplateParser().Parse("hello {Name}");
        var properties = new[]
        {
            new LogEventProperty("Name", new ScalarValue("world"))
        };

        return new LogEvent(DateTimeOffset.UtcNow, level, null, template, properties);
    }

    [Fact]
    public void Emit_IsolatesThrowingSubscriber_AndInvokesRemainingSubscribers()
    {
        var sink = new UISink();
        var received = new List<(string Message, LogEventLevel Level)>();

        sink.OnLogReceived += (_, _) => throw new InvalidOperationException("broken handler");
        sink.OnLogReceived += (message, level) => received.Add((message, level));

        var logEvent = CreateLogEvent(LogEventLevel.Warning);
        sink.Emit(logEvent);

        var item = Assert.Single(received);
        Assert.Equal("hello \"world\"", item.Message);
        Assert.Equal(LogEventLevel.Warning, item.Level);
    }

    [Fact]
    public void Emit_DoesNotThrow_WhenAllSubscribersThrow()
    {
        var sink = new UISink();
        sink.OnLogReceived += (_, _) => throw new InvalidOperationException("first");
        sink.OnLogReceived += (_, _) => throw new ArgumentException("second");

        var exception = Record.Exception(() => sink.Emit(CreateLogEvent()));

        Assert.Null(exception);
    }
}
