using System.Text;
using System.Text.Json;
using TwitchDropsBot.Core.Platform.Shared.Helpers;

namespace TwitchDropsBot.Core.Platform.Shared.Settings;

public sealed class UiState
{
    public int Left { get; set; }
    public int Top { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public string WindowState { get; set; } = UiStateValidator.NormalState;
    public int SelectedTabIndex { get; set; }
}

public readonly record struct ScreenRect(int Left, int Top, int Width, int Height)
{
    public int Right => Left + Width;
    public int Bottom => Top + Height;
}

public static class UiStateValidator
{
    public const string NormalState = "Normal";
    public const string MaximizedState = "Maximized";

    public const int MinWidth = 320;
    public const int MinHeight = 240;
    public const int MaxWidth = 20000;
    public const int MaxHeight = 20000;
    public const int MinVisibleWidth = 80;
    public const int MinVisibleHeight = 40;

    /// <summary>
    /// Validates a stored window state and clamps it into a usable screen working area.
    /// <paramref name="screens"/> should list the primary screen first. Returns null when the state is unusable.
    /// </summary>
    public static UiState? Normalize(UiState? state, IReadOnlyList<ScreenRect>? screens)
    {
        if (state is null || screens is null || screens.Count == 0)
            return null;

        if (state.Width < MinWidth || state.Height < MinHeight ||
            state.Width > MaxWidth || state.Height > MaxHeight)
            return null;

        var validScreens = screens.Where(s => s.Width > 0 && s.Height > 0).ToList();
        if (validScreens.Count == 0)
            return null;

        var primary = validScreens[0];
        ScreenRect? bestScreen = null;
        long bestVisibleArea = 0;
        foreach (var screen in validScreens)
        {
            var visibleWidth = Math.Min(state.Left + state.Width, screen.Right) - Math.Max(state.Left, screen.Left);
            var visibleHeight = Math.Min(state.Top + state.Height, screen.Bottom) - Math.Max(state.Top, screen.Top);
            if (visibleWidth < MinVisibleWidth || visibleHeight < MinVisibleHeight)
                continue;

            var area = (long)visibleWidth * visibleHeight;
            if (area > bestVisibleArea)
            {
                bestVisibleArea = area;
                bestScreen = screen;
            }
        }

        var target = bestScreen ?? primary;
        var width = Math.Max(1, Math.Min(state.Width, target.Width));
        var height = Math.Max(1, Math.Min(state.Height, target.Height));
        var maxLeft = Math.Max(target.Left, target.Right - width);
        var maxTop = Math.Max(target.Top, target.Bottom - height);
        var left = Math.Clamp(state.Left, target.Left, maxLeft);
        var top = Math.Clamp(state.Top, target.Top, maxTop);

        var windowState = string.Equals(state.WindowState, MaximizedState, StringComparison.OrdinalIgnoreCase)
            ? MaximizedState
            : NormalState;
        var selectedTabIndex = Math.Max(0, state.SelectedTabIndex);

        return new UiState
        {
            Left = left,
            Top = top,
            Width = width,
            Height = height,
            WindowState = windowState,
            SelectedTabIndex = selectedTabIndex
        };
    }
}

public sealed class UiStateStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private readonly string _filePath;
    private readonly object _lock = new();

    public UiStateStore(string? filePath = null)
    {
        _filePath = string.IsNullOrWhiteSpace(filePath)
            ? ConfigPathHelper.GetUiStateFilePath()
            : filePath;
    }

    public string FilePath => _filePath;

    public UiState? Read()
    {
        lock (_lock)
        {
            try
            {
                if (!File.Exists(_filePath))
                    return null;

                var content = File.ReadAllText(_filePath);
                if (string.IsNullOrWhiteSpace(content))
                    return null;

                return JsonSerializer.Deserialize<UiState>(content, JsonOptions);
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
            {
                return null;
            }
        }
    }

    public bool Save(UiState? state)
    {
        if (state is null)
            return false;

        lock (_lock)
        {
            string? tempPath = null;
            try
            {
                var directory = Path.GetDirectoryName(_filePath);
                if (string.IsNullOrEmpty(directory))
                    directory = Directory.GetCurrentDirectory();
                Directory.CreateDirectory(directory);

                tempPath = Path.Combine(
                    directory,
                    "." + Path.GetFileName(_filePath) + "." + Guid.NewGuid().ToString("N") + ".tmp");

                var json = JsonSerializer.Serialize(state, JsonOptions);
                using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
                {
                    var bytes = Utf8NoBom.GetBytes(json);
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(flushToDisk: true);
                }

                if (File.Exists(_filePath))
                {
                    File.Move(tempPath, _filePath, overwrite: true);
                }
                else
                {
                    File.Move(tempPath, _filePath);
                }

                tempPath = null;
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException or JsonException)
            {
                return false;
            }
            finally
            {
                if (tempPath != null)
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
    }
}
