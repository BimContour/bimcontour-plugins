using System;
using Autodesk.Revit.ApplicationServices;
using BimContour.Revit.MullionMerge.Services;
using BimContour.Revit.MullionMerge.ViewModels;
using BimContour.Revit.MullionMerge.Views;
using BimContour.Revit.PluginInfrastructure.Diagnostics;
using BimContour.Revit.PluginInfrastructure.Logging;
using BimContour.Revit.Ui.HotReload;
using BimContour.Revit.Ui.Progress;
using BimContour.Revit.Ui.Services;
using BimContour.Revit.Ui.Settings;
using BimContour.Revit.Ui.Windows;
using Microsoft.Extensions.DependencyInjection;

namespace BimContour.Revit.MullionMerge;

public static class Host
{
    private static IServiceProvider? _serviceProvider;
    private static readonly object _lock = new();

    public static void Start(ControlledApplication? controlledApplication = null)
    {
        if (_serviceProvider is not null) return;

        lock (_lock)
        {
            if (_serviceProvider is not null) return;

            var services = new ServiceCollection();
            services.AddLoggingDefaults(controlledApplication, "MullionMerge");
            services.AddSingleton(_ => new JsonSettingsStore<AppSettings>("MullionMerge"));
            services.AddSingleton<RevitTaskExecutor>();
            services.AddSingleton<ProgressWindowService>();
            services.AddSingleton<MullionMergeService>();
            services.AddSingleton<SetupTabViewModel>();
            services.AddSingleton<ResultsTabViewModel>();
            services.AddSingleton<SettingsTabViewModel>();
            services.AddSingleton<MainViewModel>();
            services.AddSingleton<SetupTabView>();
            services.AddSingleton<ResultsTabView>();
            services.AddSingleton<SettingsTabView>();
            services.AddSingleton<MainView>();
            services.AddSingleton<MullionMergeManager>();

            var assemblyDirectory = HotReloadRuntime.ResolveAssemblyDirectory(typeof(MullionMergePlugin).Assembly);
            var docsRoot = System.IO.Path.Combine(assemblyDirectory, "docs-for-user", "MullionMerge");
            services.AddSingleton(new InstructionManager(() => MullionMergePlugin.DisplayName, docsRoot));

            var provider = services.BuildServiceProvider();
            provider.GetRequiredService<AppDomainExceptionsHandler>().LogExceptions();
            _serviceProvider = provider;
        }
    }

    public static T GetService<T>() where T : class
    {
        Start();
        return _serviceProvider!.GetRequiredService<T>();
    }

    public static T? TryGetService<T>() where T : class => _serviceProvider?.GetService<T>();
}
