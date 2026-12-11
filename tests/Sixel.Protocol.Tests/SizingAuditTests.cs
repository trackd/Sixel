using System.Reflection;
using System.Text.RegularExpressions;
using Sixel.Terminal;
using Sixel.Terminal.Models;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Xunit;

namespace Sixel.Protocol.Tests;

public sealed partial class SizingAuditTests : IDisposable {
    [GeneratedRegex("q\"1;1;(?<w>[0-9]+);(?<h>[0-9]+)")]
    private static partial Regex RasterPattern();
    [GeneratedRegex(";([^\u001b]*)\u001b\\\\")]
    private static partial Regex PacketDataPattern();
    [GeneratedRegex("\u001b\\[[0-9;]*m")]
    private static partial Regex SgrPattern();
    private readonly FieldInfo cellField = typeof(Compatibility).GetField("_cellSize", BindingFlags.Static | BindingFlags.NonPublic)!;
    private readonly object? savedCell;

    public SizingAuditTests() => savedCell = cellField.GetValue(null);
    public void Dispose() => cellField.SetValue(null, savedCell);

    [Theory]
    [InlineData(13, 7, 7, 0, 9, 23, false, 63, 33)]
    [InlineData(13, 7, 63, 0, 1, 1, false, 63, 33)]
    [InlineData(11, 7, 23, 0, 9, 23, false, 207, 131)]
    [InlineData(7, 13, 0, 7, 23, 9, false, 33, 63)]
    [InlineData(13, 11, 0, 3, 11, 23, true, 78, 66)]
    [InlineData(61, 113, 7, 3, 9, 17, true, 25, 48)]
    public void FitUsesExactRatiosWithoutShrinkingTheLimitingAxis(int width, int height, int columns, int rows,
        int cellWidth, int cellHeight, bool sixel, int expectedWidth, int expectedHeight) {
        ImageLayout layout = ImageLayout.Calculate(width, height, columns, rows,
            new CellSize { PixelWidth = cellWidth, PixelHeight = cellHeight }, sixel);
        Assert.Equal(expectedWidth, layout.Pixels.Width);
        Assert.Equal(expectedHeight, layout.Pixels.Height);
    }

    [Theory]
    [InlineData(1, 1, 10, 20, 1, 1)]
    [InlineData(13, 11, 10, 20, 2, 1)]
    [InlineData(31, 21, 10, 20, 4, 2)]
    [InlineData(467, 474, 10, 20, 47, 24)]
    [InlineData(1201, 797, 11, 23, 110, 35)]
    public void UnrequestedDimensionsPreserveNativeRasterAndOnlyRoundOccupancy(int width, int height,
        int cellWidth, int cellHeight, int columns, int rows) {
        ImageLayout layout = ImageLayout.Calculate(width, height, 0, 0,
            new CellSize { PixelWidth = cellWidth, PixelHeight = cellHeight }, sixel: true);
        Assert.Equal(new Size(width, height), layout.Pixels);
        Assert.Equal(columns, layout.Cells.Width);
        Assert.Equal(rows, layout.Cells.Height);
        Assert.Equal(0, layout.ScaleCells.Width);
        Assert.Equal(0, layout.ScaleCells.Height);
    }

    [Theory]
    [InlineData(17, 20, 1)]
    [InlineData(18, 20, 1)]
    [InlineData(19, 20, 2)]
    [InlineData(20, 20, 2)]
    [InlineData(21, 20, 2)]
    [InlineData(18, 23, 1)]
    [InlineData(19, 23, 2)]
    [InlineData(6, 6, 1)]
    [InlineData(7, 6, 2)]
    public void SixelOccupancyRoundsToBandsBeforeCellsWithoutChangingPixels(int height, int cellHeight, int rows) {
        ImageLayout layout = ImageLayout.Calculate(1, height, 0, 0,
            new CellSize { PixelWidth = 1, PixelHeight = cellHeight }, sixel: true);
        Assert.Equal(height, layout.Pixels.Height);
        Assert.Equal(rows, layout.Cells.Height);
    }

    [Fact]
    public void ResizerWithoutDimensionsPreservesPixelsAndImageInstance() {
        cellField.SetValue(null, new CellSize { PixelWidth = 10, PixelHeight = 20 });
        using Image<Rgba32> image = new(13, 7);
        image[0, 0] = new Rgba32(100, 50, 25, 128);
        image[12, 6] = new Rgba32(200, 150, 100, 255);
        byte[] before = new byte[13 * 7 * 4];
        image.CopyPixelDataTo(before);
        (ImageSize Size, Image<Rgba32> ConsoleImage) result = Resizer.OldResizeToCharacterCells(image, 256, null, null);
        Assert.Same(image, result.ConsoleImage);
        Assert.Equal(new Size(13, 7), image.Size);
        byte[] after = new byte[before.Length];
        image.CopyPixelDataTo(after);
        Assert.Equal(before, after);
        Assert.Equal(2, result.Size.Width);
        Assert.Equal(1, result.Size.Height);
    }

    [Theory]
    [InlineData(0, 0, 13, 7, 2, 1)]
    [InlineData(7, 0, 63, 33, 7, 2)]
    [InlineData(0, 3, 122, 66, 14, 3)]
    [InlineData(7, 3, 63, 33, 7, 2)]
    [InlineData(1, 0, 9, 4, 1, 1)]
    public void SixelConversionOnlyResizesWhenDimensionsAreRequested(int columns, int rows,
        int expectedWidth, int expectedHeight, int expectedColumns, int expectedRows) {
        cellField.SetValue(null, new CellSize { PixelWidth = 9, PixelHeight = 23 });
        using Image<Rgba32> image = new(13, 7, new Rgba32(255, 0, 0));
        using MemoryStream input = new();
        image.SaveAsPng(input);
        input.Position = 0;
        (ImageSize Size, string Data) result = ConvertTo.ConsoleImage(ImageProtocol.Sixel, input, 16, columns, rows, true);
        Match raster = RasterPattern().Match(result.Data);
        Assert.True(raster.Success);
        Assert.Equal(expectedWidth, int.Parse(raster.Groups["w"].Value, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(expectedHeight, int.Parse(raster.Groups["h"].Value, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(expectedColumns, result.Size.Width);
        Assert.Equal(expectedRows, result.Size.Height);
    }

    [Fact]
    public void DefaultGifDimensionsPreserveEveryFrameRaster() {
        cellField.SetValue(null, new CellSize { PixelWidth = 10, PixelHeight = 20 });
        using Image<Rgba32> image = new(13, 7, new Rgba32(255, 0, 0));
        image.Frames.AddFrame(image.Frames.RootFrame);
        using MemoryStream input = new();
        image.SaveAsGif(input);
        input.Position = 0;
        SixelGif result = Sixel.Protocols.GifToSixel.ConvertGif(input, 16, 0, 1);
        Assert.Equal(2, result.Sixel.Count);
        Assert.Equal(2, result.Width);
        Assert.Equal(1, result.Height);
        Assert.All(result.Sixel, frame => {
            Match raster = RasterPattern().Match(frame);
            Assert.True(raster.Success);
            Assert.Equal("13", raster.Groups["w"].Value);
            Assert.Equal("7", raster.Groups["h"].Value);
        });
    }

    [Fact]
    public void LayoutProductsAndSixelRoundingDoNotOverflowBeforeDivision() {
        ImageLayout layout = ImageLayout.Calculate(int.MaxValue, int.MaxValue, 1, 1,
            new CellSize { PixelWidth = int.MaxValue, PixelHeight = int.MaxValue }, sixel: true);
        Assert.Equal(new Size(2147483646, 2147483646), layout.Pixels);
        Assert.Equal(1, layout.Cells.Width);
        Assert.Equal(1, layout.Cells.Height);
        ImageSize measured = ImageLayout.Measure(int.MaxValue, int.MaxValue,
            new CellSize { PixelWidth = 10, PixelHeight = 20 }, sixel: true);
        Assert.Equal(214748365, measured.Width);
        Assert.Equal(107374183, measured.Height);
    }

    [Theory]
    [InlineData(int.MaxValue, 0)]
    [InlineData(0, int.MaxValue)]
    public void UnrepresentableRequestedRasterBudgetsAreRejected(int columns, int rows) =>
        Assert.Throws<OverflowException>(() => ImageLayout.Calculate(13, 7, columns, rows,
            new CellSize { PixelWidth = 10, PixelHeight = 20 }, sixel: true));

    [Fact]
    public void HeightBudgetMustAccommodateACompleteSixelBand() {
        CellSize cell = new() { PixelWidth = 10, PixelHeight = 5 };
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageLayout.Calculate(13, 7, 0, 1, cell, sixel: true));
        ImageLayout layout = ImageLayout.Calculate(13, 7, 0, 2, cell, sixel: true);
        Assert.Equal(new Size(11, 6), layout.Pixels);
        Assert.Equal(2, layout.Cells.Height);
    }

    [Theory]
    [InlineData(0, 0, 11, 23, 2, 1)]
    [InlineData(7, 0, 9, 23, 7, 3)]
    [InlineData(0, 3, 11, 23, 8, 3)]
    [InlineData(7, 3, 9, 17, 7, 3)]
    public void PlacementMetadataDistinguishesSourcePixelsFromDisplayCells(int columns, int rows, int cellWidth, int cellHeight, int expectedColumns, int expectedRows) {
        cellField.SetValue(null, new CellSize { PixelWidth = cellWidth, PixelHeight = cellHeight });
        foreach (ImageProtocol protocol in new[] { ImageProtocol.Sixel, ImageProtocol.KittyGraphicsProtocol, ImageProtocol.InlineImageProtocol, ImageProtocol.GoodImageProtocol }) {
            using Image<Rgba32> image = new Image<Rgba32>(13, 11, new Rgba32(12, 34, 56));
            using MemoryStream input = new MemoryStream();
            image.SaveAsPng(input);
            input.Position = 0;
            (ImageSize Size, string Data) result = ConvertTo.ConsoleImage(protocol, input, 16, columns, rows, true);
            int width;
            int height;
            if (protocol == ImageProtocol.Sixel) {
                Match match = RasterPattern().Match(result.Data);
                Assert.True(match.Success);
                width = int.Parse(match.Groups["w"].Value, System.Globalization.CultureInfo.InvariantCulture);
                height = int.Parse(match.Groups["h"].Value, System.Globalization.CultureInfo.InvariantCulture);
                // Height is a conservative six-row-band footprint, not just painted pixels.
                height = (height + 5) / 6 * 6;
            }
            else {
                string base64 = protocol switch {
                    ImageProtocol.KittyGraphicsProtocol => string.Concat(PacketDataPattern().Matches(result.Data).Select(match => match.Groups[1].Value)),
                    ImageProtocol.InlineImageProtocol => result.Data.Substring(result.Data.IndexOf(':') + 1).TrimEnd('\a'),
                    _ => result.Data.Substring(result.Data.IndexOf(';') + 2, result.Data.Length - result.Data.IndexOf(';') - 4)
                };
                using Image<Rgba32> decoded = Image.Load<Rgba32>(Convert.FromBase64String(base64));
                width = decoded.Width;
                height = decoded.Height;
                Assert.Equal(13, width);
                Assert.Equal(11, height);
            }
            if (protocol == ImageProtocol.Sixel) {
                Assert.Equal((width + cellWidth - 1) / cellWidth, result.Size.Width);
                Assert.Equal((height + cellHeight - 1) / cellHeight, result.Size.Height);
            }
            Assert.Equal(expectedColumns, result.Size.Width);
            Assert.Equal(expectedRows, result.Size.Height);
            if (columns > 0) {
                Assert.InRange(result.Size.Width, 1, columns);
            }
            if (rows > 0) {
                Assert.InRange(result.Size.Height, 1, rows);
            }
        }
    }

    [Theory]
    [InlineData(ImageProtocol.Blocks, 11, 23)]
    [InlineData(ImageProtocol.Braille, 11, 23)]
    [InlineData(ImageProtocol.Blocks, 10, 20)]
    [InlineData(ImageProtocol.Braille, 10, 20)]
    public void TextMetadataMatchesTheEmittedGrid(ImageProtocol protocol, int cellWidth, int cellHeight) {
        cellField.SetValue(null, new CellSize { PixelWidth = cellWidth, PixelHeight = cellHeight });
        using Image<Rgba32> image = new Image<Rgba32>(13, 11, new Rgba32(12, 34, 56));
        using MemoryStream input = new MemoryStream();
        image.SaveAsPng(input);
        input.Position = 0;
        (ImageSize Size, string Data) result = ConvertTo.ConsoleImage(protocol, input, 16, 7, 3, true);
        string plain = SgrPattern().Replace(result.Data, string.Empty);
        string[] lines = plain.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(result.Size.Height, lines.Length);
        Assert.All(lines, line => Assert.Equal(result.Size.Width, line.Length));
    }

    [Fact]
    public void ReturnedCellMetricsCannotMutateTheCache() {
        Compatibility.SetCellSize(11, 23);
        CellSize metrics = Compatibility.GetCellSize();
        metrics.PixelWidth = 0;
        metrics.PixelHeight = 0;
        Assert.Equal(11, Compatibility.GetCellSize().PixelWidth);
        Assert.Equal(23, Compatibility.GetCellSize().PixelHeight);
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, -1)]
    public void NegativeCellBoundsAreRejected(int columns, int rows) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => ImageLayout.Calculate(13, 11, columns, rows,
            new CellSize { PixelWidth = 11, PixelHeight = 23 }, sixel: false));
}
