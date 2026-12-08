using System.Management.Automation;

namespace Sixel.Terminal;

/// <summary>Presentation for the image string's PowerShell format view. Conversion stays unwrapped.</summary>
public static class ImageFormatting {
    internal const string TypeName = "Sixel.Terminal.Image";

    // Keep a string BaseObject for modules that invoke the converters or cast their output.
    internal static void Mark(PSObject output) {
#if !NET472
        // Windows PowerShell's custom formatter counts escape packets as visible
        // text and splits them. Its backend must retain native string formatting.
        string text = output.BaseObject as string ?? string.Empty;
        if (text.StartsWith("\x1bP", StringComparison.Ordinal) ||
            text.StartsWith("\x1b_G", StringComparison.Ordinal) ||
            text.StartsWith("\x1b]1337;", StringComparison.Ordinal))
            output.TypeNames.Insert(0, TypeName);
#endif
    }

    /// <summary>Formats one image for interactive display without writing to the console or reading input.</summary>
    public static string Format(PSObject image) {
#if NET472
        if (image is null) throw new ArgumentNullException(nameof(image));
#else
        ArgumentNullException.ThrowIfNull(image);
#endif
        string payload = image.BaseObject as string ?? image.ToString();
        int rows = image.Properties["Height"]?.Value is int height ? height : 0;
        return Place(payload, rows, ImagePlacement.GetViewportHeight());
    }

    internal static string Place(string payload, int rows, int viewportHeight) {
        // Redirected/unknown output remains protocol-only.
        if (rows <= 0 || viewportHeight <= 0)
            return payload;
        if (rows >= viewportHeight) {
            // An origin that scrolls off the page cannot be restored. Good Image
            // defaults to neither cursor advancement nor scrolling, so request both
            // for display only. This applies to inline uploads and named renders.
            const string inline = "\u001bP!go=s";
            const string named = "\u001bP!go=r";
            if ((payload.StartsWith(inline, StringComparison.Ordinal) ||
                 payload.StartsWith(named, StringComparison.Ordinal)) &&
                payload.Length > inline.Length &&
                (payload[inline.Length] == ',' || payload[inline.Length] == '\u001b'))
                return payload.Insert(inline.Length, ",u,l");
            return payload;
        }

        // Reserve before saving the origin. Restore after the protocol, regardless of
        // whether that terminal moved its cursor. OutOfBand supplies the final newline,
        // so finish on the last image row rather than adding a second blank line.
        string lastRow = rows > 1 ? "\x1b[" + (rows - 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + "B" : string.Empty;
        return ImagePlacement.Begin(rows) + payload + "\u001b8" + lastRow + "\r";
    }
}
