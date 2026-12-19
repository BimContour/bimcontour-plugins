using Autodesk.Revit.ApplicationServices;
using BimContour.Revit.CodeSchedules.Core.Categories;
using BimContour.Revit.CodeSchedules.Core.Classification;
using BimContour.Revit.CodeSchedules.Core.Schedules;
using BimContour.Revit.CodeSchedules.Core.SemanticModel;
using BimContour.Revit.CodeSchedules.Services;
using BimContour.Revit.CodeSchedules.ViewModels;
using BimContour.Revit.CodeSchedules.Views;
using BimContour.Revit.PluginInfrastructure.Diagnostics;
using BimContour.Revit.PluginInfrastructure.Logging;
using BimContour.Revit.Ui.HotReload;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.Windows;
using Microsoft.Extensions.DependencyInjection;

namespace BimContour.Revit.CodeSchedules;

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

            services.AddLoggingDefaults(controlledApplication, "CodeSchedules");

            services.AddSingleton(_ => new JsonSettingsStore<AppSettings>("CodeSchedules"));
            services.AddSingleton(_ => new JsonSettingsStore<SpecificationStoreData>("CodeSchedules", "specifications.json"));
            services.AddSingleton<ClassifierTableReader>();
            services.AddSingleton<ScheduleSpecBuilder>();
            services.AddSingleton<CategoryScheduleSpecBuilder>();
            services.AddSingleton<CategoryResolver>();
            services.AddSingleton<ScheduleCreatorService>();
            services.AddSingleton<CheckViewService>();
            services.AddSingleton<RevitTaskExecutor>();
            services.AddSingleton<ProgressWindowService>();
            services.AddSingleton<ReportModelReader>();
            services.AddSingleton<SemanticModelService>();
            services.AddSingleton<SemanticModelMatcher>();
            services.AddSingleton<SemanticCheckViewService>();
            services.AddSingleton<SpecificationStore>();
            services.AddSingleton<PositionsTabViewModel>();
            services.AddSingleton<CategorySchedulesTabViewModel>();
            services.AddSingleton<SettingsTabViewModel>();
            services.AddSingleton<CheckViewsTabViewModel>();
            services.AddSingleton<CheckValueViewsTabViewModel>();
            services.AddSingleton<OldSpecificationsPageViewModel>();
            services.AddSingleton<SemanticModelTabViewModel>();
            services.AddSingleton<ArticleMatrixTabViewModel>();
            services.AddSingleton<NewCheckViewsTabViewModel>();
            services.AddSingleton<NewSpecificationsPageViewModel>();
            services.AddSingleton<MainViewModel>();
            services.AddSingleton<PositionsTabView>();
            services.AddSingleton<CategorySchedulesTabView>();
            services.AddSingleton<SettingsTabView>();
            services.AddSingleton<CheckViewsTabView>();
            services.AddSingleton<CheckValueViewsTabView>();
            services.AddSingleton<MainView>();
            services.AddSingleton<CodeSchedulesManager>();

            // Shared instruction (BimContour.Revit.Ui): opens this plugin's own docs as HTML in the browser.
            var assemblyDirectory = HotReloadRuntime.ResolveAssemblyDirectory(typeof(CodeSchedulesPlugin).Assembly);
            var docsRoot = System.IO.Path.Combine(assemblyDirectory, "docs-for-user", "CodeSchedules");

            services.AddSingleton(new InstructionManager(() => CodeSchedulesPlugin.DisplayName, docsRoot));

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
