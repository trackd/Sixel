using System.Globalization;
using Sixel.Terminal;
using Sixel.Terminal.Models;
#if NET472
using Size = System.Drawing.Size;
#else
using Size = SixLabors.ImageSharp.Size;
#endif

namespace Sixel.Protocols;

internal sealed class KittyImageOptions {
    internal int Width { get; set; }
    internal int Height { get; set; }
    internal int Format { get; set; } = 100;
    internal uint ImageId { get; set; }
    internal uint ImageNumber { get; set; }
    internal uint PlacementId { get; set; }
    internal bool Compress { get; set; }
    internal bool Animate { get; set; }
    internal bool Tmux { get; set; }
    internal int ChunkSize { get; set; } = 4096;
    internal bool Placeholder { get; set; }
    internal bool NoCursorMove { get; set; }
    internal char Action { get; set; } = 'T';
    internal int Quiet { get; set; } = 2;
    internal CellSize Cell { get; set; } = new() { PixelWidth = 10, PixelHeight = 20 };
    internal string[] Control { get; set; } = [];
}

internal static class KittyImage {
    internal static (string Text, ImageSize Cells, Size Pixels) Encode(Stream source, KittyImageOptions options) {
        if (source.CanSeek) {
            source.Position = 0;
        }
        bool nativeSizing = options.Action == 'T';
        bool preview = nativeSizing && !options.Animate && !options.Placeholder && options.Control.Length == 0;
        ArraySegment<byte> original = default;
        if (nativeSizing && options.Format == 100 && !options.Animate && options.Control.Length > 0) {
            original = ImageInputBuffer.Read(source);
        }
        using MemoryStream? encodedSource = original.Array is null ? null : new MemoryStream(original.Array, original.Offset, original.Count, writable: false);
        ImageLayout layout = default;
        using ImageBackend image = preview
            ? ImageBackend.LoadPreview(encodedSource ?? source, options.Width, options.Height, options.Cell, out layout)
            : ImageBackend.Load(encodedSource ?? source);

        if (options.Animate && (options.ImageId == 0 || options.ImageNumber != 0 || options.Action != 'T')) {
            throw new ArgumentException("Animation requires -ImageId and the TransmitAndDisplay action.", nameof(options));
        }
        if (options.Animate && !image.SupportsAnimation) {
            throw new ArgumentException("Automatic animation accepts GIF, plus animated PNG/WebP on PowerShell 7. Use Frame commands for other sources.", nameof(source));
        }
        if (options.Placeholder && (options.ImageId == 0 || options.ImageNumber != 0 || options.Action != 'T' || options.NoCursorMove)) {
            throw new ArgumentException("Placeholders require -ImageId, TransmitAndDisplay, and normal cursor movement.", nameof(options));
        }
        if (!preview) {
            layout = ImageLayout.Calculate(image.Width, image.Height, options.Width, options.Height, options.Cell, sixel: false);
            if (nativeSizing && !options.Placeholder) {
                layout = ImageLayout.CalculateKitty(image.Width, image.Height, options.Width, options.Height, options.Cell);
            }
        }
        bool resized = !nativeSizing || options.Control.Length == 0 && layout.ShouldDownscale(image.Width, image.Height);
        if (resized) {
            // Explicit uploads and frame commands retain their raster-size semantics.
            image.Resize(layout.Pixels.Width, layout.Pixels.Height, 0);
        }
        List<string> controls = new List<string> { "a=" + options.Action, Number('q', options.Quiet), Number('f', options.Format), "t=d" };
        if (options.ImageId != 0) {
            controls.Add(Number('i', options.ImageId));
        }
        if (options.ImageNumber != 0) {
            controls.Add(Number('I', options.ImageNumber));
        }
        if (options.PlacementId != 0) {
            controls.Add(Number('p', options.PlacementId));
        }
        if (options.Compress) {
            controls.Add("o=z");
        }
        if (options.NoCursorMove) {
            controls.Add("C=1");
        }
        if (options.Placeholder) {
            controls.AddRange(["U=1", Number('c', layout.Cells.Width), Number('r', layout.Cells.Height)]);
        }
        else if (nativeSizing) {
            if (layout.ScaleCells.Width > 0) {
                controls.Add(Number('c', layout.ScaleCells.Width));
            }
            if (layout.ScaleCells.Height > 0) {
                controls.Add(Number('r', layout.ScaleCells.Height));
            }
        }
        controls.AddRange(options.Control);
        using StringWriter result = new StringWriter(CultureInfo.InvariantCulture);
        int firstFrame = options.Animate ? image.FirstAnimationFrame : 0;
        ArraySegment<byte>? png = null;
        if (!resized && original.Array is not null && ImageInputBuffer.IsPng(original) && image.FrameCount == 1) {
            png = original;
        }
        WriteFrame(result, image, firstFrame, controls, options, png);
        if (options.Animate && image.FrameCount - firstFrame > 1) {
            string id = Number('i', options.ImageId);
            string quiet = Number('q', options.Quiet);
            KittyProtocol.WriteTo(result, ["a=a", id, quiet, "s=1", "r=1", Number('z', AnimationDelay(image, firstFrame))], tmux: options.Tmux);
            for (int index = firstFrame + 1; index < image.FrameCount; index++) {

                List<string> frameControls = new List<string> { "a=f", id, quiet, "t=d", Number('f', options.Format), "X=1", Number('z', AnimationDelay(image, index)) };
                if (options.Compress) {
                    frameControls.Add("o=z");
                }
                WriteFrame(result, image, index, frameControls, options);
            }
            uint repeat = image.RepeatCount;
            KittyProtocol.WriteTo(result, ["a=a", id, quiet, "s=3", Number('v', repeat == 0 ? 1 : checked((long)repeat + 1))], tmux: options.Tmux);
        }
        if (options.Placeholder) {
            result.Write(KittyPlaceholder.Encode(options.ImageId, options.PlacementId, layout.Cells.Width, layout.Cells.Height));
        }
        return (result.ToString(), layout.Cells, new Size(image.Width, image.Height));
    }

    private static int AnimationDelay(ImageBackend image, int index) {
        int delay = image.FrameDelay(index);
        // Zero-duration source frames still need to be displayed; negative Kitty gaps hide them.
        return delay <= 0 ? GifTiming.DefaultDelay : delay;
    }

    private static void WriteFrame(TextWriter writer, ImageBackend image, int index, List<string> controls, KittyImageOptions options, ArraySegment<byte>? png = null) {
        if (options.Format == 100) {
            KittyProtocol.WriteRange(writer, controls, png ?? image.FramePngBuffer(index), options.Tmux, options.ChunkSize);
            return;
        }
#if NET472
        byte[] data = image.FrameBytes(index, options.Format);
#else
        using ImagePixelBuffer data = image.RentFrameBytes(index, options.Format);
#endif
        controls.Add(Number('s', image.Width));
        controls.Add(Number('v', image.Height));
#if NET472
        KittyProtocol.WriteTo(writer, controls, data, options.Tmux, options.ChunkSize);
#else
        KittyProtocol.WriteRange(writer, controls, data.Range, options.Tmux, options.ChunkSize);
#endif
    }
    internal static string Number(char key, long value) => key + "=" + value.ToString(CultureInfo.InvariantCulture);
}
