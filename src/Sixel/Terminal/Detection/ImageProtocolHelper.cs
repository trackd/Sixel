using Sixel.Terminal.Models;

namespace Sixel.Terminal;
/// <summary>
/// Helper methods for selecting the best supported terminal image protocol.
/// Uses the same Sixel, Kitty, inline, blocks priority as automatic conversion.
/// </summary>
public static class ImageProtocolHelper {
    public static ImageProtocol GetBestSupported(ImageProtocol supported) => GetBestSupported(supported, kittyConfirmed: false);

    /// <summary>
    /// A Kitty reply measured by the runtime probe outranks Sixel: Kitty keeps full colour and
    /// alpha, while Sixel is quantized to a palette.
    /// </summary>
    internal static ImageProtocol GetBestSupported(ImageProtocol supported, bool kittyConfirmed) {
        if (kittyConfirmed && (supported & ImageProtocol.KittyGraphicsProtocol) != 0) {
            return ImageProtocol.KittyGraphicsProtocol;
        }
        if ((supported & ImageProtocol.Sixel) != 0) {
            return ImageProtocol.Sixel;
        }
        if ((supported & ImageProtocol.KittyGraphicsProtocol) != 0) {
            return ImageProtocol.KittyGraphicsProtocol;
        }
        if ((supported & ImageProtocol.InlineImageProtocol) != 0) {
            return ImageProtocol.InlineImageProtocol;
        }
        if ((supported & ImageProtocol.Blocks) != 0) {
            return ImageProtocol.Blocks;
        }
        return ImageProtocol.Blocks; // fallback
    }
}
