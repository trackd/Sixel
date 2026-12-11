#if !NET472
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.PixelFormats;

namespace Sixel.Terminal;

internal static class PngEncoding {
    private static readonly PngEncoder opaque = new() { ColorType = PngColorType.Rgb, CompressionLevel = PngCompressionLevel.Level3 };
    private static readonly PngEncoder alpha = new() { ColorType = PngColorType.RgbWithAlpha, FilterMethod = PngFilterMethod.Sub, CompressionLevel = PngCompressionLevel.Level5 };

    internal static void Save(Image<Rgba32> image, Stream destination) {
        // A multi-frame caller may have transparency outside the root frame.
        bool hasAlpha = image.Frames.Count > 1;
        image.ProcessPixelRows(accessor => {
            for (int y = 0; y < accessor.Height && !hasAlpha; y++) {
                ReadOnlySpan<Rgba32> row = accessor.GetRowSpan(y);
                for (int x = 0; x < row.Length; x++) {
                    if (row[x].A != byte.MaxValue) {
                        hasAlpha = true;
                        break;
                    }
                }
            }
        });
        // RGB avoids filtering/compressing an entirely redundant alpha channel.
        // Sub keeps transparent RGBA intact without testing five filters per row.
        image.Save(destination, hasAlpha ? alpha : opaque);
    }
}
#endif
