using System.Globalization;
using Sixel.Protocols;
using Sixel.Terminal;
using Sixel.Terminal.Models;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Xunit;
using SixelEncoder = Sixel.Protocols.Sixel;

namespace Sixel.Protocol.Tests;

public sealed class SixelPlacementTests {
    [Theory]
    [InlineData(20, 0)]
    [InlineData(21, 0)]
    [InlineData(24, 0)]
    [InlineData(25, 1)]
    [InlineData(41, 1)]
    [InlineData(42, 1)]
    [InlineData(43, 2)]
    public void EncoderEndsInTheLastPaintedBandWithoutCursorPadding(int height, int cursorRow) {
        string payload = Encode(height);
        BandTerminal terminal = new(20, wholeBands: true);
        terminal.Write(payload);
        Assert.Equal(height, terminal.PaintedHeight);
        Assert.Equal((height - 1) / 6 * 6, terminal.LastBandTop);
        Assert.Equal(cursorRow, terminal.Row);
        Assert.Equal(0, terminal.GraphicsScrolls);
    }

    [Theory]
    [InlineData(false, 23, 0)]
    [InlineData(true, 22, 1)]
    public void WholeBandScrollingCanDifferEvenWhenPaintedPixelsFit(bool wholeBands, int cursorRow, int scrolls) {
        // Contour #2429 scrolls for the raster; #2439 makes room for the whole band.
        // Nineteen painted pixels fit the final 20-pixel row, but their band needs 24.
        BandTerminal terminal = new(20, wholeBands, start: 23);
        terminal.Write(Encode(19));
        Assert.Equal(cursorRow, terminal.Row);
        Assert.Equal(scrolls, terminal.GraphicsScrolls);
    }

    [Fact]
    public void DeclaredRasterHeightAndTrailingBandCommandsHaveDifferentEffects() {
        string payload = Encode(21);
        BandTerminal original = new(20, wholeBands: true);
        original.Write(payload);
        BandTerminal declared = new(20, wholeBands: true);
        declared.Write(payload.Replace(";1;21", ";1;100", StringComparison.Ordinal));
        BandTerminal advanced = new(20, wholeBands: true);
        advanced.Write(payload.Insert(payload.Length - 2, "-"));
        Assert.Equal(0, original.Row);
        Assert.Equal(original.Row, declared.Row);
        Assert.Equal(21, declared.PaintedHeight);
        Assert.Equal(1, advanced.Row);
        Assert.Equal(24, advanced.LastBandTop);
    }

    [Theory]
    [InlineData(5, false)]
    [InlineData(5, true)]
    [InlineData(6, false)]
    [InlineData(6, true)]
    [InlineData(7, false)]
    [InlineData(7, true)]
    [InlineData(18, false)]
    [InlineData(18, true)]
    [InlineData(20, false)]
    [InlineData(20, true)]
    [InlineData(23, false)]
    [InlineData(23, true)]
    public void ReservedBandRowsPreventGraphicsScrollingAndPlaceFollowingTextBelow(int cellHeight, bool wholeBands) {
        int[] heights = [1, 5, 6, 7, 17, 18, 19, 20, 21, 24, 25, 31, 40, 41, 42, 43];
        foreach (int height in heights) {
            string payload = Encode(height);
            ImageSize cells = ImageLayout.Measure(1, height,
                new CellSize { PixelWidth = 10, PixelHeight = cellHeight }, sixel: true);
            foreach (int start in new[] { 0, 22, 23 }) {
                BandTerminal terminal = new(cellHeight, wholeBands, start);
                terminal.Write(ImageFormatting.Place(payload, cells.Height, 24));
                Assert.Equal(0, terminal.GraphicsScrolls);
                Assert.Equal(Math.Min(start, 23 - cells.Height), terminal.ImageOrigin);
                Assert.Equal(terminal.ImageOrigin + cells.Height - 1, terminal.Row);
                terminal.Write("\r\n"); // The PowerShell OutOfBand formatter's newline.
                Assert.Equal(terminal.ImageOrigin + cells.Height, terminal.Row);
                Assert.True((terminal.Row - terminal.ImageOrigin) * cellHeight >= terminal.LastBandTop + 6,
                    "Following text must start below the whole final band, including its unpainted bits.");
                Assert.Equal(0, terminal.Column);
                Assert.Equal(height, terminal.PaintedHeight);
                Assert.Equal((height - 1) / 6 * 6, terminal.LastBandTop);
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RepeatedFramesKeepTheirOriginWithoutGraphicsScrolling(bool wholeBands) {
        SixelGif gif = new() {
            Width = 1,
            Height = 2,
            LoopCount = 50,
            Delay = 0,
            Sixel = [Encode(21)]
        };
        using StringWriter captured = new(CultureInfo.InvariantCulture);
        using VTWriter writer = new(captured);
        GifToSixel.PlaySixelGif(gif, writer, leadingBlankLine: false, CancellationToken.None);
        BandTerminal terminal = new(20, wholeBands, start: 23);
        terminal.Write(captured.ToString());
        Assert.Equal(50, terminal.FrameOrigins.Count);
        Assert.All(terminal.FrameOrigins, origin => Assert.Equal(21, origin));
        Assert.Equal(0, terminal.GraphicsScrolls);
        Assert.Equal(23, terminal.Row);
        Assert.Equal(0, terminal.Column);
    }

    private static string Encode(int height) {
        using Image<Rgba32> image = new(1, height, new Rgba32(255, 0, 0));
        return SixelEncoder.FrameToSixelString(image.Frames.RootFrame);
    }

    // A deliberately limited protocol model, not a terminal emulator or runtime proof.
    // Cursor rule: Contour #2429, 8c09e764, Screen::sixelImage.
    // Whole-band scroll rule: #2439, 964320a0, sixelLinesToScroll.
    // Only the 1:1, opaque, full-viewport streams generated in these tests are supported.
    private sealed class BandTerminal(int cellHeight, bool wholeBands, int start = 0) {
        private int savedRow;
        private int savedColumn;
        internal int Row { get; private set; } = start;
        internal int Column { get; private set; } = 7;
        internal int ImageOrigin { get; private set; }
        internal int GraphicsScrolls { get; private set; }
        internal int PaintedHeight { get; private set; }
        internal int LastBandTop { get; private set; }
        internal List<int> FrameOrigins { get; } = [];

        internal void Write(string text) {
            for (int index = 0; index < text.Length;) {
                char value = text[index++];
                if (value == '\r') {
                    Column = 0;
                    continue;
                }
                if (value == '\n') {
                    Row = Math.Min(23, Row + 1);
                    continue;
                }
                Assert.Equal('\u001b', value);
                switch (text[index++]) {
                    case 'D':
                        Row = Math.Min(23, Row + 1);
                        break;
                    case '7':
                        savedRow = Row;
                        savedColumn = Column;
                        break;
                    case '8':
                        Row = savedRow;
                        Column = savedColumn;
                        break;
                    case '[':
                        if (text[index] == '?') {
                            int begin = ++index;
                            while (char.IsDigit(text[index]) || text[index] == ';') {
                                index++;
                            }
                            Assert.True(text[begin..index] is "25" or "80" or "8452" or "80;8452");
                            Assert.True(text[index++] is 'h' or 'l' or 's' or 'r');
                            break;
                        }
                        int count = 0;
                        while (char.IsDigit(text[index])) {
                            count = count * 10 + text[index++] - '0';
                        }
                        char direction = text[index++];
                        Assert.True(direction is 'A' or 'B');
                        Row = Math.Clamp(Row + (direction == 'A' ? -count : count), 0, 23);
                        break;
                    case 'P':
                        int end = text.IndexOf("\u001b\\", index, StringComparison.Ordinal);
                        Assert.True(end >= index);
                        Draw(text.AsSpan(index, end - index));
                        index = end + 2;
                        break;
                    default:
                        Assert.Fail("Unsupported placement control.");
                        break;
                }
            }
        }

        private void Draw(ReadOnlySpan<char> packet) {
            int bandTop = 0;
            int painted = 0;
            int declared = 0;
            int index = packet.IndexOf('q') + 1;
            Assert.True(index > 0);
            while (index < packet.Length) {
                char value = packet[index++];
                if (value is '#' or '"') {
                    int begin = index;
                    while (index < packet.Length && (char.IsDigit(packet[index]) || packet[index] == ';')) {
                        index++;
                    }
                    if (value == '"') {
                        string[] attributes = packet[begin..index].ToString().Split(';');
                        Assert.Equal("1", attributes[0]);
                        Assert.Equal("1", attributes[1]);
                        declared = int.Parse(attributes[3], CultureInfo.InvariantCulture);
                    }
                }
                else if (value == '-') {
                    bandTop += 6;
                }
                else if (value == '!') {
                    while (char.IsDigit(packet[index])) {
                        index++;
                    }
                    Paint(packet[index++]);
                }
                else if (value != '$') {
                    Paint(value);
                }
            }
            LastBandTop = bandTop;
            PaintedHeight = painted;
            ImageOrigin = Row;
            int scrolls;
            if (wholeBands) {
                long initial = (24L - Row) * cellHeight;
                long available = initial;
                for (int top = 0; top <= bandTop; top += 6) {
                    if (top + 6 <= available) {
                        continue;
                    }
                    while (available <= top + 6 && available < top + 24L * cellHeight) {
                        available += cellHeight;
                    }
                }
                scrolls = (int)((available - initial) / cellHeight);
            }
            else {
                int rows = (Math.Max(painted, declared) + cellHeight - 1) / cellHeight;
                scrolls = Math.Max(0, ImageOrigin + rows - 24);
            }
            GraphicsScrolls += scrolls;
            ImageOrigin -= scrolls;
            FrameOrigins.Add(ImageOrigin);
            Row = Math.Clamp(ImageOrigin + bandTop / cellHeight, 0, 23);

            void Paint(char sixel) {
                Assert.InRange(sixel, '?', '~');
                int bits = sixel - '?';
                int height = 0;
                while (bits != 0) {
                    height++;
                    bits >>= 1;
                }
                if (height > 0) {
                    painted = Math.Max(painted, bandTop + height);
                }
            }
        }
    }
}
