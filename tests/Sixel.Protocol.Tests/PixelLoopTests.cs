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
        Func<Rgba32, bool>[] classifiers = [.. new[] { typeof(Blocks), typeof(Braille) }.Select(type =>
            type.GetMethod("IsTransparent", BindingFlags.NonPublic | BindingFlags.Static)!
                .CreateDelegate<Func<Rgba32, bool>>())];
        Rgba32[] colors = [new(0, 0, 0), new(1, 1, 1), new(2, 2, 2), new(3, 3, 3), new(11, 11, 11),
            new(12, 12, 12), new(13, 13, 13), new(38, 38, 38), new(39, 39, 39),
            new(255, 0, 0), new(0, 255, 0), new(0, 0, 255), new(255, 255, 255)];
        foreach (Rgba32 color in colors) {
            for (int alpha = 0; alpha <= 255; alpha++) {
                Rgba32 pixel = new Rgba32(color.R, color.G, color.B, (byte)alpha);
                float luminance = ((0.299f * pixel.R) + (0.587f * pixel.G) + (0.114f * pixel.B)) / 255f;
                bool expected = alpha <= 8 || (alpha < 32 && luminance < 0.15f) ||
                    (alpha < 64 && pixel.R < 12 && pixel.G < 12 && pixel.B < 12) ||
                    (alpha < 128 && luminance < 0.05f) || (alpha < 240 && luminance < 0.01f);
                foreach (Func<Rgba32, bool> classify in classifiers) {
                    Assert.Equal(expected, classify(pixel));
                }
            }
        }
    }

    private static readonly Func<ImageFrame<Rgba32>, string> BrailleFrame =
        typeof(Braille).GetMethod("ProcessFrameBraille", BindingFlags.NonPublic | BindingFlags.Static)!
            .CreateDelegate<Func<ImageFrame<Rgba32>, string>>();

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(15)]
    [InlineData(16)]
    [InlineData(17)]
    [InlineData(31)]
    [InlineData(32)]
    [InlineData(33)]
    [InlineData(63)]
    [InlineData(64)]
    [InlineData(65)]
    [InlineData(127)]
    [InlineData(128)]
    [InlineData(129)]
    public void SolidSixelRunsPreserveRowAndBandBoundaries(int width) {
        using Image<Rgba32> image = new Image<Rgba32>(width, 7, new Rgba32(255, 0, 0));
        Assert.Equal(SixelText.Solid(width, 7, "100;0;0"), Protocols.Sixel.FrameToSixelString(image.Frames.RootFrame));
    }

    [Fact]
    public void SixelRunTransitionsPreservePaletteOrderAndTransparency() {
        Rgba32[] colors = [new(255, 0, 0), new(10, 20, 30, 0), new(90, 80, 70, 0),
            new(255, 0, 0, 128), new(0, 0, 255), new(255, 0, 0)];
        using Image<Rgba32> image = new Image<Rgba32>(102, 1);
        for (int x = 0; x < image.Width; x++) {
            image[x, 0] = colors[x / 17];
        }

        const string expected = "\u001bP0;1q\"1;1;102;1#0;2;0;0;0" +
            "#0;2;100;0;0#1;2;0;0;100" +
            "#0!17@!34?!17@!17?!17@$#1!68?!17@\u001b\\";
        Assert.Equal(expected, Protocols.Sixel.FrameToSixelString(image.Frames.RootFrame));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(15)]
    [InlineData(16)]
    [InlineData(17)]
    [InlineData(31)]
    [InlineData(32)]
    [InlineData(33)]
    [InlineData(63)]
    [InlineData(64)]
    [InlineData(65)]
    [InlineData(129)]
    public void SixelRunSearchStopsAtTheFirstDifferentPixel(int length) {
        using Image<Rgba32> image = new Image<Rgba32>(length + 5, 1, new Rgba32(255, 0, 0));
        image[length, 0] = new Rgba32(0, 0, 255);
        for (int x = length + 1; x < length + 4; x++) {
            image[x, 0] = new Rgba32(0, 255, 0);
        }

        string run = SixelText.Run('@', length);
        string expected = $"\u001bP0;1q\"1;1;{length + 5};1#0;2;0;0;0" +
            "#0;2;100;0;0#1;2;0;0;100#2;2;0;100;0" +
            $"#0{run}!4?@$#1{SixelText.Run('?', length)}@$#2{SixelText.Run('?', length + 1)}@@@\u001b\\";
        Assert.Equal(expected, Protocols.Sixel.FrameToSixelString(image.Frames.RootFrame));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(15)]
    [InlineData(16)]
    [InlineData(17)]
    [InlineData(31)]
    [InlineData(32)]
    [InlineData(33)]
    [InlineData(63)]
    [InlineData(64)]
    [InlineData(65)]
    [InlineData(129)]
    public void RgbPackingPreservesChannelsAcrossAlphaAndTailLengths(int width) {
        byte[] alphas = [0, 1, 8, 31, 32, 63, 64, 127, 128, 239, 240, 254, 255];
        using Image<Rgba32> source = new Image<Rgba32>(width, 13);
        Random random = new Random(582);
        for (int y = 0; y < source.Height; y++) {
            for (int x = 0; x < width; x++) {
                source[x, y] = new Rgba32((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256), alphas[y]);
            }
        }
        using MemoryStream stream = new MemoryStream();
        source.SaveAsPng(stream);
        stream.Position = 0;
        using Image<Rgba32> decoded = Image.Load<Rgba32>(stream);
        stream.Position = 0;
        using ImageBackend backend = ImageBackend.Load(stream);
        byte[] rgb = backend.FrameBytes(0, 24);
        byte[] rgba = backend.FrameBytes(0, 32);
        Assert.Equal(width * 13 * 3, rgb.Length);
        Assert.Equal(width * 13 * 4, rgba.Length);
        for (int y = 0; y < decoded.Height; y++) {
            for (int x = 0; x < width; x++) {
                Rgba32 pixel = decoded[x, y];
                int offset = ((y * width) + x) * 3;
                int alphaOffset = ((y * width) + x) * 4;
                Assert.Equal(pixel.R, rgb[offset]);
                Assert.Equal(pixel.G, rgb[offset + 1]);
                Assert.Equal(pixel.B, rgb[offset + 2]);
                Assert.Equal(pixel.R, rgba[alphaOffset]);
                Assert.Equal(pixel.G, rgba[alphaOffset + 1]);
                Assert.Equal(pixel.B, rgba[alphaOffset + 2]);
                Assert.Equal(pixel.A, rgba[alphaOffset + 3]);
            }
        }
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(3, 3)]
    [InlineData(17, 5)]
    public void BlockRowSpansPreserveMissingBottomAndTransparentColumns(int width, int height) {
        using Image<Rgba32> image = new Image<Rgba32>(width, height);
        for (int y = 0; y < height; y++) {
            for (int x = 0; x + 1 < width; x++) {
                image[x, y] = y % 2 == 0 ? new Rgba32(255, 0, 0) : new Rgba32(0, 0, 255);
            }
        }
        StringBuilder expected = new StringBuilder();
        for (int y = 0; y < height; y += 2) {
            string cell = y + 1 < height ? "\u001b[38;2;255;0;0;48;2;0;0;255m▀\u001b[0m" : "\u001b[38;2;255;0;0m▀\u001b[0m";
            for (int x = 0; x + 1 < width; x++) {
                _ = expected.Append(cell);
            }

            _ = expected.Append(' ').AppendLine();
        }
        string actual = Blocks.ProcessFrameBlocks(image.Frames.RootFrame);
        Assert.Equal(expected.ToString(), ExpandCombinedReset(actual));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(3, 3)]
    [InlineData(3, 4)]
    [InlineData(5, 5)]
    [InlineData(17, 6)]
    [InlineData(33, 7)]
    public void BrailleRowSpansPreservePartialCellsAndDotPositions(int width, int height) {
        using Image<Rgba32> image = new Image<Rgba32>(width, height, new Rgba32(255, 0, 0));
        int[] left = [0, 1, 3, 7, 71];
        int[] right = [0, 8, 24, 56, 184];
        StringBuilder expected = new StringBuilder();
        for (int y = 0; y < height; y += 4) {
            int rows = Math.Min(4, height - y);
            for (int x = 0; x < width; x += 2) {
                char glyph = (char)(0x2800 | left[rows] | (x + 1 < width ? right[rows] : 0));
                _ = expected.Append("\u001b[38;2;255;0;0m").Append(glyph).Append("\u001b[0m");
            }
            _ = expected.AppendLine();
        }
        Assert.Equal(expected.ToString(), ExpandCombinedReset(BrailleFrame(image.Frames.RootFrame)));
    }

    [Fact]
    public void BrailleRowSpansPreserveAlphaWeightedColor() {
        using Image<Rgba32> image = new Image<Rgba32>(1, 2);
        image[0, 0] = new Rgba32(255, 0, 0, 32);
        image[0, 1] = new Rgba32(0, 0, 255, 224);
        Assert.Equal("\u001b[38;2;31;0;223m⠃\u001b[0m" + Environment.NewLine, BrailleFrame(image.Frames.RootFrame));
    }

    [Fact]
    public void BlockSgrMergingClearsBackgroundBeforeTransparentCells() {
        using Image<Rgba32> image = new(3, 2);
        image[0, 0] = new Rgba32(255, 0, 0);
        image[0, 1] = new Rgba32(0, 0, 255);
        image[1, 0] = new Rgba32(0, 255, 0);
        string actual = Blocks.ProcessFrameBlocks(image.Frames.RootFrame);
        Assert.Equal("\x1b[38;2;255;0;0;48;2;0;0;255m▀\x1b[0;38;2;0;255;0m▀\x1b[0m " + Environment.NewLine, actual);
        Assert.Equal(actual.Length + 2, ExpandCombinedReset(actual).Length);
    }

    [Fact]
    public void BrailleClearsForegroundBeforeTransparentSpaceAndAtLineEnd() {
        using Image<Rgba32> image = new(5, 4);
        for (int y = 0; y < 4; y++) {
            image[0, y] = new Rgba32(255, 0, 0);
            image[1, y] = new Rgba32(255, 0, 0);
            image[4, y] = new Rgba32(0, 0, 255);
        }
        Assert.Equal("\x1b[38;2;255;0;0m⣿\x1b[0m \x1b[38;2;0;0;255m⡇\x1b[0m" + Environment.NewLine,
            BrailleFrame(image.Frames.RootFrame));
    }

    private static string ExpandCombinedReset(string text) =>
        text.Replace("\x1b[0;38;2;", "\x1b[0m\x1b[38;2;", StringComparison.Ordinal);
}
