using System;
using System.IO;
using Autodesk.Revit.ApplicationServices;
using BimContour.Revit.LinkedElementFinder.Services;
using BimContour.Revit.LinkedElementFinder.Services.Abstractions;
using BimContour.Revit.LinkedElementFinder.ViewModels;
using BimContour.Revit.LinkedElementFinder.Views;
using BimContour.Revit.PluginInfrastructure.Diagnostics;
using BimContour.Revit.PluginInfrastructure.Logging;
using BimContour.Revit.Ui.HotReload;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.Windows;
using Microsoft.Extensions.DependencyInjection;

namespace BimContour.Revit.LinkedElementFinder;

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

            services.AddLoggingDefaults(controlledApplication, LinkedElementFinderConstants.PluginName);

            services.AddSingleton(_ => new JsonSettingsStore<AppSettings>(LinkedElementFinderConstants.SettingsSubfolder));
            services.AddSingleton<RevitTaskExecutor>();

            // Revit side: source catalog, element lookup, geometry, view navigation, picking.
            services.AddSingleton<ILinkSourceCatalog, LinkSourceCatalog>();
            services.AddSingleton<LinkedElementLocator>();
            services.AddSingleton<ElementBoundsExtractor>();
            services.AddSingleton<ILinkedElementSearchService, LinkedElementSearchService>();
            services.AddSingleton<ILinkedElementViewService, LinkedElementViewService>();
            services.AddSingleton<ILinkedElementPicker, LinkedElementPicker>();

            // UI side.
            services.AddSingleton<SearchTabViewModel>();
            services.AddSingleton<ResultsTabViewModel>();
            services.AddSingleton<SettingsTabViewModel>();
            services.AddSingleton<MainViewModel>();
            services.AddSingleton<SearchTabView>();
            services.AddSingleton<ResultsTabView>();
            services.AddSingleton<SettingsTabView>();
            services.AddSingleton<MainView>();
            services.AddSingleton<LinkedElementFinderManager>();

            // Shared instruction (BimContour.Revit.Ui): opens this plugin's own docs as HTML in the browser.
            var assemblyDirectory = HotReloadRuntime.ResolveAssemblyDirectory(typeof(LinkedElementFinderPlugin).Assembly);
            var docsRoot = Path.Combine(assemblyDirectory, "docs-for-user", LinkedElementFinderConstants.DocsFolder);

            services.AddSingleton(new InstructionManager(() => LinkedElementFinderPlugin.DisplayName, docsRoot));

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
