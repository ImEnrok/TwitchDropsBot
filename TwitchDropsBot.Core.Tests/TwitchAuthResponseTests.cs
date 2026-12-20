using System.Net;
using System.Text.Json;
using TwitchDropsBot.Core.Platform.Twitch.Services;

namespace TwitchDropsBot.Core.Tests;

public class TwitchAuthResponseTests
{
    [Fact]
    public void ReadDeviceCodePollingOptions_UsesServerExpiresInAndInterval()
    {
        using var document = JsonDocument.Parse("{\"device_code\":\"code\",\"expires_in\":1800,\"interval\":7}");

        var options = TwitchAuthService.ReadDeviceCodePollingOptions(document.RootElement);

        Assert.Equal(1800, options.ExpiresInSeconds);
        Assert.Equal(7, options.IntervalSeconds);
    }

    [Fact]
    public void ReadDeviceCodePollingOptions_MissingFields_FallsBackToDefaults()
    {
        using var document = JsonDocument.Parse("{\"device_code\":\"code\"}");

        var options = TwitchAuthService.ReadDeviceCodePollingOptions(document.RootElement);

        Assert.Equal(1200, options.ExpiresInSeconds);
        Assert.Equal(5, options.IntervalSeconds);
    }

    [Theory]
    [InlineData("{\"expires_in\":0,\"interval\":0}")]
    [InlineData("{\"expires_in\":-10,\"interval\":-2}")]
    [InlineData("{\"expires_in\":\"1800\",\"interval\":\"7\"}")]
    [InlineData("{\"expires_in\":null,\"interval\":null}")]
    [InlineData("{\"expires_in\":1.5,\"interval\":2.5}")]
    public void ReadDeviceCodePollingOptions_InvalidValues_FallBackToDefaults(string json)
    {
        using var document = JsonDocument.Parse(json);

        var options = TwitchAuthService.ReadDeviceCodePollingOptions(document.RootElement);

        Assert.Equal(1200, options.ExpiresInSeconds);
        Assert.Equal(5, options.IntervalSeconds);
    }

    [Fact]
    public void ReadDeviceCodePollingOptions_NonObjectRoot_FallsBackToDefaults()
    {
        using var document = JsonDocument.Parse("[]");

        var options = TwitchAuthService.ReadDeviceCodePollingOptions(document.RootElement);

        Assert.Equal(1200, options.ExpiresInSeconds);
        Assert.Equal(5, options.IntervalSeconds);
    }

    [Fact]
    public void Classify_200Ok_WithToken_ReturnsSuccess()
    {
        var body = "{\"access_token\":\"test-token\",\"token_type\":\"bearer\"}";

        Assert.Equal(DeviceTokenResponseKind.Success,
            TwitchAuthService.ClassifyDeviceTokenResponse(HttpStatusCode.OK, body));
    }

    [Theory]
    [InlineData("authorization_pending", DeviceTokenResponseKind.Pending)]
    [InlineData("slow_down", DeviceTokenResponseKind.SlowDown)]
    [InlineData("expired_token", DeviceTokenResponseKind.Expired)]
    [InlineData("access_denied", DeviceTokenResponseKind.AccessDenied)]
    public void Classify_KnownOAuthError_ReturnsExpectedOutcome(string error, DeviceTokenResponseKind expected)
    {
        var body = $"{{\"status\":400,\"message\":\"something\",\"error\":\"{error}\"}}";

        Assert.Equal(expected, TwitchAuthService.ClassifyDeviceTokenResponse(HttpStatusCode.BadRequest, body));
    }

    [Theory]
    [InlineData("authorization_pending", DeviceTokenResponseKind.Pending)]
    [InlineData("slow_down", DeviceTokenResponseKind.SlowDown)]
    [InlineData("expired_token", DeviceTokenResponseKind.Expired)]
    [InlineData("access_denied", DeviceTokenResponseKind.AccessDenied)]
    public void Classify_KnownOAuthFailureInMessageField_ReturnsExpectedOutcome(string error, DeviceTokenResponseKind expected)
    {
        var body = $"{{\"status\":400,\"message\":\"{error}\"}}";

        Assert.Equal(expected, TwitchAuthService.ClassifyDeviceTokenResponse(HttpStatusCode.BadRequest, body));
    }

    [Theory]
    [InlineData("invalid_request")]
    [InlineData("")]
    [InlineData(123)]
    public void Classify_UnknownOrInvalidMessageField_ReturnsError(object message)
    {
        var body = $"{{\"status\":400,\"message\":{JsonSerializer.Serialize(message)}}}";

        Assert.Equal(DeviceTokenResponseKind.Error,
            TwitchAuthService.ClassifyDeviceTokenResponse(HttpStatusCode.BadRequest, body));
    }

    [Fact]
    public void Classify_OtherOAuthError_ReturnsError()
    {
        var body = "{\"status\":400,\"message\":\"invalid request\",\"error\":\"invalid_request\"}";

        Assert.Equal(DeviceTokenResponseKind.Error,
            TwitchAuthService.ClassifyDeviceTokenResponse(HttpStatusCode.BadRequest, body));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("{\"error\":null}")]
    [InlineData("{\"error\":\"\"}")]
    [InlineData("{\"error\":123}")]
    [InlineData(null)]
    public void Classify_InvalidOrMissingBody_ReturnsError(string? body)
    {
        Assert.Equal(DeviceTokenResponseKind.Error,
            TwitchAuthService.ClassifyDeviceTokenResponse(HttpStatusCode.BadRequest, body));
    }

    [Fact]
    public void Classify_ServerError_ReturnsError()
    {
        var body = "{\"status\":500,\"message\":\"server error\",\"error\":\"authorization_pending\"}";

        Assert.Equal(DeviceTokenResponseKind.Error,
            TwitchAuthService.ClassifyDeviceTokenResponse(HttpStatusCode.InternalServerError, body));
    }

    [Fact]
    public void Classify_UnauthorizedWithPendingBody_StillUsesOAuthErrorOnClientError()
    {
        var body = "{\"error\":\"authorization_pending\"}";

        Assert.Equal(DeviceTokenResponseKind.Pending,
            TwitchAuthService.ClassifyDeviceTokenResponse(HttpStatusCode.BadRequest, body));
    }
}
