using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using TwitchDropsBot.Core;
using TwitchDropsBot.Core.Platform.Shared.Services;

namespace TwitchDropsBot.WinForms
{
    public sealed record UpdateInstallPlan(
        string UpdateDirectory,
        string StagingDirectory,
        string InstallDirectory,
        string ExecutablePath,
        string ApplyScriptPath,
        string? ChecksumWarning);

    /// <summary>
    /// WinForms update orchestration: checks GitHub releases and prepares a verified,
    /// staging-based installer that never touches config.json or logs.
    /// </summary>
    public sealed class UpdateService
    {
        private const string ExecutableName = UpdateInstallerScript.DefaultExecutableName;
        private static readonly TimeSpan DownloadTimeout = TimeSpan.FromMinutes(10);
        private static readonly Regex UnsafeTagChars = new(@"[^A-Za-z0-9._-]", RegexOptions.Compiled);

        private static readonly HttpClient SharedHttpClient = new(new HttpClientHandler
        {
            AllowAutoRedirect = false
        })
        {
            Timeout = Timeout.InfiniteTimeSpan
        };

        private readonly GitHubUpdateChecker _checker = new();
        private readonly ILogger? _logger;
        private readonly HttpClient _httpClient;

        public UpdateService(ILogger? logger = null, HttpClient? httpClient = null)
        {
            _logger = logger;
            _httpClient = httpClient ?? SharedHttpClient;

            var versionText = VersionHelper.GetUIVersion(typeof(UpdateService).Assembly);
            CurrentVersion = UpdateVersion.TryParse(versionText, out var parsed)
                ? parsed.NumericVersion
                : new Version(0, 0, 0, 0);
            CurrentVersionText = versionText;
        }

        public Version CurrentVersion { get; }

        public string CurrentVersionText { get; }

        public Task<UpdateInfo?> CheckAsync(CancellationToken ct = default)
        {
            return _checker.CheckAsync(CurrentVersion, GitHubUpdateChecker.DefaultRepository, ct, _httpClient);
        }

        public async Task<UpdateInstallPlan> DownloadAndPrepareAsync(UpdateInfo info, CancellationToken ct = default)
        {
            ArgumentNullException.ThrowIfNull(info);

            if (string.IsNullOrWhiteSpace(info.DownloadUrl) ||
                !UpdateUrlSafety.IsAllowedDownloadUrl(info.DownloadUrl))
            {
                throw new InvalidOperationException("No valid Windows update package URL is available for this release.");
            }

            var tempRoot = Path.Combine(Path.GetTempPath(), "TwitchDropsBot");
            var updateDirectory = Path.Combine(tempRoot, "update-" + SanitizeTagForFolder(info.Tag));
            EnsureChildPath(tempRoot, updateDirectory);

            Directory.CreateDirectory(tempRoot);
            if (Directory.Exists(updateDirectory))
                Directory.Delete(updateDirectory, recursive: true);
            Directory.CreateDirectory(updateDirectory);

            try
            {
                var assetUri = new Uri(info.DownloadUrl, UriKind.Absolute);
                var assetName = SanitizeAssetFileName(Path.GetFileName(Uri.UnescapeDataString(assetUri.AbsolutePath)));
                if (!assetName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("The update package is not a zip archive.");

                var zipPath = Path.Combine(updateDirectory, assetName);
                EnsureChildPath(updateDirectory, zipPath);

                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeoutCts.CancelAfter(DownloadTimeout);

                await DownloadFileAsync(info.DownloadUrl, zipPath, timeoutCts.Token).ConfigureAwait(false);

                string? checksumWarning = null;
                string? expectedHash = null;
                if (!string.IsNullOrWhiteSpace(info.ChecksumUrl))
                {
                    if (!UpdateUrlSafety.IsAllowedDownloadUrl(info.ChecksumUrl))
                        throw new InvalidOperationException("The update checksum URL is not allowed.");

                    var checksumText = await DownloadStringAsync(info.ChecksumUrl, timeoutCts.Token).ConfigureAwait(false);
                    expectedHash = UpdateChecksum.FindExpectedSha256(checksumText, assetName);
                    if (expectedHash is null)
                        throw new InvalidOperationException("The release checksum file does not contain a checksum for this update package.");

                    if (!UpdateChecksum.VerifyFileSha256(zipPath, expectedHash))
                        throw new InvalidOperationException("The update package checksum verification failed.");
                }
                else
                {
                    checksumWarning = "This release does not publish a checksum file, so the update package could not be verified.";
                    _logger?.LogWarning("Update {Tag} has no checksum asset; continuing without checksum verification.", info.Tag);
                }

                var stagingDirectory = Path.Combine(updateDirectory, "staging");
                EnsureChildPath(updateDirectory, stagingDirectory);
                ExtractSafely(zipPath, stagingDirectory);

                var executablePath = LocateExecutable(stagingDirectory);
                var stagingRoot = UpdateInstallerScript.NormalizeDirectoryArgument(Path.GetDirectoryName(executablePath)!);
                var installDirectory = UpdateInstallerScript.NormalizeDirectoryArgument(AppContext.BaseDirectory);
                var applyScriptPath = Path.Combine(updateDirectory, "apply-update.cmd");
                var helperScriptPath = Path.Combine(updateDirectory, "apply-update.ps1");

                WriteInstallerScripts(
                    helperScriptPath,
                    applyScriptPath,
                    stagingRoot,
                    installDirectory,
                    Environment.ProcessId,
                    updateDirectory);

                _logger?.LogInformation("Prepared update {Tag} in {Directory} (verified: {Verified}).", info.Tag, updateDirectory, expectedHash != null);

                return new UpdateInstallPlan(
                    UpdateDirectory: updateDirectory,
                    StagingDirectory: stagingRoot,
                    InstallDirectory: installDirectory,
                    ExecutablePath: executablePath,
                    ApplyScriptPath: applyScriptPath,
                    ChecksumWarning: checksumWarning);
            }
            catch
            {
                TryDeleteDirectory(updateDirectory);
                throw;
            }
        }

        public void LaunchInstaller(UpdateInstallPlan plan)
        {
            ArgumentNullException.ThrowIfNull(plan);
            if (!File.Exists(plan.ApplyScriptPath))
                throw new FileNotFoundException("The update helper script was not found.", plan.ApplyScriptPath);

            var startInfo = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c \"\"{plan.ApplyScriptPath}\"\"",
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                CreateNoWindow = true,
                WorkingDirectory = plan.UpdateDirectory
            };

            var process = Process.Start(startInfo);
            if (process is null)
                throw new InvalidOperationException("Unable to start the update helper process.");
        }

        public void DiscardPreparedUpdate(UpdateInstallPlan plan)
        {
            ArgumentNullException.ThrowIfNull(plan);
            TryDeleteDirectory(plan.UpdateDirectory);
            _logger?.LogInformation("Discarded prepared update in {Directory}.", plan.UpdateDirectory);
        }

        public static string GetReleasesPageUrl()
            => $"https://github.com/{GitHubUpdateChecker.DefaultRepository}/releases";

        public bool TryOpenReleasePage(string? releaseUrl)
        {
            var target = UpdateUrlSafety.IsAllowedReleasePageUrl(releaseUrl)
                ? releaseUrl!
                : GetReleasesPageUrl();

            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = target,
                    UseShellExecute = true
                });
                return true;
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Unable to open release page");
                return false;
            }
        }

        private async Task DownloadFileAsync(string url, string destinationPath, CancellationToken ct)
        {
            using var response = await UpdateHttp.SendAsync(
                _httpClient,
                () => CreateDownloadRequest(),
                url,
                ct: ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw new HttpRequestException($"Update download failed with status {(int)response.StatusCode}.", null, response.StatusCode);

            await using var output = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);
            await using var input = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            await input.CopyToAsync(output, ct).ConfigureAwait(false);
        }

        private async Task<string> DownloadStringAsync(string url, CancellationToken ct)
        {
            using var response = await UpdateHttp.SendAsync(
                _httpClient,
                () => CreateDownloadRequest(),
                url,
                ct: ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw new HttpRequestException($"Checksum download failed with status {(int)response.StatusCode}.", null, response.StatusCode);

            return await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        }

        private static HttpRequestMessage CreateDownloadRequest()
        {
            var request = new HttpRequestMessage(HttpMethod.Get, "https://github.com/");
            request.Headers.UserAgent.ParseAdd("TwitchDropsBot-Updater/1.0");
            return request;
        }

        private static void ExtractSafely(string zipPath, string stagingDirectory)
        {
            using (var archive = ZipFile.OpenRead(zipPath))
            {
                UpdateZipSafety.ValidateEntryNames(archive.Entries.Select(entry => entry.FullName));
            }

            Directory.CreateDirectory(stagingDirectory);
            ZipFile.ExtractToDirectory(zipPath, stagingDirectory, overwriteFiles: true);
        }

        private static string LocateExecutable(string stagingDirectory)
        {
            var stagingFull = Path.GetFullPath(stagingDirectory);
            var direct = Path.Combine(stagingFull, ExecutableName);
            if (File.Exists(direct))
                return direct;

            var found = Directory
                .GetFiles(stagingFull, ExecutableName, SearchOption.AllDirectories)
                .OrderBy(path => path.Count(c => c == Path.DirectorySeparatorChar))
                .FirstOrDefault();

            if (found is null)
                throw new InvalidOperationException($"{ExecutableName} was not found in the update package.");

            EnsureChildPath(stagingFull, found);
            return Path.GetFullPath(found);
        }

        private static void WriteInstallerScripts(
            string helperScriptPath,
            string commandScriptPath,
            string stagingDirectory,
            string installDirectory,
            int currentProcessId,
            string? cleanupDirectory = null)
        {
            var ps1 = UpdateInstallerScript.BuildPowerShellInstaller(stagingDirectory, installDirectory, currentProcessId, ExecutableName, cleanupDirectory);
            File.WriteAllText(helperScriptPath, ps1, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

            var cmd = "@echo off\r\n" +
                      "powershell.exe -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"%~dp0apply-update.ps1\"\r\n" +
                      "exit /b %ERRORLEVEL%\r\n";
            File.WriteAllText(commandScriptPath, cmd, Encoding.ASCII);
        }

        private static string SanitizeTagForFolder(string? tag)
        {
            var raw = (tag ?? string.Empty).Trim();
            var sanitized = UnsafeTagChars.Replace(raw, "_");
            sanitized = sanitized.Trim('.', ' ');
            if (sanitized.Length > 64)
                sanitized = sanitized[..64];
            if (string.IsNullOrWhiteSpace(sanitized) || sanitized is "." or "..")
                return "update";
            return sanitized;
        }

        private static string SanitizeAssetFileName(string? fileName)
        {
            var name = Path.GetFileName(fileName ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(name) || name is "." or "..")
                throw new InvalidOperationException("The update package file name is invalid.");
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new InvalidOperationException("The update package file name is invalid.");
            return name;
        }

        private static void EnsureChildPath(string parentDirectory, string candidatePath)
        {
            var parentFull = Path.GetFullPath(parentDirectory);
            if (!parentFull.EndsWith(Path.DirectorySeparatorChar))
                parentFull += Path.DirectorySeparatorChar;
            var candidateFull = Path.GetFullPath(candidatePath);
            if (!candidateFull.StartsWith(parentFull, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("The update path escapes the temporary update directory.");
        }

        private static void TryDeleteDirectory(string path)
        {
            try
            {
                if (Directory.Exists(path))
                    Directory.Delete(path, recursive: true);
            }
            catch
            {
            }
        }
    }
}
