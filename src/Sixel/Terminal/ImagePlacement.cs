using System.Globalization;
using System.Text;

namespace Sixel.Terminal;

/// <summary>Placement used by image formatting and GIF playback, never by conversion.</summary>
internal static class ImagePlacement {
    // Request inline scrolling with the optional cursor-right mode disabled.
    // XTSAVE keeps the user's settings (Contour sets 8452 by default) for RestoreSixelModes.
    internal const string SixelModes = "\x1b[?80;8452s\x1b[?80l\x1b[?8452l";
    // XTRESTORE; terminals without XTSAVE ignore both.
    internal const string RestoreSixelModes = "\x1b[?80;8452r";
    // IND (ESC D) scrolls like a newline but keeps the cursor column, so an
    // image drawn after CUP or other text starts where the cursor was.
    internal static string Begin(int rows) {
        string count = rows.ToString(CultureInfo.InvariantCulture);
        StringBuilder result = new StringBuilder(checked(rows * 2 + count.Length + 5));
        for (int row = 0; row < rows; row++) {
            result.Append("\x1b" + "D");
        }
        return result.
            Append("\x1b[").
            Append(count).
            Append("A\x1b" + "7").ToString();
    }

    internal static string End(int rows) =>
        "\x1b" + "8\x1b[" + rows.ToString(CultureInfo.InvariantCulture) + "B\r";

    internal static int GetViewportHeight() {
        if (Console.IsOutputRedirected) {
            return 0;
        }
        try {
            return Console.WindowHeight;
        }
        catch (IOException) {
            return 0;
        }
        catch (PlatformNotSupportedException) {
            return 0;
        }
    }
}
