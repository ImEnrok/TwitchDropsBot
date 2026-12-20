using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using TwitchDropsBot.Core.Platform.Shared.Exceptions;
using TwitchDropsBot.Core.Platform.Shared.Services;
using TwitchDropsBot.Core.Platform.Twitch.Repository;
using TwitchDropsBot.Core.Platform.Twitch.Settings;
using Constant = TwitchDropsBot.Core.Platform.Twitch.Utils.Constant;

namespace TwitchDropsBot.Core.Platform.Twitch.Services;

public enum DeviceTokenResponseKind
{
    Success,
    Pending,
    SlowDown,
    Expired,
    AccessDenied,
    Error,
}

public class TwitchAuthService
{
    // SMARTBOX (Android TV) client id: the only official client that still allows
    // external device-code login (Twitch disabled it for the Android app client id
    // in September 2026). Tokens issued for this client work with the bot's requests
    // (they are long-lived and accepted by GQL with the Android Client-Id header).
    private const string DeviceFlowClientId = "ue6666qo983tsx6so1t0vnawi233wa";
    private const int DefaultDeviceCodeLifetimeSeconds = 1200;
    private const int DefaultPollIntervalSeconds = 5;
    private const int SlowDownIntervalIncrementSeconds = 5;
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(20);

    private static readonly SocketsHttpHandler SharedHandler = new()
    {
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        MaxConnectionsPerServer = 10,
    };

    private static readonly HttpClient SharedHttpClient = new(SharedHandler, disposeHandler: false)
    {
        Timeout = RequestTimeout,
    };

    public static DeviceTokenResponseKind ClassifyDeviceTokenResponse(HttpStatusCode statusCode, string? responseBody)
    {
        if (statusCode == HttpStatusCode.OK)
        {
            return DeviceTokenResponseKind.Success;
        }

        if ((int)statusCode >= 500 || string.IsNullOrWhiteSpace(responseBody))
        {
            return DeviceTokenResponseKind.Error;
        }

        try
        {
            using var document = JsonDocument.Parse(responseBody);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return DeviceTokenResponseKind.Error;
            }

            // Twitch currently returns some device-flow errors as
            // {"status":400,"message":"authorization_pending"} instead of the OAuth
            // {"error":"authorization_pending"} shape. Accept both, preferring "error".
            var error = TryGetErrorCode(document.RootElement, "error")
                ?? TryGetErrorCode(document.RootElement, "message");
            if (string.IsNullOrWhiteSpace(error))
            {
                return DeviceTokenResponseKind.Error;
            }

            return error.Trim().ToLowerInvariant() switch
            {
                "authorization_pending" => DeviceTokenResponseKind.Pending,
                "slow_down" => DeviceTokenResponseKind.SlowDown,
                "expired_token" => DeviceTokenResponseKind.Expired,
                "access_denied" => DeviceTokenResponseKind.AccessDenied,
                _ => DeviceTokenResponseKind.Error,
            };
        }
        catch (JsonException)
        {
            return DeviceTokenResponseKind.Error;
        }
    }

    private static string? TryGetErrorCode(JsonElement root, string propertyName)
    {
        if (root.TryGetProperty(propertyName, out var element) &&
            element.ValueKind == JsonValueKind.String)
        {
            return element.GetString();
        }

        return null;
    }

    public static (int ExpiresInSeconds, int IntervalSeconds) ReadDeviceCodePollingOptions(JsonElement deviceCodeResponse)
    {
        return (
            ReadPositiveOption(deviceCodeResponse, "expires_in", DefaultDeviceCodeLifetimeSeconds),
            ReadPositiveOption(deviceCodeResponse, "interval", DefaultPollIntervalSeconds));
    }

    private static int ReadPositiveOption(JsonElement deviceCodeResponse, string propertyName, int fallback)
    {
        if (deviceCodeResponse.ValueKind == JsonValueKind.Object &&
            deviceCodeResponse.TryGetProperty(propertyName, out var element) &&
            element.ValueKind == JsonValueKind.Number &&
            element.TryGetInt32(out var value) &&
            value > 0)
        {
            return value;
        }

        return fallback;
    }

    public static async Task<JsonDocument> GetCodeAsync(CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://id.twitch.tv/oauth2/device");
        var content = new MultipartFormDataContent();

        content.Add(new StringContent(DeviceFlowClientId), "client_id");
        content.Add(
            new StringContent("channel_read chat:read user_blocks_edit user_blocks_read user_follows_edit user_read"),
            "scopes");
        request.Content = content;

        using var response = await SharedHttpClient.SendAsync(request, ct);

        response.EnsureSuccessStatusCode();

        var responseContent = await response.Content.ReadAsStringAsync(ct);

        return JsonDocument.Parse(responseContent);
    }

    public static async Task<JsonDocument?> CodeConfirmationAsync(
        string deviceCode,
        ILogger logger,
        CancellationToken? token = default,
        int expiresInSeconds = DefaultDeviceCodeLifetimeSeconds,
        int initialIntervalSeconds = DefaultPollIntervalSeconds,
        Action<DeviceTokenResponseKind>? onFailure = null)
    {
        var ct = token ?? CancellationToken.None;
        var lifetimeSeconds = expiresInSeconds > 0 ? expiresInSeconds : DefaultDeviceCodeLifetimeSeconds;
        var deadline = DateTimeOffset.UtcNow + TimeSpan.FromSeconds(lifetimeSeconds);
        var interval = TimeSpan.FromSeconds(initialIntervalSeconds > 0 ? initialIntervalSeconds : DefaultPollIntervalSeconds);

        while (true)
        {
            ct.ThrowIfCancellationRequested();

            var remaining = deadline - DateTimeOffset.UtcNow;
            if (remaining <= TimeSpan.Zero)
            {
                logger.LogWarning("Twitch device login timed out waiting for authorization.");
                onFailure?.Invoke(DeviceTokenResponseKind.Expired);
                return null;
            }

            // Never sleep past the device code deadline.
            var delay = interval <= remaining ? interval : remaining;
            await Task.Delay(delay, ct);

            if (DateTimeOffset.UtcNow >= deadline)
            {
                logger.LogWarning("Twitch device login timed out waiting for authorization.");
                onFailure?.Invoke(DeviceTokenResponseKind.Expired);
                return null;
            }

            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, "https://id.twitch.tv/oauth2/token");
                var content = new MultipartFormDataContent();

                content.Add(new StringContent(DeviceFlowClientId), "client_id");
                content.Add(new StringContent(deviceCode), "device_code");
                content.Add(new StringContent("urn:ietf:params:oauth:grant-type:device_code"), "grant_type");
                request.Content = content;

                using var response = await SharedHttpClient.SendAsync(request, ct);
                var responseContent = await response.Content.ReadAsStringAsync(ct);

                switch (ClassifyDeviceTokenResponse(response.StatusCode, responseContent))
                {
                    case DeviceTokenResponseKind.Success:
                        return JsonDocument.Parse(responseContent);
                    case DeviceTokenResponseKind.Pending:
                        logger.LogInformation("Waiting for user to authenticate...");
                        break;
                    case DeviceTokenResponseKind.SlowDown:
                        interval += TimeSpan.FromSeconds(SlowDownIntervalIncrementSeconds);
                        logger.LogDebug("Twitch requested slower device login polling; interval is now {Seconds} seconds.",
                            interval.TotalSeconds);
                        break;
                    case DeviceTokenResponseKind.Expired:
                        logger.LogWarning("Twitch device login code expired.");
                        onFailure?.Invoke(DeviceTokenResponseKind.Expired);
                        return null;
                    case DeviceTokenResponseKind.AccessDenied:
                        logger.LogWarning("Twitch device login was denied.");
                        onFailure?.Invoke(DeviceTokenResponseKind.AccessDenied);
                        return null;
                    default:
                        logger.LogError("Twitch device login failed with an unexpected OAuth error response.");
                        onFailure?.Invoke(DeviceTokenResponseKind.Error);
                        return null;
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (OperationCanceledException)
            {
                logger.LogWarning("Twitch device login poll timed out; retrying.");
            }
            catch (HttpRequestException ex)
            {
                logger.LogWarning(ex, "Twitch device login poll failed with a network error; retrying.");
            }
        }
    }

    public static async Task<TwitchUserSettings> ClientSecretUserAsync(string secret)
    {
        using var validateRequest = new HttpRequestMessage(HttpMethod.Get, "https://id.twitch.tv/oauth2/validate");
        validateRequest.Headers.TryAddWithoutValidation("Authorization", "OAuth " + secret);
        using var validateResponse = await SharedHttpClient.SendAsync(validateRequest);

        validateResponse.EnsureSuccessStatusCode();

        var responseContent = await validateResponse.Content.ReadAsStringAsync();
        using var jsonResponse = JsonDocument.Parse(responseContent);

        var userConfig = new TwitchUserSettings
        {
            ClientSecret = secret,
            Id = jsonResponse.RootElement.GetProperty("user_id").GetString() ?? string.Empty,
            Login = jsonResponse.RootElement.GetProperty("login").GetString() ?? string.Empty,
        };

        // Do request to TwitchClient URL to get the unique id
        using var siteRequest = new HttpRequestMessage(HttpMethod.Get, "https://m.twitch.tv");
        siteRequest.Headers.TryAddWithoutValidation("Accept", "*/*");

        using var siteResponse = await SharedHttpClient.SendAsync(siteRequest);

        siteResponse.EnsureSuccessStatusCode();

        // Get header set cookie and extract the unique id when Twitch sends one
        if (siteResponse.Headers.TryGetValues("Set-Cookie", out var setCookies))
        {
            foreach (var cookie in setCookies)
            {
                if (cookie.Contains("unique_id=", StringComparison.Ordinal))
                {
                    userConfig.UniqueId = cookie.Split(';').First().Split('=').Last();
                    break;
                }
            }
        }

        userConfig.FavouriteGames = new List<string>();
        userConfig.Enabled = true;

        return userConfig;
    }

    public static async Task<bool> ValidateTokenAsync(string token, CancellationToken ct = default)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "https://id.twitch.tv/oauth2/validate");
            request.Headers.TryAddWithoutValidation("Authorization", "OAuth " + token);
            using var response = await SharedHttpClient.SendAsync(request, ct);

            if (response.StatusCode == HttpStatusCode.OK)
            {
                return true;
            }

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                return false;
            }

            var retryAfter = GqlRetryPolicy.ParseRetryAfter(response.Headers.RetryAfter, DateTimeOffset.UtcNow);
            if (GqlRetryPolicy.Classify(response.StatusCode) == GqlFailureKind.Transient)
            {
                throw new TwitchTransientException(
                    $"Twitch token validation failed with HTTP {(int)response.StatusCode}.", retryAfter);
            }

            throw new TwitchTransientException(
                $"Twitch token validation returned an unexpected HTTP {(int)response.StatusCode} response.", retryAfter);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException ex)
        {
            throw new TwitchTransientException("Twitch token validation timed out.", null, ex);
        }
        catch (HttpRequestException ex)
        {
            throw new TwitchTransientException("Twitch token validation failed due to a network error.", null, ex);
        }
    }
}
