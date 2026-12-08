using System.Reflection;
using System.Text;
using Sixel.Protocols;
using Sixel.Terminal;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Xunit;

namespace Sixel.Protocol.Tests;

public sealed class PixelLoopTests {
    [Fact]
    public void OpaqueFastPathMatchesTransparencyRulesAtEveryAlpha() {
        var classifiers = new[] { typeof(Blocks), typeof(Braille) }.Select(type =>
            (Func<Rgba32, bool>)type.GetMethod("IsTransparent", BindingFlags.NonPublic | BindingFlags.Static)!
                .CreateDelegate(typeof(Func<Rgba32, bool>))).ToArray();
        Rgba32[] colors = [new(0, 0, 0), new(1, 1, 1), new(2, 2, 2), new(3, 3, 3), new(11, 11, 11),
            new(12, 12, 12), new(13, 13, 13), new(38, 38, 38), new(39, 39, 39),
            new(255, 0, 0), new(0, 255, 0), new(0, 0, 255), new(255, 255, 255)];
        foreach (Rgba32 color in colors) {
            for (int alpha = 0; alpha <= 255; alpha++) {
                var pixel = new Rgba32(color.R, color.G, color.B, (byte)alpha);
                float luminance = ((0.299f * pixel.R) + (0.587f * pixel.G) + (0.114f * pixel.B)) / 255f;
                bool expected = alpha <= 8 || (alpha < 32 && luminance < 0.15f) ||
                    (alpha < 64 && pixel.R < 12 && pixel.G < 12 && pixel.B < 12) ||
                    (alpha < 128 && luminance < 0.05f) || (alpha < 240 && luminance < 0.01f);
                foreach (var classify in classifiers) Assert.Equal(expected, classify(pixel));
            }
        }
    }

    private static readonly Func<ImageFrame<Rgba32>, string> BrailleFrame =
        (Func<ImageFrame<Rgba32>, string>)typeof(Braille).GetMethod("ProcessFrameBraille", BindingFlags.NonPublic | BindingFlags.Static)!
            .CreateDelegate(typeof(Func<ImageFrame<Rgba32>, string>));

    [Theory]
    [InlineData(1)] [InlineData(2)] [InlineData(3)]
    [InlineData(7)] [InlineData(8)] [InlineData(9)]
    [InlineData(15)] [InlineData(16)] [InlineData(17)]
    [InlineData(31)] [InlineData(32)] [InlineData(33)]
    [InlineData(63)] [InlineData(64)] [InlineData(65)]
    [InlineData(127)] [InlineData(128)] [InlineData(129)]
    public void SolidSixelRunsPreserveRowAndBandBoundaries(int width) {
        using var image = new Image<Rgba32>(width, 7, new Rgba32(255, 0, 0));
        var expected = new StringBuilder($"\u001bP0;1q\"1;1;{width};7#0;2;0;0;0#0;2;100;0;0");
        for (int row = 0; row < 7; row++) {
            expected.Append("#0");
            if (width > 1) expected.Append('!').Append(width);
            expected.Append((char)('?' + (1 << (row % 6)))).Append('$');
            if (row == 5) expected.Append('-');
        }
        expected.Append("\u001b\\");
        Assert.Equal(expected.ToString(), Protocols.Sixel.FrameToSixelString(image.Frames.RootFrame));
    }

    [Fact]
    public void SixelRunTransitionsPreservePaletteOrderAndTransparency() {
        Rgba32[] colors = [new(255, 0, 0), new(10, 20, 30, 0), new(90, 80, 70, 0),
            new(255, 0, 0, 128), new(0, 0, 255), new(255, 0, 0)];
        using var image = new Image<Rgba32>(102, 1);
        for (int x = 0; x < image.Width; x++) image[x, 0] = colors[x / 17];
        const string expected = "\u001bP0;1q\"1;1;102;1#0;2;0;0;0" +
            "#0;2;100;0;0#1;2;100;0;0#2;2;0;0;100" +
            "#0!17@!34?#1!17@#2!17@#0!17@$\u001b\\";
        Assert.Equal(expected, Protocols.Sixel.FrameToSixelString(image.Frames.RootFrame));
    }

    [Theory]
    [InlineData(1)] [InlineData(2)] [InlineData(7)] [InlineData(8)] [InlineData(9)]
    [InlineData(15)] [InlineData(16)] [InlineData(17)] [InlineData(31)] [InlineData(32)]
    [InlineData(33)] [InlineData(63)] [InlineData(64)] [InlineData(65)] [InlineData(129)]
    public void SixelRunSearchStopsAtTheFirstDifferentPixel(int length) {
        using var image = new Image<Rgba32>(length + 5, 1, new Rgba32(255, 0, 0));
        image[length, 0] = new Rgba32(0, 0, 255);
        for (int x = length + 1; x < length + 4; x++) image[x, 0] = new Rgba32(0, 255, 0);
        string run = length == 1 ? "@" : $"!{length}@";
        string expected = $"\u001bP0;1q\"1;1;{length + 5};1#0;2;0;0;0" +
            "#0;2;100;0;0#1;2;0;0;100#2;2;0;100;0" + $"#0{run}#1@#2!3@#0@$\u001b\\";
        Assert.Equal(expected, Protocols.Sixel.FrameToSixelString(image.Frames.RootFrame));
    }

    [Theory]
    [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(7)] [InlineData(8)] [InlineData(9)]
    [InlineData(15)] [InlineData(16)] [InlineData(17)] [InlineData(31)] [InlineData(32)]
    [InlineData(33)] [InlineData(63)] [InlineData(64)] [InlineData(65)] [InlineData(129)]
    public void RgbPackingPreservesChannelsAcrossAlphaAndTailLengths(int width) {
        byte[] alphas = [0, 1, 8, 31, 32, 63, 64, 127, 128, 239, 240, 254, 255];
        using var source = new Image<Rgba32>(width, 13);
        var random = new Random(582);
        for (int y = 0; y < source.Height; y++) {
            for (int x = 0; x < width; x++)
                source[x, y] = new Rgba32((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256), alphas[y]);
        }
        using var stream = new MemoryStream();
        source.SaveAsPng(stream);
        stream.Position = 0;
        using var decoded = Image.Load<Rgba32>(stream);
        stream.Position = 0;
        using var backend = ImageBackend.Load(stream);
        byte[] rgb = backend.FrameBytes(0, 24), rgba = backend.FrameBytes(0, 32);
        Assert.Equal(width * 13 * 3, rgb.Length);
        Assert.Equal(width * 13 * 4, rgba.Length);
        for (int y = 0; y < decoded.Height; y++) {
            for (int x = 0; x < width; x++) {
                Rgba32 pixel = decoded[x, y];
                int offset = (y * width + x) * 3, alphaOffset = (y * width + x) * 4;
                Assert.Equal(pixel.R, rgb[offset]); Assert.Equal(pixel.G, rgb[offset + 1]); Assert.Equal(pixel.B, rgb[offset + 2]);
                Assert.Equal(pixel.R, rgba[alphaOffset]); Assert.Equal(pixel.G, rgba[alphaOffset + 1]);
                Assert.Equal(pixel.B, rgba[alphaOffset + 2]); Assert.Equal(pixel.A, rgba[alphaOffset + 3]);
            }
        }
    }

    [Theory]
    [InlineData(1, 1)] [InlineData(2, 2)] [InlineData(3, 3)] [InlineData(17, 5)]
    public void BlockRowSpansPreserveMissingBottomAndTransparentColumns(int width, int height) {
        using var image = new Image<Rgba32>(width, height);
        for (int y = 0; y < height; y++) {
            for (int x = 0; x + 1 < width; x++) image[x, y] = y % 2 == 0 ? new Rgba32(255, 0, 0) : new Rgba32(0, 0, 255);
        }
        var expected = new StringBuilder();
        for (int y = 0; y < height; y += 2) {
            string cell = y + 1 < height ? "\u001b[38;2;255;0;0;48;2;0;0;255m▀\u001b[0m" : "\u001b[38;2;255;0;0m▀\u001b[0m";
            for (int x = 0; x + 1 < width; x++) expected.Append(cell);
            expected.Append(' ').AppendLine();
        }
        Assert.Equal(expected.ToString(), Blocks.ProcessFrameBlocks(image.Frames.RootFrame));
    }

    [Theory]
    [InlineData(1, 1)] [InlineData(2, 2)] [InlineData(3, 3)] [InlineData(3, 4)]
    [InlineData(5, 5)] [InlineData(17, 6)] [InlineData(33, 7)]
    public void BrailleRowSpansPreservePartialCellsAndDotPositions(int width, int height) {
        using var image = new Image<Rgba32>(width, height, new Rgba32(255, 0, 0));
        int[] left = [0, 1, 3, 7, 71], right = [0, 8, 24, 56, 184];
        var expected = new StringBuilder();
        for (int y = 0; y < height; y += 4) {
            int rows = Math.Min(4, height - y);
            for (int x = 0; x < width; x += 2) {
                char glyph = (char)(0x2800 | left[rows] | (x + 1 < width ? right[rows] : 0));
                expected.Append("\u001b[38;2;255;0;0m").Append(glyph).Append("\u001b[0m");
            }
            expected.AppendLine();
        }
        Assert.Equal(expected.ToString(), BrailleFrame(image.Frames.RootFrame));
    }

    [Fact]
    public void BrailleRowSpansPreserveAlphaWeightedColor() {
        using var image = new Image<Rgba32>(1, 2);
        image[0, 0] = new Rgba32(255, 0, 0, 32);
        image[0, 1] = new Rgba32(0, 0, 255, 224);
        Assert.Equal("\u001b[38;2;31;0;223m⠃\u001b[0m" + Environment.NewLine, BrailleFrame(image.Frames.RootFrame));
    }
}
