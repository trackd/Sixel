#if NET472
using System.Drawing;
using System.Drawing.Imaging;
using Sixel.Terminal.Models;

namespace Sixel.Terminal;

internal sealed partial class ImageBackend : IDisposable {
    private readonly Image image;
    private int width;
    private int height;
    private int maxColors;
    private int paddedWidth;
    private int paddedHeight;
    // Per-image workspace: GIF frames reuse the bounded histogram, never palette
    // colors or diffusion errors. No global state or rented buffers outlive a call.
    private DrawingQuantizer? quantizer;
    private DrawingRaster? sixelRaster;

    private ImageBackend(Image image) {
        this.image = image;
        width = image.Width;
        height = image.Height;
    }

    internal static ImageBackend Load(Stream source) {
        try {
            return new(Image.FromStream(source));
        }
        catch (ArgumentException exception) {
            // GDI+ reports undecodable data as "Parameter is not valid".
            throw new InvalidDataException("The input is not a supported image.", exception);
        }
    }
    internal static bool CanDownscalePreview(Stream source, int columns, int rows, CellSize cell) => false;
    internal static ImageBackend LoadSixel(Stream source, int columns, int rows, CellSize cell, out ImageLayout layout) {
        ImageBackend image = Load(source);
        try {
            layout = ImageLayout.Calculate(image.Width, image.Height, columns, rows, cell, sixel: true);
            return image;
        }
        catch {
            image.Dispose();
            throw;
        }
    }
    internal static ImageBackend LoadPreview(Stream source, int columns, int rows, CellSize cell, out ImageLayout layout, bool kitty = true) {
        if (source.CanSeek) {
            source.Position = 0;
        }
        ImageBackend image = Load(source);
        try {
            layout = kitty
                ? ImageLayout.CalculateKitty(image.Width, image.Height, columns, rows, cell)
                : ImageLayout.Calculate(image.Width, image.Height, columns, rows, cell, sixel: false);
            return image;
        }
        catch {
            image.Dispose();
            throw;
        }
    }
    internal int Width => paddedWidth == 0 ? width : paddedWidth;
    internal int Height => paddedHeight == 0 ? height : paddedHeight;
    internal int FrameCount => DrawingRaster.FrameCount(image);
    internal bool SupportsAnimation => image.RawFormat.Guid == ImageFormat.Gif.Guid;
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822:Mark members as static",
        Justification = "The ImageSharp implementation reads APNG metadata through the same instance contract.")]
    internal int FirstAnimationFrame => 0;
    internal uint RepeatCount => DrawingRaster.RepeatCount(image);
    // System.Drawing decodes only GIF animation, so every delay follows GIF timing.
    internal int FrameDelay(int index) => GifTiming.Normalize(DrawingRaster.FrameDelay(image, index));
    internal int GifDelay(int index) => FrameDelay(index);

    // GDI+ selects frames on the decoder. Apply the same transform to each selected
    // frame lazily, keeping only one independent bitmap alive at a time.
    internal void Resize(int width, int height, int maxColors) {
        this.width = width;
        this.height = height;
        this.maxColors = maxColors;
    }

    internal void Pad(ImageSize cells, CellSize cell) {
        paddedWidth = checked(cells.Width * cell.PixelWidth);
        paddedHeight = checked(cells.Height * cell.PixelHeight);
    }

    private Bitmap RenderFrame(int index) {
        DrawingRaster.SelectFrame(image, index);
        Bitmap frame = DrawingRaster.Resize(image, width, height);
        try {
            if (paddedWidth == 0) {
                return frame;
            }
            Bitmap padded = DrawingRaster.Pad(frame, paddedWidth, paddedHeight);
            frame.Dispose();
            return padded;
        }
        catch {
            frame.Dispose();
            throw;
        }
    }

    internal string SixelFrame(int index) => SixelFrame(index, out _);

    internal string SixelFrame(int index, out bool hasTransparency) {
        using Bitmap frame = RenderFrame(index);
        if (sixelRaster is null || sixelRaster.Width != frame.Width || sixelRaster.Height != frame.Height) {
            sixelRaster = new DrawingRaster(frame);
        }
        else {
            sixelRaster.ReadPixels(frame);
        }
        quantizer ??= new DrawingQuantizer();
        quantizer.Quantize(sixelRaster.Pixels, sixelRaster.Width, maxColors);
        return Protocols.Sixel.FrameToSixelString(sixelRaster, out hasTransparency);
    }

    internal string InlineText(ImageSize cells) {
        if (FrameCount > 1) {
            throw new NotSupportedException("Resized inline animation requires PowerShell 7. Use ConvertTo-SixelGif or ConvertTo-Kitty -Animate on Windows PowerShell.");
        }
        return Protocols.InlineImage.ImageToInline(FramePngBuffer(0), cells.Width, cells.Height);
    }

    internal byte[] FrameBytes(int index, int pixelFormat) {
        using Bitmap frame = RenderFrame(index);
        if (pixelFormat == 100) {
            return DrawingRaster.Png(frame);
        }
        int channels = pixelFormat == 24 ? 3 : 4;
        return new DrawingRaster(frame).Bytes(channels);
    }

    internal ArraySegment<byte> FramePngBuffer(int index) {
        using Bitmap frame = RenderFrame(index);
        return DrawingRaster.PngBuffer(frame);
    }

    public void Dispose() => image.Dispose();
}
#endif
