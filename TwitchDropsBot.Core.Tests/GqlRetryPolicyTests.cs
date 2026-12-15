using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using TwitchDropsBot.Core.Platform.Twitch.Repository;

namespace TwitchDropsBot.Core.Tests;

public class GqlRetryPolicyTests
{
    private sealed class FixedRandom : Random
    {
        private readonly double _value;

        public FixedRandom(double value)
        {
            _value = value;
        }

        public override double NextDouble() => _value;
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, GqlFailureKind.Auth)]
    [InlineData(HttpStatusCode.Forbidden, GqlFailureKind.Auth)]
    [InlineData(HttpStatusCode.RequestTimeout, GqlFailureKind.Transient)]
    [InlineData(HttpStatusCode.TooManyRequests, GqlFailureKind.Transient)]
    [InlineData(HttpStatusCode.InternalServerError, GqlFailureKind.Transient)]
    [InlineData(HttpStatusCode.BadGateway, GqlFailureKind.Transient)]
    [InlineData(HttpStatusCode.ServiceUnavailable, GqlFailureKind.Transient)]
    [InlineData(HttpStatusCode.GatewayTimeout, GqlFailureKind.Transient)]
    [InlineData(HttpStatusCode.BadRequest, GqlFailureKind.Fatal)]
    [InlineData(HttpStatusCode.NotFound, GqlFailureKind.Fatal)]
    [InlineData(HttpStatusCode.MethodNotAllowed, GqlFailureKind.Fatal)]
    [InlineData(HttpStatusCode.UnprocessableEntity, GqlFailureKind.Fatal)]
    public void ClassifyStatusCode_ReturnsExpectedKind(HttpStatusCode statusCode, GqlFailureKind expected)
    {
        Assert.Equal(expected, GqlRetryPolicy.Classify(statusCode));
    }

    [Fact]
    public void ClassifyException_HttpRequestException_IsTransient()
    {
        Assert.Equal(GqlFailureKind.Transient, GqlRetryPolicy.Classify(new HttpRequestException("network")));
    }

    [Fact]
    public void ClassifyException_TimeoutException_IsTransient()
    {
        Assert.Equal(GqlFailureKind.Transient, GqlRetryPolicy.Classify(new TimeoutException("timeout")));
    }

    [Fact]
    public void ClassifyException_TaskCanceledException_IsTransient()
    {
        Assert.Equal(GqlFailureKind.Transient, GqlRetryPolicy.Classify(new TaskCanceledException("timeout")));
    }

    [Fact]
    public void ClassifyException_OperationCanceledException_IsTransient()
    {
        Assert.Equal(GqlFailureKind.Transient, GqlRetryPolicy.Classify(new OperationCanceledException("timeout")));
    }

    [Fact]
    public void ClassifyException_InvalidOperationException_IsFatal()
    {
        Assert.Equal(GqlFailureKind.Fatal, GqlRetryPolicy.Classify(new InvalidOperationException("bug")));
    }

    [Fact]
    public void ClassifyException_JsonException_IsFatal()
    {
        Assert.Equal(GqlFailureKind.Fatal, GqlRetryPolicy.Classify(new JsonException("bad json")));
    }

    [Fact]
    public void MaxAttempts_DefaultsToThree()
    {
        Assert.Equal(3, GqlRetryPolicy.DefaultMaxAttempts);
        Assert.Equal(3, new GqlRetryPolicy().MaxAttempts);
    }

    [Fact]
    public void MaxAttempts_CanBeConfigured()
    {
        Assert.Equal(5, new GqlRetryPolicy(5).MaxAttempts);
    }

    [Theory]
    [InlineData(0, typeof(ArgumentOutOfRangeException))]
    [InlineData(-1, typeof(ArgumentOutOfRangeException))]
    public void Constructor_NonPositiveMaxAttempts_Throws(int maxAttempts, Type exceptionType)
    {
        Assert.Throws(exceptionType, () => new GqlRetryPolicy(maxAttempts));
    }

    [Theory]
    [InlineData(1, 1.0)]
    [InlineData(2, 2.0)]
    [InlineData(3, 4.0)]
    [InlineData(4, 8.0)]
    [InlineData(5, 15.0)]
    [InlineData(8, 15.0)]
    public void GetDelay_ExponentialBackoffWithoutJitter_IsCapped(int attempt, double expectedSeconds)
    {
        var policy = new GqlRetryPolicy(random: new FixedRandom(0.0));

        Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), policy.GetDelay(attempt));
    }

    [Theory]
    [InlineData(1, 1.2)]
    [InlineData(3, 4.8)]
    [InlineData(6, 18.0)]
    public void GetDelay_AppliesJitterFromInjectedRandom(int attempt, double expectedMaxSeconds)
    {
        var policy = new GqlRetryPolicy(random: new FixedRandom(1.0));

        Assert.Equal(TimeSpan.FromSeconds(expectedMaxSeconds), policy.GetDelay(attempt));
    }

    [Fact]
    public void GetDelay_SameSeed_ProducesSameJitterWithinBounds()
    {
        var first = new GqlRetryPolicy(random: new Random(1234));
        var second = new GqlRetryPolicy(random: new Random(1234));

        var firstDelay = first.GetDelay(3);
        var secondDelay = second.GetDelay(3);

        Assert.Equal(firstDelay, secondDelay);
        Assert.InRange(firstDelay, TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(4.8));
    }

    [Fact]
    public void GetDelay_NonPositiveAttempt_Throws()
    {
        var policy = new GqlRetryPolicy();

        Assert.Throws<ArgumentOutOfRangeException>(() => policy.GetDelay(0));
    }

    [Fact]
    public void GetDelay_RetryAfter_OverridesBackoff()
    {
        var policy = new GqlRetryPolicy(random: new FixedRandom(1.0));

        Assert.Equal(TimeSpan.FromSeconds(42), policy.GetDelay(1, TimeSpan.FromSeconds(42)));
    }

    [Fact]
    public void GetDelay_ZeroRetryAfter_OverridesBackoff()
    {
        var policy = new GqlRetryPolicy(random: new FixedRandom(1.0));

        Assert.Equal(TimeSpan.Zero, policy.GetDelay(1, TimeSpan.Zero));
    }

    [Theory]
    [InlineData("5", 5)]
    [InlineData("0", 0)]
    [InlineData("120", 120)]
    public void ParseRetryAfter_Seconds_ParsesDelta(string header, int expectedSeconds)
    {
        var now = new DateTimeOffset(2026, 10, 21, 7, 0, 0, TimeSpan.Zero);

        Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), GqlRetryPolicy.ParseRetryAfter(header, now));
    }

    [Fact]
    public void ParseRetryAfter_HttpDate_ParsesRelativeToNow()
    {
        var now = new DateTimeOffset(2015, 10, 21, 7, 27, 0, TimeSpan.Zero);

        var delay = GqlRetryPolicy.ParseRetryAfter("Wed, 21 Oct 2015 07:28:00 GMT", now);

        Assert.Equal(TimeSpan.FromSeconds(60), delay);
    }

    [Fact]
    public void ParseRetryAfter_HttpDateInPast_ReturnsZero()
    {
        var now = new DateTimeOffset(2015, 10, 21, 7, 29, 0, TimeSpan.Zero);

        var delay = GqlRetryPolicy.ParseRetryAfter("Wed, 21 Oct 2015 07:28:00 GMT", now);

        Assert.Equal(TimeSpan.Zero, delay);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("-1")]
    [InlineData("1.5")]
    [InlineData("garbage")]
    public void ParseRetryAfter_InvalidValue_ReturnsNull(string? header)
    {
        var now = new DateTimeOffset(2026, 10, 21, 7, 0, 0, TimeSpan.Zero);

        Assert.Null(GqlRetryPolicy.ParseRetryAfter(header, now));
    }

    [Fact]
    public void ParseRetryAfter_RetryConditionHeader_DeltaAndDate()
    {
        var now = new DateTimeOffset(2015, 10, 21, 7, 27, 0, TimeSpan.Zero);

        Assert.Equal(TimeSpan.FromSeconds(7),
            GqlRetryPolicy.ParseRetryAfter(new RetryConditionHeaderValue(TimeSpan.FromSeconds(7)), now));
        Assert.Equal(TimeSpan.FromSeconds(60),
            GqlRetryPolicy.ParseRetryAfter(
                new RetryConditionHeaderValue(new DateTimeOffset(2015, 10, 21, 7, 28, 0, TimeSpan.Zero)), now));
        Assert.Null(GqlRetryPolicy.ParseRetryAfter((RetryConditionHeaderValue?)null, now));
    }

    [Theory]
    [InlineData("PersistedQueryNotFound")]
    [InlineData("PersistedQueryNotFound: query hash mismatch")]
    [InlineData("persisted query not found")]
    [InlineData("PERSISTEDQUERYNOTFOUND")]
    public void IsPersistedQueryNotFound_RecognizesMessage(string message)
    {
        Assert.True(GqlRetryPolicy.IsPersistedQueryNotFound(new[] { message }));
    }

    [Fact]
    public void IsPersistedQueryNotFound_ChecksAllMessages()
    {
        Assert.True(GqlRetryPolicy.IsPersistedQueryNotFound(new[] { "other error", "PersistedQueryNotFound" }));
    }

    [Theory]
    [InlineData("Something else")]
    [InlineData("")]
    public void IsPersistedQueryNotFound_UnrelatedMessage_ReturnsFalse(string message)
    {
        Assert.False(GqlRetryPolicy.IsPersistedQueryNotFound(new[] { message }));
    }

    [Fact]
    public void IsPersistedQueryNotFound_NullOrEmpty_ReturnsFalse()
    {
        Assert.False(GqlRetryPolicy.IsPersistedQueryNotFound(null));
        Assert.False(GqlRetryPolicy.IsPersistedQueryNotFound(Array.Empty<string>()));
    }
}
