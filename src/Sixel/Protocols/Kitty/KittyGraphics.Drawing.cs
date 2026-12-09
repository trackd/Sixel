#if NET472
using Sixel.Terminal;
using Sixel.Terminal.Models;

namespace Sixel.Protocols;

public static class KittyGraphics {
    internal static string Encode(ImageBackend image, ImageSize cells) {
        List<string> controls = new List<string> { "a=T", "q=2", "f=100",
            KittyImage.Number('c', cells.Width), KittyImage.Number('r', cells.Height) };
        using StringWriter writer = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
        KittyProtocol.WriteRange(writer, controls, image.FramePngBuffer(0));
        return writer.ToString();
    }

}
#endif
