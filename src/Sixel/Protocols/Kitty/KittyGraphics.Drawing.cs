#if NET472
using Sixel.Terminal;
using Sixel.Terminal.Models;

namespace Sixel.Protocols;

public static class KittyGraphics {
    internal static string Encode(ImageBackend image, ImageSize cells) => Encode(image.FramePngBuffer(0), cells);

    internal static string Encode(ArraySegment<byte> image, ImageSize cells) {
        List<string> controls = new List<string> { "a=T", "q=2", "f=100" };
        if (cells.Width > 0) {
            controls.Add(KittyImage.Number('c', cells.Width));
        }
        if (cells.Height > 0) {
            controls.Add(KittyImage.Number('r', cells.Height));
        }
        using StringWriter writer = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
        KittyProtocol.WriteRange(writer, controls, image);
        return writer.ToString();
    }

}
#endif
