using System.ComponentModel;
using System.Text;
using Microsoft.Extensions.Logging;

namespace TwitchDropsBot.Core.Platform.Shared.Bots;

/// <summary>
/// Writes a file atomically by flushing a hidden temp file in the target directory and moving it over the target.
/// </summary>
public static class StatusSnapshotFile
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    public static void WriteAtomic(string path, string content)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("Status path is required.", nameof(path));

        var fullPath = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(fullPath);
        if (string.IsNullOrEmpty(directory))
            directory = Directory.GetCurrentDirectory();
        Directory.CreateDirectory(directory);

        var tempPath = Path.Combine(
            directory,
            "." + Path.GetFileName(fullPath) + "." + Guid.NewGuid().ToString("N") + ".tmp");

        try
        {
            var bytes = Utf8NoBom.GetBytes(content ?? string.Empty);
            using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(flushToDisk: true);
            }

            File.Move(tempPath, fullPath, overwrite: true);
        }
        finally
        {
            try
            {
                if (File.Exists(tempPath))
                    File.Delete(tempPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Best effort temp cleanup.
            }
        }
    }
}

/// <summary>
/// Periodically writes a status JSON snapshot and rewrites it promptly when a tracked account changes state.
/// </summary>
public sealed class StatusJsonWriter : IAsyncDisposable
{
    public static readonly TimeSpan DefaultInterval = TimeSpan.FromSeconds(15);

    private readonly string _path;
    private readonly Func<IReadOnlyList<BotUser>> _usersProvider;
    private readonly ILogger _logger;
    private readonly TimeSpan _interval;
    private readonly CancellationTokenSource _stopCts = new();
    private readonly SemaphoreSlim _changeSignal = new(0, int.MaxValue);
    private readonly object _sync = new();
    private readonly List<BotUser> _hookedUsers = new();
    private Task? _loopTask;
    private bool _stopped;
    private bool _finalWriteDone;

    public StatusJsonWriter(string path, Func<IReadOnlyList<BotUser>> usersProvider, ILogger logger, TimeSpan? interval = null)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("Status path is required.", nameof(path));

        _path = path;
        _usersProvider = usersProvider ?? throw new ArgumentNullException(nameof(usersProvider));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _interval = interval is { } value && value > TimeSpan.Zero ? value : DefaultInterval;
    }

    public string Path => _path;

    public void Start()
    {
        lock (_sync)
        {
            if (_loopTask is not null)
                return;

            foreach (var user in _usersProvider())
            {
                user.PropertyChanged += OnUserPropertyChanged;
                _hookedUsers.Add(user);
            }

            _loopTask = Task.Run(() => LoopAsync(_stopCts.Token));
        }

        WriteSnapshot();
    }

    public async Task StopAsync()
    {
        Task? loopTask;
        lock (_sync)
        {
            loopTask = _loopTask;
            if (!_stopped)
            {
                _stopped = true;
                _stopCts.Cancel();
                foreach (var user in _hookedUsers)
                    user.PropertyChanged -= OnUserPropertyChanged;
                _hookedUsers.Clear();
            }
        }

        if (loopTask is not null)
        {
            try
            {
                await loopTask.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Normal cancellation during shutdown.
            }
        }

        lock (_sync)
        {
            if (_finalWriteDone)
                return;
            _finalWriteDone = true;
        }

        WriteSnapshot();
    }

    private void OnUserPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        try
        {
            _changeSignal.Release();
        }
        catch (ObjectDisposedException)
        {
            // Writer already disposed.
        }
        catch (SemaphoreFullException)
        {
            // Plenty of pending notifications already; one rewrite will cover them all.
        }
    }

    private async Task LoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            using var waitCts = CancellationTokenSource.CreateLinkedTokenSource(token);
            var signalTask = _changeSignal.WaitAsync(waitCts.Token);
            var delayTask = Task.Delay(_interval, waitCts.Token);

            await Task.WhenAny(signalTask, delayTask).ConfigureAwait(false);
            waitCts.Cancel();

            try
            {
                await Task.WhenAll(signalTask, delayTask).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Expected when either the change signal, the timer or shutdown cancels the wait.
            }
            catch (ObjectDisposedException)
            {
                // Writer is shutting down.
            }

            if (token.IsCancellationRequested)
                break;

            while (_changeSignal.Wait(0))
            {
                // Coalesce bursts of property changes into one write.
            }

            WriteSnapshot();
        }
    }

    private void WriteSnapshot()
    {
        try
        {
            var users = _usersProvider() ?? Array.Empty<BotUser>();
            var snapshot = BotStatusSnapshotBuilder.Build(users, DateTime.UtcNow);
            var json = BotStatusSnapshotBuilder.Serialize(snapshot);
            StatusSnapshotFile.WriteAtomic(_path, json);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            _logger.LogWarning(ex, "Failed to write status JSON to {StatusPath}", _path);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync().ConfigureAwait(false);
        _stopCts.Dispose();
        _changeSignal.Dispose();
    }
}
