#if !NET472
using System.Runtime.InteropServices;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Sixel.Terminal;
using Sixel.Terminal.Models;

namespace Sixel.Protocols;

public static partial class Sixel {
    /// <summary>Converts an image to a Sixel string.</summary>
    public static string ImageToSixel(Image<Rgba32> image, ImageSize imageSize, int maxColors) {
        Image<Rgba32> resized = Resizer.ResizeToCharacterCells(image, imageSize, maxColors);
        return FrameToSixelString(resized.Frames[0]);
    }

    internal static string FrameToSixelString(ImageFrame<Rgba32> frame) => FrameToSixelString(frame, out _);

    internal static string FrameToSixelString(ImageFrame<Rgba32> frame, out bool hasTransparency) {
        using FrameEncoder encoder = FrameEncoder.Rent(frame.Width, frame.Height);
        frame.ProcessPixelRows(accessor => {
            for (int y = 0; y < accessor.Height; y++) {
                ReadOnlySpan<Rgba32> pixelRow = accessor.GetRowSpan(y);
                // Reinterpret only for equality; channel extraction remains endian-independent.
                ReadOnlySpan<uint> packed = MemoryMarshal.Cast<Rgba32, uint>(pixelRow);
                for (int x = 0; x < pixelRow.Length;) {
                    int count = 1;
                    if (x + 1 < packed.Length && packed[x + 1] == packed[x]) {
                        // The framework supplies SIMD dispatch and safe remainder handling.
                        int different = packed[(x + 2)..].IndexOfAnyExcept(packed[x]);
                        count = different < 0 ? packed.Length - x : different + 2;
                    }
                    ref readonly Rgba32 pixel = ref pixelRow[x];
                    encoder.Pixel(pixel.R, pixel.G, pixel.B, pixel.A, count);
                    x += count;
                }
                encoder.EndRow();
            }
        });
        hasTransparency = encoder.HasTransparency;
        return encoder.Finish();
    }
}
#endif
