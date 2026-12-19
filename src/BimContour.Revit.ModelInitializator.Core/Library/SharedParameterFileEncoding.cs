using System.Text;

namespace BimContour.Revit.ModelInitializator.Core.Library;

/// <summary>
///     The text encoding Revit expects for a shared parameter file (ФОП). Revit reads the file as
///     ANSI, so writing UTF-8 turns Cyrillic parameter names into mojibake.
/// </summary>
public static class SharedParameterFileEncoding
{
    private static readonly Encoding AnsiEncoding;

    static SharedParameterFileEncoding()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        AnsiEncoding = Encoding.GetEncoding(1251);
    }

    /// <summary>
    ///     The ANSI code page (Windows-1251) used by Revit for shared parameter files.
    /// </summary>
    public static Encoding Ansi => AnsiEncoding;
}
