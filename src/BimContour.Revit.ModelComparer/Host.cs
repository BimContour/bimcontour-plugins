using System.IO;
using Autodesk.Revit.ApplicationServices;
using BimContour.Revit.ModelComparer.Services;
using BimContour.Revit.ModelComparer.ViewModels;
using BimContour.Revit.ModelComparer.Views;
using BimContour.Revit.PluginInfrastructure.Diagnostics;
using BimContour.Revit.PluginInfrastructure.Logging;
using BimContour.Revit.Ui.HotReload;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.Windows;
using Microsoft.Extensions.DependencyInjection;

namespace BimContour.Revit.ModelComparer;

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

            services.AddLoggingDefaults(controlledApplication, ModelComparerConstants.PluginName);

            services.AddSingleton(_ => new JsonSettingsStore<AppSettings>(ModelComparerConstants.SettingsSubfolder));
            services.AddSingleton<RevitTaskExecutor>();
            services.AddSingleton<ProgressWindowService>();

            // Revit side: open documents, snapshots of both models, the comparison and the selection
            // of the reported elements in the old or the new model.
            services.AddSingleton<DocumentCatalogService>();
            services.AddSingleton<ModelGeometryReader>();
            services.AddSingleton<ModelSnapshotReader>();
            services.AddSingleton<ModelComparisonService>();
            services.AddSingleton<ModelSelectionService>();
            services.AddSingleton<ModelParameterReader>();

            // UI side.
            services.AddSingleton<CompareTabViewModel>();
            services.AddSingleton<DashboardTabViewModel>();
            services.AddSingleton<ParametersTabViewModel>();
            services.AddSingleton<ResultsTabViewModel>();
            services.AddSingleton<MainViewModel>();
            services.AddSingleton<CompareTabView>();
            services.AddSingleton<DashboardTabView>();
            services.AddSingleton<ParametersTabView>();
            services.AddSingleton<ResultsTabView>();
            services.AddSingleton<MainView>();
            services.AddSingleton<ModelComparerManager>();

            // Shared instruction (BimContour.Revit.Ui): opens this plugin's own docs as HTML in the browser.
            var assemblyDirectory = HotReloadRuntime.ResolveAssemblyDirectory(typeof(ModelComparerPlugin).Assembly);
            var docsRoot = Path.Combine(assemblyDirectory, "docs-for-user", ModelComparerConstants.DocsFolder);

            services.AddSingleton(new InstructionManager(() => ModelComparerPlugin.DisplayName, docsRoot));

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
