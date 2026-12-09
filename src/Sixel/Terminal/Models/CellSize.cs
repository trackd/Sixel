namespace Sixel.Terminal.Models;
/// <summary>
/// Represents the size of a terminal cell in pixels for Sixel rendering.
/// </summary>
public class CellSize {
    /// <summary>
    /// Gets the width of a cell in pixels.
    /// </summary>
    public int PixelWidth { get; set; }

    /// <summary>
    /// Gets the height of a cell in pixels.
    /// Used for aspect-ratio fitting and measuring the output's occupied cell rows.
    /// </summary>
    public int PixelHeight { get; set; }
}
