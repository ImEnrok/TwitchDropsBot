using TwitchDropsBot.Core.Platform.Shared.Helpers;

namespace TwitchDropsBot.Core.Tests;

public class ConfigPathHelperTests
{
    private static readonly string BaseDir = Path.Combine(Path.GetTempPath(), "tdb-base");

    [Fact]
    public void ResolveConfigDirectory_ConfigDirOverride_WinsOverDockerAndBase()
    {
        var result = ConfigPathHelper.ResolveConfigDirectory("/custom/config", "true", BaseDir);

        Assert.Equal("/custom/config", result);
    }

    [Fact]
    public void ResolveConfigDirectory_ConfigDirOverride_IsTrimmed()
    {
        var result = ConfigPathHelper.ResolveConfigDirectory("  /custom/config  ", null, BaseDir);

        Assert.Equal("/custom/config", result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ResolveConfigDirectory_BlankOverride_UsesDockerDefault(string? overrideValue)
    {
        var result = ConfigPathHelper.ResolveConfigDirectory(overrideValue, "true", BaseDir);

        Assert.Equal(Path.Combine(BaseDir, "Configuration"), result);
    }

    [Theory]
    [InlineData("true")]
    [InlineData("TRUE")]
    [InlineData(" True ")]
    public void ResolveConfigDirectory_InsideDockerTrue_UsesConfigurationSubdirectory(string insideDocker)
    {
        var result = ConfigPathHelper.ResolveConfigDirectory(null, insideDocker, BaseDir);

        Assert.Equal(Path.Combine(BaseDir, "Configuration"), result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("false")]
    [InlineData("1")]
    public void ResolveConfigDirectory_NotInsideDocker_UsesBaseDirectory(string? insideDocker)
    {
        var result = ConfigPathHelper.ResolveConfigDirectory(null, insideDocker, BaseDir);

        Assert.Equal(BaseDir, result);
    }

    [Fact]
    public void ResolveLogsDirectory_LogsDirOverride_WinsOverBase()
    {
        var result = ConfigPathHelper.ResolveLogsDirectory("/custom/logs", BaseDir);

        Assert.Equal("/custom/logs", result);
    }

    [Fact]
    public void ResolveLogsDirectory_LogsDirOverride_IsTrimmed()
    {
        var result = ConfigPathHelper.ResolveLogsDirectory("  /custom/logs  ", BaseDir);

        Assert.Equal("/custom/logs", result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ResolveLogsDirectory_BlankOverride_UsesBaseLogsDirectory(string? overrideValue)
    {
        var result = ConfigPathHelper.ResolveLogsDirectory(overrideValue, BaseDir);

        Assert.Equal(Path.Combine(BaseDir, "logs"), result);
    }
}
