using Autodesk.Revit.ApplicationServices;
using BimContour.Revit.ElementVolume.Localization;
using BimContour.Revit.ElementVolume.Services;
using BimContour.Revit.ElementVolume.ViewModels;
using BimContour.Revit.ElementVolume.Views;
using BimContour.Revit.PluginInfrastructure.Diagnostics;
using BimContour.Revit.PluginInfrastructure.Logging;
using BimContour.Revit.Ui.HotReload;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.Windows;
using Microsoft.Extensions.DependencyInjection;

namespace BimContour.Revit.ElementVolume;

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

            services.AddLoggingDefaults(controlledApplication, "ElementVolume");

            services.AddSingleton(_ => new JsonSettingsStore<AppSettings>("ElementVolume", normalize: AppSettings.Normalize));
            services.AddSingleton<RevitTaskExecutor>();
            services.AddSingleton<ProgressWindowService>();
            services.AddSingleton<ProjectParameterFileService>();
            services.AddSingleton<ElementVolumeService>();
            services.AddSingleton<SettingsTabViewModel>();
            services.AddSingleton<CalculationTabViewModel>();
            services.AddSingleton<MainViewModel>();
            services.AddSingleton<SettingsTabView>();
            services.AddSingleton<CalculationTabView>();
            services.AddSingleton<MainView>();
            services.AddSingleton<ElementVolumeManager>();

            // Общая справка (BimContour.Revit.Ui): открывает справку модуля как HTML в браузере.
            var assemblyDirectory = HotReloadRuntime.ResolveAssemblyDirectory(typeof(ElementVolumePlugin).Assembly);
            var docsRoot = System.IO.Path.Combine(assemblyDirectory, "docs-for-user", "ElementVolume");

            services.AddSingleton(new InstructionManager(() => ElementVolumePlugin.DisplayName, docsRoot));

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
