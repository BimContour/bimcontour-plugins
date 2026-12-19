using System.IO;
using Autodesk.Revit.ApplicationServices;
using BimContour.Revit.PluginInfrastructure.Diagnostics;
using BimContour.Revit.PluginInfrastructure.Logging;
using BimContour.Revit.SmartContour.Services;
using BimContour.Revit.SmartContour.ViewModels;
using BimContour.Revit.SmartContour.Views;
using BimContour.Revit.Ui.HotReload;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.Windows;
using Microsoft.Extensions.DependencyInjection;

namespace BimContour.Revit.SmartContour;

/// <summary>
///     Provides a host for the plugin's services and manages their lifetimes.
/// </summary>
public static class Host
{
    private static IServiceProvider? _serviceProvider;
    private static readonly object Lock = new();

    /// <summary>
    ///     Registers the plugin services and starts the host. Idempotent: subsequent calls are no-ops.
    /// </summary>
    public static void Start(ControlledApplication? controlledApplication = null)
    {
        if (_serviceProvider is not null) return;

        lock (Lock)
        {
            if (_serviceProvider is not null) return;

            var services = new ServiceCollection();

            services.AddLoggingDefaults(controlledApplication, SmartContourConstants.PluginName);

            services.AddSingleton(_ => new JsonSettingsStore<AppSettings>(SmartContourConstants.PluginName));
            services.AddSingleton<RevitTaskExecutor>();
            services.AddSingleton<ProgressWindowService>();
            services.AddSingleton<ContourLineWriter>();
            services.AddSingleton<FloorContourReader>();
            services.AddSingleton<ViewCropContourService>();
            services.AddSingleton<FloorUnionContourService>();
            services.AddSingleton<DimensionReferenceCollector>();
            services.AddSingleton<DimensionChainService>();
            services.AddSingleton<ContourEngine>();
            services.AddSingleton<ResultsTabViewModel>();
            services.AddSingleton<BuildTabViewModel>();
            services.AddSingleton<DimensionsTabViewModel>();
            services.AddSingleton<MainViewModel>();
            services.AddSingleton<ResultsTabView>();
            services.AddSingleton<BuildTabView>();
            services.AddSingleton<DimensionsTabView>();
            services.AddSingleton<MainView>();
            services.AddSingleton<SmartContourManager>();

            // Shared instruction (BimContour.Revit.Ui): opens this plugin's own docs as HTML in the browser.
            // A hot-loaded build has no assembly location, so the shared loader resolves the deploy
            // folder the build came from.
            var assemblyDirectory = HotReloadRuntime.ResolveAssemblyDirectory(typeof(SmartContourPlugin).Assembly);
            var docsRoot = Path.Combine(assemblyDirectory, "docs-for-user", SmartContourConstants.DocsFolder);

            services.AddSingleton(new InstructionManager(() => SmartContourPlugin.DisplayName, docsRoot));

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
    ///     <see langword="null" /> when the host has not been started or the service is not
    ///     registered. Safe to call during shutdown: an empty host must not be started there.
    /// </summary>
    public static T? TryGetService<T>() where T : class => _serviceProvider?.GetService<T>();
}
