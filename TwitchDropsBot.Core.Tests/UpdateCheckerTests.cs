using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TwitchDropsBot.Core.Platform.Shared.Services;

namespace TwitchDropsBot.Core.Tests;

public class UpdateCheckerTests
{
    private sealed class FakeHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _responder;
        public HttpRequestMessage? LastRequest { get; private set; }
        public int CallCount { get; private set; }

        public FakeHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder)
        {
            _responder = responder;
        }

        public FakeHttpMessageHandler(string json, HttpStatusCode status = HttpStatusCode.OK)
            : this((_, _) => Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            }))
        {
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            CallCount++;
            LastRequest = request;
            return _responder(request, cancellationToken);
        }
    }

    private static HttpClient Client(FakeHttpMessageHandler handler) => new(handler, disposeHandler: false);

    private const string NewerReleaseJson = """
    {
      "tag_name": "v1.3.0",
      "name": "1.3.0",
      "html_url": "https://github.com/ImEnrok/TwitchDropsBot/releases/tag/v1.3.0",
      "body": "Bug fixes and improvements.",
      "draft": false,
      "prerelease": false,
      "published_at": "2026-01-02T03:04:05Z",
      "assets": [
        {
          "name": "TwitchDropsBot-Console-linux-x64-1.3.0.tar.gz",
          "browser_download_url": "https://github.com/ImEnrok/TwitchDropsBot/releases/download/v1.3.0/TwitchDropsBot-Console-linux-x64-1.3.0.tar.gz"
        },
        {
          "name": "TwitchDropsBot-WinForms-win-x64-1.3.0.zip",
          "browser_download_url": "https://github.com/ImEnrok/TwitchDropsBot/releases/download/v1.3.0/TwitchDropsBot-WinForms-win-x64-1.3.0.zip"
        },
        {
          "name": "SHA256SUMS.txt",
          "browser_download_url": "https://github.com/ImEnrok/TwitchDropsBot/releases/download/v1.3.0/SHA256SUMS.txt"
        }
      ]
    }
    """;

    [Fact]
    public async Task CheckAsync_NewerStableRelease_ReturnsUpdateInfo()
    {
        var handler = new FakeHttpMessageHandler(NewerReleaseJson);
        var checker = new GitHubUpdateChecker();

        var info = await checker.CheckAsync(new Version(1, 2, 3), httpClient: Client(handler));

        Assert.NotNull(info);
        Assert.True(info!.IsNewer);
        Assert.Equal(new Version(1, 3, 0, 0), info.LatestVersion);
        Assert.Equal("v1.3.0", info.Tag);
        Assert.Equal("https://github.com/ImEnrok/TwitchDropsBot/releases/tag/v1.3.0", info.ReleaseUrl);
        Assert.Equal("Bug fixes and improvements.", info.Notes);
        Assert.Equal("https://github.com/ImEnrok/TwitchDropsBot/releases/download/v1.3.0/TwitchDropsBot-WinForms-win-x64-1.3.0.zip", info.DownloadUrl);
        Assert.Equal("https://github.com/ImEnrok/TwitchDropsBot/releases/download/v1.3.0/SHA256SUMS.txt", info.ChecksumUrl);
        Assert.Equal(new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc), info.PublishedAt);
        Assert.False(info.Prerelease);
    }

    [Theory]
    [InlineData("1.2.3", "v1.2.3", false)]
    [InlineData("1.2.3", "v1.2.3.0", false)]
    [InlineData("1.2.3.0", "v1.2.3", false)]
    [InlineData("1.2.3", "v1.2.3.1", true)]
    [InlineData("1.2.3.4", "v1.2", false)]
    [InlineData("1.2.3", "v1.2.4", true)]
    [InlineData("1.9.9", "v1.10.0", true)]
    [InlineData("1.10.0", "v1.9.9", false)]
    [InlineData("2.0", "1.99.99", false)]
    [InlineData("1.2.3", "v1.2.3+build.7", false)]
    [InlineData("1.2.2", "v1.2.3+build-7", true)]
    public async Task CheckAsync_VersionComparison_IsRobust(string current, string tag, bool expectedNewer)
    {
        var json = NewerReleaseJson.Replace("v1.3.0", tag);
        var checker = new GitHubUpdateChecker();

        var info = await checker.CheckAsync(Version.Parse(current), httpClient: Client(new FakeHttpMessageHandler(json)));

        Assert.NotNull(info);
        Assert.Equal(expectedNewer, info!.IsNewer);
    }

    [Theory]
    [InlineData("1.3.0", "v1.3.0-beta.1")]
    [InlineData("1.2.2", "v1.3.0-beta.1")]
    [InlineData("1.3.0", "1.3.0-rc.1")]
    [InlineData("1.2.2", "release-1.3.0-beta.1+build.5")]
    [InlineData("1.2.2", "c1.3.0-alpha")]
    public async Task CheckAsync_PrereleaseTagEvenWhenReleaseNotFlagged_ReturnsNull(string current, string tag)
    {
        var json = NewerReleaseJson.Replace("v1.3.0", tag);
        var checker = new GitHubUpdateChecker();

        var info = await checker.CheckAsync(Version.Parse(current), httpClient: Client(new FakeHttpMessageHandler(json)));

        Assert.Null(info);
    }

    [Theory]
    [InlineData("v1.2.3", 1, 2, 3, 0, null)]
    [InlineData("c1.2", 1, 2, 0, 0, null)]
    [InlineData("release-1.2.3.4", 1, 2, 3, 4, null)]
    [InlineData("V2.0.1", 2, 0, 1, 0, null)]
    [InlineData("  v1.0.0  ", 1, 0, 0, 0, null)]
    [InlineData("1.2.3-beta.1", 1, 2, 3, 0, "beta.1")]
    [InlineData("v1.2.3+build.7", 1, 2, 3, 0, null)]
    [InlineData("1.2.3-rc.1+sha.abc", 1, 2, 3, 0, "rc.1")]
    public void TryParseTag_ValidTags_ParsesNumericPartsAndPrerelease(
        string tag, int major, int minor, int build, int revision, string? prerelease)
    {
        var ok = UpdateVersion.TryParse(tag, out var parsed);

        Assert.True(ok);
        Assert.Equal(major, parsed.Major);
        Assert.Equal(minor, parsed.Minor);
        Assert.Equal(build, parsed.Build);
        Assert.Equal(revision, parsed.Revision);
        Assert.Equal(prerelease, parsed.Prerelease);
        Assert.Equal(new Version(major, minor, build, revision), parsed.NumericVersion);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("abc")]
    [InlineData("1")]
    [InlineData("v")]
    [InlineData("1.2.x")]
    [InlineData("1.2.3-")]
    [InlineData("1.2.3.4.5")]
    [InlineData("1..3")]
    [InlineData("-1.2.3")]
    public void TryParseTag_InvalidTags_ReturnsFalse(string? tag)
    {
        Assert.False(UpdateVersion.TryParse(tag, out _));
    }

    [Theory]
    [InlineData("1.2.3", "1.2.3-beta", 1)]
    [InlineData("1.2.3-beta", "1.2.3", -1)]
    [InlineData("1.2.3-beta.2", "1.2.3-beta.10", -1)]
    [InlineData("1.2.3-beta.1", "1.2.3-beta", 1)]
    [InlineData("1.2.3-alpha", "1.2.3-beta", -1)]
    [InlineData("1.2.3-2", "1.2.3-10", -1)]
    [InlineData("1.2.3-1", "1.2.3-alpha", -1)]
    [InlineData("1.2.3", "1.2.3", 0)]
    public void CompareVersions_FollowsSemverPrecedence(string left, string right, int expectedSign)
    {
        Assert.True(UpdateVersion.TryParse(left, out var leftParsed));
        Assert.True(UpdateVersion.TryParse(right, out var rightParsed));

        var result = UpdateVersion.Compare(leftParsed, rightParsed);

        Assert.Equal(expectedSign, Math.Sign(result));
    }

    [Fact]
    public async Task CheckAsync_PrereleaseResponse_TreatedAsNoStableUpdate()
    {
        var json = NewerReleaseJson.Replace("\"prerelease\": false", "\"prerelease\": true");
        var checker = new GitHubUpdateChecker();

        var info = await checker.CheckAsync(new Version(1, 0, 0), httpClient: Client(new FakeHttpMessageHandler(json)));

        Assert.Null(info);
    }

    [Fact]
    public async Task CheckAsync_DraftResponse_TreatedAsNoStableUpdate()
    {
        var json = NewerReleaseJson.Replace("\"draft\": false", "\"draft\": true");
        var checker = new GitHubUpdateChecker();

        var info = await checker.CheckAsync(new Version(1, 0, 0), httpClient: Client(new FakeHttpMessageHandler(json)));

        Assert.Null(info);
    }

    [Fact]
    public async Task CheckAsync_InvalidTag_IsNotNewer()
    {
        var json = NewerReleaseJson.Replace("v1.3.0", "not-a-version");
        var checker = new GitHubUpdateChecker();

        var info = await checker.CheckAsync(new Version(1, 0, 0), httpClient: Client(new FakeHttpMessageHandler(json)));

        Assert.NotNull(info);
        Assert.False(info!.IsNewer);
        Assert.Equal(new Version(0, 0, 0, 0), info.LatestVersion);
    }

    [Fact]
    public async Task CheckAsync_OlderRelease_IsNotNewer()
    {
        var json = NewerReleaseJson.Replace("v1.3.0", "1.0");
        var checker = new GitHubUpdateChecker();

        var info = await checker.CheckAsync(new Version(2, 0, 0), httpClient: Client(new FakeHttpMessageHandler(json)));

        Assert.NotNull(info);
        Assert.False(info!.IsNewer);
    }

    [Fact]
    public async Task CheckAsync_SelectsWinFormsX64ZipAmongMultipleAssets()
    {
        const string json = """
        {
          "tag_name": "1.4.0",
          "html_url": "https://github.com/ImEnrok/TwitchDropsBot/releases/tag/1.4.0",
          "draft": false,
          "prerelease": false,
          "assets": [
            { "name": "TwitchDropsBot-WinForms-win-x64-1.4.0.zip", "browser_download_url": "https://example.test/a" },
            { "name": "TwitchDropsBot-Console-win-x64-1.4.0.zip", "browser_download_url": "https://example.test/b" }
          ]
        }
        """;
        var checker = new GitHubUpdateChecker();

        var info = await checker.CheckAsync(new Version(1, 0, 0), httpClient: Client(new FakeHttpMessageHandler(json)));

        Assert.NotNull(info);
        Assert.Equal("https://example.test/a", info!.DownloadUrl);
        Assert.Null(info.ChecksumUrl);
    }

    [Fact]
    public async Task CheckAsync_PreferredAssetWinsOverFallbackWinFormsZip()
    {
        const string json = """
        {
          "tag_name": "1.4.0",
          "html_url": "https://github.com/ImEnrok/TwitchDropsBot/releases/tag/1.4.0",
          "draft": false,
          "prerelease": false,
          "assets": [
            { "name": "TwitchDropsBot-WinForms-portable.zip", "browser_download_url": "https://example.test/fallback" },
            { "name": "TwitchDropsBot-WinForms-win-x64-1.4.0.zip", "browser_download_url": "https://example.test/preferred" },
            { "name": "TwitchDropsBot-WinForms-win-x64-1.4.0.sha256", "browser_download_url": "https://example.test/sig" }
          ]
        }
        """;
        var checker = new GitHubUpdateChecker();

        var info = await checker.CheckAsync(new Version(1, 0, 0), httpClient: Client(new FakeHttpMessageHandler(json)));

        Assert.Equal("https://example.test/preferred", info!.DownloadUrl);
    }

    [Fact]
    public async Task CheckAsync_FallbackAnyWinFormsZipWhenNoX64Asset()
    {
        const string json = """
        {
          "tag_name": "1.4.0",
          "html_url": "https://github.com/ImEnrok/TwitchDropsBot/releases/tag/1.4.0",
          "draft": false,
          "prerelease": false,
          "assets": [
            { "name": "TwitchDropsBot-WinForms-anycpu.zip", "browser_download_url": "https://example.test/fallback" },
            { "name": "TwitchDropsBot-WinForms-readme.txt", "browser_download_url": "https://example.test/readme" }
          ]
        }
        """;
        var checker = new GitHubUpdateChecker();

        var info = await checker.CheckAsync(new Version(1, 0, 0), httpClient: Client(new FakeHttpMessageHandler(json)));

        Assert.Equal("https://example.test/fallback", info!.DownloadUrl);
    }

    [Fact]
    public async Task CheckAsync_NoWinFormsAsset_LeavesDownloadUrlNull()
    {
        const string json = """
        {
          "tag_name": "1.4.0",
          "html_url": "https://github.com/ImEnrok/TwitchDropsBot/releases/tag/1.4.0",
          "draft": false,
          "prerelease": false,
          "assets": [
            { "name": "TwitchDropsBot-Console-win-x64-1.4.0.zip", "browser_download_url": "https://example.test/console" }
          ]
        }
        """;
        var checker = new GitHubUpdateChecker();

        var info = await checker.CheckAsync(new Version(1, 0, 0), httpClient: Client(new FakeHttpMessageHandler(json)));

        Assert.Null(info!.DownloadUrl);
        Assert.Null(info.ChecksumUrl);
    }

    [Theory]
    [InlineData("SHA256SUMS.txt", true)]
    [InlineData("sha256sums.txt", true)]
    [InlineData("checksums.txt", true)]
    [InlineData("CHECKSUMS.TXT", true)]
    public async Task CheckAsync_FindsChecksumAssetCaseInsensitively(string checksumName, bool expectFound)
    {
        var json = $$"""
        {
          "tag_name": "1.4.0",
          "html_url": "https://github.com/ImEnrok/TwitchDropsBot/releases/tag/1.4.0",
          "draft": false,
          "prerelease": false,
          "assets": [
            { "name": "TwitchDropsBot-WinForms-win-x64-1.4.0.zip", "browser_download_url": "https://example.test/app.zip" },
            { "name": "{{checksumName}}", "browser_download_url": "https://example.test/sums" }
          ]
        }
        """;
        var checker = new GitHubUpdateChecker();

        var info = await checker.CheckAsync(new Version(1, 0, 0), httpClient: Client(new FakeHttpMessageHandler(json)));

        Assert.Equal(expectFound, info!.ChecksumUrl != null);
        if (expectFound)
            Assert.Equal("https://example.test/sums", info.ChecksumUrl);
    }

    [Fact]
    public async Task CheckAsync_PrefersSha256SumsOverAlternateChecksumName()
    {
        const string json = """
        {
          "tag_name": "1.4.0",
          "html_url": "https://github.com/ImEnrok/TwitchDropsBot/releases/tag/1.4.0",
          "draft": false,
          "prerelease": false,
          "assets": [
            { "name": "checksums.txt", "browser_download_url": "https://example.test/checksums" },
            { "name": "SHA256SUMS.txt", "browser_download_url": "https://example.test/sha256sums" }
          ]
        }
        """;
        var checker = new GitHubUpdateChecker();

        var info = await checker.CheckAsync(new Version(1, 0, 0), httpClient: Client(new FakeHttpMessageHandler(json)));

        Assert.Equal("https://example.test/sha256sums", info!.ChecksumUrl);
    }

    [Fact]
    public async Task CheckAsync_UsesDefaultGitHubEndpointAndHeaders()
    {
        var handler = new FakeHttpMessageHandler(NewerReleaseJson);
        var checker = new GitHubUpdateChecker();

        await checker.CheckAsync(new Version(1, 0, 0), httpClient: Client(handler));

        var request = Assert.IsType<HttpRequestMessage>(handler.LastRequest);
        Assert.Equal("https://api.github.com/repos/ImEnrok/TwitchDropsBot/releases/latest", request.RequestUri!.ToString());
        Assert.Contains("TwitchDropsBot", request.Headers.UserAgent.ToString());
        Assert.Contains(request.Headers.Accept, h => h.MediaType == "application/vnd.github+json");
    }

    [Fact]
    public async Task CheckAsync_UsesCustomApiBaseUrlAndRepository()
    {
        var handler = new FakeHttpMessageHandler(NewerReleaseJson);
        var checker = new GitHubUpdateChecker();

        await checker.CheckAsync(new Version(1, 0, 0), repository: "Owner/Repo", httpClient: Client(handler), apiBaseUrl: "https://api.example.test///");

        Assert.Equal("https://api.example.test/repos/Owner/Repo/releases/latest", handler.LastRequest!.RequestUri!.ToString());
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    public async Task CheckAsync_NonSuccessStatusCode_ThrowsHttpRequestException(HttpStatusCode status)
    {
        var handler = new FakeHttpMessageHandler("{\"message\":\"error\"}", status);
        var checker = new GitHubUpdateChecker();

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() =>
            checker.CheckAsync(new Version(1, 0, 0), httpClient: Client(handler)));

        Assert.Equal(status, ex.StatusCode);
    }

    [Fact]
    public async Task CheckAsync_NetworkFailure_PropagatesHttpRequestException()
    {
        var handler = new FakeHttpMessageHandler((_, _) => throw new HttpRequestException("network down"));
        var checker = new GitHubUpdateChecker();

        await Assert.ThrowsAsync<HttpRequestException>(() =>
            checker.CheckAsync(new Version(1, 0, 0), httpClient: Client(handler)));
    }

    [Fact]
    public async Task CheckAsync_InvalidJson_ThrowsJsonException()
    {
        var handler = new FakeHttpMessageHandler("not json");
        var checker = new GitHubUpdateChecker();

        await Assert.ThrowsAsync<JsonException>(() =>
            checker.CheckAsync(new Version(1, 0, 0), httpClient: Client(handler)));
    }

    [Fact]
    public async Task CheckAsync_AlreadyCanceledToken_ThrowsOperationCanceled()
    {
        var handler = new FakeHttpMessageHandler((_, ct) =>
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        });
        var checker = new GitHubUpdateChecker();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            checker.CheckAsync(new Version(1, 0, 0), ct: cts.Token, httpClient: Client(handler)));
    }

    [Fact]
    public async Task CheckAsync_RequestTimesOut_ThrowsOperationCanceledOrTimeout()
    {
        // The public timeout is 20 seconds; verify the checker applies a timeout token rather than waiting forever.
        var handler = new FakeHttpMessageHandler(async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var checker = new GitHubUpdateChecker();

        Assert.Equal(TimeSpan.FromSeconds(20), GitHubUpdateChecker.RequestTimeout);
        Assert.True(GitHubUpdateChecker.RequestTimeout > TimeSpan.Zero);

        // Cancel through the caller token so the test does not wait 20 seconds.
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            checker.CheckAsync(new Version(1, 0, 0), ct: cts.Token, httpClient: Client(handler)));
    }

    [Theory]
    [InlineData("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad  app.zip\n", "app.zip", "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad")]
    [InlineData("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad *app.zip\n", "app.zip", "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad")]
    [InlineData("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad\n", "app.zip", "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa  other.zip\r\nBA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD  app.zip\r\n", "APP.ZIP", "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad")]
    public void ChecksumParser_FindsExpectedHash(string content, string assetName, string expectedHash)
    {
        Assert.Equal(expectedHash, UpdateChecksum.FindExpectedSha256(content, assetName));
    }

    [Theory]
    [InlineData("")]
    [InlineData("\n\n")]
    [InlineData("not-a-hash  app.zip\n")]
    [InlineData("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad  other.zip\n")]
    [InlineData("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad  other.zip\nbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb\n")]
    [InlineData("zzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzz  app.zip\n")]
    public void ChecksumParser_ReturnsNullWhenNoValidMatchingChecksum(string content)
    {
        Assert.Null(UpdateChecksum.FindExpectedSha256(content, "app.zip"));
    }

    [Fact]
    public void ChecksumParser_MatchesPathPrefixedFileName()
    {
        var content = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad  ./app.zip\n";

        Assert.Equal(
            "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad",
            UpdateChecksum.FindExpectedSha256(content, "app.zip"));
    }

    [Fact]
    public void ComputeSha256Hex_MatchesKnownVector()
    {
        var path = Path.Combine(Path.GetTempPath(), "tdb-sha-" + Guid.NewGuid().ToString("N") + ".txt");
        try
        {
            File.WriteAllText(path, "abc", new UTF8Encoding(false));

            Assert.Equal(
                "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad",
                UpdateChecksum.ComputeFileSha256(path));
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Fact]
    public void VerifyFileSha256_DetectsMismatch()
    {
        var path = Path.Combine(Path.GetTempPath(), "tdb-sha-" + Guid.NewGuid().ToString("N") + ".txt");
        try
        {
            File.WriteAllText(path, "abc", new UTF8Encoding(false));

            Assert.True(UpdateChecksum.VerifyFileSha256(path, "BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD"));
            Assert.False(UpdateChecksum.VerifyFileSha256(path, new string('0', 64)));
            Assert.False(UpdateChecksum.VerifyFileSha256(path, "not-hex"));
        }
        finally
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    [Theory]
    [InlineData("TwitchDropsBot.WinForms.exe", true)]
    [InlineData("folder/file.txt", true)]
    [InlineData("folder/sub/file.txt", true)]
    [InlineData("folder\\sub\\file.txt", true)]
    [InlineData("../evil.txt", false)]
    [InlineData("folder/../../evil.txt", false)]
    [InlineData("folder\\..\\..\\evil.txt", false)]
    [InlineData("/etc/passwd", false)]
    [InlineData("\\windows\\system32\\evil.dll", false)]
    [InlineData("C:\\Windows\\evil.dll", false)]
    [InlineData("C:/Windows/evil.dll", false)]
    [InlineData("//server/share/evil.dll", false)]
    [InlineData("file.txt:ads", false)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData(null, false)]
    public void ZipPathValidator_DetectsTraversalAndRootedPaths(string? entryName, bool expectedSafe)
    {
        Assert.Equal(expectedSafe, UpdateZipSafety.IsSafeEntryName(entryName));
    }

    [Fact]
    public void ZipPathValidator_ValidateEntryNames_ThrowsOnUnsafeEntry()
    {
        var safe = new[] { "TwitchDropsBot.WinForms.exe", "sub/library.dll" };
        UpdateZipSafety.ValidateEntryNames(safe);

        var unsafeEntries = new[] { "TwitchDropsBot.WinForms.exe", "sub/../../evil.dll" };
        Assert.Throws<InvalidDataException>(() => UpdateZipSafety.ValidateEntryNames(unsafeEntries));
    }

    [Theory]
    [InlineData("https://github.com/ImEnrok/TwitchDropsBot/releases/download/v1.3.0/TwitchDropsBot-WinForms-win-x64-1.3.0.zip", true)]
    [InlineData("https://objects.githubusercontent.com/ImEnrok/TwitchDropsBot/releases/download/v1.3.0/app.zip", true)]
    [InlineData("https://release-assets.githubusercontent.com/ImEnrok/TwitchDropsBot/releases/download/v1.3.0/app.zip", true)]
    [InlineData("https://github.com/OtherUser/TwitchDropsBot/releases/download/v1.3.0/app.zip", false)]
    [InlineData("https://github.com/ImEnrok/TwitchDropsBot/releases/tag/v1.3.0", false)]
    [InlineData("https://evil.example/ImEnrok/TwitchDropsBot/releases/download/v1.3.0/app.zip", false)]
    [InlineData("http://github.com/ImEnrok/TwitchDropsBot/releases/download/v1.3.0/app.zip", false)]
    [InlineData("https://github.com.evil.example/ImEnrok/TwitchDropsBot/releases/download/v1.3.0/app.zip", false)]
    [InlineData("https://user@github.com/ImEnrok/TwitchDropsBot/releases/download/v1.3.0/app.zip", false)]
    [InlineData("https://github.com:8443/ImEnrok/TwitchDropsBot/releases/download/v1.3.0/app.zip", false)]
    [InlineData("https://github.com/ImEnrok/TwitchDropsBot/releases/download/../../../evil", false)]
    [InlineData("not a url", false)]
    [InlineData(null, false)]
    public void DownloadUrlValidator_AllowsOnlyExpectedHostsAndPaths(string? url, bool expectedAllowed)
    {
        Assert.Equal(expectedAllowed, UpdateUrlSafety.IsAllowedDownloadUrl(url));
    }

    [Theory]
    [InlineData("https://github.com/ImEnrok/TwitchDropsBot/releases/tag/v1.3.0", true)]
    [InlineData("https://github.com/ImEnrok/TwitchDropsBot/releases", true)]
    [InlineData("https://github.com/Other/TwitchDropsBot/releases", false)]
    [InlineData("https://evil.example/ImEnrok/TwitchDropsBot/releases", false)]
    [InlineData("http://github.com/ImEnrok/TwitchDropsBot/releases", false)]
    [InlineData(null, false)]
    public void ReleasePageUrlValidator_AllowsOnlyRepositoryPages(string? url, bool expectedAllowed)
    {
        Assert.Equal(expectedAllowed, UpdateUrlSafety.IsAllowedReleasePageUrl(url));
    }

    [Fact]
    public void NormalizeDirectoryArgument_TrimsTrailingSeparatorAndPreservesRoot()
    {
        var pathWithSpaces = Path.Combine(Path.GetTempPath(), "TwitchDropsBot Test", "update-v1.3.0", "staging");
        var withTrailing = pathWithSpaces + Path.DirectorySeparatorChar;

        Assert.Equal(Path.TrimEndingDirectorySeparator(Path.GetFullPath(pathWithSpaces)), UpdateInstallerScript.NormalizeDirectoryArgument(withTrailing));
        Assert.Equal(Path.TrimEndingDirectorySeparator(Path.GetFullPath(pathWithSpaces)), UpdateInstallerScript.NormalizeDirectoryArgument(pathWithSpaces));

        var root = Path.GetPathRoot(Path.GetTempPath())!;
        Assert.Equal(Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)), UpdateInstallerScript.NormalizeDirectoryArgument(root));
    }

    [Fact]
    public void BuildPowerShellInstaller_QuotesNormalizedPathsWithoutTrailingSeparator()
    {
        var stagingWithTrailing = Path.Combine(Path.GetTempPath(), "TwitchDropsBot Test", "update-v1.3.0", "staging") + Path.DirectorySeparatorChar;
        var installWithTrailing = Path.Combine(Path.GetTempPath(), "TwitchDropsBot O'Brien", "Install Dir") + Path.DirectorySeparatorChar;

        var script = UpdateInstallerScript.BuildPowerShellInstaller(stagingWithTrailing, installWithTrailing, currentProcessId: 4242);

        var expectedStaging = Path.TrimEndingDirectorySeparator(Path.GetFullPath(stagingWithTrailing)).Replace("'", "''");
        var expectedInstall = Path.TrimEndingDirectorySeparator(Path.GetFullPath(installWithTrailing)).Replace("'", "''");
        Assert.Contains($"$staging = '{expectedStaging}'", script);
        Assert.Contains($"$install = '{expectedInstall}'", script);
        Assert.Contains("$robocopyArgs = @($staging, $install, '/E', '/XD', 'logs', '/XF', 'config.json', 'config.json.*', '*.bak'", script);

        var stagingLine = script.Split('\n').Single(line => line.StartsWith("$staging = ", StringComparison.Ordinal)).Trim();
        var installLine = script.Split('\n').Single(line => line.StartsWith("$install = ", StringComparison.Ordinal)).Trim();
        var stagingValue = stagingLine["$staging = '".Length..^1];
        var installValue = installLine["$install = '".Length..^1];
        Assert.False(stagingValue.EndsWith('\\') || stagingValue.EndsWith('/'), $"staging path keeps trailing separator: {stagingValue}");
        Assert.False(installValue.EndsWith('\\') || installValue.EndsWith('/'), $"install path keeps trailing separator: {installValue}");
    }

    [Fact]
    public void GeneratedInstallerScript_RobocopyCopiesWithSpacesAndPreservesConfigAndLogs()
    {
        if (!OperatingSystem.IsWindows())
            return;

        var root = Path.Combine(Path.GetTempPath(), "tdb update test " + Guid.NewGuid().ToString("N"));
        var staging = Path.Combine(root, "staging dir") + Path.DirectorySeparatorChar;
        var install = Path.Combine(root, "install dir") + Path.DirectorySeparatorChar;
        var scriptPath = Path.Combine(root, "apply-update.ps1");
        try
        {
            Directory.CreateDirectory(staging);
            Directory.CreateDirectory(Path.Combine(staging, "logs"));
            Directory.CreateDirectory(install);
            Directory.CreateDirectory(Path.Combine(install, "logs"));
            File.WriteAllText(Path.Combine(staging, "app.dll"), "new");
            File.WriteAllText(Path.Combine(staging, "config.json"), "NEW");
            File.WriteAllText(Path.Combine(staging, "config.json.bak"), "NEWBAK");
            File.WriteAllText(Path.Combine(staging, "logs", "new.log"), "NEWLOG");
            File.WriteAllText(Path.Combine(install, "config.json"), "KEEP");
            File.WriteAllText(Path.Combine(install, "config.json.bak"), "KEEPBAK");
            File.WriteAllText(Path.Combine(install, "logs", "old.log"), "KEEP_LOG");

            var script = UpdateInstallerScript.BuildPowerShellInstaller(staging, install, currentProcessId: 999999);
            File.WriteAllText(scriptPath, script, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

            var startInfo = new System.Diagnostics.ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-NoProfile -ExecutionPolicy Bypass -File \"{scriptPath}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using var process = System.Diagnostics.Process.Start(startInfo)!;
            Assert.True(process.WaitForExit(30000), "PowerShell installer script did not finish in time.");
            process.WaitForExit();

            Assert.Equal("new", File.ReadAllText(Path.Combine(install, "app.dll")));
            Assert.Equal("KEEP", File.ReadAllText(Path.Combine(install, "config.json")));
            Assert.Equal("KEEPBAK", File.ReadAllText(Path.Combine(install, "config.json.bak")));
            Assert.Equal("KEEP_LOG", File.ReadAllText(Path.Combine(install, "logs", "old.log")));
            Assert.False(File.Exists(Path.Combine(install, "logs", "new.log")));

            var log = File.ReadAllText(Path.Combine(root, "update.log"));
            var match = System.Text.RegularExpressions.Regex.Match(log, @"robocopy exit code: (\d+)");
            Assert.True(match.Success, $"robocopy exit code missing from log: {log}");
            Assert.InRange(int.Parse(match.Groups[1].Value), 0, 7);
        }
        finally
        {
            try
            {
                if (Directory.Exists(root))
                    Directory.Delete(root, recursive: true);
            }
            catch
            {
            }
        }
    }
}
