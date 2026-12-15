using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Serilog;
using TwitchDropsBot.Core;
using TwitchDropsBot.Core.Platform.Shared.Helpers;
using TwitchDropsBot.Core.Platform.Shared.Services;
using TwitchDropsBot.Core.Platform.Shared.Services.Extensions;
using TwitchDropsBot.Core.Platform.Shared.Settings;

namespace TwitchDropsBot.WinForms
{
    internal static class Program
    {
        /// <summary>
        ///  The main entry point for the application.
        /// </summary>
        [STAThread]
        static void Main(string[] args)
        {
            var launchArguments = LaunchArguments.Parse(args);
            var configFilePath = ConfigPathHelper.GetConfigFilePath("config.json"); // bot dynamic config
            var settingsManager = new SettingsManager(configFilePath);
            try
            {
                var startupSettings = settingsManager.Read();
                LocalizationService.SetLanguage(startupSettings.Language);
                ThemeManager.ApplyTheme(ThemeManager.ParseMode(startupSettings.Theme));
            }
            catch
            {
                LocalizationService.SetLanguage("en");
                ThemeManager.ApplyTheme(ThemeMode.System);
            }

            // Prevent multiple instances (they would fight over the same accounts and log files)
            using var singleInstance = new Mutex(true, "TwitchDropsBot.SingleInstance", out var isNewInstance);

            if (!isNewInstance)
            {
                MessageBox.Show(LocalizationService.T("app.alreadyRunning"), LocalizationService.T("app.title"),
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var builder = new ConfigurationBuilder()
                .AddJsonFile("appsettings.json", false, true)
                .AddJsonFile("appsettings.Development.json", true, true);

            var configuration = builder.Build();

            var botBuilder = new ConfigurationBuilder()
                .AddJsonFile(configFilePath, optional: false, reloadOnChange: true);

            var botConfiguration = botBuilder.Build();

            var services = new ServiceCollection();

            var logDirectory = ConfigPathHelper.GetLogsDirectory();
            var systemLogPath = Path.Combine(logDirectory, "system-log.log");

            Log.Logger = new LoggerConfiguration()
                .ReadFrom.Configuration(configuration)
                .WriteTo.File(
                    systemLogPath,
                    rollingInterval: RollingInterval.Day,
                    fileSizeLimitBytes: 10L * 1024 * 1024,
                    rollOnFileSizeLimit: true,
                    retainedFileCountLimit: 14)
                .CreateLogger();

            services.AddLogging(loggingBuilder =>
                loggingBuilder.ClearProviders()
                    .AddSerilog(Log.Logger, dispose: true));

            services.AddSingleton<IConfiguration>(configuration);
            services.Configure<BotSettings>(botConfiguration);
            services.AddSingleton<IOptionsChangeTokenSource<BotSettings>>(
                new ConfigurationChangeTokenSource<BotSettings>(Options.DefaultName, botConfiguration));
            
            services.AddBotService();
            services.AddTwitchService();
            services.AddKickService();
            
            services.AddSingleton(launchArguments);
            services.AddTransient<MainForm>();


            services.AddSingleton(settingsManager);

            using var provider = services.BuildServiceProvider();
            
            // To customize application configuration such as set high DPI settings or default font,
            // see https://aka.ms/applicationconfiguration.
            ApplicationConfiguration.Initialize();

            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (_, e) =>
            {
                Log.Error(e.Exception, "Unhandled exception on the UI thread");
            };
            TaskScheduler.UnobservedTaskException += (_, e) =>
            {
                Log.Error(e.Exception, "Unobserved task exception");
                e.SetObserved();
            };

            try
            {
#if RELEASE
                try
                {
                    Application.Run(provider.GetRequiredService<MainForm>());
                }
                catch (Exception e)
                {
                    var logger = provider.GetRequiredService<ILogger<MainForm>>();
                    logger.LogError(e, e.Message);
                    Log.CloseAndFlush();
                    Environment.Exit(1);
                }
#else
                Application.Run(provider.GetRequiredService<MainForm>());
#endif
            }
            finally
            {
                Log.CloseAndFlush();
            }
        }
    }
}
