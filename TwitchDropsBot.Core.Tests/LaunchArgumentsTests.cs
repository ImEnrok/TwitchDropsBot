using TwitchDropsBot.Core.Platform.Shared.Settings;

namespace TwitchDropsBot.Core.Tests;

public class LaunchArgumentsTests
{
    [Fact]
    public void Parse_NullArgs_NotMinimized()
    {
        Assert.False(LaunchArguments.Parse(null).StartMinimized);
    }

    [Fact]
    public void Parse_EmptyArgs_NotMinimized()
    {
        Assert.False(LaunchArguments.Parse(Array.Empty<string>()).StartMinimized);
    }

    [Theory]
    [InlineData(new[] { "--minimized" }, true)]
    [InlineData(new[] { "--MINIMIZED" }, true)]
    [InlineData(new[] { "  --minimized  " }, true)]
    [InlineData(new[] { "--other", "--minimized" }, true)]
    [InlineData(new[] { "--other" }, false)]
    [InlineData(new[] { "minimized" }, false)]
    [InlineData(new[] { "--minimized=true" }, false)]
    [InlineData(new[] { "-m" }, false)]
    public void Parse_RecognizesMinimizedFlag(string[] args, bool expected)
    {
        Assert.Equal(expected, LaunchArguments.Parse(args).StartMinimized);
    }

    [Fact]
    public void BuildStartupCommand_QuotesPathWithSpaces_AndAddsMinimizedFlag()
    {
        var command = StartupRegistration.BuildCommand(@"C:\Program Files\Twitch Drops\TwitchDropsBot.exe");

        Assert.Equal("\"C:\\Program Files\\Twitch Drops\\TwitchDropsBot.exe\" --minimized", command);
    }

    [Fact]
    public void BuildStartupCommand_StripsExistingQuotes()
    {
        var command = StartupRegistration.BuildCommand("\"C:\\Apps\\TwitchDropsBot.exe\"");

        Assert.Equal("\"C:\\Apps\\TwitchDropsBot.exe\" --minimized", command);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void BuildStartupCommand_EmptyPath_Throws(string? path)
    {
        Assert.ThrowsAny<ArgumentException>(() => StartupRegistration.BuildCommand(path!));
    }

    [Fact]
    public void StartupRegistration_UsesExpectedRegistryValueName()
    {
        Assert.Equal("TwitchDropsBot", StartupRegistration.RegistryValueName);
    }
}
