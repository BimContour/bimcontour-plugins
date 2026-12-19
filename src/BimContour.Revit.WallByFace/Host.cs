using System.IO;
using Autodesk.Revit.ApplicationServices;
using BimContour.Revit.PluginInfrastructure.Diagnostics;
using BimContour.Revit.PluginInfrastructure.Logging;
using BimContour.Revit.Ui.HotReload;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.Windows;
using BimContour.Revit.WallByFace.Models;
using BimContour.Revit.WallByFace.Services;
using BimContour.Revit.WallByFace.ViewModels;
using BimContour.Revit.WallByFace.Views;
using Microsoft.Extensions.DependencyInjection;

namespace BimContour.Revit.WallByFace;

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

            services.AddLoggingDefaults(controlledApplication, WallByFaceConstants.PluginName);

            services.AddSingleton(_ => new JsonSettingsStore<AppSettings>(WallByFaceConstants.SettingsSubfolder));
            services.AddSingleton(_ => new JsonSettingsStore<PresetLibrary>(WallByFaceConstants.SettingsSubfolder, PresetStore.FileName));
            services.AddSingleton<PresetStore>();
            services.AddSingleton<RevitTaskExecutor>();
            services.AddSingleton<ProgressWindowService>();

            // Revit side: the catalog of filter choices, the element filter, the temporary mass basis,
            // the wall-by-face engine, the side-wall engine, the hosted profile engine and the edge-wall engine.
            services.AddSingleton<DocumentCatalogService>();
            services.AddSingleton<ElementFilterCollector>();
            services.AddSingleton<MassBasisBuilder>();
            services.AddSingleton<SideWallBuilder>();
            services.AddSingleton<HostedSweepBuilder>();
            services.AddSingleton<EdgeWallBuilder>();
            services.AddSingleton<WallSweepBuilder>();
            services.AddSingleton<ParameterTransferService>();
            services.AddSingleton<ElementBuildService>();

            // «Контур стен» tab: its filter catalog, wall contour reader and offset contour builder.
            services.AddSingleton<ContourCatalogService>();
            services.AddSingleton<ContourElementFilterCollector>();
            services.AddSingleton<WallContourReader>();
            services.AddSingleton<ContourBuildService>();

            // UI side.
            services.AddSingleton<SetupTabViewModel>();
            services.AddSingleton<ResultsTabViewModel>();
            services.AddSingleton<PresetsTabViewModel>();
            services.AddSingleton<ContourTabViewModel>();
            services.AddSingleton<MainViewModel>();
            services.AddSingleton<SetupTabView>();
            services.AddSingleton<ResultsTabView>();
            services.AddSingleton<PresetsTabView>();
            services.AddSingleton<ContourTabView>();
            services.AddSingleton<MainView>();
            services.AddSingleton<WallByFaceManager>();

            // Shared instruction (BimContour.Revit.Ui): opens this plugin's own docs as HTML in the browser.
            var assemblyDirectory = HotReloadRuntime.ResolveAssemblyDirectory(typeof(WallByFacePlugin).Assembly);
            var docsRoot = Path.Combine(assemblyDirectory, "docs-for-user", WallByFaceConstants.DocsFolder);

            services.AddSingleton(new InstructionManager(() => WallByFacePlugin.DisplayName, docsRoot));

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
