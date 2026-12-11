using System.Management.Automation;

namespace Sixel.Terminal;

/// <summary>Presentation for the image string's PowerShell format view. Conversion stays unwrapped.</summary>
public static class ImageFormatting {
    internal const string TypeName = "Sixel.Terminal.Image";

    // Keep a string BaseObject for modules that invoke the converters or cast their output.
    internal static void Mark(PSObject output, int scrollOffset = -1) {
#if !NET472
        // Windows PowerShell's custom formatter counts escape packets as visible
        // text and splits them. Its backend must retain native string formatting.
        output.TypeNames.Insert(0, TypeName);
        if (scrollOffset >= 0) {
            output.Properties.Add(new PSNoteProperty("ScrollOffset", scrollOffset));
        }
#endif
    }

    /// <summary>Formats one image for interactive display without writing to the console or reading input.</summary>
    public static string Format(PSObject image) {
        ThrowHelper.ThrowIfNull(image);
        string payload = image.BaseObject as string ?? image.ToString();
        int rows = image.Properties["Height"]?.Value is int height ? height : 0;
        int scrollOffset = image.Properties["ScrollOffset"]?.Value is int offset ? offset : -1;
        return Place(payload, rows, ImagePlacement.GetViewportHeight(), scrollOffset);
    }

    internal static string Place(string payload, int rows, int viewportHeight, int scrollOffset = -1) {
        // Redirected/unknown output remains protocol-only.
        if (rows <= 0 || viewportHeight <= 0) {
            return payload;
        }
        if (rows >= viewportHeight) {
            // The encoder records where native scrolling flags belong. No image
            // payload is searched or re-encoded when its origin cannot be restored.
            if (scrollOffset >= 0) {
                return payload.Insert(scrollOffset, ",u,l");
            }
            return payload;
        }

        // Reserve before saving the origin. Restore after the protocol, regardless of
        // whether that terminal moved its cursor. OutOfBand supplies the final newline,
        // so finish on the last image row rather than adding a second blank line.
        string lastRow = rows > 1 ? "\x1b[" + (rows - 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + "B" : string.Empty;
        return ImagePlacement.Begin(rows) + payload + "\u001b8" + lastRow + "\r";
    }
}
