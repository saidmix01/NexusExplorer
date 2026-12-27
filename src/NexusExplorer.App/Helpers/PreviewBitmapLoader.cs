using Avalonia.Media.Imaging;

namespace NexusExplorer.App.Helpers;

/// <summary>Decodes preview images. Call it from a background thread.</summary>
internal static class PreviewBitmapLoader
{
    private const int DefaultMaxWidth = 800;

    /// <param name="path">Image file to decode.</param>
    /// <param name="pixelWidth">Width read from the file header, or null if unknown.</param>
    /// <param name="maxWidth">Maximum decode width (defaults to 800; Quick Look uses a larger width).</param>
    /// <returns>The bitmap, or null if the file cannot be decoded.</returns>
    public static Bitmap? TryLoad(string path, int? pixelWidth, int maxWidth = DefaultMaxWidth)
    {
        // Avalonia's Bitmap does not decode SVG.
        if (path.EndsWith(".svg", StringComparison.OrdinalIgnoreCase))
            return null;

        try
        {
            using var stream = new FileStream(
                path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

            // DecodeToWidth would enlarge small images, so only use it to shrink.
            return pixelWidth > maxWidth
                ? Bitmap.DecodeToWidth(stream, maxWidth)
                : new Bitmap(stream);
        }
        catch
        {
            return null;
        }
    }
}
