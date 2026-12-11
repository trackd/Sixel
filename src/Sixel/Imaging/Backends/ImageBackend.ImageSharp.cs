#if !NET472
using System.Runtime.InteropServices;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.PixelFormats;
using Sixel.Terminal.Models;

namespace Sixel.Terminal;

// Only image operations live here. Protocol framing and placement are shared.
internal sealed class ImageBackend : IDisposable {
    private readonly Image<Rgba32> image;
    private readonly string format;

    private ImageBackend(Image<Rgba32> image) {
        this.image = image;
        format = image.Metadata.DecodedImageFormat?.Name.ToUpperInvariant() ?? string.Empty;
    }

    internal static ImageBackend Load(Stream source) {
        try {
            return new(Image.Load<Rgba32>(source));
        }
        catch (ImageFormatException exception) {
            // One exception type for unreadable input on both backends.
            throw new InvalidDataException(exception.Message, exception);
        }
    }
    internal static bool CanDownscalePreview(Stream source, int columns, int rows, CellSize cell) {
        if (!source.CanSeek || columns == 0 && rows == 0) {
            return false;
        }
        // Image-input cmdlets rewind seekable streams, including sliced MemoryStreams.
        source.Position = 0;
        try {
            ImageInfo info = Image.Identify(new DecoderOptions { SkipMetadata = true }, source);
            ImageLayout layout = ImageLayout.Calculate(info.Width, info.Height, columns, rows, cell, sixel: false);
            return info.FrameMetadataCollection.Count == 1 && layout.ShouldDownscale(info.Width, info.Height);
        }
        catch (ImageFormatException exception) {
            throw new InvalidDataException(exception.Message, exception);
        }
        finally {
            source.Position = 0;
        }
    }
    internal static ImageBackend LoadSixel(Stream source, int columns, int rows, CellSize cell, out ImageLayout layout) =>
        LoadSized(source, columns, rows, cell, sixel: true, kitty: false, out layout);

    internal static ImageBackend LoadPreview(Stream source, int columns, int rows, CellSize cell, out ImageLayout layout, bool kitty = true) {
        if (source.CanSeek) {
            source.Position = 0;
        }
        return LoadSized(source, columns, rows, cell, sixel: false, kitty, out layout);
    }

    private static ImageBackend LoadSized(Stream source, int columns, int rows, CellSize cell, bool sixel, bool kitty, out ImageLayout layout) {
        try {
            if (source.CanSeek && (columns > 0 || rows > 0)) {
                ImageInfo? info = IdentifyJpeg(source);
                if (info is not null) {
                    layout = kitty
                        ? ImageLayout.CalculateKitty(info.Width, info.Height, columns, rows, cell)
                        : ImageLayout.Calculate(info.Width, info.Height, columns, rows, cell, sixel);
                    // Keep at least four source pixels per final pixel on each axis.
                    // IDCT scaling needs a further factor of two to reduce the decode.
                    if ((long)info.Width >= (long)layout.Pixels.Width * 8 && (long)info.Height >= (long)layout.Pixels.Height * 8) {
                        DecoderOptions options = new() {
                            TargetSize = new Size(checked(layout.Pixels.Width * 4), checked(layout.Pixels.Height * 4))
                        };
                        JpegDecoderOptions jpeg = new() { GeneralOptions = options, ResizeMode = JpegDecoderResizeMode.IdctOnly };
                        return new(JpegDecoder.Instance.Decode<Rgba32>(jpeg, source));
                    }
                }
            }
        }
        catch (ImageFormatException exception) {
            throw new InvalidDataException(exception.Message, exception);
        }
        ImageBackend image = Load(source);
        try {
            layout = kitty
                ? ImageLayout.CalculateKitty(image.Width, image.Height, columns, rows, cell)
                : ImageLayout.Calculate(image.Width, image.Height, columns, rows, cell, sixel);
            return image;
        }
        catch {
            image.Dispose();
            throw;
        }
    }
    private static ImageInfo? IdentifyJpeg(Stream source) {
        long start = source.Position;
        try {
            if (source.ReadByte() != 0xff || source.ReadByte() != 0xd8) {
                return null;
            }
            source.Position = start;
            return Image.Identify(new DecoderOptions { SkipMetadata = true }, source);
        }
        finally {
            source.Position = start;
        }
    }
    internal int Width => image.Width;
    internal int Height => image.Height;
    internal int FrameCount => image.Frames.Count;
    internal bool SupportsAnimation => format is "GIF" or "PNG" or "WEBP";
    internal int FirstAnimationFrame => format == "PNG" && !image.Metadata.GetPngMetadata().AnimateRootFrame && FrameCount > 1 ? 1 : 0;
    internal uint RepeatCount => format switch {
        "PNG" => image.Metadata.GetPngMetadata().RepeatCount,
        "WEBP" => image.Metadata.GetWebpMetadata().RepeatCount,
        _ => image.Metadata.GetGifMetadata().RepeatCount
    };

    internal int FrameDelay(int index) => format switch {
        "PNG" => checked((int)Math.Round(image.Frames[index].Metadata.GetPngMetadata().FrameDelay.ToDouble() * 1000, MidpointRounding.AwayFromZero)),
        "WEBP" => checked((int)image.Frames[index].Metadata.GetWebpMetadata().FrameDelay),
        _ => GifDelay(index)
    };
    internal int GifDelay(int index) => GifTiming.Normalize(checked(image.Frames[index].Metadata.GetGifMetadata().FrameDelay * 10));

    internal void Resize(int width, int height, int maxColors) => Resizer.ResizeToPixels(image, new Size(width, height), maxColors);
    internal void Pad(ImageSize cells, CellSize cell) => Resizer.PadToCells(image, cells, cell);
    internal string SixelFrame(int index) => SixelFrame(index, out _);
    internal string SixelFrame(int index, out bool hasTransparency) =>
        Protocols.Sixel.FrameToSixelString(image.Frames[index], out hasTransparency);
    internal Image<Rgba32> NativeImage => image;
    internal (ImageSize Size, string Data) Text(ImageSize cells, bool braille) => braille
        ? Protocols.Braille.ImageToBraille(image, cells.Width, cells.Height)
        : (cells, Protocols.Blocks.ImageToBlocks(image, cells));

    internal string InlineText(ImageSize cells) {
        using MemoryStream stream = new MemoryStream();
        if (FrameCount > 1) {
            image.SaveAsGif(stream);
        }
        else {
            image.SaveAsPng(stream);
        }
        return Protocols.InlineImage.ImageToInline(stream, cells.Width, cells.Height);
    }

    internal byte[] FrameBytes(int index, int pixelFormat) {
        if (pixelFormat == 100) {
            return FramePngBuffer(index).AsSpan().ToArray();
        }
        ImageFrame<Rgba32> frame = image.Frames[index];
        int channels = pixelFormat == 24 ? 3 : 4;
        byte[] data = new byte[checked(frame.Width * frame.Height * channels)];
        CopyFrameBytes(frame, channels, data);
        return data;
    }

    internal ImagePixelBuffer RentFrameBytes(int index, int pixelFormat) {
        ImageFrame<Rgba32> frame = image.Frames[index];
        int channels = pixelFormat == 24 ? 3 : 4;
        ImagePixelBuffer buffer = new(checked(frame.Width * frame.Height * channels));
        try {
            CopyFrameBytes(frame, channels, buffer.Range.Array!);
            return buffer;
        }
        catch {
            buffer.Dispose();
            throw;
        }
    }

    private void CopyFrameBytes(ImageFrame<Rgba32> frame, int channels, byte[] data) {
        if (channels == 4) {
            frame.CopyPixelDataTo(data.AsSpan(0, checked(frame.Width * frame.Height * channels)));
            return;
        }
        int offset = 0;
        frame.ProcessPixelRows(accessor => {
            for (int row = 0; row < accessor.Height; row++) {
                ReadOnlySpan<Rgba32> source = accessor.GetRowSpan(row);
                int length = source.Length * 3;
                Span<Rgb24> destination = MemoryMarshal.Cast<byte, Rgb24>(data.AsSpan(offset, length));
                PixelOperations<Rgba32>.Instance.ToRgb24(image.Configuration, source, destination);
                offset += length;
            }
        });
    }

    internal ArraySegment<byte> FramePngBuffer(int index) {
        using MemoryStream stream = new MemoryStream();
        if (index == 0 && image.Frames.Count == 1) {
            PngEncoding.Save(image, stream);
        }
        else {
            using Image<Rgba32> singleFrame = image.Frames.CloneFrame(index);
            PngEncoding.Save(singleFrame, stream);
        }
        // MemoryStream owns an ordinary managed array, not pooled image memory.
        // The returned range keeps it alive after the stream and frame are disposed.
        return new ArraySegment<byte>(stream.GetBuffer(), 0, checked((int)stream.Length));
    }

    public void Dispose() => image.Dispose();
}
#endif
