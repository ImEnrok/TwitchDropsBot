using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using TwitchDropsBot.Core.Platform.Shared.Exceptions;
using TwitchDropsBot.Core.Platform.Shared.Services;
using TwitchDropsBot.Core.Platform.Shared.WatchManager;
using TwitchDropsBot.Core.Platform.Twitch.Bot;
using TwitchDropsBot.Core.Platform.Twitch.Device;
using TwitchDropsBot.Core.Platform.Twitch.Models;
using TwitchDropsBot.Core.Platform.Twitch.Repository;
using TwitchDropsBot.Core.Platform.Twitch.Utils;
using Stream = TwitchDropsBot.Core.Platform.Twitch.Models.Stream;

namespace TwitchDropsBot.Core.Platform.Twitch.WatchManager;

public class WatchRequest : ITwitchWatchManager
{
    private static readonly HttpClient SharedHttpClient = new(new SocketsHttpHandler
    {
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        MaxConnectionsPerServer = 10,
    })
    {
        Timeout = TimeSpan.FromSeconds(20),
    };

    public TwitchUser BotUser { get; }
    private ILogger _logger;

    private string? streamUrl;
    private readonly TwitchGqlRepository twitchGraphQlClient;
    private DateTime lastRequestTime;
    private readonly bool enableOldSystem;
    private readonly object segmentWatcherLock = new();
    private HlsSegmentWatcher? segmentWatcher;

    public WatchRequest(TwitchUser user, ILogger logger, bool enableOldSystem)
    {
        BotUser = user;
        twitchGraphQlClient = BotUser.TwitchRepository;
        this.enableOldSystem = enableOldSystem;
        lastRequestTime = DateTime.MinValue;
        streamUrl = null;

        _logger = logger;
    }

    /*
     * Inspired by DevilXD's TwitchDropsMiner
     * https://github.dev/DevilXD/TwitchDropsMiner/blob/b20f98da7a72ddca20eb462229faf330026b3511/channel.py#L76
     */
    public async Task WatchStreamAsync(User broadcaster, Game game)
    {
        DateTime requestTime = DateTime.Now;
        HttpClient client = SharedHttpClient;

        try
        {
            if (enableOldSystem)
            {
                if (streamUrl == null)
                {
                    PlaybackAccessToken? streamPlaybackAccessToken =
                        await twitchGraphQlClient.FetchPlaybackAccessTokenAsync(broadcaster.Login);

                    if (streamPlaybackAccessToken is null ||
                        string.IsNullOrEmpty(streamPlaybackAccessToken.Signature) ||
                        string.IsNullOrEmpty(streamPlaybackAccessToken.Value))
                    {
                        throw new StreamOffline();
                    }

                    var requestBroadcastQualitiesURL =
                        $"https://usher.ttvnw.net/api/channel/hls/{broadcaster.Login}.m3u8?sig={streamPlaybackAccessToken.Signature}&token={streamPlaybackAccessToken.Value}";

                    using HttpResponseMessage response = await client.GetAsync(requestBroadcastQualitiesURL);
                    if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
                    {
                        throw new StreamOffline();
                    }

                    response.EnsureSuccessStatusCode();
                    string responseBody = await response.Content.ReadAsStringAsync();

                    string[] lines = responseBody.Split("\n");
                    var regex = new Regex(@"VIDEO=""([^""]+)""");
                    var qualitiesPlaylist = new Dictionary<string, string>();
                    foreach (var line in lines)
                    {
                        if (line.StartsWith("https"))
                        {
                            var previousLine = Array.IndexOf(lines, line) - 1;
                            var match = regex.Match(lines[previousLine]);
                            if (match.Success)
                            {
                                qualitiesPlaylist.Add(match.Groups[1].Value, line);
                            }
                        }
                    }

                    if (qualitiesPlaylist.TryGetValue("chunked", out var chunkedUrl))
                    {
                        streamUrl = chunkedUrl;
                    }
                    else
                    {
                        streamUrl = qualitiesPlaylist.Values.FirstOrDefault();
                    }
                }

                using HttpResponseMessage response2 = await client.GetAsync(streamUrl);
                if (response2.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
                {
                    throw new StreamOffline();
                }

                response2.EnsureSuccessStatusCode();
                string responseBody2 = await response2.Content.ReadAsStringAsync();

                string[] lines2 = responseBody2.Split("\n");
                string lastLine2 = lines2[lines2.Length - 2];

                using var headRequest = new HttpRequestMessage(HttpMethod.Head, lastLine2);
                using HttpResponseMessage response3 = await client.SendAsync(headRequest);
                if (response3.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
                {
                    throw new StreamOffline();
                }

                response3.EnsureSuccessStatusCode();
            }

            if ((requestTime - lastRequestTime).TotalSeconds >= 59)
            {
                var tempBroadcaster = await twitchGraphQlClient.FetchStreamInformationAsync(broadcaster.Login);

                if (tempBroadcaster is null || tempBroadcaster.Stream is null)
                {
                    throw new StreamOffline();
                }

                if (game.DisplayName != "Special Events")
                {
                    if (tempBroadcaster?.BroadcastSettings?.Game?.Id != game.Id)
                    {
                        throw new WrongCategoryException("Wrong game");
                    }
                }

                var stream = tempBroadcaster.Stream;

                if (Constant.TwitchDevice == TwitchDeviceType.ANDROID_APP)
                {
                    var payload = GetPayload(tempBroadcaster, stream, game, true);
                    await twitchGraphQlClient.SimulateWatchMobileAsync(payload);
                }
                else
                {
                    var payload = GetPayload(tempBroadcaster, stream, game, false);
                    await twitchGraphQlClient.SimulateWatchAsync(payload);
                }

                lastRequestTime = DateTime.Now;
            }

            // Twitch only counts the minutes above while the stream's segments are being requested.
            EnsureSegmentWatcher(broadcaster);
        }
        catch (StreamOffline)
        {
            throw;
        }
        catch (WrongCategoryException)
        {
            _logger.LogInformation("Watch request for {Login} is on a different category; switching.", broadcaster.Login);
            throw;
        }
        catch (TwitchAuthExpiredException)
        {
            throw;
        }
        catch (TwitchTransientException)
        {
            throw;
        }
        catch (OperationCanceledException ex) when (BotUser.CancellationTokenSource?.Token.IsCancellationRequested == true)
        {
            throw;
        }
        catch (OperationCanceledException ex)
        {
            _logger.LogWarning("Watch request for {Login} timed out.", broadcaster.Login);
            throw new TwitchTransientException($"Watch request for {broadcaster.Login} timed out.", null, ex);
        }
        catch (TimeoutException ex)
        {
            _logger.LogWarning("Watch request for {Login} timed out.", broadcaster.Login);
            throw new TwitchTransientException($"Watch request for {broadcaster.Login} timed out.", null, ex);
        }
        catch (HttpRequestException ex)
        {
            if (ex.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
            {
                _logger.LogInformation(
                    "Watch request for {Login} got HTTP {StatusCode}; treating stream as offline.",
                    broadcaster.Login, (int)ex.StatusCode.Value);
                throw new StreamOffline();
            }

            _logger.LogWarning(
                "Watch request for {Login} failed with a network/HTTP error ({Status}).",
                broadcaster.Login, ex.StatusCode is { } code ? $"HTTP {(int)code}" : "network error");
            throw new TwitchTransientException(
                $"Watch request for {broadcaster.Login} failed due to a network/HTTP error.", null, ex);
        }
        catch (Exception ex)
        {
            _logger.LogError("Watch request for {Login} failed ({ErrorType}).", broadcaster.Login, ex.GetType().Name);
            throw;
        }
    }

    private void EnsureSegmentWatcher(User broadcaster)
    {
        lock (segmentWatcherLock)
        {
            if (segmentWatcher is { IsRunning: true } && segmentWatcher.Login == broadcaster.Login)
            {
                segmentWatcher.Touch();
                return;
            }

            segmentWatcher?.Dispose();
            segmentWatcher = new HlsSegmentWatcher(broadcaster.Login, twitchGraphQlClient, _logger);
        }
    }

    public async Task<DropCurrentSession?> FakeWatchAsync(User broadcaster, Game game, int tryCount = 1)
    {
        _logger.LogDebug("Watching {seconds} seconds to ensure drops are registered...", (20 * tryCount));

        for (int i = 0; i < tryCount; i++)
        {
            await WatchStreamAsync(broadcaster, game);
            await Task.Delay(TimeSpan.FromSeconds(20));
            Close();
        }

        return await BotUser.TwitchRepository.FetchCurrentSessionContextAsync(broadcaster);
    }

    public void Close()
    {
        streamUrl = null;
        lastRequestTime = DateTime.MinValue;

        lock (segmentWatcherLock)
        {
            segmentWatcher?.Dispose();
            segmentWatcher = null;
        }
    }

    private string GetPayload(User broadcaster, Stream stream, Game game, bool onlyB64 = false)
    {
        var payload = new[]
        {
            new Dictionary<string, object>
            {
                ["event"] = "minute-watched",
                ["properties"] = new Dictionary<string, object>
                {
                    ["broadcast_id"] = stream.Id,
                    ["channel_id"] = broadcaster.Id,
                    ["channel"] = broadcaster.Login,
                    ["client_time"] = DateTime.UtcNow.ToString("o").Replace("+00:00", "Z"),
                    ["game"] = game.Name ?? game.DisplayName ?? "",
                    ["game_id"] = game.Id ?? "",
                    ["hidden"] = false,
                    ["is_live"] = true,
                    ["live"] = true,
                    ["logged_in"] = true,
                    ["minutes_logged"] = 1,
                    ["muted"] = false,
                    ["user_id"] = int.Parse(BotUser.Id),
                }
            }
        };
        
        var json = JsonSerializer.Serialize(payload);
        
        if (onlyB64)
        {
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(json));
        }
        
        var jsonBytes = Encoding.UTF8.GetBytes(json);
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            gzip.Write(jsonBytes, 0, jsonBytes.Length);
        }

        var compressedBytes = output.ToArray();
        var b64 = Convert.ToBase64String(compressedBytes);
        return b64;
    }
}