using Autodesk.Revit.ApplicationServices;
using BimContour.Revit.LevelParameter.Services;
using BimContour.Revit.LevelParameter.ViewModels;
using BimContour.Revit.LevelParameter.Views;
using BimContour.Revit.PluginInfrastructure.Diagnostics;
using BimContour.Revit.PluginInfrastructure.Logging;
using BimContour.Revit.Ui.HotReload;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.Windows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace BimContour.Revit.LevelParameter;

/// <summary>
///     Provides a host for the plugin's services and manages their lifetimes.
/// </summary>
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

            services.AddLoggingDefaults(controlledApplication, "LevelParameter", LogLevel.Information);

            services.AddSingleton(_ => new JsonSettingsStore<AppSettings>("LevelParameter"));
            services.AddSingleton<RevitTaskExecutor>();
            services.AddSingleton<LevelParameterEngine>();
            services.AddSingleton<CheckViewService>();
            services.AddSingleton<LevelViewService>();
            services.AddSingleton<ProgressWindowService>();
            services.AddSingleton<SetupTabViewModel>();
            services.AddSingleton<ParameterizeTabViewModel>();
            services.AddSingleton<CheckViewsTabViewModel>();
            services.AddSingleton<PlansTabViewModel>();
            services.AddSingleton<ThreeDTabViewModel>();
            services.AddSingleton<ResultsTabViewModel>();
            services.AddSingleton<MainViewModel>();
            services.AddSingleton<SetupTabView>();
            services.AddSingleton<ParameterizeTabView>();
            services.AddSingleton<CheckViewsTabView>();
            services.AddSingleton<LevelViewsTabView>();
            services.AddSingleton<ResultsTabView>();
            services.AddSingleton<MainView>();
            services.AddSingleton<LevelParameterManager>();

            // Shared instruction (BimContour.Revit.Ui): opens this plugin's own docs as HTML in the browser.
            var assemblyDirectory = HotReloadRuntime.ResolveAssemblyDirectory(typeof(LevelParameterPlugin).Assembly);
            var docsRoot = System.IO.Path.Combine(assemblyDirectory, "docs-for-user", "LevelParameter");

            services.AddSingleton(new InstructionManager(() => LevelParameterPlugin.DisplayName, docsRoot));

            var provider = services.BuildServiceProvider();
            provider.GetRequiredService<AppDomainExceptionsHandler>().LogExceptions();
            _serviceProvider = provider;
        }
    }

    /// <summary>
    ///     Gets the service of the specified type from the plugin service provider.
    /// </summary>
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
