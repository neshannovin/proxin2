using System.IO;
using System.Text.Json;
using System.Windows;
using FlowProxy.App.Services;
using FlowProxy.App.ViewModels;
using FlowProxy.Core;
using FlowProxy.Core.Config;
using FlowProxy.Core.Data;
using FlowProxy.Core.Events;
using FlowProxy.Core.Flow;
using FlowProxy.Core.Runner;
using FlowProxy.Engine;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Formatting.Json;

namespace FlowProxy.App;

/// <summary>
/// WPF Application entry point with single-instance enforcement, DI host, and Serilog configuration.
/// </summary>
public partial class App : Application
{
    private SingleInstanceService? _singleInstance;
    private IHost? _host;

    /// <summary>Handles application startup.</summary>
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstance = new SingleInstanceService();
        if (!_singleInstance.TryAcquire())
        {
            SingleInstanceService.NotifyExistingInstance();
            Shutdown();
            return;
        }

        AppSettings.EnsureDirectories();
        AppSettings settings = AppSettings.Load();
        var eventBus = new EventBus();

        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .WriteTo.File(
                new JsonFormatter(),
                Path.Combine(AppSettings.LogsDirectory, "flowproxy-.json"),
                rollingInterval: RollingInterval.Day,
                fileSizeLimitBytes: 20 * 1024 * 1024,
                retainedFileCountLimit: 5)
            .WriteTo.Sink(new EventBusLogSink(eventBus))
            .CreateLogger();

        _host = Host.CreateDefaultBuilder(e.Args)
            .UseSerilog()
            .ConfigureServices((_, services) =>
            {
                services.AddSingleton(eventBus);
                services.AddFlowProxyCore(settings);
                services.AddSingleton<BrowserFactory>();
                services.AddSingleton<IBrowserProvider, PlaywrightBrowserProvider>();
                services.AddSingleton<TrayService>();
                services.AddSingleton<ToastService>();

                services.AddSingleton<SourcesViewModel>();
                services.AddSingleton<PoolViewModel>();
                services.AddSingleton<FlowEditorViewModel>();
                services.AddSingleton<RunViewModel>();
                services.AddSingleton<ResultsViewModel>();
                services.AddSingleton<SettingsViewModel>();
                services.AddSingleton<LogsViewModel>();
                services.AddSingleton<MainViewModel>();
                services.AddSingleton<MainWindow>();
            })
            .Build();

        await _host.StartAsync();

        Db db = _host.Services.GetRequiredService<Db>();
        await db.MigrateAsync();
        await SeedData.EnsureSeededAsync(db);

        StartupRegistrationService.EnsureFileAssociation();
        JumpListService.Configure();

        MainViewModel mainVm = _host.Services.GetRequiredService<MainViewModel>();
        await HandleStartupArgsAsync(e.Args, mainVm, db);

        MainWindow window = _host.Services.GetRequiredService<MainWindow>();
        MainWindow = window;
        window.Show();
    }

    private static async Task HandleStartupArgsAsync(string[] args, MainViewModel mainVm, Db db)
    {
        if (args.Length == 0)
        {
            await mainVm.NavigateAsync("Sources");
            return;
        }

        string first = args[0];
        if (first.EndsWith(".fpflow", StringComparison.OrdinalIgnoreCase) && File.Exists(first))
        {
            try
            {
                string json = await File.ReadAllTextAsync(first);
                FlowTemplate? flow = JsonSerializer.Deserialize<FlowTemplate>(json, FlowJson.Options);
                if (flow is not null)
                {
                    await db.SaveFlowAsync(flow);
                    await mainVm.NavigateAsync("FlowEditor");
                    mainVm.FlowEditor.SelectFlow(flow);
                    return;
                }
            }
            catch
            {
                // Fall back to default view
            }
        }

        if (args.Length >= 2 && args[0].Equals("--view", StringComparison.OrdinalIgnoreCase))
        {
            string viewKey = args[1].ToLowerInvariant() switch
            {
                "run" => "Run",
                "pool" => "Pool",
                "flow" => "FlowEditor",
                _ => "Sources"
            };
            await mainVm.NavigateAsync(viewKey);
            return;
        }

        await mainVm.NavigateAsync("Sources");
    }

    /// <summary>Performs graceful shutdown of host, browser factory, and tray icon.</summary>
    public async Task ShutdownGracefullyAsync()
    {
        if (_host is not null)
        {
            await _host.StopAsync(TimeSpan.FromSeconds(5));
            _host.Dispose();
        }
        Log.CloseAndFlush();
        _singleInstance?.Dispose();
        Shutdown();
    }

    private sealed class EventBusLogSink(EventBus bus) : ILogEventSink
    {
        public void Emit(LogEvent logEvent)
        {
            bus.Publish(new LogMessageEvent(
                logEvent.Timestamp,
                logEvent.Level.ToString(),
                logEvent.RenderMessage()));
        }
    }
}
