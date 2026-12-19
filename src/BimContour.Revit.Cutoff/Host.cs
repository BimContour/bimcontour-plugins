using System;
using System.IO;
using Autodesk.Revit.ApplicationServices;
using BimContour.Revit.Cutoff.Core.Settings;
using BimContour.Revit.Cutoff.Services;
using BimContour.Revit.Cutoff.ViewModels;
using BimContour.Revit.Cutoff.Views;
using BimContour.Revit.PluginInfrastructure.Diagnostics;
using BimContour.Revit.PluginInfrastructure.Logging;
using BimContour.Revit.Ui.HotReload;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.Windows;
using Microsoft.Extensions.DependencyInjection;

namespace BimContour.Revit.Cutoff;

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
    /// <param name="controlledApplication">
    ///     The controlled application, available during startup. May be <see langword="null" /> when the host is
    ///     started lazily outside of startup (e.g. when a command is run directly from the Add-In Manager); in
    ///     that case the Revit journal logger is skipped.
    /// </param>
    public static void Start(ControlledApplication? controlledApplication = null)
    {
        if (_serviceProvider is not null) return;

        lock (_lock)
        {
            if (_serviceProvider is not null) return;

            var services = new ServiceCollection();

            services.AddLoggingDefaults(controlledApplication, CutoffDefaults.PluginName);

            services.AddSingleton(_ => new JsonSettingsStore<AppSettings>(CutoffDefaults.PluginName));

            // Both the window (modeless, WPF thread) and the Revit work need these: the executor runs
            // the API work on the Revit thread, the progress service owns its own STA window.
            services.AddSingleton<RevitTaskExecutor>();
            services.AddSingleton<ProgressWindowService>();

            // Revit layer: room heights, room volumes and the two cutoff builders.
            services.AddSingleton<WorksetService>();
            services.AddSingleton<RoomHeightService>();
            services.AddSingleton<RoomVolumeService>();
            services.AddSingleton<InternalCutoffService>();
            services.AddSingleton<ExternalCutoffService>();

            // The results table is shared by all steps: one instance, replaced rows.
            services.AddSingleton<ResultsTabViewModel>();

            // The level list is one shared choice: the table lives on «Главное» (step 3) and every
            // pipeline step reads the same selection instead of keeping its own copy.
            services.AddSingleton<LevelSelectionViewModel>();

            services.AddTransient<MainTabViewModel>();
            services.AddSingleton<SettingsTabViewModel>();
            services.AddTransient<MainViewModel>();
            services.AddTransient<MainView>();
            services.AddSingleton<CutoffManager>();

            // Shared instruction (BimContour.Revit.Ui): opens this plugin's own docs as HTML in the browser.
            // A hot-loaded build has no assembly location, so the shared loader resolves the deploy
            // folder the build came from.
            var assemblyDirectory = HotReloadRuntime.ResolveAssemblyDirectory(typeof(CutoffPlugin).Assembly);
            var docsRoot = Path.Combine(assemblyDirectory, "docs-for-user", CutoffDefaults.DocsFolder);

            services.AddSingleton(new InstructionManager(() => CutoffPlugin.DisplayName, docsRoot));

            var provider = services.BuildServiceProvider();
            provider.GetRequiredService<AppDomainExceptionsHandler>().LogExceptions();
            _serviceProvider = provider;
        }
    }

    /// <summary>
    ///     Gets the service of the specified type from the plugin service provider.
    ///     Starts the host on first use if it has not been started yet.
    /// </summary>
    /// <typeparam name="T">The type of service to resolve.</typeparam>
    /// <returns>The service instance.</returns>
    /// <exception cref="InvalidOperationException">No service of type <typeparamref name="T" /> is registered.</exception>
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
    /// <typeparam name="T">The type of service to resolve.</typeparam>
    public static T? TryGetService<T>() where T : class => _serviceProvider?.GetService<T>();
}
