using Microsoft.Extensions.Logging;
using TwitchDropsBot.Core.Platform.Shared.Services;
using TwitchDropsBot.Core.Platform.Twitch.Services;
using TwitchDropsBot.Core.Platform.Twitch.Settings;

namespace TwitchDropsBot.Console.Platform;

public class Twitch
{
    public static async Task<bool> AuthTwitchDeviceAsync(SettingsManager manager, ILogger logger, CancellationToken ct = default)
    {
        try
        {
            using var jsonResponse = await TwitchAuthService.GetCodeAsync(ct);
            if (!jsonResponse.RootElement.TryGetProperty("device_code", out var deviceCodeElement) ||
                !jsonResponse.RootElement.TryGetProperty("user_code", out var userCodeElement) ||
                !jsonResponse.RootElement.TryGetProperty("verification_uri", out var verificationUriElement))
            {
                logger.LogError("Failed to get device code.");
                return false;
            }

            var deviceCode = deviceCodeElement.GetString();
            var userCode = userCodeElement.GetString();
            var verificationUri = verificationUriElement.GetString();
            if (string.IsNullOrWhiteSpace(deviceCode) ||
                string.IsNullOrWhiteSpace(userCode) ||
                string.IsNullOrWhiteSpace(verificationUri))
            {
                logger.LogError("Failed to get device code.");
                return false;
            }

            var (expiresInSeconds, intervalSeconds) =
                TwitchAuthService.ReadDeviceCodePollingOptions(jsonResponse.RootElement);

            logger.LogInformation("Please go to {VerificationUri} and enter the code: {UserCode}", verificationUri, userCode);

            using var tokenResponse = await TwitchAuthService.CodeConfirmationAsync(
                deviceCode,
                logger,
                ct,
                expiresInSeconds: expiresInSeconds,
                initialIntervalSeconds: intervalSeconds);

            if (tokenResponse is null)
            {
                logger.LogError("Failed to authenticate the user.");
                return false;
            }

            if (!tokenResponse.RootElement.TryGetProperty("access_token", out var accessTokenElement))
            {
                logger.LogError("Failed to get secret.");
                return false;
            }

            var secret = accessTokenElement.GetString();
            if (string.IsNullOrWhiteSpace(secret))
            {
                logger.LogError("Failed to get secret.");
                return false;
            }

            var user = await TwitchAuthService.ClientSecretUserAsync(secret);
            if (string.IsNullOrWhiteSpace(user.Id) && string.IsNullOrWhiteSpace(user.Login))
            {
                logger.LogError("Failed to resolve the authenticated Twitch user.");
                return false;
            }

            // Save the user into config.json
            manager.Update(settings =>
            {
                settings.TwitchSettings.TwitchUsers.RemoveAll(x => x.Id == user.Id);
                settings.TwitchSettings.TwitchUsers.Add(user);
            });

            logger.LogInformation("Twitch account {Login} added successfully.", user.Login);
            return true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            logger.LogInformation("Twitch authentication cancelled.");
            return false;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Twitch authentication failed.");
            return false;
        }
    }
}
