#if !NET472
using Sixel.Terminal.Models;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using SixLabors.ImageSharp.Processing.Processors.Quantization;

namespace Sixel.Terminal;

/// <summary>Fits image content in pixel space before measuring occupied terminal cells.</summary>
public static class Resizer {
    /// <summary>
    /// Preserves native size by default; explicit cell dimensions resize with aspect ratio preserved and may upscale.
    /// </summary>
    public static (ImageSize Size, Image<Rgba32> ConsoleImage) OldResizeToCharacterCells(
        Image<Rgba32> image, int maxColors, int? RequestedWidth, int? RequestedHeight, bool quantize = false) {
        ImageLayout layout = ImageLayout.Calculate(image.Width, image.Height,
            RequestedWidth ?? 0, RequestedHeight ?? 0, Compatibility.GetCellSize(), sixel: true);
        ResizeToPixels(image, layout.Pixels, quantize ? maxColors : 0);
        return (layout.Cells, image);
    }

    /// <summary>Fits an image within sixel cell bounds, including six-pixel band occupancy.</summary>
    public static Image<Rgba32> ResizeToCharacterCells(Image<Rgba32> image, ImageSize imageSize, int maxColors) {
        ImageLayout layout = ImageLayout.Calculate(image.Width, image.Height,
            imageSize.Width, imageSize.Height, Compatibility.GetCellSize(), sixel: true);
        return ResizeToPixels(image, layout.Pixels, maxColors);
    }

    internal static Image<Rgba32> ResizeToPixels(Image<Rgba32> image, Size pixels, int maxColors) {
        if (image.Width != pixels.Width || image.Height != pixels.Height) {
            image.Mutate(ctx => ctx.Resize(new ResizeOptions {
                // ImageLayout already fitted the aspect ratio. Apply those exact pixels
                // without a second fit or a rounded cell-sized padding canvas.
                Mode = ResizeMode.Stretch,
                Size = pixels,
                Sampler = KnownResamplers.Bicubic,
                PremultiplyAlpha = true
            }));
        }
        if (maxColors > 0) {
            HexadecatreeQuantizer quantizer = new(new() {
                MaxColors = maxColors,
                Dither = FloydSteinbergDither.Instance
            });
            int workers = Math.Min(4, Environment.ProcessorCount);
            if (image.Configuration.MaxDegreeOfParallelism > 0) {
                workers = Math.Min(workers, image.Configuration.MaxDegreeOfParallelism);
            }
            if (image.Frames.Count == 1 || workers == 1 || (long)image.Width * image.Height < 16384) {
                image.Mutate(ctx => ctx.Quantize(quantizer));
            }
            else {
                // Each frame has its own palette and dither state, as in ImageSharp's
                // serial processor. Bound concurrency to limit quantizer workspaces.
                Parallel.For(0, image.Frames.Count, new ParallelOptions { MaxDegreeOfParallelism = workers },
                    index => QuantizeFrame(image.Frames[index], image.Configuration, quantizer));
            }
        }
        return image;
    }

    private static void QuantizeFrame(ImageFrame<Rgba32> frame, Configuration configuration, HexadecatreeQuantizer quantizer) {
        using IQuantizer<Rgba32> frameQuantizer = quantizer.CreatePixelSpecificQuantizer<Rgba32>(configuration);
        using IndexedImageFrame<Rgba32> indexed = frameQuantizer.BuildPaletteAndQuantizeFrame(frame, frame.Bounds);
        frame.ProcessPixelRows(accessor => {
            ReadOnlySpan<Rgba32> palette = indexed.Palette.Span;
            for (int y = 0; y < accessor.Height; y++) {
                ReadOnlySpan<byte> indices = indexed.DangerousGetRowSpan(y);
                Span<Rgba32> destination = accessor.GetRowSpan(y);
                for (int x = 0; x < destination.Length; x++) {
                    destination[x] = palette[indices[x]];
                }
            }
        });
    }

    // Pad only after fitting, so explicit whole-cell placement preserves the content aspect ratio.
    internal static void PadToCells(Image<Rgba32> image, ImageSize cells, CellSize cell) {
        int width = checked(cells.Width * cell.PixelWidth);
        int height = checked(cells.Height * cell.PixelHeight);
        if (image.Width != width || image.Height != height) {
            image.Mutate(ctx => ctx.Resize(new ResizeOptions {
                Mode = ResizeMode.BoxPad,
                Position = AnchorPositionMode.TopLeft,
                PadColor = Color.Transparent,
                Size = new Size(width, height)
            }));
        }
    }
}
#endif
