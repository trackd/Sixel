using Sixel.Terminal.Models;
#if NET472
using System.Drawing;
#else
using SixLabors.ImageSharp;
#endif

namespace Sixel.Terminal;

/// <summary>Resolves pixels and occupied cells together, before any rasterization.</summary>
internal readonly struct ImageLayout {
    internal Size Pixels { get; }
    internal ImageSize Cells { get; }
    internal ImageSize ScaleCells { get; }

    // Bound a preview's transfer raster, never enlarge it locally. Native-size
    // layouts equal the source, so omitted dimensions retain the original pixels.
    internal bool ShouldDownscale(int width, int height) =>
        width >= Pixels.Width && height >= Pixels.Height && (width > Pixels.Width || height > Pixels.Height);

    private ImageLayout(Size pixels, ImageSize cells, ImageSize scaleCells) {
        Pixels = pixels;
        Cells = cells;
        ScaleCells = scaleCells;
    }

    internal static ImageLayout CalculateKitty(int width, int height, int columns, int rows, CellSize cell) {
        ImageLayout layout = Calculate(width, height, columns, rows, cell, sixel: false);
        ImageSize cells = layout.Cells;
        Size pixels = layout.Pixels;
        // Kitty derives the omitted axis from the source aspect ratio and rounds occupied
        // cells up. Do not first truncate that dimension to a whole raster pixel.
        if (layout.ScaleCells.Width > 0) {
            long numerator = (long)layout.Pixels.Width * height;
            long denominator = (long)width * cell.PixelHeight;
            cells = new ImageSize(cells.Width, checked((int)((numerator + denominator - 1) / denominator)));
            pixels.Height = checked((int)(((long)pixels.Width * height + width - 1) / width));
        }
        else if (layout.ScaleCells.Height > 0) {
            long numerator = (long)layout.Pixels.Height * width;
            long denominator = (long)height * cell.PixelWidth;
            cells = new ImageSize(checked((int)((numerator + denominator - 1) / denominator)), cells.Height);
            pixels.Width = checked((int)(((long)pixels.Height * width + height - 1) / height));
        }
        return new ImageLayout(pixels, cells, layout.ScaleCells);
    }

    internal static ImageSize Measure(int width, int height, CellSize cell, bool sixel) {
        ValidateCell(cell);
        // Reserve terminal rows for complete sixel bands without padding the raster.
        // For example, 21 painted pixels occupy 24 band pixels and two 20-pixel rows.
        long occupiedHeight = sixel ? ((long)height + 5) / 6 * 6 : height;
        return new ImageSize(
            checked((int)Math.Max(1, ((long)width + cell.PixelWidth - 1) / cell.PixelWidth)),
            checked((int)Math.Max(1, (occupiedHeight + cell.PixelHeight - 1) / cell.PixelHeight)));
    }

    internal static ImageLayout Calculate(int width, int height, int columns, int rows, CellSize cell, bool sixel) {
        ValidateCell(cell);
        if (width <= 0 || height <= 0) {
            throw new ArgumentOutOfRangeException(nameof(width), "Image dimensions must be positive.");
        }
        if (columns < 0 || rows < 0) {
            throw new ArgumentOutOfRangeException(nameof(columns), "Cell bounds cannot be negative; zero means unconstrained.");
        }

        // Cell occupancy is metadata, not a resize request. Preserve partial cells
        // and partial sixel bands when neither dimension was explicitly requested.
        if (columns == 0 && rows == 0) {
            return new ImageLayout(new Size(width, height), Measure(width, height, cell, sixel), default);
        }

        long maxWidth = columns > 0 ? checked(columns * cell.PixelWidth) : 0;
        long maxHeight = rows > 0 ? checked(rows * cell.PixelHeight) : 0;
        if (sixel && rows > 0) {
            maxHeight = maxHeight / 6 * 6;
            if (maxHeight < 6) {
                throw new ArgumentOutOfRangeException(nameof(rows), "The height must accommodate at least one sixel band (6 pixels).");
            }
        }

        // Compare rational scales exactly, then divide only the unconstrained axis.
        // Floating-point multiplication could shrink the limiting axis by one pixel
        // (e.g. 13 * (63 / 13.0) floors to 62). Products fit Int64 because each
        // dimension/budget is bounded by Int32 above.
        int pixelWidth = width;
        int pixelHeight = height;
        ImageSize scaleCells = default;
        if (columns > 0 && (rows == 0 || maxWidth * height <= maxHeight * width)) {
            pixelWidth = checked((int)maxWidth);
            pixelHeight = checked((int)Math.Max(1, height * maxWidth / width));
            scaleCells = new ImageSize(columns, 0);
        }
        else if (rows > 0) {
            pixelHeight = checked((int)maxHeight);
            pixelWidth = checked((int)Math.Max(1, width * maxHeight / height));
            scaleCells = new ImageSize(0, rows);
        }
        Size pixels = new Size(pixelWidth, pixelHeight);
        return new ImageLayout(pixels, Measure(pixelWidth, pixelHeight, cell, sixel), scaleCells);
    }

    private static void ValidateCell(CellSize cell) {
        if (cell.PixelWidth <= 0 || cell.PixelHeight <= 0) {
            throw new ArgumentOutOfRangeException(nameof(cell), "Cell dimensions must be positive.");
        }
    }
}
