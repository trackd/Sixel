using System.Globalization;
using System.Text;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Xunit;

namespace Sixel.Protocol.Tests;

/// <summary>Decodes encoder output and compares it with the source pixels.</summary>
public sealed class SixelBandEncodingTests {
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(8)]
    [InlineData(16)]
    [InlineData(17)]
    [InlineData(64)]
    [InlineData(256)]
    public void DenseAndSparsePalettesPreservePixelsAndPartialBands(int colors) {
        using Image<Rgba32> image = new(97, 19);
        for (int y = 0; y < image.Height; y++) {
            for (int x = 0; x < image.Width; x++) {
                int color = (x * 31 + y * 11) % colors;
                image[x, y] = new Rgba32((byte)color, (byte)(255 - color), (byte)(color * 73),
                    (x + y) % 13 == 0 ? (byte)0 : (byte)255);
            }
        }
        AssertRoundTrip(image);
    }

    [Fact]
    public void PaletteGrowthSwitchesStrategyWithoutLeakingBandOrFrameState() {
        using Image<Rgba32> image = new(37, 13);
        for (int y = 0; y < image.Height; y++) {
            for (int x = 0; x < image.Width; x++) {
                int color = y < 6 ? x % 2 : (x + y) % 32;
                image[x, y] = new Rgba32((byte)(color * 7), (byte)(255 - color * 7), (byte)(color * 3));
            }
        }
        string retained = Protocols.Sixel.FrameToSixelString(image.Frames.RootFrame);
        AssertRoundTrip(image);
        using Image<Rgba32> small = new(5, 2, new Rgba32(255, 0, 0));
        Assert.Equal(SixelText.Solid(5, 2, "100;0;0"), Protocols.Sixel.FrameToSixelString(small.Frames.RootFrame));
        Assert.Equal(retained, Protocols.Sixel.FrameToSixelString(image.Frames.RootFrame));
        AssertRoundTrip(image);
    }

    [Theory]
    [InlineData(1, 1, 1)]
    [InlineData(3, 5, 2)]
    [InlineData(7, 6, 3)]
    [InlineData(9, 7, 4)]
    [InlineData(17, 12, 5)]
    [InlineData(40, 13, 6)]
    [InlineData(64, 25, 7)]
    public void DecodedOutputMatchesSourcePixels(int width, int height, int seed) {
        Random random = new(seed);
        Rgba32[] colors = [new(255, 0, 0), new(0, 128, 255), new(10, 200, 30), new(255, 255, 255), new(1, 2, 3, 0)];
        using Image<Rgba32> image = new(width, height);
        for (int y = 0; y < height; y++) {
            for (int x = 0; x < width; x++) {
                // Short runs mixed with noise exercise gaps, merges and band edges.
                image[x, y] = random.Next(4) == 0 ? colors[random.Next(colors.Length)] : colors[(x / 3 + y) % colors.Length];
            }
        }
        AssertRoundTrip(image);
    }

    [Fact]
    public void TransparentImageWritesNoSixels() {
        using Image<Rgba32> image = new(8, 13, new Rgba32(0, 0, 0, 0));
        string sixel = Protocols.Sixel.FrameToSixelString(image.Frames.RootFrame);
        Assert.Equal("\u001bP0;1q\"1;1;8;13#0;2;0;0;0--\u001b\\", sixel);
        AssertRoundTrip(image);
    }

    [Fact]
    public void ColourRowsEndAtTheirLastPaintedColumn() {
        using Image<Rgba32> image = new(30, 9, new Rgba32(0, 0, 0, 0));
        image[2, 1] = new Rgba32(255, 0, 0);
        image[3, 1] = new Rgba32(255, 0, 0);
        image[5, 7] = new Rgba32(0, 0, 255);
        string sixel = Protocols.Sixel.FrameToSixelString(image.Frames.RootFrame);
        // No empty sixel may precede a carriage return, band advance or terminator.
        Assert.DoesNotMatch(@"\?[$\-\u001b]", sixel);
        Assert.EndsWith("#0??AA-#1!5?A\u001b\\", sixel, StringComparison.Ordinal);
        AssertRoundTrip(image);
    }

    [Fact]
    public void BandOutputIsSmallerThanRowOutput() {
        using Image<Rgba32> image = new(120, 60);
        for (int y = 0; y < image.Height; y++) {
            for (int x = 0; x < image.Width; x++) {
                image[x, y] = (x / 10 + y / 4) % 2 == 0 ? new Rgba32(200, 30, 30) : new Rgba32(30, 30, 200);
            }
        }
        string sixel = Protocols.Sixel.FrameToSixelString(image.Frames.RootFrame);
        // Row-at-a-time encoding wrote 12 selector+run pairs on each of the 60 rows
        // (about 4,300 characters); a band writes each colour once.
        Assert.True(sixel.Length < 2000, $"Band encoding produced {sixel.Length} characters.");
        AssertRoundTrip(image);
    }

    [Fact]
    public void TransparencyComesFromPixelsNotGapSixels() {
        using Image<Rgba32> opaque = new(12, 6, new Rgba32(255, 0, 0));
        opaque[8, 2] = new Rgba32(0, 0, 255);
        string sixel = Protocols.Sixel.FrameToSixelString(opaque.Frames.RootFrame, out bool transparent);
        // The blue colour starts with a '?' gap although every pixel is opaque.
        Assert.Contains("#1!8?", sixel, StringComparison.Ordinal);
        Assert.False(transparent);
        opaque[0, 5] = new Rgba32(0, 0, 0, 0);
        _ = Protocols.Sixel.FrameToSixelString(opaque.Frames.RootFrame, out transparent);
        Assert.True(transparent);
    }

    internal static void AssertRoundTrip(Image<Rgba32> image) {
        string sixel = Protocols.Sixel.FrameToSixelString(image.Frames.RootFrame);
        int[] decoded = Decode(sixel, out int width, out int height);
        Assert.Equal(image.Width, width);
        Assert.Equal(image.Height, height);
        for (int y = 0; y < height; y++) {
            for (int x = 0; x < width; x++) {
                Rgba32 pixel = image[x, y];
                int expected = pixel.A == 0 ? -1 : Percent(pixel.R) << 16 | Percent(pixel.G) << 8 | Percent(pixel.B);
                Assert.True(expected == decoded[(y * width) + x], $"Pixel {x},{y}: expected {expected}, decoded {decoded[(y * width) + x]}.");
            }
        }
    }

    private static int Percent(byte value) => ((value * 100) + 127) / 255;

    /// <summary>Minimal DECSIXEL decoder: colour definitions, selection, repeats, '$' and '-'.</summary>
    internal static int[] Decode(string sixel, out int width, out int height) {
        int index = sixel.IndexOf('q', StringComparison.Ordinal) + 1;
        Assert.Equal('"', sixel[index]);
        string[] raster = sixel[(index + 1)..sixel.IndexOf('#', index)].Split(';');
        width = int.Parse(raster[2], CultureInfo.InvariantCulture);
        height = int.Parse(raster[3], CultureInfo.InvariantCulture);
        index = sixel.IndexOf('#', index);
        int[] pixels = new int[width * height];
        Array.Fill(pixels, -1);
        Dictionary<int, int> registers = [];
        int color = 0;
        int x = 0;
        int bandTop = 0;
        while (index < sixel.Length && sixel[index] != '\u001b') {
            char current = sixel[index++];
            switch (current) {
                case '#': {
                        int register = ReadNumber(sixel, ref index);
                        if (index < sixel.Length && sixel[index] == ';') {
                            index++;
                            Assert.Equal(2, ReadNumber(sixel, ref index));
                            index++;
                            int r = ReadNumber(sixel, ref index);
                            index++;
                            int g = ReadNumber(sixel, ref index);
                            index++;
                            int b = ReadNumber(sixel, ref index);
                            registers[register] = r << 16 | g << 8 | b;
                        }
                        else {
                            color = registers[register];
                        }
                        break;
                    }
                case '!': {
                        int count = ReadNumber(sixel, ref index);
                        Assert.True(count > 3, "Runs of three or fewer are shorter written out.");
                        Paint(pixels, width, height, sixel[index++], count, color, ref x, bandTop);
                        break;
                    }
                case '$':
                    x = 0;
                    break;
                case '-':
                    x = 0;
                    bandTop += 6;
                    break;
                default:
                    Paint(pixels, width, height, current, 1, color, ref x, bandTop);
                    break;
            }
        }
        return pixels;
    }

    private static void Paint(int[] pixels, int width, int height, char sixel, int count, int color, ref int x, int bandTop) {
        Assert.InRange(sixel, '?', '~');
        int bits = sixel - '?';
        for (int repeat = 0; repeat < count; repeat++, x++) {
            Assert.True(x < width, "A sixel was written past the raster width.");
            for (int bit = 0; bit < 6; bit++) {
                if ((bits & (1 << bit)) != 0) {
                    Assert.True(bandTop + bit < height, "A sixel was written below the raster height.");
                    pixels[((bandTop + bit) * width) + x] = color;
                }
            }
        }
    }

    private static int ReadNumber(string text, ref int index) {
        int start = index;
        while (index < text.Length && char.IsAsciiDigit(text[index])) {
            index++;
        }
        return int.Parse(text.AsSpan(start, index - start), CultureInfo.InvariantCulture);
    }
}

/// <summary>Builds expected Sixel text with the encoder's run rules.</summary>
internal static class SixelText {
    internal static string Run(char sixel, int count) =>
        count <= 3 ? new string(sixel, count) : "!" + count.ToString(CultureInfo.InvariantCulture) + sixel;

    /// <summary>A solid single-colour frame: one "#0" run per band.</summary>
    internal static string Solid(int width, int height, string rgb) {
        StringBuilder expected = new($"\u001bP0;1q\"1;1;{width};{height}#0;2;0;0;0#0;2;{rgb}");
        for (int top = 0; top < height; top += 6) {
            if (top > 0) {
                expected.Append('-');
            }
            int rows = Math.Min(6, height - top);
            expected.Append("#0").Append(Run((char)('?' + ((1 << rows) - 1)), width));
        }
        return expected.Append("\u001b\\").ToString();
    }
}
