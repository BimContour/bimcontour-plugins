using System.IO;
using System.Windows;

namespace BimContour.Web.Host;

/// <summary>
///     Hosts the published Blazor WebAssembly gallery in a WebView2 window.
/// </summary>
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var webRoot = ResolveWebRoot(e.Args);
        var indexPath = Path.Combine(webRoot, "index.html");
        if (!File.Exists(indexPath))
        {
            MessageBox.Show(
                $"Не найден файл {indexPath}. Опубликуйте BimContour.Web.Gallery и передайте путь к wwwroot.",
                "BimContour.Web.Host",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        new MainWindow(webRoot).Show();
    }

    private static string ResolveWebRoot(string[] args)
    {
        if (args.Length > 0)
        {
            return Path.GetFullPath(args[0]);
        }

        var environmentPath = Environment.GetEnvironmentVariable("BIMCONTOUR_WEB_WWWROOT");
        if (!string.IsNullOrWhiteSpace(environmentPath))
        {
            return Path.GetFullPath(environmentPath);
        }

        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "web", "artifacts", "gallery", "wwwroot");
            if (File.Exists(Path.Combine(candidate, "index.html")))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        return Path.Combine(AppContext.BaseDirectory, "wwwroot");
    }
}
