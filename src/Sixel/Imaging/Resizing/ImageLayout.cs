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

    private ImageLayout(Size pixels, ImageSize cells) {
        Pixels = pixels;
        Cells = cells;
    }

    internal static ImageSize Measure(int width, int height, CellSize cell, bool sixel) {
        ValidateCell(cell);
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
        if (columns > 0 && (rows == 0 || maxWidth * height <= maxHeight * width)) {
            pixelWidth = checked((int)maxWidth);
            pixelHeight = checked((int)Math.Max(1, height * maxWidth / width));
        }
        else if (rows > 0) {
            pixelHeight = checked((int)maxHeight);
            pixelWidth = checked((int)Math.Max(1, width * maxHeight / height));
        }
        Size pixels = new Size(pixelWidth, pixelHeight);
        return new ImageLayout(pixels, Measure(pixelWidth, pixelHeight, cell, sixel));
    }

    private static void ValidateCell(CellSize cell) {
        if (cell.PixelWidth <= 0 || cell.PixelHeight <= 0) {
            throw new ArgumentOutOfRangeException(nameof(cell), "Cell dimensions must be positive.");
        }
    }
}
