using Sixel.Terminal;
using Sixel.Terminal.Models;
#if NET472
using Size = System.Drawing.Size;
#else
using Size = SixLabors.ImageSharp.Size;
#endif

namespace Sixel.Protocols;

/// <summary>What ConvertTo-GoodImage does with a decoded source.</summary>
internal enum GoodImageAction {
    /// <summary>o=s, or o=u followed by o=r when the image is named.</summary>
    Display,
    /// <summary>o=u only, for later o=r renders by name.</summary>
    Upload,
}

internal sealed class GoodImageOptions {
    /// <summary>Requested cells (c/r). Zero leaves the axis to the aspect ratio.</summary>
    internal int Width { get; set; }
    internal int Height { get; set; }
    internal CellSize Cell { get; set; } = new() { PixelWidth = 10, PixelHeight = 20 };
    internal string? Name { get; set; }
    internal GoodImageAction Action { get; set; } = GoodImageAction.Display;
    internal GoodImageFormat Format { get; set; } = GoodImageFormat.Png;
    internal GoodImageRender Render { get; set; } = new();
    internal bool RequestStatus { get; set; }
    internal bool Passthrough { get; set; }
    /// <summary>Raw headers appended to the last operation; later headers override earlier ones.</summary>
    internal string[] Headers { get; set; } = [];
}

/// <summary>Builds Good Image Protocol output for ConvertTo-GoodImage and ConvertTo-Sixel.</summary>
internal static class GoodImage {
    internal static (string Text, ImageSize Cells, Size Pixels) Encode(Stream source, GoodImageOptions options) =>
        Encode(source, options, out _);

    internal static (string Text, ImageSize Cells, Size Pixels) Encode(Stream source, GoodImageOptions options, out int scrollOffset) {
        if (options.Name is null && options.Action == GoodImageAction.Display && !options.Passthrough && options.Headers.Length == 0 &&
            options.Render.Resize == GoodImageResize.ResizeToFit && options.Render.Crop is null &&
            ImageBackend.CanDownscalePreview(source, options.Width, options.Height, options.Cell)) {
            using ImageBackend preview = ImageBackend.LoadPreview(source, options.Width, options.Height, options.Cell, out ImageLayout layout, kitty: false);
            preview.Resize(layout.Pixels.Width, layout.Pixels.Height, 0);
            return EncodeRange(preview, null, options, out scrollOffset);
        }
        ArraySegment<byte> original = ReadBuffer(source);
        using MemoryStream encoded = new(original.Array!, original.Offset, original.Count, writable: false);
        using ImageBackend image = ImageBackend.Load(encoded);
        return EncodeRange(image, original, options, out scrollOffset);
    }

    /// <param name="original">The encoded source, sent unchanged when it is already a single-frame PNG
    /// without re-encoding; null to always re-encode.</param>
    internal static (string Text, ImageSize Cells, Size Pixels) Encode(ImageBackend image, byte[]? original, GoodImageOptions options) =>
        EncodeRange(image, original is null ? (ArraySegment<byte>?)null : new ArraySegment<byte>(original), options, out _);

    internal static (string Text, ImageSize Cells, Size Pixels) Encode(ImageBackend image, ArraySegment<byte> original, GoodImageOptions options) =>
        EncodeRange(image, original, options, out _);

    private static (string Text, ImageSize Cells, Size Pixels) EncodeRange(ImageBackend image, ArraySegment<byte>? original, GoodImageOptions options, out int scrollOffset) {
        scrollOffset = -1;
        GoodImageRender requested = options.Render;
        bool named = options.Name is not null;
        if (options.Name is not null) {
            GoodImageProtocol.CheckName(options.Name);
        }
        if (requested.Crop.HasValue && !named) {
            throw new ArgumentException("A crop needs -Name: the oneshot operation cannot crop, so the image is uploaded and rendered by name.");
        }
        if (options.Action == GoodImageAction.Upload && !named) {
            throw new ArgumentException("Upload needs -Name, the name later renders refer to.");
        }

        // The cells follow the part of the source that is shown.
        (int sourceWidth, int sourceHeight) = (image.Width, image.Height);
        if (requested.Crop is { } crop) {
            if (crop.X >= image.Width || crop.Y >= image.Height) {
                throw new ArgumentOutOfRangeException(nameof(options), "The crop starts outside the image.");
            }
            sourceWidth = crop.Width > 0 ? Math.Min(crop.Width, image.Width - crop.X) : image.Width - crop.X;
            sourceHeight = crop.Height > 0 ? Math.Min(crop.Height, image.Height - crop.Y) : image.Height - crop.Y;
        }

        bool display = options.Action == GoodImageAction.Display;
        ImageLayout layout = ImageLayout.Calculate(sourceWidth, sourceHeight, options.Width, options.Height, options.Cell, sixel: false);
        ImageSize cells = layout.Cells;

        // Keep uploaded pixels unchanged. The render operation owns resizing, padding and alignment.
        if (requested.Resize != GoodImageResize.ResizeToFit) {
            cells = new ImageSize(options.Width > 0 ? options.Width : cells.Width, options.Height > 0 ? options.Height : cells.Height);
        }
        // Named images retain their source pixels for subsequent renders/crops.
        // Only a fitted oneshot preview has a known, disposable display raster.
        if (!named && display && !options.Passthrough && options.Headers.Length == 0 && requested.Crop is null &&
            requested.Resize == GoodImageResize.ResizeToFit && layout.ShouldDownscale(image.Width, image.Height)) {
            image.Resize(layout.Pixels.Width, layout.Pixels.Height, 0);
            original = null;
        }
        Size pixels = new(image.Width, image.Height);
        GoodImageResize resize = requested.Resize;
        if (options.Width == 0 && options.Height == 0 && resize == GoodImageResize.ResizeToFit) {
            // Occupied cells include partial cells; fitting to them would enlarge the source.
            resize = GoodImageResize.NoResize;
        }

        ArraySegment<byte> body;
        if (options.Format == GoodImageFormat.Png && original is { } originalBuffer &&
            IsPng(originalBuffer) && image.FrameCount == 1) {
            body = originalBuffer;
        }
        else if (options.Format is GoodImageFormat.Rgb or GoodImageFormat.Rgba) {
            int pixelFormat = options.Format == GoodImageFormat.Rgb ? 24 : 32;
            body = new ArraySegment<byte>(image.FrameBytes(0, pixelFormat));
        }
        else {
            body = image.FramePngBuffer(0);
        }
        bool raw = options.Format is GoodImageFormat.Rgb or GoodImageFormat.Rgba;
        int rawWidth = raw ? pixels.Width : 0;
        int rawHeight = raw ? pixels.Height : 0;

        GoodImageRender render = new() {
            Columns = cells.Width,
            Rows = cells.Height,
            Alignment = requested.Alignment,
            Resize = resize,
            Layer = requested.Layer,
            Crop = requested.Crop,
            UpdateCursor = requested.UpdateCursor,
            AutoScroll = requested.AutoScroll,
        };

        string text;
        if (!named) {
            text = GoodImageProtocol.OneshotRange(body, render, options.Format, rawWidth, rawHeight, options.RequestStatus, options.Headers);
            scrollOffset = GoodImageProtocol.OperationEnd;
        }
        else if (!display) {
            text = GoodImageProtocol.UploadRange(options.Name!, body, options.Format, rawWidth, rawHeight, options.RequestStatus, options.Headers);
        }
        else {
            string upload = GoodImageProtocol.UploadRange(options.Name!, body, options.Format, rawWidth, rawHeight, options.RequestStatus);
            scrollOffset = upload.Length + GoodImageProtocol.OperationEnd;
            text = upload +
                GoodImageProtocol.Render(options.Name!, render, options.RequestStatus, options.Headers);
        }
        return (text, cells, pixels);
    }

    /// <summary>o=r for an image uploaded earlier, without terminal placement wrappers.</summary>
    internal static string Render(GoodImageOptions options) {
        if (options.Name is null) {
            throw new ArgumentException("Rendering by name needs -Name.");
        }
        GoodImageRender requested = options.Render;
        GoodImageRender render = new() {
            Columns = options.Width,
            Rows = options.Height,
            Alignment = requested.Alignment,
            Resize = requested.Resize,
            Layer = requested.Layer,
            Crop = requested.Crop,
            UpdateCursor = requested.UpdateCursor,
            AutoScroll = requested.AutoScroll,
        };
        string text = GoodImageProtocol.Render(options.Name, render, options.RequestStatus, options.Headers);
        return text;
    }

    internal static bool IsPng(byte[] data) => IsPng(new ArraySegment<byte>(data));

    private static bool IsPng(ArraySegment<byte> data) => ImageInputBuffer.IsPng(data);

    internal static ArraySegment<byte> ReadBuffer(Stream source) => ImageInputBuffer.Read(source);
}
