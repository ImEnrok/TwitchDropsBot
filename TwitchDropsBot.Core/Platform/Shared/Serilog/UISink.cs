using Serilog.Core;
using Serilog.Events;

namespace TwitchDropsBot.Core.Platform.Shared.Serilog;

public class UISink : ILogEventSink
{
    public event Action<string, LogEventLevel> OnLogReceived;

    public void Emit(LogEvent logEvent)
    {
        if (logEvent is null)
        {
            return;
        }

        var message = logEvent.RenderMessage();
        var handlers = OnLogReceived;
        if (handlers is null)
        {
            return;
        }

        foreach (var subscriber in handlers.GetInvocationList())
        {
            try
            {
                ((Action<string, LogEventLevel>)subscriber)(message, logEvent.Level);
            }
            catch
            {
                // A broken UI subscriber must not break logging or other subscribers.
            }
        }
    }
}