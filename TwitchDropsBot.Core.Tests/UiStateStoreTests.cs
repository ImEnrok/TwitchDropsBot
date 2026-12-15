using TwitchDropsBot.Core.Platform.Shared.Helpers;
using TwitchDropsBot.Core.Platform.Shared.Settings;

namespace TwitchDropsBot.Core.Tests;

public class UiStateStoreTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _statePath;

    public UiStateStoreTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "tdb-uistate-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _statePath = Path.Combine(_tempDir, "ui-state.json");
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch
        {
            // Best effort cleanup of temp test directory.
        }
    }

    private static UiState CreateState() => new()
    {
        Left = 120,
        Top = 80,
        Width = 1000,
        Height = 700,
        WindowState = "Normal",
        SelectedTabIndex = 2
    };

    [Fact]
    public void Read_MissingFile_ReturnsNull()
    {
        var store = new UiStateStore(_statePath);

        Assert.Null(store.Read());
    }

    [Fact]
    public void Read_CorruptJson_ReturnsNull()
    {
        File.WriteAllText(_statePath, "{ not valid json");
        var store = new UiStateStore(_statePath);

        Assert.Null(store.Read());
    }

    [Fact]
    public void Read_EmptyFile_ReturnsNull()
    {
        File.WriteAllText(_statePath, "   ");
        var store = new UiStateStore(_statePath);

        Assert.Null(store.Read());
    }

    [Fact]
    public void SaveAndRead_RoundTrips()
    {
        var store = new UiStateStore(_statePath);
        var state = CreateState();

        Assert.True(store.Save(state));

        var loaded = store.Read();
        Assert.NotNull(loaded);
        Assert.Equal(state.Left, loaded!.Left);
        Assert.Equal(state.Top, loaded.Top);
        Assert.Equal(state.Width, loaded.Width);
        Assert.Equal(state.Height, loaded.Height);
        Assert.Equal(state.WindowState, loaded.WindowState);
        Assert.Equal(state.SelectedTabIndex, loaded.SelectedTabIndex);
    }

    [Fact]
    public void Save_CreatesMissingParentDirectory()
    {
        var nested = Path.Combine(_tempDir, "nested", "dir", "ui-state.json");
        var store = new UiStateStore(nested);

        Assert.True(store.Save(CreateState()));
        Assert.True(File.Exists(nested));
    }

    [Fact]
    public void Save_DoesNotLeaveTempFilesBehind()
    {
        var store = new UiStateStore(_statePath);

        store.Save(CreateState());
        store.Save(CreateState());

        var files = Directory.GetFiles(_tempDir);
        Assert.Single(files);
        Assert.Equal(_statePath, files[0]);
    }

    [Fact]
    public void Normalize_NullState_ReturnsNull()
    {
        var screens = new[] { new ScreenRect(0, 0, 1920, 1040) };

        Assert.Null(UiStateValidator.Normalize(null, screens));
    }

    [Fact]
    public void Normalize_NoScreens_ReturnsNull()
    {
        Assert.Null(UiStateValidator.Normalize(CreateState(), Array.Empty<ScreenRect>()));
    }

    [Theory]
    [InlineData(0, 700)]
    [InlineData(-100, 700)]
    [InlineData(1000, 0)]
    [InlineData(1000, -20)]
    [InlineData(50, 50)]
    [InlineData(319, 700)]
    [InlineData(1000, 239)]
    [InlineData(30000, 700)]
    public void Normalize_InvalidSize_ReturnsNull(int width, int height)
    {
        var screens = new[] { new ScreenRect(0, 0, 1920, 1040) };
        var state = CreateState();
        state.Width = width;
        state.Height = height;

        Assert.Null(UiStateValidator.Normalize(state, screens));
    }

    [Fact]
    public void Normalize_VisibleOnPrimary_KeepsBounds()
    {
        var screens = new[] { new ScreenRect(0, 0, 1920, 1040) };
        var state = CreateState();

        var normalized = UiStateValidator.Normalize(state, screens);

        Assert.NotNull(normalized);
        Assert.Equal(120, normalized!.Left);
        Assert.Equal(80, normalized.Top);
        Assert.Equal(1000, normalized.Width);
        Assert.Equal(700, normalized.Height);
        Assert.Equal(2, normalized.SelectedTabIndex);
        Assert.Equal("Normal", normalized.WindowState);
    }

    [Fact]
    public void Normalize_VisibleOnSecondary_KeepsPositionOnSecondary()
    {
        var screens = new[]
        {
            new ScreenRect(0, 0, 1920, 1040),
            new ScreenRect(1920, 0, 1920, 1040)
        };
        var state = CreateState();
        state.Left = 2100;
        state.Top = 100;

        var normalized = UiStateValidator.Normalize(state, screens);

        Assert.NotNull(normalized);
        Assert.Equal(2100, normalized!.Left);
        Assert.Equal(100, normalized.Top);
        Assert.Equal(1000, normalized.Width);
        Assert.Equal(700, normalized.Height);
    }

    [Fact]
    public void Normalize_OffScreen_ClampsIntoPrimaryWorkingArea()
    {
        var screens = new[] { new ScreenRect(0, 0, 1920, 1040) };
        var state = CreateState();
        state.Left = -5000;
        state.Top = -5000;

        var normalized = UiStateValidator.Normalize(state, screens);

        Assert.NotNull(normalized);
        Assert.Equal(0, normalized!.Left);
        Assert.Equal(0, normalized.Top);
        Assert.Equal(1000, normalized.Width);
        Assert.Equal(700, normalized.Height);
    }

    [Fact]
    public void Normalize_PartiallyOffScreen_ClampsFullyInsideScreen()
    {
        var screens = new[] { new ScreenRect(0, 0, 1920, 1040) };
        var state = CreateState();
        state.Left = 1800;
        state.Top = 900;

        var normalized = UiStateValidator.Normalize(state, screens);

        Assert.NotNull(normalized);
        Assert.Equal(920, normalized!.Left);
        Assert.Equal(340, normalized.Top);
        Assert.Equal(1000, normalized.Width);
        Assert.Equal(700, normalized.Height);
    }

    [Fact]
    public void Normalize_TinyVisibleSliver_ClampsInsideScreen()
    {
        var screens = new[] { new ScreenRect(0, 0, 1920, 1040) };
        var state = CreateState();
        state.Left = -980;
        state.Top = 80;

        var normalized = UiStateValidator.Normalize(state, screens);

        Assert.NotNull(normalized);
        Assert.Equal(0, normalized!.Left);
        Assert.Equal(80, normalized.Top);
    }

    [Fact]
    public void Normalize_OversizedWindow_ClampsToScreenSize()
    {
        var screens = new[] { new ScreenRect(0, 0, 1920, 1040) };
        var state = CreateState();
        state.Left = 100;
        state.Top = 100;
        state.Width = 5000;
        state.Height = 4000;

        var normalized = UiStateValidator.Normalize(state, screens);

        Assert.NotNull(normalized);
        Assert.Equal(1920, normalized!.Width);
        Assert.Equal(1040, normalized.Height);
        Assert.Equal(0, normalized.Left);
        Assert.Equal(0, normalized.Top);
    }

    [Fact]
    public void Normalize_HandlesSecondaryMonitorWithNegativeCoordinates()
    {
        var screens = new[]
        {
            new ScreenRect(0, 0, 1920, 1040),
            new ScreenRect(-1920, 0, 1920, 1040)
        };
        var state = CreateState();
        state.Left = -1500;
        state.Top = 50;

        var normalized = UiStateValidator.Normalize(state, screens);

        Assert.NotNull(normalized);
        Assert.Equal(-1500, normalized!.Left);
        Assert.Equal(50, normalized.Top);
    }

    [Theory]
    [InlineData("Normal", "Normal")]
    [InlineData("Maximized", "Maximized")]
    [InlineData("maximized", "Maximized")]
    [InlineData("Minimized", "Normal")]
    [InlineData("bogus", "Normal")]
    [InlineData("", "Normal")]
    public void Normalize_CoercesWindowState(string input, string expected)
    {
        var screens = new[] { new ScreenRect(0, 0, 1920, 1040) };
        var state = CreateState();
        state.WindowState = input;

        var normalized = UiStateValidator.Normalize(state, screens);

        Assert.NotNull(normalized);
        Assert.Equal(expected, normalized!.WindowState);
    }

    [Fact]
    public void Normalize_NegativeSelectedTabIndex_ClampsToZero()
    {
        var screens = new[] { new ScreenRect(0, 0, 1920, 1040) };
        var state = CreateState();
        state.SelectedTabIndex = -5;

        var normalized = UiStateValidator.Normalize(state, screens);

        Assert.NotNull(normalized);
        Assert.Equal(0, normalized!.SelectedTabIndex);
    }

    [Fact]
    public void ConfigPathHelper_UiStateAndLogsPaths_AreUnderExpectedDirectories()
    {
        var uiStatePath = ConfigPathHelper.GetUiStateFilePath();
        Assert.Equal("ui-state.json", Path.GetFileName(uiStatePath));
        Assert.Equal(
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(ConfigPathHelper.GetConfigDirectory())),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetDirectoryName(uiStatePath)!)));

        var logsDirectory = ConfigPathHelper.GetLogsDirectory();
        Assert.True(Directory.Exists(logsDirectory));
        Assert.Equal("logs", Path.GetFileName(logsDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)));
    }
}
