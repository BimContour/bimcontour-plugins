using Autodesk.Revit.ApplicationServices;
using BimContour.Revit.AssignerClass.Core.Ai;
using BimContour.Revit.AssignerClass.Core.Import;
using BimContour.Revit.AssignerClass.Core.Library;
using BimContour.Revit.AssignerClass.Core.Uniformat;
using BimContour.Revit.AssignerClass.Services;
using BimContour.Revit.AssignerClass.ViewModels;
using BimContour.Revit.AssignerClass.Views;
using BimContour.Revit.PluginInfrastructure.Diagnostics;
using BimContour.Revit.PluginInfrastructure.Logging;
using BimContour.Revit.Ui.HotReload;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.Windows;
using Microsoft.Extensions.DependencyInjection;

namespace BimContour.Revit.AssignerClass;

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
            services.AddLoggingDefaults(controlledApplication, "AssignerClass");

            RegisterServices(services);
            RegisterStores(services);
            RegisterWindow(services);

            var provider = services.BuildServiceProvider();
            provider.GetRequiredService<AppDomainExceptionsHandler>().LogExceptions();
            _serviceProvider = provider;
        }
    }

    /// <summary>Registers the run pipeline, the snapshot reader and the shared UI services.</summary>
    private static void RegisterServices(IServiceCollection services)
    {
        services.AddSingleton(_ => new JsonSettingsStore<AppSettings>(
            "AssignerClass", normalize: NormalizeSettings));

        services.AddSingleton(UniformatCatalog.Load());
        services.AddSingleton<ClassifierWorkbookReader>();
        services.AddSingleton<RevitTaskExecutor>();
        services.AddSingleton<ProgressWindowService>();
        services.AddSingleton<NotificationService>();
        services.AddSingleton<InputPromptService>();
        services.AddSingleton<WorkingSetService>();
        services.AddSingleton<ElementSnapshotService>();
        services.AddSingleton<ModelContextService>();
        services.AddSingleton<CodeWriter>();
        services.AddSingleton<ExcludedCategoryService>();
        services.AddSingleton<ExcludedElementService>();

        // The cache lives for the whole session, so a repeated run over the same elements and
        // context skips the AI calls; the pipeline is the single run coordinator.
        services.AddSingleton<AiResultCache>();
        services.AddSingleton<AssignmentPipelineService>();
    }

    /// <summary>
    ///     Registers the library stores. The library root is read from the settings on every call,
    ///     so changing the path on the settings tab takes effect without recreating the store.
    /// </summary>
    private static void RegisterStores(IServiceCollection services)
    {
        services.AddSingleton(provider =>
        {
            var settings = provider.GetRequiredService<JsonSettingsStore<AppSettings>>();
            return new CodeLibraryStore(() => settings.Load().LibraryPath);
        });

        services.AddSingleton(provider =>
        {
            var settings = provider.GetRequiredService<JsonSettingsStore<AppSettings>>();
            return new RevitClassifierStore(() => settings.Load().LibraryPath);
        });

        services.AddSingleton(provider =>
        {
            var settings = provider.GetRequiredService<JsonSettingsStore<AppSettings>>();
            return new PositionsLibraryStore(() => settings.Load().LibraryPath);
        });

        services.AddSingleton(provider =>
        {
            var settings = provider.GetRequiredService<JsonSettingsStore<AppSettings>>();
            return new ProjectContextStore(() => settings.Load().LibraryPath);
        });

        services.AddSingleton(provider =>
        {
            var settings = provider.GetRequiredService<JsonSettingsStore<AppSettings>>();
            return new ModelContextLibraryStore(() => settings.Load().LibraryPath);
        });
    }

    /// <summary>Registers the window, its tab view models and the shared instruction viewer.</summary>
    private static void RegisterWindow(IServiceCollection services)
    {
        services.AddSingleton<AssignerClassManager>();
        services.AddSingleton<MainViewModel>();
        services.AddTransient<CodesLibraryTabViewModel>();
        services.AddTransient<PositionsTabViewModel>();
        services.AddTransient<ProjectContextTabViewModel>();
        services.AddTransient<SelectionTabViewModel>();

        // The selection tab receives the preview instance that the window binds to, so the preview
        // must be shared: a transient would hand the selection tab a second, unseen instance and
        // the run result would never reach the visible tab.
        services.AddSingleton<PreviewTabViewModel>();
        services.AddTransient<SettingsTabViewModel>();
        services.AddSingleton<MainView>();

        RegisterInstruction(services);
    }

    /// <summary>Points the shared instruction at this plugin's own docs, opened as HTML in the browser.</summary>
    private static void RegisterInstruction(IServiceCollection services)
    {
        var assemblyDirectory = HotReloadRuntime.ResolveAssemblyDirectory(typeof(AssignerClassPlugin).Assembly);
        var docsRoot = System.IO.Path.Combine(assemblyDirectory, "docs-for-user", "AssignerClass");

        services.AddSingleton(new InstructionManager(() => AssignerClassPlugin.DisplayName, docsRoot));
    }

    /// <summary>Fills the settings defaults a hand-edited settings.json may have lost.</summary>
    private static AppSettings NormalizeSettings(AppSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.LibraryPath))
            settings.LibraryPath = AppSettings.DefaultLibraryPath;
        if (string.IsNullOrWhiteSpace(settings.AiBaseUrl))
            settings.AiBaseUrl = AppSettings.DefaultAiBaseUrl;
        if (string.IsNullOrWhiteSpace(settings.AiModel))
            settings.AiModel = AppSettings.DefaultAiModel;
        else
            settings.AiModel = AppSettings.NormalizeLegacyModelId(settings.AiModel);
        if (string.IsNullOrWhiteSpace(settings.ParameterName))
            settings.ParameterName = AppSettings.DefaultParameterName;

        // A hand-edited settings.json may carry a null list; the defaults keep the auxiliary
        // categories excluded instead of silently classifying them.
        settings.ExcludedCategories ??= new List<string>(AppSettings.DefaultExcludedCategories);

        // A hand-edited settings.json may carry a number that is not a declared mode; the run must
        // fall back to the batching behaviour instead of seeing an undefined value.
        if (!Enum.IsDefined(typeof(ModelSizeMode), settings.ModelSizeMode))
            settings.ModelSizeMode = ModelSizeMode.Large;
        return settings;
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
    public static T? TryGetService<T>() where T : class => _serviceProvider?.GetService<T>();
}
