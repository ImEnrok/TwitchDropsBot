using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace TwitchDropsBot.Core.Platform.Shared.Services;

public sealed record UpdateInfo(
    Version LatestVersion,
    bool IsNewer,
    string ReleaseUrl,
    string? Notes,
    string? DownloadUrl,
    string? ChecksumUrl,
    string Tag,
    DateTime? PublishedAt,
    bool Prerelease);

public readonly record struct ParsedVersion(
    int Major,
    int Minor,
    int Build,
    int Revision,
    string? Prerelease,
    Version NumericVersion)
{
    public bool IsPrerelease => !string.IsNullOrEmpty(Prerelease);
}

/// <summary>
/// Tag and version parsing/comparison for release update checks.
/// Supports 2 to 4 numeric parts (missing parts are zero) and an optional semver prerelease suffix.
/// </summary>
public static class UpdateVersion
{
    public static bool TryParse(string? text, out ParsedVersion version)
    {
        version = default;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        var value = text.Trim();

        // Strip common tag prefixes such as v1.2.3, c1.2.3 or release-1.2.3.
        while (true)
        {
            if (value.StartsWith("release-", StringComparison.OrdinalIgnoreCase))
            {
                value = value["release-".Length..];
                continue;
            }

            if (value.Length > 1 && (value[0] is 'v' or 'V' or 'c' or 'C') && char.IsAsciiDigit(value[1]))
            {
                value = value[1..];
                continue;
            }

            break;
        }

        var plusIndex = value.IndexOf('+');
        if (plusIndex >= 0)
        {
            var buildMetadata = value[(plusIndex + 1)..];
            if (buildMetadata.Length == 0)
                return false;
            value = value[..plusIndex];
        }

        string? prerelease = null;
        var dashIndex = value.IndexOf('-');
        if (dashIndex >= 0)
        {
            prerelease = value[(dashIndex + 1)..];
            if (!IsValidPrerelease(prerelease))
                return false;
            value = value[..dashIndex];
        }

        var parts = value.Split('.');
        if (parts.Length < 2 || parts.Length > 4)
            return false;

        var numbers = new int[4];
        for (var i = 0; i < parts.Length; i++)
        {
            var part = parts[i];
            if (part.Length == 0 || !part.All(char.IsAsciiDigit))
                return false;
            if (!int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out numbers[i]))
                return false;
        }

        var numericVersion = new Version(numbers[0], numbers[1], numbers[2], numbers[3]);
        version = new ParsedVersion(numbers[0], numbers[1], numbers[2], numbers[3], prerelease, numericVersion);
        return true;
    }

    public static ParsedVersion FromVersion(Version? version)
    {
        if (version is null)
            return new ParsedVersion(0, 0, 0, 0, null, new Version(0, 0, 0, 0));

        var major = Math.Max(0, version.Major);
        var minor = Math.Max(0, version.Minor);
        var build = version.Build < 0 ? 0 : version.Build;
        var revision = version.Revision < 0 ? 0 : version.Revision;
        return new ParsedVersion(major, minor, build, revision, null, new Version(major, minor, build, revision));
    }

    public static int Compare(ParsedVersion left, ParsedVersion right)
    {
        var numeric = left.NumericVersion.CompareTo(right.NumericVersion);
        if (numeric != 0)
            return Math.Sign(numeric);

        if (!left.IsPrerelease && !right.IsPrerelease)
            return 0;
        if (left.IsPrerelease && !right.IsPrerelease)
            return -1;
        if (!left.IsPrerelease && right.IsPrerelease)
            return 1;

        return ComparePrerelease(left.Prerelease!, right.Prerelease!);
    }

    private static int ComparePrerelease(string left, string right)
    {
        var leftParts = left.Split('.');
        var rightParts = right.Split('.');
        var count = Math.Min(leftParts.Length, rightParts.Length);

        for (var i = 0; i < count; i++)
        {
            var result = ComparePrereleaseIdentifier(leftParts[i], rightParts[i]);
            if (result != 0)
                return result;
        }

        return leftParts.Length.CompareTo(rightParts.Length);
    }

    private static int ComparePrereleaseIdentifier(string left, string right)
    {
        var leftNumeric = IsNumericIdentifier(left);
        var rightNumeric = IsNumericIdentifier(right);

        if (leftNumeric && rightNumeric)
        {
            var leftTrimmed = left.TrimStart('0');
            var rightTrimmed = right.TrimStart('0');
            var lengthCompare = leftTrimmed.Length.CompareTo(rightTrimmed.Length);
            if (lengthCompare != 0)
                return Math.Sign(lengthCompare);
            return Math.Sign(string.CompareOrdinal(leftTrimmed, rightTrimmed));
        }

        if (leftNumeric != rightNumeric)
            return leftNumeric ? -1 : 1;

        return Math.Sign(string.CompareOrdinal(left, right));
    }

    private static bool IsNumericIdentifier(string value)
        => value.Length > 0 && value.All(char.IsAsciiDigit);

    private static bool IsValidPrerelease(string prerelease)
    {
        if (string.IsNullOrEmpty(prerelease))
            return false;

        foreach (var part in prerelease.Split('.'))
        {
            if (part.Length == 0)
                return false;
            foreach (var ch in part)
            {
                if (!char.IsAsciiLetterOrDigit(ch) && ch != '-')
                    return false;
            }
        }

        return true;
    }
}

/// <summary>
/// GitHub release API client used by the update checker.
/// HTTP failures throw HttpRequestException with the response status code so the UI can report them.
/// </summary>
public sealed class GitHubUpdateChecker
{
    public const string DefaultRepository = "ImEnrok/TwitchDropsBot";
    public const string DefaultApiBaseUrl = "https://api.github.com";
    public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(20);

    private const string UserAgentValue = "TwitchDropsBot-Updater/1.0";
    private const string AcceptValue = "application/vnd.github+json";
    private const string Sha256SumsAssetName = "SHA256SUMS.txt";
    private const string AlternateChecksumAssetName = "checksums.txt";

    private static readonly HttpClient SharedHttpClient = new() { Timeout = Timeout.InfiniteTimeSpan };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public async Task<UpdateInfo?> CheckAsync(
        Version currentVersion,
        string repository = DefaultRepository,
        CancellationToken ct = default,
        HttpClient? httpClient = null,
        string? apiBaseUrl = null)
    {
        var repo = string.IsNullOrWhiteSpace(repository) ? DefaultRepository : repository.Trim().Trim('/');
        var repoSegments = repo.Split('/');
        if (repoSegments.Length != 2 || repoSegments.Any(string.IsNullOrWhiteSpace))
            throw new ArgumentException("Repository must use the owner/name format.", nameof(repository));

        var apiBase = string.IsNullOrWhiteSpace(apiBaseUrl)
            ? DefaultApiBaseUrl
            : apiBaseUrl.Trim().TrimEnd('/');
        var requestUrl = $"{apiBase}/repos/{repo}/releases/latest";

        var client = httpClient ?? SharedHttpClient;
        using var request = new HttpRequestMessage(HttpMethod.Get, requestUrl);
        request.Headers.UserAgent.ParseAdd(UserAgentValue);
        request.Headers.Accept.ParseAdd(AcceptValue);
        request.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28");

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(RequestTimeout);

        using var response = await client
            .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token)
            .ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"GitHub releases request failed with status {(int)response.StatusCode} ({response.ReasonPhrase}).",
                inner: null,
                statusCode: response.StatusCode);
        }

        var json = await response.Content.ReadAsStringAsync(timeoutCts.Token).ConfigureAwait(false);
        var release = JsonSerializer.Deserialize<ReleaseDto>(json, JsonOptions);
        if (release is null)
            return null;

        if (release.Draft || release.Prerelease)
            return null;

        var tag = release.TagName ?? string.Empty;
        var parsedOk = UpdateVersion.TryParse(tag, out var latest);
        // Defense in depth: even if a prerelease tag was published without GitHub's prerelease flag,
        // never offer it as a stable update.
        if (parsedOk && latest.IsPrerelease)
            return null;

        var latestVersion = parsedOk ? latest.NumericVersion : new Version(0, 0, 0, 0);
        var current = UpdateVersion.FromVersion(currentVersion);
        var isNewer = parsedOk && UpdateVersion.Compare(latest, current) > 0;

        var assets = release.Assets ?? new List<AssetDto>();
        var downloadUrl = SelectWinFormsAsset(assets)?.BrowserDownloadUrl;
        var checksumUrl = SelectChecksumAsset(assets)?.BrowserDownloadUrl;

        DateTime? publishedAt = null;
        if (!string.IsNullOrWhiteSpace(release.PublishedAt) &&
            DateTimeOffset.TryParse(release.PublishedAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var published))
        {
            publishedAt = published.UtcDateTime;
        }

        return new UpdateInfo(
            LatestVersion: latestVersion,
            IsNewer: isNewer,
            ReleaseUrl: release.HtmlUrl ?? string.Empty,
            Notes: release.Body,
            DownloadUrl: string.IsNullOrWhiteSpace(downloadUrl) ? null : downloadUrl,
            ChecksumUrl: string.IsNullOrWhiteSpace(checksumUrl) ? null : checksumUrl,
            Tag: tag,
            PublishedAt: publishedAt,
            Prerelease: release.Prerelease);
    }

    private static AssetDto? SelectWinFormsAsset(List<AssetDto> assets)
    {
        var candidates = assets
            .Where(asset => !string.IsNullOrWhiteSpace(asset.Name) &&
                            !string.IsNullOrWhiteSpace(asset.BrowserDownloadUrl) &&
                            asset.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) &&
                            asset.Name.Contains("WinForms", StringComparison.OrdinalIgnoreCase))
            .ToList();

        return candidates.FirstOrDefault(asset => asset.Name.Contains("win-x64", StringComparison.OrdinalIgnoreCase))
               ?? candidates.FirstOrDefault();
    }

    private static AssetDto? SelectChecksumAsset(List<AssetDto> assets)
    {
        var valid = assets
            .Where(asset => !string.IsNullOrWhiteSpace(asset.Name) &&
                            !string.IsNullOrWhiteSpace(asset.BrowserDownloadUrl))
            .ToList();

        return valid.FirstOrDefault(asset => string.Equals(asset.Name, Sha256SumsAssetName, StringComparison.OrdinalIgnoreCase))
               ?? valid.FirstOrDefault(asset => string.Equals(asset.Name, AlternateChecksumAssetName, StringComparison.OrdinalIgnoreCase));
    }

    private sealed class ReleaseDto
    {
        [JsonPropertyName("tag_name")]
        public string? TagName { get; set; }

        [JsonPropertyName("html_url")]
        public string? HtmlUrl { get; set; }

        [JsonPropertyName("body")]
        public string? Body { get; set; }

        [JsonPropertyName("draft")]
        public bool Draft { get; set; }

        [JsonPropertyName("prerelease")]
        public bool Prerelease { get; set; }

        [JsonPropertyName("published_at")]
        public string? PublishedAt { get; set; }

        [JsonPropertyName("assets")]
        public List<AssetDto>? Assets { get; set; }
    }

    private sealed class AssetDto
    {
        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("browser_download_url")]
        public string? BrowserDownloadUrl { get; set; }
    }
}

/// <summary>
/// Parsing and verification of SHA-256 checksum files produced by sha256sum.
/// </summary>
public static class UpdateChecksum
{
    private static readonly Regex Sha256LineRegex = new(
        @"^(?<hash>[0-9a-fA-F]{64})(?:\s+\*?(?<name>.+))?$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static string? FindExpectedSha256(string? checksumFileContent, string assetFileName)
    {
        if (string.IsNullOrWhiteSpace(checksumFileContent) || string.IsNullOrWhiteSpace(assetFileName))
            return null;

        var targetName = NormalizeFileName(assetFileName);
        var entries = new List<(string Hash, string? FileName)>();

        foreach (var rawLine in checksumFileContent.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
                continue;

            var match = Sha256LineRegex.Match(line);
            if (!match.Success)
                continue;

            var hash = match.Groups["hash"].Value.ToLowerInvariant();
            string? fileName = null;
            if (match.Groups["name"].Success)
            {
                var name = match.Groups["name"].Value.Trim();
                if (name.Length > 0)
                    fileName = NormalizeFileName(name);
            }

            entries.Add((hash, fileName));
        }

        if (entries.Count == 0)
            return null;

        foreach (var entry in entries)
        {
            if (entry.FileName is not null &&
                string.Equals(entry.FileName, targetName, StringComparison.OrdinalIgnoreCase))
            {
                return entry.Hash;
            }
        }

        // A checksum file with a single unnamed hash is treated as the checksum for the only asset.
        if (entries.Count == 1 && entries[0].FileName is null)
            return entries[0].Hash;

        return null;
    }

    public static string ComputeFileSha256(string filePath)
    {
        using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        var hash = SHA256.HashData(stream);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public static bool VerifyFileSha256(string filePath, string? expectedSha256)
    {
        if (!IsValidSha256(expectedSha256))
            return false;

        var actual = ComputeFileSha256(filePath);
        return string.Equals(actual, expectedSha256, StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsValidSha256(string? value)
    {
        if (value is null || value.Length != 64)
            return false;
        foreach (var ch in value)
        {
            if (!char.IsAsciiHexDigit(ch))
                return false;
        }
        return true;
    }

    private static string NormalizeFileName(string value)
    {
        var normalized = value.Trim().Replace('\\', '/');
        var slash = normalized.LastIndexOf('/');
        return slash >= 0 ? normalized[(slash + 1)..] : normalized;
    }
}

/// <summary>
/// Validation for zip entry names before extraction to prevent path traversal attacks.
/// </summary>
public static class UpdateZipSafety
{
    public static bool IsSafeEntryName(string? entryName)
    {
        if (string.IsNullOrWhiteSpace(entryName))
            return false;

        var normalized = entryName.Trim().Replace('\\', '/');
        if (normalized.StartsWith('/') || normalized.StartsWith(':'))
            return false;
        if (normalized.Contains(':'))
            return false;

        foreach (var ch in normalized)
        {
            if (char.IsControl(ch))
                return false;
        }

        // Reject drive-letter-like prefixes even if they use mixed separators.
        if (normalized.Length >= 2 && char.IsAsciiLetter(normalized[0]) && normalized[1] == ':')
            return false;

        var segments = normalized.Split('/');
        foreach (var segment in segments)
        {
            if (segment == "..")
                return false;
        }

        return true;
    }

    public static void ValidateEntryNames(IEnumerable<string> entryNames)
    {
        ArgumentNullException.ThrowIfNull(entryNames);
        foreach (var entryName in entryNames)
        {
            if (!IsSafeEntryName(entryName))
                throw new InvalidDataException($"Unsafe zip entry path: '{entryName}'.");
        }
    }
}

/// <summary>
/// URL validation for update downloads and release pages.
/// </summary>
public static class UpdateUrlSafety
{
    public static readonly string[] AllowedDownloadHosts =
    {
        "github.com",
        "objects.githubusercontent.com",
        "release-assets.githubusercontent.com"
    };

    private static readonly HashSet<string> AllowedHostSet = new(AllowedDownloadHosts, StringComparer.OrdinalIgnoreCase);

    public static bool IsAllowedDownloadUrl(string? url, string repository = GitHubUpdateChecker.DefaultRepository)
    {
        if (!TryParseHttps(url, out var uri))
            return false;
        if (!AllowedHostSet.Contains(uri.Host))
            return false;

        var repo = repository.Trim().Trim('/');
        var prefix = $"/{repo}/releases/download/";
        return uri.AbsolutePath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsAllowedReleasePageUrl(string? url, string repository = GitHubUpdateChecker.DefaultRepository)
    {
        if (!TryParseHttps(url, out var uri))
            return false;
        if (!string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase))
            return false;

        var repo = repository.Trim().Trim('/');
        var prefix = $"/{repo}/releases";
        var path = uri.AbsolutePath;
        return string.Equals(path, prefix, StringComparison.OrdinalIgnoreCase) ||
               path.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Validates the target of an HTTP redirect during an update download. GitHub release
    /// downloads redirect from github.com to objects.githubusercontent.com, so any path
    /// on those trusted hosts is allowed, but never another scheme, port or host.
    /// </summary>
    public static bool IsAllowedRedirectUrl(string? url)
    {
        if (!TryParseHttps(url, out var uri))
            return false;

        return AllowedHostSet.Contains(uri.Host);
    }

    private static bool TryParseHttps(string? url, out Uri uri)
    {
        uri = null!;
        if (string.IsNullOrWhiteSpace(url))
            return false;
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var parsed))
            return false;
        if (!string.Equals(parsed.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            return false;
        if (!parsed.IsDefaultPort)
            return false;
        if (!string.IsNullOrEmpty(parsed.UserInfo))
            return false;
        uri = parsed;
        return true;
    }
}

/// <summary>
/// Sends update HTTP requests with manual redirect handling so every redirect target
/// is validated by <see cref="UpdateUrlSafety.IsAllowedRedirectUrl"/>.
/// </summary>
public static class UpdateHttp
{
    public static async Task<HttpResponseMessage> SendAsync(
        HttpClient client,
        Func<HttpRequestMessage> requestFactory,
        string url,
        string repository = GitHubUpdateChecker.DefaultRepository,
        CancellationToken ct = default,
        int maxRedirects = 5)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(requestFactory);
        if (maxRedirects < 0)
            throw new ArgumentOutOfRangeException(nameof(maxRedirects));

        var currentUrl = url;
        if (!UpdateUrlSafety.IsAllowedDownloadUrl(currentUrl, repository))
            throw new InvalidOperationException("The update download URL is not allowed.");

        for (var redirects = 0; ; redirects++)
        {
            using var request = requestFactory();
            request.RequestUri = new Uri(currentUrl, UriKind.Absolute);

            var response = await client
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct)
                .ConfigureAwait(false);

            if (!IsRedirect(response.StatusCode))
                return response;

            if (redirects >= maxRedirects)
            {
                response.Dispose();
                throw new InvalidOperationException("The update download redirected too many times.");
            }

            var location = response.Headers.Location;
            if (location is null)
            {
                response.Dispose();
                throw new InvalidOperationException("The update download redirect had no target.");
            }

            var nextUri = location.IsAbsoluteUri
                ? location
                : new Uri(new Uri(currentUrl, UriKind.Absolute), location);
            if (!UpdateUrlSafety.IsAllowedRedirectUrl(nextUri.AbsoluteUri))
            {
                response.Dispose();
                throw new InvalidOperationException("The update download redirected to an untrusted host.");
            }

            response.Dispose();
            currentUrl = nextUri.AbsoluteUri;
        }
    }

    private static bool IsRedirect(HttpStatusCode status)
        => status is HttpStatusCode.MovedPermanently
            or HttpStatusCode.Found
            or HttpStatusCode.SeeOther
            or HttpStatusCode.TemporaryRedirect
            or HttpStatusCode.PermanentRedirect;
}

/// <summary>
/// Builds the PowerShell helper used to apply a staged update after the app exits.
/// Directory arguments are normalized without a trailing separator because Windows PowerShell 5.1
/// can turn a quoted path ending in a backslash (for example "C:\Program Files\App\") into a
/// malformed native argument for robocopy.
/// </summary>
public static class UpdateInstallerScript
{
    public const string DefaultExecutableName = "TwitchDropsBot.WinForms.exe";

    public static string NormalizeDirectoryArgument(string directory)
    {
        if (string.IsNullOrWhiteSpace(directory))
            throw new ArgumentException("Directory path is required.", nameof(directory));

        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory.Trim()));
    }

    public static string BuildPowerShellInstaller(
        string stagingDirectory,
        string installDirectory,
        int currentProcessId,
        string executableName = DefaultExecutableName,
        string? cleanupDirectory = null)
    {
        if (string.IsNullOrWhiteSpace(executableName))
            throw new ArgumentException("Executable name is required.", nameof(executableName));

        static string Quote(string value) => "'" + value.Replace("'", "''") + "'";

        var staging = Quote(NormalizeDirectoryArgument(stagingDirectory));
        var install = Quote(NormalizeDirectoryArgument(installDirectory));
        var exeName = Quote(executableName);
        var descriptor = new StringBuilder();

        descriptor.AppendLine("$ErrorActionPreference = 'Continue'");
        descriptor.AppendLine("$log = Join-Path $PSScriptRoot 'update.log'");
        descriptor.AppendLine("function Write-UpdateLog([string]$message) {");
        descriptor.AppendLine("    try { Add-Content -LiteralPath $log -Value (\"[{0}] {1}\" -f (Get-Date -Format 'o'), $message) -Encoding UTF8 } catch { }");
        descriptor.AppendLine("}");
        descriptor.AppendLine($"$pidToWait = {currentProcessId}");
        descriptor.AppendLine($"$staging = {staging}");
        descriptor.AppendLine($"$install = {install}");
        descriptor.AppendLine($"$exeName = {exeName}");
        descriptor.AppendLine("Write-UpdateLog (\"Starting update for PID {0}\" -f $pidToWait)");
        descriptor.AppendLine("try {");
        descriptor.AppendLine("    $process = Get-Process -Id $pidToWait -ErrorAction SilentlyContinue");
        descriptor.AppendLine("    if ($null -ne $process) {");
        descriptor.AppendLine("        $exited = $process.WaitForExit(120000)");
        descriptor.AppendLine("        if (-not $exited) {");
        descriptor.AppendLine("            Write-UpdateLog 'Timed out waiting for the application to exit; aborting update.'");
        descriptor.AppendLine("            exit 1");
        descriptor.AppendLine("        }");
        descriptor.AppendLine("    }");
        descriptor.AppendLine("} catch {");
        descriptor.AppendLine("    Write-UpdateLog (\"Wait error: {0}\" -f $_.Exception.Message)");
        descriptor.AppendLine("}");
        descriptor.AppendLine("Start-Sleep -Milliseconds 800");
        descriptor.AppendLine("Write-UpdateLog (\"Copying files from {0} to {1}\" -f $staging, $install)");
        descriptor.AppendLine("$robocopyArgs = @($staging, $install, '/E', '/XD', 'logs', '/XF', 'config.json', 'config.json.*', '*.bak', '/R:3', '/W:1', '/NFL', '/NDL', '/NP')");
        descriptor.AppendLine("$robocopyOutput = & robocopy.exe @robocopyArgs 2>&1");
        descriptor.AppendLine("$robocopyExitCode = $LASTEXITCODE");
        descriptor.AppendLine("foreach ($line in @($robocopyOutput)) { Write-UpdateLog ([string]$line) }");
        descriptor.AppendLine("Write-UpdateLog (\"robocopy exit code: {0}\" -f $robocopyExitCode)");
        descriptor.AppendLine("if ($robocopyExitCode -ge 8) {");
        descriptor.AppendLine("    Write-UpdateLog 'Update copy failed; application was not restarted.'");
        descriptor.AppendLine("    exit 1");
        descriptor.AppendLine("}");
        descriptor.AppendLine("$exePath = Join-Path $install $exeName");
        descriptor.AppendLine("Write-UpdateLog (\"Starting {0}\" -f $exePath)");
        descriptor.AppendLine("try {");
        descriptor.AppendLine("    Start-Process -FilePath $exePath -WorkingDirectory $install");
        descriptor.AppendLine("    Write-UpdateLog 'Update applied; application restarted.'");
        if (!string.IsNullOrWhiteSpace(cleanupDirectory))
        {
            var cleanupPath = NormalizeDirectoryArgument(cleanupDirectory);
            var quotedPath = Quote(cleanupPath);
            var cleanupScript = "Start-Sleep -Seconds 3; Remove-Item -LiteralPath " + quotedPath + " -Recurse -Force -ErrorAction SilentlyContinue";
            var escapedCleanupScript = cleanupScript
                .Replace("`", "``")
                .Replace("\"", "`\"")
                .Replace("$", "`$");
            descriptor.AppendLine($"    $cleanupScript = \"{escapedCleanupScript}\"");
            descriptor.AppendLine("    Start-Process -FilePath 'powershell.exe' -ArgumentList @('-NoProfile','-WindowStyle','Hidden','-Command', $cleanupScript) -WindowStyle Hidden");
        }
        descriptor.AppendLine("} catch {");
        descriptor.AppendLine("    Write-UpdateLog (\"Unable to restart application: {0}\" -f $_.Exception.Message)");
        descriptor.AppendLine("    exit 1");
        descriptor.AppendLine("}");
        return descriptor.ToString();
    }
}
