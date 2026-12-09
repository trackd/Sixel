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
