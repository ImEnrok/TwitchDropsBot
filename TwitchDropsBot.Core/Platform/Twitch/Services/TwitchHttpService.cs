using System.Net.Http.Headers;
using TwitchDropsBot.Core.Platform.Twitch.Bot;
using TwitchDropsBot.Core.Platform.Twitch.Device;
using Constant = TwitchDropsBot.Core.Platform.Twitch.Utils.Constant;

namespace TwitchDropsBot.Core.Platform.Twitch.Services;

public class TwitchHttpService
{
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(20);
    private static readonly SocketsHttpHandler SharedHandler = new()
    {
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        MaxConnectionsPerServer = 10,
    };

    public HttpClient HttpClient { get; }
    private TwitchDevice twitchDevice;

    public TwitchHttpService(TwitchUser? twitchUser = null)
    {
        twitchDevice = Constant.TwitchDevice;
        HttpClient = new HttpClient(SharedHandler, disposeHandler: false)
        {
            Timeout = RequestTimeout,
        };

        if (twitchUser is not null)
        {
            var userAgent = twitchDevice.UserAgents[new Random().Next(twitchDevice.UserAgents.Count)];
            HttpClient.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("OAuth", twitchUser.ClientSecret);
            HttpClient.DefaultRequestHeaders.Add("Client-Id", twitchDevice.ClientID);
            HttpClient.DefaultRequestHeaders.Add("Origin", twitchDevice.URL);
            HttpClient.DefaultRequestHeaders.Add("Referer", twitchDevice.URL);
            HttpClient.DefaultRequestHeaders.Add("User-Agent", userAgent);
        }
    }

    public async Task<HttpResponseMessage> GetAsync(string url, Dictionary<string, string>? headers = null)
    {
        var response = await this.HttpClient.GetAsync(url);
        response.EnsureSuccessStatusCode();
        return response;
    }
}
