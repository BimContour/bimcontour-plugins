using System;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace BimContour.Revit.CodeSchedules.ViewModels;

/// <summary>
///     Loads the plugin's icons for the page navigation. The pack URI is built from the runtime
///     assembly name: a Debug build carries the unique hot-reload stamp, so a hard-coded assembly
///     name would stop resolving after the first rebuild.
/// </summary>
internal static class PageIcons
{
    /// <summary>
    ///     Loads an icon from the plugin's <c>Resources/Icons</c> folder, or returns
    ///     <see langword="null" /> when the resource cannot be read (a missing icon must not break
    ///     the window).
    /// </summary>
    public static ImageSource? Load(string fileName)
    {
        try
        {
            var assemblyName = typeof(PageIcons).Assembly.GetName().Name;
            var image = new BitmapImage();
            image.BeginInit();
            image.UriSource = new Uri(
                $"pack://application:,,,/{assemblyName};component/Resources/Icons/{fileName}",
                UriKind.Absolute);
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
