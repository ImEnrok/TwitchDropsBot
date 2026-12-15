using System.Globalization;
using System.Net;
using System.Net.Http.Headers;

namespace TwitchDropsBot.Core.Platform.Twitch.Repository;

public enum GqlFailureKind
{
    Auth,
    Transient,
    Fatal,
}

/// <summary>
/// Pure retry/error classification helper shared by the Twitch GraphQL transport and token validation.
/// </summary>
public sealed class GqlRetryPolicy
{
    public const int DefaultMaxAttempts = 3;
    public const double MaxDelaySeconds = 15;
    private const double BaseDelaySeconds = 1;
    private const double JitterFraction = 0.2;

    private readonly Random _random;

    public int MaxAttempts { get; }

    public GqlRetryPolicy(int maxAttempts = DefaultMaxAttempts, Random? random = null)
    {
        if (maxAttempts < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maxAttempts), maxAttempts, "Max attempts must be at least 1.");
        }

        MaxAttempts = maxAttempts;
        _random = random ?? Random.Shared;
    }

    public static GqlFailureKind Classify(HttpStatusCode statusCode)
    {
        if (statusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            return GqlFailureKind.Auth;
        }

        if (statusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests ||
            (int)statusCode >= 500 && (int)statusCode <= 599)
        {
            return GqlFailureKind.Transient;
        }

        return GqlFailureKind.Fatal;
    }

    public static GqlFailureKind Classify(Exception exception)
    {
        return exception switch
        {
            TimeoutException => GqlFailureKind.Transient,
            OperationCanceledException => GqlFailureKind.Transient,
            HttpRequestException => GqlFailureKind.Transient,
            _ => GqlFailureKind.Fatal,
        };
    }

    /// <summary>
    /// Returns the delay before the next retry. A server provided Retry-After value always wins.
    /// Otherwise the delay grows exponentially (1s, 2s, 4s...) up to 15s with additive jitter of 0-20%.
    /// </summary>
    public TimeSpan GetDelay(int attempt, TimeSpan? retryAfter = null)
    {
        if (attempt < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(attempt), attempt, "Attempt number is 1-based.");
        }

        if (retryAfter.HasValue)
        {
            return retryAfter.Value < TimeSpan.Zero ? TimeSpan.Zero : retryAfter.Value;
        }

        var exponent = Math.Min(attempt - 1, 30);
        var baseSeconds = Math.Min(MaxDelaySeconds, BaseDelaySeconds * Math.Pow(2, exponent));
        var jitterSeconds = baseSeconds * JitterFraction * _random.NextDouble();
        return TimeSpan.FromSeconds(baseSeconds + jitterSeconds);
    }

    public static TimeSpan? ParseRetryAfter(string? headerValue, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(headerValue))
        {
            return null;
        }

        var value = headerValue.Trim();

        if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds))
        {
            return TimeSpan.FromSeconds(seconds);
        }

        if (DateTimeOffset.TryParseExact(value, "r", CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var date))
        {
            var delay = date - now;
            return delay < TimeSpan.Zero ? TimeSpan.Zero : delay;
        }

        return null;
    }

    public static TimeSpan? ParseRetryAfter(RetryConditionHeaderValue? retryAfter, DateTimeOffset now)
    {
        if (retryAfter is null)
        {
            return null;
        }

        if (retryAfter.Delta.HasValue)
        {
            return retryAfter.Delta.Value < TimeSpan.Zero ? TimeSpan.Zero : retryAfter.Delta.Value;
        }

        if (retryAfter.Date.HasValue)
        {
            var delay = retryAfter.Date.Value - now;
            return delay < TimeSpan.Zero ? TimeSpan.Zero : delay;
        }

        return null;
    }

    public static bool IsPersistedQueryNotFound(IEnumerable<string>? errors)
    {
        if (errors is null)
        {
            return false;
        }

        foreach (var message in errors)
        {
            if (string.IsNullOrEmpty(message))
            {
                continue;
            }

            if (message.Contains("PersistedQueryNotFound", StringComparison.OrdinalIgnoreCase) ||
                message.Contains("persisted query not found", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
