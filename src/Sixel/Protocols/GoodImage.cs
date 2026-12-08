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
    /// <summary>Send the source at its own size and let the terminal apply the resize policy.</summary>
    internal bool Passthrough { get; set; }
    internal GoodImageRender Render { get; set; } = new();
    internal bool RequestStatus { get; set; }
    /// <summary>Raw headers appended to the last operation; later headers override earlier ones.</summary>
    internal string[] Headers { get; set; } = [];
}

/// <summary>Builds Good Image Protocol output for ConvertTo-GoodImage and ConvertTo-Sixel.</summary>
internal static class GoodImage {
    internal static (string Text, ImageSize Cells, Size Pixels) Encode(Stream source, GoodImageOptions options) {
        byte[] original = ReadAll(source);
        using var image = ImageBackend.Load(new MemoryStream(original));
        return Encode(image, original, options);
    }

    /// <param name="original">The encoded source, sent unchanged when it is already a single-frame PNG
    /// that needs no local resizing; null to always re-encode.</param>
    internal static (string Text, ImageSize Cells, Size Pixels) Encode(ImageBackend image, byte[]? original, GoodImageOptions options) {
        GoodImageRender requested = options.Render;
        bool named = options.Name is not null;
        if (options.Name is not null) GoodImageProtocol.CheckName(options.Name);
        if (requested.Crop.HasValue && !named)
            throw new ArgumentException("A crop needs -Name: the oneshot operation cannot crop, so the image is uploaded and rendered by name.");
        if (options.Action == GoodImageAction.Upload && !named)
            throw new ArgumentException("Upload needs -Name, the name later renders refer to.");

        // The cells follow the part of the source that is shown.
        (int sourceWidth, int sourceHeight) = (image.Width, image.Height);
        if (requested.Crop is { } crop) {
            if (crop.X >= image.Width || crop.Y >= image.Height)
                throw new ArgumentOutOfRangeException(nameof(options), "The crop starts outside the image.");
            sourceWidth = crop.Width > 0 ? Math.Min(crop.Width, image.Width - crop.X) : image.Width - crop.X;
            sourceHeight = crop.Height > 0 ? Math.Min(crop.Height, image.Height - crop.Y) : image.Height - crop.Y;
        }

        bool display = options.Action == GoodImageAction.Display;
        ImageLayout layout = ImageLayout.Calculate(sourceWidth, sourceHeight, options.Width, options.Height, options.Cell, sixel: false);
        ImageSize cells = layout.Cells;

        // Fit is done here, exactly, padded to whole cells. Any other policy, a crop or passthrough
        // sends the source at its own size and lets the terminal resize it into the requested cells.
        bool fitLocally = !options.Passthrough && !requested.Crop.HasValue && requested.Resize == GoodImageResize.ResizeToFit;
        if (fitLocally) {
            image.Resize(layout.Pixels.Width, layout.Pixels.Height, 0);
            image.Pad(cells, options.Cell);
        }
        else if (requested.Resize != GoodImageResize.ResizeToFit) {
            cells = new ImageSize(options.Width > 0 ? options.Width : cells.Width, options.Height > 0 ? options.Height : cells.Height);
        }
        var pixels = new Size(image.Width, image.Height);

        ArraySegment<byte> body = options.Format == GoodImageFormat.Png && !fitLocally && original is not null &&
            IsPng(original) && image.FrameCount == 1
            ? new ArraySegment<byte>(original)
            : options.Format is GoodImageFormat.Rgb or GoodImageFormat.Rgba
                ? new ArraySegment<byte>(image.FrameBytes(0, options.Format == GoodImageFormat.Rgb ? 24 : 32))
                : image.FramePngBuffer(0);
        bool raw = options.Format is GoodImageFormat.Rgb or GoodImageFormat.Rgba;
        int rawWidth = raw ? pixels.Width : 0, rawHeight = raw ? pixels.Height : 0;

        var render = new GoodImageRender {
            Columns = cells.Width,
            Rows = cells.Height,
            Alignment = requested.Alignment,
            Resize = requested.Resize,
            Layer = requested.Layer,
            Crop = requested.Crop,
            UpdateCursor = requested.UpdateCursor,
            AutoScroll = requested.AutoScroll,
        };

        string text;
        if (!named) {
            text = GoodImageProtocol.OneshotRange(body, render, options.Format, rawWidth, rawHeight, options.RequestStatus, options.Headers);
        }
        else if (!display) {
            text = GoodImageProtocol.UploadRange(options.Name!, body, options.Format, rawWidth, rawHeight, options.RequestStatus, options.Headers);
        }
        else {
            text = GoodImageProtocol.UploadRange(options.Name!, body, options.Format, rawWidth, rawHeight, options.RequestStatus) +
                GoodImageProtocol.Render(options.Name!, render, options.RequestStatus, options.Headers);
        }
        return (text, cells, pixels);
    }

    /// <summary>o=r for an image uploaded earlier, without terminal placement wrappers.</summary>
    internal static string Render(GoodImageOptions options) {
        if (options.Name is null) throw new ArgumentException("Rendering by name needs -Name.");
        GoodImageRender requested = options.Render;
        var render = new GoodImageRender {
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

    internal static bool IsPng(byte[] data) =>
        data.Length >= 8 && data[0] == 0x89 && data[1] == (byte)'P' && data[2] == (byte)'N' && data[3] == (byte)'G' &&
        data[4] == 0x0D && data[5] == 0x0A && data[6] == 0x1A && data[7] == 0x0A;

    private static byte[] ReadAll(Stream source) {
        if (source.CanSeek) source.Position = 0;
        using var buffer = new MemoryStream();
        source.CopyTo(buffer);
        return buffer.ToArray();
    }
}
