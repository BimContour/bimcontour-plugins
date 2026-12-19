using System.Windows;
using Microsoft.Web.WebView2.Core;

namespace BimContour.Web.Host;

/// <summary>
///     The host window that maps the published gallery to a virtual host for WebView2.
/// </summary>
public partial class MainWindow : Window
{
    private const string GalleryHostName = "bimcontour.local";
    private readonly string _webRoot;

    /// <summary>
    ///     Initializes a new instance of the <see cref="MainWindow" /> class.
    /// </summary>
    /// <param name="webRoot">The published wwwroot directory of the Blazor gallery.</param>
    public MainWindow(string webRoot)
    {
        _webRoot = webRoot;
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            await WebView.EnsureCoreWebView2Async();
            WebView.CoreWebView2.DocumentTitleChanged += (_, _) => Title = WebView.CoreWebView2.DocumentTitle;
            WebView.CoreWebView2.SetVirtualHostNameToFolderMapping(
                GalleryHostName,
                _webRoot,
                CoreWebView2HostResourceAccessKind.Allow);
            WebView.CoreWebView2.Navigate($"https://{GalleryHostName}/index.html");
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"Не удалось запустить WebView2: {exception.Message}",
                "BimContour.Web.Host",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }
}
