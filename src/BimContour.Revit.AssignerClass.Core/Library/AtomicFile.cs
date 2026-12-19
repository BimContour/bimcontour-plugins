using System;
using System.IO;
using System.Text;

namespace BimContour.Revit.AssignerClass.Core.Library;

/// <summary>
///     Writes a file atomically: the content first goes to a uniquely named sibling <c>.tmp</c> file,
///     which then replaces the target in one step. A reader never observes a half-written document,
///     and a failed write leaves the previous file intact. The unique temporary name lets parallel
///     writers of the same target coexist; only the final swap is serialized.
/// </summary>
internal static class AtomicFile
{
    internal const string TemporarySuffix = ".tmp";

    private static readonly object PublishSync = new();

    internal static void WriteAllText(string path, string content)
        => WriteAllText(path, content, encoding: null);

    /// <summary>
    ///     Writes the text with the given encoding; <see langword="null" /> keeps the framework
    ///     default (UTF-8 without a byte-order mark) that the library files are written with.
    /// </summary>
    internal static void WriteAllText(string path, string content, Encoding? encoding)
    {
        var temporaryPath = path + "." + Guid.NewGuid().ToString("N") + TemporarySuffix;

        try
        {
            if (encoding is null) File.WriteAllText(temporaryPath, content);
            else File.WriteAllText(temporaryPath, content, encoding);

            Publish(temporaryPath, path);
        }
        finally
        {
            DeleteTemporary(temporaryPath);
        }
    }

    private static void Publish(string temporaryPath, string path)
    {
        lock (PublishSync)
        {
            if (File.Exists(path))
                File.Replace(temporaryPath, path, null);
            else
                File.Move(temporaryPath, path);
        }
    }

    private static void DeleteTemporary(string path)
    {
        if (!File.Exists(path)) return;

        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // The original write failure is more valuable than a failed cleanup.
        }
        catch (UnauthorizedAccessException)
        {
            // Same as above: never mask the original exception.
        }
    }
}
