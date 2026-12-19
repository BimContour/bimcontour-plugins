using Autodesk.Revit.ApplicationServices;
using BimContour.Revit.FilterAssigner.Core.Serialization;
using BimContour.Revit.FilterAssigner.Services;
using BimContour.Revit.FilterAssigner.ViewModels;
using BimContour.Revit.FilterAssigner.Views;
using BimContour.Revit.PluginInfrastructure.Diagnostics;
using BimContour.Revit.PluginInfrastructure.Logging;
using BimContour.Revit.Ui.HotReload;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.Windows;
using Microsoft.Extensions.DependencyInjection;

namespace BimContour.Revit.FilterAssigner;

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

            services.AddLoggingDefaults(controlledApplication, "FilterAssigner");

            services.AddSingleton(_ => new JsonSettingsStore<AppSettings>(
                "FilterAssigner", normalize: AppSettings.Normalize));
            services.AddSingleton<ConfigurationSerializer>();
            services.AddSingleton<PresetStore>();
            services.AddSingleton<RevitTaskExecutor>();
            services.AddSingleton<ProgressWindowService>();
            services.AddSingleton<ElementFilterResolver>();
            services.AddSingleton<FilterCatalogService>();
            services.AddSingleton<ConstantValueWriter>();
            services.AddSingleton<DocumentSettingsStore>();
            services.AddSingleton<FilterAssignerEngine>();
            services.AddSingleton<AssignmentTabViewModel>();
            services.AddSingleton<ResultsTabViewModel>();
            services.AddSingleton<PresetsViewModel>();
            services.AddSingleton<SettingsTabViewModel>();
            services.AddSingleton<MainViewModel>();
            services.AddSingleton<AssignmentTabView>();
            services.AddSingleton<ResultsTabView>();
            services.AddSingleton<PresetsView>();
            services.AddSingleton<SettingsTabView>();
            services.AddSingleton<MainView>();
            services.AddSingleton<FilterAssignerManager>();

            // Shared instruction (BimContour.Revit.Ui): opens this plugin's own docs as HTML in the browser.
            var assemblyDirectory = HotReloadRuntime.ResolveAssemblyDirectory(typeof(FilterAssignerPlugin).Assembly);
            var docsRoot = System.IO.Path.Combine(assemblyDirectory, "docs-for-user", "FilterAssigner");

            services.AddSingleton(new InstructionManager(() => FilterAssignerPlugin.DisplayName, docsRoot));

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
