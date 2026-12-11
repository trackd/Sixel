using Sixel.Protocols;
using Sixel.Terminal.Models;
#if NET472
using Size = System.Drawing.Size;
#else
using Size = SixLabors.ImageSharp.Size;
#endif
namespace Sixel.Terminal;

/// <summary>
/// Provides methods to load and convert images to terminal-compatible formats using various image protocols.
/// </summary>
public static class ConvertTo {
    /// <summary>
    /// Load an image and convert it to a terminal compatible format.
    /// </summary>
    /// <param name="imageProtocol">The image protocol to use for conversion.</param>
    /// <param name="imageStream">The image stream to convert.</param>
    /// <param name="maxColors">The maximum number of colors to use (for Sixel).</param>
    /// <param name="width">The target width in character cells, or 0 to use default size.</param>
    /// <param name="height">The target height in character cells, or 0 to maintain aspect ratio.</param>
    /// <param name="Force">Whether to force conversion even if terminal doesn't support the protocol.</param>
    /// <returns>A tuple containing the image size and the converted image data.</returns>
    /// <exception cref="InvalidOperationException"></exception>
    public static (ImageSize Size, string Data) ConsoleImage(
        ImageProtocol imageProtocol,
        Stream imageStream,
        int maxColors,
        int width = 0,
        int height = 0,
        bool Force = false
    ) => ConsoleImage(imageProtocol, imageStream, maxColors, width, height, Force, out _);

    internal static (ImageSize Size, string Data) ConsoleImage(
        ImageProtocol imageProtocol,
        Stream imageStream,
        int maxColors,
        int width,
        int height,
        bool Force,
        out ImageProtocol protocol
    ) {
        /// this is a guess at the protocol based on the environment variables and VT responses.
        /// the parameter `imageProtocol` is the chosen protocol, we need to see if that is supported.
        ImageProtocol[] autoProtocol = Compatibility.GetTerminalInfo().Protocol;

        // Auto: a probe-confirmed Kitty reply first, then Sixel > Kitty > Inline > Blocks.
        protocol = imageProtocol;
        if (imageProtocol == ImageProtocol.Auto) {
            ImageProtocol supported = default;
            foreach (ImageProtocol available in autoProtocol) {
                supported |= available;
            }
            protocol = ImageProtocolHelper.GetBestSupported(supported, Compatibility.GetRuntimeCapabilities().Kitty == true);
        }
        ArraySegment<byte> original = default;
        CellSize cell = Compatibility.GetCellSize();
        bool boundedPreview = protocol == ImageProtocol.GoodImageProtocol &&
            ImageBackend.CanDownscalePreview(imageStream, width, height, cell);
        if (protocol is ImageProtocol.InlineImageProtocol or ImageProtocol.GoodImageProtocol) {
            if (!boundedPreview) {
                original = ImageInputBuffer.Read(imageStream);
            }
        }
        using MemoryStream? encodedSource = original.Array is null ? null : new MemoryStream(original.Array, original.Offset, original.Count, writable: false);
        ImageLayout layout = default;
        using ImageBackend image = LoadImage(protocol, encodedSource ?? imageStream, width, height, cell, out layout);
        if (protocol is not ImageProtocol.Sixel and not ImageProtocol.KittyGraphicsProtocol) {
            layout = ImageLayout.Calculate(image.Width, image.Height, width, height, cell, sixel: false);
        }
        ImageSize constrainedSize = layout.Cells;

        // Use the resolved protocol for all logic below
        switch (protocol) {
            case ImageProtocol.Sixel:
                if (!autoProtocol.Contains(ImageProtocol.Sixel) && !Compatibility.TerminalSupportsSixel() && !Force) {
                    throw new InvalidOperationException("Terminal does not support sixel, override with -Force");
                }
                // Raster dimensions and occupied cells come from the same layout.
                image.Resize(layout.Pixels.Width, layout.Pixels.Height, maxColors);
                ImageSize finalSize = layout.Cells;
                string data = image.SixelFrame(0);
                return (finalSize, data);

            case ImageProtocol.KittyGraphicsProtocol:
                if (!autoProtocol.Contains(ImageProtocol.KittyGraphicsProtocol) && !Compatibility.TerminalSupportsKitty() && !Force) {
                    throw new InvalidOperationException("Terminal does not support Kitty, override with -Force");
                }
                ImageSize kittySize = layout.Cells;
                if (layout.ShouldDownscale(image.Width, image.Height)) {
                    image.Resize(layout.Pixels.Width, layout.Pixels.Height, 0);
                }
                return (kittySize, KittyGraphics.Encode(image, layout.ScaleCells));

            case ImageProtocol.GoodImageProtocol:
                // Preview: only when asked for, and only after DA1 announced it (or -Force).
                if (!Compatibility.TerminalSupportsGoodImageProtocol() && !Force) {
                    throw new InvalidOperationException("Terminal did not announce the Good Image Protocol (DA1 90), override with -Force");
                }
                (string Text, ImageSize Cells, Size Pixels) gip = GoodImage.Encode(image, original, new GoodImageOptions { Width = width, Height = height, Cell = cell });
                return (gip.Cells, gip.Text);

            case ImageProtocol.InlineImageProtocol:
                if (!autoProtocol.Contains(ImageProtocol.InlineImageProtocol) && !Force) {
                    throw new InvalidOperationException("Terminal does not support Inline Image, override with -Force");
                }
                // Rounded occupied cells must not turn a native-size image into a resize.
                ImageSize inlineSize = width == 0 && height == 0 ? default : layout.Cells;
                if (ImageInputBuffer.IsInlineFormat(original) && (!ImageInputBuffer.IsPng(original) || image.FrameCount == 1)) {
                    return (layout.Cells, InlineImage.ImageToInline(original, inlineSize.Width, inlineSize.Height));
                }
                return (layout.Cells, image.InlineText(inlineSize));

            case ImageProtocol.Blocks:
                return image.Text(constrainedSize, braille: false);

            case ImageProtocol.Braille:
                return image.Text(constrainedSize, braille: true);
            case ImageProtocol.Auto:
                // Defensive assertion: the Auto protocol should have been resolved to a concrete protocol above.
                // Reaching this case indicates a logic error in the protocol resolution code.
                throw new InvalidOperationException("Auto protocol should have been resolved");
            default:
                throw new InvalidOperationException($"Unsupported image protocol: {protocol}");
        }
    }

    private static ImageBackend LoadImage(ImageProtocol protocol, Stream source, int width, int height,
        CellSize cell, out ImageLayout layout) {
        if (protocol == ImageProtocol.Sixel) {
            return ImageBackend.LoadSixel(source, width, height, cell, out layout);
        }
        if (protocol is ImageProtocol.KittyGraphicsProtocol or ImageProtocol.GoodImageProtocol) {
            return ImageBackend.LoadPreview(source, width, height, cell, out layout, kitty: protocol == ImageProtocol.KittyGraphicsProtocol);
        }
        layout = default;
        return ImageBackend.Load(source);
    }
}
