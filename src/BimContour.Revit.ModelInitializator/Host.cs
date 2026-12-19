using Autodesk.Revit.ApplicationServices;
using BimContour.Revit.ModelInitializator.Core.Serialization;
using BimContour.Revit.ModelInitializator.Services;
using BimContour.Revit.ModelInitializator.ViewModels;
using BimContour.Revit.ModelInitializator.Views;
using BimContour.Revit.PluginInfrastructure.Diagnostics;
using BimContour.Revit.PluginInfrastructure.Logging;
using BimContour.Revit.Ui.HotReload;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.Windows;
using Microsoft.Extensions.DependencyInjection;

namespace BimContour.Revit.ModelInitializator;

/// <summary>
///     Provides a host for the application's services and manages their lifetimes.
/// </summary>
public static class Host
{
    private static IServiceProvider? _serviceProvider;
    private static readonly object _lock = new();

    /// <summary>
    ///     Registers the add-in services and starts the host. Idempotent: subsequent calls are no-ops.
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

            services.AddLoggingDefaults(controlledApplication, "ModelInitializator");

            services.AddSingleton<TemplateSerializer>();
            services.AddSingleton(_ => new JsonSettingsStore<AppSettings>(
                "ModelInitializator",
                normalize: settings =>
                {
                    if (string.IsNullOrWhiteSpace(settings.LibraryPath))
                        settings.LibraryPath = AppSettings.DefaultLibraryPath;
                    return settings;
                }));

            services.AddSingleton<PortableKeyResolver>();
            services.AddSingleton<ScheduleBuilder>();
            services.AddSingleton<ViewBuilder>();
            services.AddSingleton<ProjectBrowserSource>();
            services.AddSingleton<ConflictDialogService>();
            services.AddSingleton<InputPromptService>();
            services.AddSingleton<SharedParameterDialogService>();
            services.AddSingleton<NativeTemplateStore>();
            services.AddSingleton<TemplateFileStore>();
            services.AddSingleton<SharedParameterService>();
            services.AddSingleton<RevitTaskExecutor>();
            services.AddSingleton<ProgressWindowService>();
            services.AddSingleton<NotificationService>();
            services.AddSingleton<LibraryEvents>();

            services.AddSingleton<ModelInitializatorManager>();
            services.AddSingleton<MainViewModel>();
            services.AddTransient<ModelViewsViewModel>();
            services.AddTransient<SchedulesViewModel>();
            services.AddTransient<TemplateFilesViewModel>();
            services.AddTransient<SaveViewModel>();
            services.AddTransient<SettingsViewModel>();
            services.AddTransient<ParametersViewModel>();
            services.AddSingleton<MainView>();

            // Shared instruction (BimContour.Revit.Ui): opens this plugin's own docs as HTML in the browser.
            var assemblyDirectory = HotReloadRuntime.ResolveAssemblyDirectory(typeof(ModelInitializatorPlugin).Assembly);
            var docsRoot = System.IO.Path.Combine(assemblyDirectory, "docs-for-user", "ModelInitializator");

            services.AddSingleton(new InstructionManager(() => ModelInitializatorPlugin.DisplayName, docsRoot));

            var provider = services.BuildServiceProvider();
            provider.GetRequiredService<AppDomainExceptionsHandler>().LogExceptions();
            _serviceProvider = provider;
        }
    }

    /// <summary>
    ///     Gets the service of the specified type from the add-in service provider.
    ///     Starts the host on first use if it has not been started yet.
    /// </summary>
    /// <typeparam name="T">The type of service to resolve.</typeparam>
    /// <returns>The service instance.</returns>
    /// <exception cref="System.InvalidOperationException">No service of type <typeparamref name="T" /> is registered.</exception>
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
