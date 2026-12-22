using System.Threading;
using Autodesk.Revit.ApplicationServices;
using BimContour.Revit.CurtainWallRounding.Services;
using BimContour.Revit.CurtainWallRounding.ViewModels;
using BimContour.Revit.CurtainWallRounding.Views;
using BimContour.Revit.PluginInfrastructure.Diagnostics;
using BimContour.Revit.PluginInfrastructure.Logging;
using BimContour.Revit.Ui.HotReload;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.Windows;
using Microsoft.Extensions.DependencyInjection;

namespace BimContour.Revit.CurtainWallRounding;

/// <summary>Provides a host for the plugin's services and manages their lifetimes.</summary>
public static class Host
{
    private static IServiceProvider? _serviceProvider;
    private static readonly object _lock = new();

    /// <summary>
    ///     Registers the plugin services and starts the host. Idempotent: subsequent calls are no-ops.
    /// </summary>
    public static void Start(ControlledApplication? controlledApplication = null)
    {
        if (_serviceProvider is not null) return;

        lock (_lock)
        {
            if (_serviceProvider is not null) return;

            var services = new ServiceCollection();

            services.AddLoggingDefaults(controlledApplication, CurtainWallRoundingConstants.PluginName);
            services.AddSingleton(_ => new JsonSettingsStore<AppSettings>(
                CurtainWallRoundingConstants.SettingsSubfolder,
                normalize: AppSettings.Normalize));
            services.AddSingleton<RevitTaskExecutor>();
            services.AddSingleton<ProgressWindowService>();
            services.AddSingleton<CurtainWallRoundingService>();
            services.AddSingleton<ResultsTabViewModel>();
            services.AddSingleton<SetupTabViewModel>();
            services.AddSingleton<MainViewModel>();
            services.AddSingleton<ResultsTabView>();
            services.AddSingleton<SetupTabView>();
            services.AddSingleton<MainView>();
            services.AddSingleton<CurtainWallRoundingManager>();
            services.AddSingleton(provider => new Lazy<CurtainWallRoundingManager>(
                provider.GetRequiredService<CurtainWallRoundingManager>, LazyThreadSafetyMode.PublicationOnly));

            // Shared instruction (BimContour.Revit.Ui): opens this plugin's own docs as HTML in the browser.
            var assemblyDirectory = HotReloadRuntime.ResolveAssemblyDirectory(typeof(CurtainWallRoundingPlugin).Assembly);
            const string relativeDocsPath = @"docs-for-user\CurtainWallRounding";
            var docsRoot = assemblyDirectory.Length == 0
                ? relativeDocsPath
                : $@"{assemblyDirectory.TrimEnd('\\', '/')}\{relativeDocsPath}";
            services.AddSingleton(new InstructionManager(() => CurtainWallRoundingPlugin.DisplayName, docsRoot));

            var provider = services.BuildServiceProvider();
            provider.GetRequiredService<AppDomainExceptionsHandler>().LogExceptions();
            _serviceProvider = provider;
        }
    }

    /// <summary>Gets the service of the specified type from the plugin service provider.</summary>
    public static T GetService<T>() where T : class
    {
        Start();
        return _serviceProvider!.GetRequiredService<T>();
    }

    /// <summary>
    ///     Gets the service of the specified type without starting the host. Returns
    ///     <see langword="null" /> when the host has not been started or the service is not registered.
    ///     Safe to call during shutdown: an empty host must not be started there.
    /// </summary>
    public static T? TryGetService<T>() where T : class => _serviceProvider?.GetService<T>();
}
