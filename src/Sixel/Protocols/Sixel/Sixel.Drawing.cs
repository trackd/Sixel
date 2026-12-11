#if NET472
using System.Drawing;
using Sixel.Terminal;
using Sixel.Terminal.Models;

namespace Sixel.Protocols;

public static partial class Sixel {
    /// <summary>Converts an image to a Sixel string.</summary>
    public static string ImageToSixel(Bitmap image, ImageSize imageSize, int maxColors) {
        ImageLayout layout = ImageLayout.Calculate(image.Width, image.Height, imageSize.Width, imageSize.Height,
            Compatibility.GetCellSize(), sixel: true);
        using Bitmap resized = DrawingRaster.Resize(image, layout.Pixels.Width, layout.Pixels.Height);
        DrawingRaster raster = new DrawingRaster(resized);
        raster.Quantize(maxColors);
        return FrameToSixelString(raster);
    }

    internal static string FrameToSixelString(DrawingRaster raster) => FrameToSixelString(raster, out _);

    internal static string FrameToSixelString(DrawingRaster raster, out bool hasTransparency) {
        using FrameEncoder encoder = FrameEncoder.Rent(raster.Width, raster.Height);
        for (int y = 0; y < raster.Height; y++) {
            int end = (y + 1) * raster.Width;
            for (int index = y * raster.Width; index < end;) {
                int pixel = raster.Pixels[index];
                int next = index + 1;
                while (next < end && raster.Pixels[next] == pixel) {
                    next++;
                }
                encoder.Pixel((byte)(pixel >> 16), (byte)(pixel >> 8), (byte)pixel, (byte)(pixel >> 24), next - index);
                index = next;
            }
            encoder.EndRow();
        }
        hasTransparency = encoder.HasTransparency;
        return encoder.Finish();
    }
}
#endif
