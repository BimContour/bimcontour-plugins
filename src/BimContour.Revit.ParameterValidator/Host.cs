using Autodesk.Revit.ApplicationServices;
using BimContour.Revit.ParameterValidator.Services;
using BimContour.Revit.ParameterValidator.ViewModels;
using BimContour.Revit.ParameterValidator.Views;
using BimContour.Revit.PluginInfrastructure.Diagnostics;
using BimContour.Revit.PluginInfrastructure.Logging;
using BimContour.Revit.Ui.HotReload;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.Windows;
using Microsoft.Extensions.DependencyInjection;

namespace BimContour.Revit.ParameterValidator;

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

            services.AddLoggingDefaults(controlledApplication, "ParameterValidator");

            services.AddSingleton(_ => new JsonSettingsStore<AppSettings>("ParameterValidator"));
            services.AddSingleton<RevitTaskExecutor>();
            services.AddSingleton<ValidationService>();
            services.AddSingleton<CodeScheduleService>();
            services.AddSingleton<ProgressWindowService>();
            services.AddSingleton<SettingsTabViewModel>();
            services.AddSingleton<ReportTabViewModel>();
            services.AddSingleton<MainViewModel>();
            services.AddSingleton<SettingsTabView>();
            services.AddSingleton<ReportTabView>();
            services.AddSingleton<MainView>();
            services.AddSingleton<ParameterValidatorManager>();

            // Shared instruction (BimContour.Revit.Ui): opens this plugin's own docs as HTML in the browser.
            var assemblyDirectory = HotReloadRuntime.ResolveAssemblyDirectory(typeof(ParameterValidatorPlugin).Assembly);
            var docsRoot = System.IO.Path.Combine(assemblyDirectory, "docs-for-user", "ParameterValidator");

            services.AddSingleton(new InstructionManager(() => ParameterValidatorPlugin.DisplayName, docsRoot));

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
