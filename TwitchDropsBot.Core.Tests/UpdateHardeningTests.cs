using System.Net;
using System.Text;
using TwitchDropsBot.Core.Platform.Shared.Services;

namespace TwitchDropsBot.Core.Tests;

public class UpdateHardeningTests
{
    private sealed class SequenceHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, int, HttpResponseMessage> _responder;
        public int CallCount { get; private set; }
        public List<string> RequestedUris { get; } = new();

        public SequenceHandler(Func<HttpRequestMessage, int, HttpResponseMessage> responder)
        {
            _responder = responder;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            CallCount++;
            RequestedUris.Add(request.RequestUri?.ToString() ?? string.Empty);
            return Task.FromResult(_responder(request, CallCount));
        }
    }

    private const string DownloadUrl = "https://github.com/ImEnrok/TwitchDropsBot/releases/download/v1.4.0/TwitchDropsBot-WinForms-win-x64-1.4.0.zip";

    [Theory]
    [InlineData("https://objects.githubusercontent.com/github-production-release-asset/123?X-Amz-Signature=abc", true)]
    [InlineData("https://release-assets.githubusercontent.com/github-production-release-asset/123?sig=1", true)]
    [InlineData("https://github.com/ImEnrok/TwitchDropsBot/releases/download/v1.4.0/file.zip", true)]
    [InlineData("http://objects.githubusercontent.com/file", false)]
    [InlineData("https://evil.example/file", false)]
    [InlineData("https://objects.githubusercontent.com.evil.example/file", false)]
    [InlineData("https://objects.githubusercontent.com:8443/file", false)]
    [InlineData("https://user@objects.githubusercontent.com/file", false)]
    public void IsAllowedRedirectUrl_AllowsOnlyHttpsGitHubHosts(string url, bool expected)
    {
        Assert.Equal(expected, UpdateUrlSafety.IsAllowedRedirectUrl(url));
    }

    [Fact]
    public async Task UpdateHttp_FollowsAllowedRedirectAndReturnsFinalResponse()
    {
        var handler = new SequenceHandler((_, call) =>
        {
            if (call == 1)
            {
                var redirect = new HttpResponseMessage(HttpStatusCode.Found);
                redirect.Headers.Location = new Uri("https://objects.githubusercontent.com/github-production-release-asset/123?sig=abc");
                return redirect;
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("payload", Encoding.UTF8, "text/plain")
            };
        });
        using var client = new HttpClient(handler);

        using var response = await UpdateHttp.SendAsync(
            client,
            () => new HttpRequestMessage(HttpMethod.Get, DownloadUrl),
            DownloadUrl,
            ct: CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("payload", await response.Content.ReadAsStringAsync());
        Assert.Equal(2, handler.CallCount);
        Assert.Equal(DownloadUrl, handler.RequestedUris[0]);
        Assert.Equal("https://objects.githubusercontent.com/github-production-release-asset/123?sig=abc", handler.RequestedUris[1]);
    }

    [Fact]
    public async Task UpdateHttp_RejectsRedirectToDisallowedHost()
    {
        var handler = new SequenceHandler((_, _) =>
        {
            var redirect = new HttpResponseMessage(HttpStatusCode.Found);
            redirect.Headers.Location = new Uri("https://evil.example/stolen.zip");
            return redirect;
        });
        using var client = new HttpClient(handler);

        await Assert.ThrowsAsync<InvalidOperationException>(() => UpdateHttp.SendAsync(
            client,
            () => new HttpRequestMessage(HttpMethod.Get, DownloadUrl),
            DownloadUrl,
            ct: CancellationToken.None));

        Assert.Equal(1, handler.CallCount);
    }

    [Fact]
    public async Task UpdateHttp_RejectsTooManyRedirects()
    {
        var handler = new SequenceHandler((_, _) =>
        {
            var redirect = new HttpResponseMessage(HttpStatusCode.Found);
            redirect.Headers.Location = new Uri("https://github.com/ImEnrok/TwitchDropsBot/releases/download/v1.4.0/again.zip");
            return redirect;
        });
        using var client = new HttpClient(handler);

        await Assert.ThrowsAsync<InvalidOperationException>(() => UpdateHttp.SendAsync(
            client,
            () => new HttpRequestMessage(HttpMethod.Get, DownloadUrl),
            DownloadUrl,
            ct: CancellationToken.None,
            maxRedirects: 2));

        Assert.Equal(3, handler.CallCount);
    }

    [Fact]
    public async Task UpdateHttp_RejectsDisallowedInitialUrlWithoutSending()
    {
        var handler = new SequenceHandler((_, _) => new HttpResponseMessage(HttpStatusCode.OK));
        using var client = new HttpClient(handler);

        await Assert.ThrowsAsync<InvalidOperationException>(() => UpdateHttp.SendAsync(
            client,
            () => new HttpRequestMessage(HttpMethod.Get, "https://evil.example/file.zip"),
            "https://evil.example/file.zip",
            ct: CancellationToken.None));

        Assert.Equal(0, handler.CallCount);
    }

    [Fact]
    public void BuildPowerShellInstaller_WithCleanupDirectory_SchedulesTempCleanup()
    {
        var cleanup = Path.Combine(Path.GetTempPath(), "TwitchDropsBot O'Brien", "update-v1.4.0");
        var script = UpdateInstallerScript.BuildPowerShellInstaller(
            Path.Combine(cleanup, "staging"),
            Path.Combine(Path.GetTempPath(), "TwitchDropsBot Install"),
            currentProcessId: 4242,
            cleanupDirectory: cleanup);

        Assert.Contains("Remove-Item", script);
        Assert.Contains("update-v1.4.0", script);
        Assert.Contains("O''Brien", script);
    }
}
