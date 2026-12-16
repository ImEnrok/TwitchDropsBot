using System.Collections.Concurrent;
using System.Drawing;
using System.Net.Http;
using System.Windows.Forms;
using TwitchDropsBot.Core;

namespace TwitchDropsBot.WinForms
{
    /// <summary>
    /// Small async image cache for Twitch drop and game artwork shown by the modern UI.
    /// Images are downloaded once, cached in memory and painted by owner controls via BeginInvoke.
    /// </summary>
    internal static class PulseImageCache
    {
        private static readonly HttpClient Http = CreateClient();
        private static readonly ConcurrentDictionary<string, Image> Cache = new(StringComparer.Ordinal);
        private static readonly ConcurrentDictionary<string, byte> Failed = new(StringComparer.Ordinal);
        private static readonly ConcurrentDictionary<string, byte> Loading = new(StringComparer.Ordinal);
        private static readonly ConcurrentDictionary<string, List<WeakReference<Control>>> Waiters = new(StringComparer.Ordinal);
        private static readonly SemaphoreSlim Gate = new(6, 6);

        private static HttpClient CreateClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("TwitchDropsBot/" + VersionHelper.GetUIVersion(typeof(PulseImageCache).Assembly));
            return client;
        }

        public static Image? Get(string? rawUrl, Control owner)
        {
            if (string.IsNullOrWhiteSpace(rawUrl))
                return null;
            var url = rawUrl.Trim();
            if (url.StartsWith("//", StringComparison.Ordinal))
                url = "https:" + url;
            if (!url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                return null;

            if (Cache.TryGetValue(url, out var image))
                return image;
            if (Failed.ContainsKey(url))
                return null;

            if (owner != null && !owner.IsDisposed && !owner.Disposing)
            {
                var list = Waiters.GetOrAdd(url, _ => new List<WeakReference<Control>>());
                lock (list)
                {
                    bool already = false;
                    for (int i = list.Count - 1; i >= 0; i--)
                    {
                        if (!list[i].TryGetTarget(out var target) || target == null || target.IsDisposed)
                        {
                            list.RemoveAt(i);
                            continue;
                        }
                        if (ReferenceEquals(target, owner))
                        {
                            already = true;
                            break;
                        }
                    }
                    if (!already)
                        list.Add(new WeakReference<Control>(owner));
                }
            }

            if (Loading.TryAdd(url, 1))
                _ = Task.Run(() => LoadAsync(url));
            return null;
        }

        private static async Task LoadAsync(string url)
        {
            Image? loaded = null;
            try
            {
                await Gate.WaitAsync().ConfigureAwait(false);
                try
                {
                    using var response = await Http.GetAsync(url).ConfigureAwait(false);
                    if (!response.IsSuccessStatusCode)
                    {
                        Failed[url] = 1;
                        return;
                    }
                    var bytes = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                    if (bytes.Length == 0)
                    {
                        Failed[url] = 1;
                        return;
                    }
                    using var stream = new MemoryStream(bytes);
                    using var temp = Image.FromStream(stream);
                    loaded = new Bitmap(temp);
                    if (Cache.Count < 800)
                        Cache[url] = loaded;
                }
                finally
                {
                    Gate.Release();
                }
            }
            catch
            {
                Failed[url] = 1;
            }
            finally
            {
                Loading.TryRemove(url, out _);
            }

            if (Waiters.TryRemove(url, out var waiters))
            {
                foreach (var weak in waiters)
                {
                    if (!weak.TryGetTarget(out var control) || control == null || control.IsDisposed || control.Disposing)
                        continue;
                    try
                    {
                        if (control.IsHandleCreated)
                            control.BeginInvoke(new Action(control.Invalidate));
                    }
                    catch
                    {
                    }
                }
            }
        }
    }
}
