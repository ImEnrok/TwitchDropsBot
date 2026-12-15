using System.Net;
using TwitchDropsBot.Core.Platform.Twitch.WatchManager;

namespace TwitchDropsBot.Core.Tests;

public class HlsPlaylistTests
{
    private static readonly Uri BaseUrl = new("https://video.example.invalid/live/index.m3u8?sig=secret");

    [Fact]
    public void ParseMediaPlaylist_ReturnsSegmentUris()
    {
        const string playlist = "#EXTM3U\n#EXT-X-TARGETDURATION:2\n#EXTINF:2.0,\nseg1.ts\n#EXTINF:2.0,\nseg2.ts\n";

        var urls = HlsSegmentWatcher.ParsePlaylist(playlist, BaseUrl, master: false);

        Assert.Equal(2, urls.Count);
        Assert.Equal("https://video.example.invalid/live/seg1.ts", urls[0].AbsoluteUri);
        Assert.Equal("https://video.example.invalid/live/seg2.ts", urls[1].AbsoluteUri);
    }

    [Fact]
    public void ParsePlaylist_MasterPlaylist_ReturnsVariants()
    {
        const string playlist = "#EXTM3U\n#EXT-X-STREAM-INF:BANDWIDTH=1000\nlow.m3u8\n#EXT-X-STREAM-INF:BANDWIDTH=2000\nhigh.m3u8\n";

        var urls = HlsSegmentWatcher.ParsePlaylist(playlist, BaseUrl, master: true);

        Assert.Equal(2, urls.Count);
        Assert.EndsWith("/live/low.m3u8", urls[0].AbsoluteUri);
        Assert.EndsWith("/live/high.m3u8", urls[1].AbsoluteUri);
    }

    [Fact]
    public void IsPlaylistEndList_DetectsTag()
    {
        Assert.True(HlsSegmentWatcher.IsPlaylistEndList("#EXTM3U\n#EXTINF:2.0,\nseg.ts\n#EXT-X-ENDLIST\n"));
        Assert.True(HlsSegmentWatcher.IsPlaylistEndList("#EXTM3U\r\n#EXT-X-ENDLIST  \r\n"));
        Assert.False(HlsSegmentWatcher.IsPlaylistEndList("#EXTM3U\n#EXTINF:2.0,\nseg.ts\n"));
        Assert.False(HlsSegmentWatcher.IsPlaylistEndList(string.Empty));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Gone)]
    public void IsExpiredPlaylistStatus_ReturnsTrueForExpiryStatuses(HttpStatusCode status)
    {
        Assert.True(HlsSegmentWatcher.IsExpiredPlaylistStatus(status));
    }

    [Theory]
    [InlineData(HttpStatusCode.OK)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public void IsExpiredPlaylistStatus_ReturnsFalseForOtherStatuses(HttpStatusCode status)
    {
        Assert.False(HlsSegmentWatcher.IsExpiredPlaylistStatus(status));
    }
}
