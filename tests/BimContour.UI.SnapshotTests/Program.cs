using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BimContour.UI.Controls;
using BimContour.UI.Gallery;
using BimContour.UI.Themes;
using Wpf.Ui.Appearance;
using Wpf.Ui.Markup;

namespace BimContour.UI.SnapshotTests;

internal static class Program
{
    private const int ChannelTolerance = 8;
    private const double AllowedDifferenceRatio = 0.002;
    private static readonly int[] Widths = [760, 1160];

    [STAThread]
    private static int Main(string[] args)
    {
        if (!TryParseArguments(args, out var theme, out var update, out var showHelp))
        {
            PrintUsage();
            return 2;
        }

        if (showHelp)
        {
            PrintUsage();
            return 0;
        }

        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        var application = new Application
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown
        };
        application.Resources.MergedDictionaries.Add(new ThemesDictionary());
        application.Resources.MergedDictionaries.Add(new BimContourResources());
        ApplicationThemeManager.Apply(theme);

        var background = application.TryFindResource("ApplicationBackgroundBrush") as Brush ?? Brushes.White;
        var baselineDirectory = FindBaselineDirectory();
        Directory.CreateDirectory(baselineDirectory);

        var failed = false;
        foreach (var width in Widths)
        {
            var scene = new GalleryScene();
            DisableAnimations(scene);

            var root = new Border
            {
                Width = width,
                Background = background,
                UseLayoutRounding = true,
                SnapsToDevicePixels = true,
                Child = scene
            };

            root.Measure(new Size(width, double.PositiveInfinity));
            var height = (int)Math.Ceiling(root.DesiredSize.Height);
            root.Arrange(new Rect(0, 0, width, height));
            root.UpdateLayout();

            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(root);

            var themeName = theme == ApplicationTheme.Dark ? "dark" : "light";
            var name = $"gallery-{themeName}-{width}";
            var baselinePath = Path.Combine(baselineDirectory, name + ".png");

            if (update)
            {
                Save(bitmap, baselinePath);
                Console.WriteLine($"updated {name} ({width}x{height})");
                continue;
            }

            if (!File.Exists(baselinePath))
            {
                Console.Error.WriteLine($"missing baseline {baselinePath}; run with --update");
                failed = true;
                continue;
            }

            var differences = Compare(bitmap, baselinePath, out var differingPixels, out var totalPixels);
            if (differences)
            {
                var actualPath = Path.Combine(Path.GetTempPath(), "BimContour.UI.SnapshotTests", name + ".actual.png");
                Directory.CreateDirectory(Path.GetDirectoryName(actualPath)!);
                Save(bitmap, actualPath);
                Console.Error.WriteLine(
                    $"snapshot {name} differs: {differingPixels} of {totalPixels} pixels over tolerance; actual {actualPath}");
                failed = true;
                continue;
            }

            Console.WriteLine($"passed {name} ({width}x{height})");
        }

        return failed ? 1 : 0;
    }

    private static bool TryParseArguments(
        string[] args,
        out ApplicationTheme theme,
        out bool update,
        out bool showHelp)
    {
        theme = ApplicationTheme.Light;
        update = false;
        showHelp = false;
        var themeName = string.Empty;

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--update":
                    update = true;
                    break;
                case "--help":
                case "-h":
                    showHelp = true;
                    return true;
                case "--theme" when i + 1 < args.Length:
                    themeName = args[++i];
                    break;
                default:
                    return false;
            }
        }

        switch (themeName)
        {
            case "light":
                return true;
            case "dark":
                theme = ApplicationTheme.Dark;
                return true;
            default:
                return false;
        }
    }

    private static void PrintUsage()
    {
        Console.WriteLine("Usage: BimContour.UI.SnapshotTests --theme light|dark [--update]");
    }

    private static string FindBaselineDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "BimContour.UI.SnapshotTests.csproj")))
            {
                return Path.Combine(directory.FullName, "baselines");
            }

            directory = directory.Parent;
        }

        return Path.Combine(AppContext.BaseDirectory, "baselines");
    }

    private static void DisableAnimations(DependencyObject dependencyObject)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(dependencyObject))
        {
            if (child is StatusBanner banner)
            {
                banner.IsAnimated = false;
            }

            if (child is DependencyObject childObject)
            {
                DisableAnimations(childObject);
            }
        }
    }

    private static void Save(BitmapSource bitmap, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write);
        encoder.Save(stream);
    }

    private static bool Compare(BitmapSource actual, string baselinePath, out int differingPixels, out int totalPixels)
    {
        differingPixels = 0;
        totalPixels = 0;

        using var stream = new FileStream(baselinePath, FileMode.Open, FileAccess.Read);
        var decoder = new PngBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var baseline = new FormatConvertedBitmap(decoder.Frames[0], PixelFormats.Pbgra32, null, 0);

        if (actual.PixelWidth != baseline.PixelWidth || actual.PixelHeight != baseline.PixelHeight)
        {
            differingPixels = Math.Max(actual.PixelWidth * actual.PixelHeight, baseline.PixelWidth * baseline.PixelHeight);
            totalPixels = differingPixels;
            return true;
        }

        var stride = actual.PixelWidth * 4;
        var actualPixels = new byte[stride * actual.PixelHeight];
        var baselinePixels = new byte[stride * baseline.PixelHeight];
        actual.CopyPixels(actualPixels, stride, 0);
        baseline.CopyPixels(baselinePixels, stride, 0);

        totalPixels = actual.PixelWidth * actual.PixelHeight;
        for (var offset = 0; offset < actualPixels.Length; offset += 4)
        {
            var differs =
                Math.Abs(actualPixels[offset] - baselinePixels[offset]) > ChannelTolerance ||
                Math.Abs(actualPixels[offset + 1] - baselinePixels[offset + 1]) > ChannelTolerance ||
                Math.Abs(actualPixels[offset + 2] - baselinePixels[offset + 2]) > ChannelTolerance ||
                Math.Abs(actualPixels[offset + 3] - baselinePixels[offset + 3]) > ChannelTolerance;
            if (differs)
            {
                differingPixels++;
            }
        }

        return differingPixels > totalPixels * AllowedDifferenceRatio;
    }
}
