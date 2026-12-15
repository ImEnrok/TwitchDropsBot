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
            ApplyLocalization();
            this.Load += AuthDevice_Load;
            this.FormClosing += AuthDevice_FormClosing;
            this.Disposed += AuthDevice_Disposed;
        }

        private static string L(string key, params object[] args) => LocalizationService.T(key, args);

        private void ApplyLocalization()
        {
            Text = L("auth.title");
            AuthStatus.Text = L("auth.status.waiting");
            AuthCode.Text = L("auth.code.initial");
            buttonCancel.Text = L("auth.cancel");
        }

        private void linkLabel1_LinkClicked(object? sender, LinkLabelLinkClickedEventArgs e)
        {
            var userCode = code;
            if (string.IsNullOrWhiteSpace(userCode))
            {
                SetStatus(L("auth.status.codeNotReady"));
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
                SetStatus(L("auth.status.openFailed"));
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
            ThemeManager.Apply(this);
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
                SetStatus(L("auth.error.generic"));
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
                PostUi(() => SetStatus(L("auth.error.noDeviceCode")));
                return;
            }

            code = userCode;
            var (expiresInSeconds, intervalSeconds) = TwitchAuthService.ReadDeviceCodePollingOptions(root);
            var activateUri = string.IsNullOrWhiteSpace(verificationUri) ? DefaultVerificationUri : verificationUri!;

            PostUi(() =>
            {
                AuthCode.Text = L("auth.code.enter", code);
                AuthCode.TextAlign = ContentAlignment.MiddleCenter;
                AuthStatus.Text = L("auth.status.waiting");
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
                    DeviceTokenResponseKind.Expired => L("auth.error.expired"),
                    DeviceTokenResponseKind.AccessDenied => L("auth.error.denied"),
                    _ => L("auth.error.failed")
                };
                _logger.LogInformation("Twitch device login did not complete: {FailureKind}", failureKind);
                PostUi(() => SetStatus(message));
                return;
            }

            var secret = ReadString(tokenResponse.RootElement, "access_token");
            if (string.IsNullOrWhiteSpace(secret))
            {
                PostUi(() => SetStatus(L("auth.error.noToken")));
                return;
            }

            CheckCancellation();
            var user = await TwitchAuthService.ClientSecretUserAsync(secret!);
            CheckCancellation();
            if (string.IsNullOrWhiteSpace(user.Id))
            {
                PostUi(() => SetStatus(L("auth.error.noUser")));
                return;
            }

            _settingsManager.Update(settings => TwitchAccountSettingsEditor.Upsert(settings, user));
            AddedUser = user;

            PostUi(() =>
            {
                if (IsDisposed || Disposing)
                    return;

                AuthStatus.Text = L("auth.status.success");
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
