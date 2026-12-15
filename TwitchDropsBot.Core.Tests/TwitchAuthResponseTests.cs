using System.Net;
using TwitchDropsBot.Core.Platform.Twitch.Services;

namespace TwitchDropsBot.Core.Tests;

public class TwitchAuthResponseTests
{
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
