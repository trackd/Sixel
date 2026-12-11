#if !NET472
using System.Numerics;
using System.Runtime.CompilerServices;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing.Processors.Dithering;
using SixLabors.ImageSharp.Processing.Processors.Quantization;

namespace Sixel.Terminal;

/// <summary>Floyd-Steinberg diffusion over row spans, preserving ImageSharp's pixel arithmetic.</summary>
internal sealed class FloydSteinbergDither : IDither {
    internal static readonly FloydSteinbergDither Instance = new();
    public void ApplyQuantizationDither<TQuantizer, TPixel>(ref TQuantizer quantizer, ImageFrame<TPixel> source,
        IndexedImageFrame<TPixel> destination, Rectangle bounds)
        where TQuantizer : struct, IQuantizer<TPixel>
        where TPixel : unmanaged, IPixel<TPixel> {
        if (typeof(TPixel) != typeof(Rgba32) || bounds != source.Bounds || destination.Width != source.Width || destination.Height != source.Height) {
            ErrorDither.FloydSteinberg.ApplyQuantizationDither(ref quantizer, source, destination, bounds);
            return;
        }
        TQuantizer local = quantizer;
        float scale = quantizer.Options.DitherScale;
        source.ProcessPixelRows(rows => {
            for (int y = 0; y < rows.Height; y++) {
                Span<TPixel> current = rows.GetRowSpan(y);
                Span<TPixel> next = default;
                if (y + 1 < rows.Height) {
                    next = rows.GetRowSpan(y + 1);
                }
                Span<byte> indices = destination.GetWritablePixelRowSpanUnsafe(y);
                for (int x = 0; x < current.Length; x++) {
                    TPixel pixel = current[x];
                    indices[x] = local.GetQuantizedColor(pixel, out TPixel match);
                    if (pixel.Equals(match)) {
                        continue;
                    }
                    Vector4 error = (pixel.ToUnassociatedScaledVector4() - match.ToUnassociatedScaledVector4()) * scale;
                    // Same neighbour order and per-write rounding as ImageSharp's matrix path.
                    if (x + 1 < current.Length) {
                        Spread(ref current[x + 1], error, 0.4375f);
                    }
                    if (!next.IsEmpty) {
                        if (x > 0) {
                            Spread(ref next[x - 1], error, 0.1875f);
                        }
                        Spread(ref next[x], error, 0.3125f);
                        if (x + 1 < next.Length) {
                            Spread(ref next[x + 1], error, 0.0625f);
                        }
                    }
                }
            }
        });
        quantizer = local;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Spread<TPixel>(ref TPixel pixel, Vector4 error, float weight)
        where TPixel : unmanaged, IPixel<TPixel> {
        Vector4 value = pixel.ToUnassociatedScaledVector4();
        if (!(value.W <= 0f)) {
            value += error * weight;
            pixel = TPixel.FromUnassociatedScaledVector4(value);
        }
    }
    public void ApplyPaletteDither<TProcessor, TPixel>(in TProcessor processor, ImageFrame<TPixel> source, Rectangle bounds)
        where TProcessor : struct, IPaletteDitherImageProcessor<TPixel>
        where TPixel : unmanaged, IPixel<TPixel> =>
        ErrorDither.FloydSteinberg.ApplyPaletteDither(in processor, source, bounds);
}
#endif
