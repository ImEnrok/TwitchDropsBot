using Microsoft.Extensions.Logging;
using TwitchDropsBot.Console.Helpers;
using TwitchDropsBot.Core.Platform.Kick.Services;
using TwitchDropsBot.Core.Platform.Kick.Settings;
using TwitchDropsBot.Core.Platform.Shared.Services;

namespace TwitchDropsBot.Console.Platform;

public class Kick
{
    public static async Task<bool> AuthKickDeviceAsync(ILogger logger, SettingsManager manager, CancellationToken ct = default)
    {
        try
        {
            var (guid, code, url) = KickAuthService.CreateLoginUrl();

            logger.LogInformation("Please, open this link with the Kick mobile app");
            logger.LogInformation(url);
            QrConsoleHelper.DisplayQrCode(url, "Scan this QR code with your phone:");

            var pollService = new KickAuthPollService();

            var token = await pollService.PollAuthenticateAsync(logger, guid, code, ct: ct);

            if (token is null)
            {
                logger.LogError("Failed to authenticate the Kick account.");
                return false;
            }

            var (id, username) = await pollService.GetUserInfo(token, ct);

            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(username))
            {
                logger.LogError("Failed to read the authenticated Kick user profile.");
                return false;
            }

            var userConfig = new KickUserSettings
            {
                Login = username,
                Id = id,
                BearerToken = token,
                Enabled = true
            };

            manager.Update(settings =>
            {
                settings.KickSettings.KickUsers.RemoveAll(x => x.Id == userConfig.Id);
                settings.KickSettings.KickUsers.Add(userConfig);
            });

            logger.LogInformation("Kick account {Login} added successfully.", username);
            return true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            logger.LogInformation("Kick authentication cancelled.");
            return false;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Kick authentication failed.");
            return false;
        }
    }
}
