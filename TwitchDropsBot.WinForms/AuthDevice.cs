using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TwitchDropsBot.Core.Platform.Shared.Settings;
using TwitchDropsBot.Core.Platform.Twitch.Services;
using TwitchDropsBot.Core.Platform.Twitch.Settings;

namespace TwitchDropsBot.WinForms
{
    public partial class AuthDevice : Form
    {
        private const string DefaultVerificationUri = "https://www.twitch.tv/activate";

        private string? code;
        private string? verificationUri;
        private CancellationTokenSource? cts;
        private bool _ctsDisposed;
        private bool _authStarted;
        private bool _closing;
        private IOptionsMonitor<BotSettings> config;
        private ILogger _logger;
        private SettingsManager _settingsManager;

        public TwitchUserSettings? AddedUser { get; private set; }

        public AuthDevice(IOptionsMonitor<BotSettings> botSettings, ILogger logger, SettingsManager settingsManager)
        {
            config = botSettings;
            _logger = logger;
            _settingsManager = settingsManager;
            InitializeComponent();
            this.Load += AuthDevice_Load;
            this.FormClosing += AuthDevice_FormClosing;
            this.Disposed += AuthDevice_Disposed;
        }

        private void linkLabel1_LinkClicked(object? sender, LinkLabelLinkClickedEventArgs e)
        {
            var userCode = code;
            if (string.IsNullOrWhiteSpace(userCode))
            {
                SetStatus("Please wait until the code is ready.");
                return;
            }

            var baseUri = string.IsNullOrWhiteSpace(verificationUri) ? DefaultVerificationUri : verificationUri!;
            var separator = baseUri.Contains('?') ? "&" : "?";
            var target = $"{baseUri}{separator}device-code={Uri.EscapeDataString(userCode)}";

            try
            {
                Process.Start(new ProcessStartInfo(target)
                {
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Unable to open Twitch activation page.");
                SetStatus("Unable to open the activation page in your browser.");
            }
        }

        private void buttonCancel_Click(object? sender, EventArgs e)
        {
            CancelPendingAuthentication();
            if (IsDisposed || Disposing)
                return;

            DialogResult = DialogResult.Cancel;
            Close();
        }

        private async void AuthDevice_Load(object? sender, EventArgs e)
        {
            if (_authStarted)
                return;
            _authStarted = true;

            if (_closing || IsDisposed || Disposing)
                return;

            cts = new CancellationTokenSource();
            var token = cts.Token;
            try
            {
                await AuthenticateDeviceAsync(token);
            }
            catch (OperationCanceledException)
            {
                _logger.LogInformation("Twitch device login cancelled.");
            }
            catch (ObjectDisposedException)
            {
                // The dialog was closed while a request was completing.
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Twitch device login failed.");
                SetStatus("An error occurred while signing in. Please try again.");
            }
        }

        private void AuthDevice_FormClosing(object? sender, FormClosingEventArgs e)
        {
            _closing = true;
            CancelPendingAuthentication();
            if (DialogResult == DialogResult.None)
                DialogResult = DialogResult.Cancel;
        }

        private void AuthDevice_Disposed(object? sender, EventArgs e)
        {
            _closing = true;
            CancelPendingAuthentication();
            if (_ctsDisposed)
                return;

            _ctsDisposed = true;
            try
            {
                cts?.Dispose();
            }
            catch (ObjectDisposedException)
            {
            }
            cts = null;
        }

        private void CancelPendingAuthentication()
        {
            var source = cts;
            if (source == null || _ctsDisposed)
                return;

            try
            {
                if (!source.IsCancellationRequested)
                    source.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
            catch (AggregateException)
            {
                // A callback registered on the token threw while cancelling; polling still observes cancellation.
            }
        }

        private async Task AuthenticateDeviceAsync(CancellationToken token)
        {
            void CheckCancellation() => token.ThrowIfCancellationRequested();

            CheckCancellation();
            using var codeResponse = await TwitchAuthService.GetCodeAsync(token);
            CheckCancellation();

            var root = codeResponse.RootElement;
            var deviceCode = ReadString(root, "device_code");
            var userCode = ReadString(root, "user_code");
            verificationUri = ReadString(root, "verification_uri");

            if (string.IsNullOrWhiteSpace(deviceCode) || string.IsNullOrWhiteSpace(userCode))
            {
                PostUi(() => SetStatus("Twitch did not return a device code. Please try again."));
                return;
            }

            code = userCode;
            var (expiresInSeconds, intervalSeconds) = TwitchAuthService.ReadDeviceCodePollingOptions(root);
            var activateUri = string.IsNullOrWhiteSpace(verificationUri) ? DefaultVerificationUri : verificationUri!;

            PostUi(() =>
            {
                AuthCode.Text = $"Please enter the code: {code}";
                AuthCode.TextAlign = ContentAlignment.MiddleCenter;
                AuthStatus.Text = "Waiting for user to authenticate...";
                linkLabel1.Text = activateUri;
            });

            CheckCancellation();
            var failureKind = DeviceTokenResponseKind.Error;
            using var tokenResponse = await TwitchAuthService.CodeConfirmationAsync(
                deviceCode!,
                _logger,
                token,
                expiresInSeconds,
                intervalSeconds,
                kind => failureKind = kind);
            CheckCancellation();

            if (tokenResponse == null)
            {
                var message = failureKind switch
                {
                    DeviceTokenResponseKind.Expired => "The login code expired. Please close this window and try again.",
                    DeviceTokenResponseKind.AccessDenied => "Sign in was denied on Twitch. Please try again.",
                    _ => "Twitch login failed. Please close this window and try again."
                };
                _logger.LogInformation("Twitch device login did not complete: {FailureKind}", failureKind);
                PostUi(() => SetStatus(message));
                return;
            }

            var secret = ReadString(tokenResponse.RootElement, "access_token");
            if (string.IsNullOrWhiteSpace(secret))
            {
                PostUi(() => SetStatus("Twitch did not return an access token. Please try again."));
                return;
            }

            CheckCancellation();
            var user = await TwitchAuthService.ClientSecretUserAsync(secret!);
            CheckCancellation();
            if (string.IsNullOrWhiteSpace(user.Id))
            {
                PostUi(() => SetStatus("Twitch did not return account details. Please try again."));
                return;
            }

            _settingsManager.Update(settings => TwitchAccountSettingsEditor.Upsert(settings, user));
            AddedUser = user;

            PostUi(() =>
            {
                if (IsDisposed || Disposing)
                    return;

                AuthStatus.Text = "Signed in successfully.";
                DialogResult = DialogResult.OK;
                Close();
            });
        }

        private void SetStatus(string message)
        {
            if (IsDisposed || Disposing)
                return;

            PostUi(() =>
            {
                if (AuthStatus != null && !AuthStatus.IsDisposed)
                    AuthStatus.Text = message;
            });
        }

        private void PostUi(Action action)
        {
            if (IsDisposed || Disposing)
                return;

            try
            {
                if (IsHandleCreated && InvokeRequired)
                {
                    BeginInvoke(new Action(() =>
                    {
                        if (!IsDisposed && !Disposing)
                            action();
                    }));
                    return;
                }

                if (IsHandleCreated)
                    action();
            }
            catch (ObjectDisposedException)
            {
            }
            catch (InvalidOperationException)
            {
            }
        }

        private static string? ReadString(JsonElement element, string propertyName)
        {
            if (element.ValueKind == JsonValueKind.Object &&
                element.TryGetProperty(propertyName, out var property) &&
                property.ValueKind == JsonValueKind.String)
            {
                return property.GetString();
            }

            return null;
        }
    }
}
