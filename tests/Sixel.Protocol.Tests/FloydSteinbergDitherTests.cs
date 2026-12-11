using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using SixLabors.ImageSharp.Processing.Processors.Quantization;
using Sixel.Terminal;
using Xunit;

namespace Sixel.Protocol.Tests;

public sealed class FloydSteinbergDitherTests {
    [Theory]
    [InlineData(1, 1, 1)]
    [InlineData(1, 17, 256)]
    [InlineData(2, 1, 2)]
    [InlineData(2, 17, 16)]
    [InlineData(3, 7, 256)]
    [InlineData(15, 13, 16)]
    [InlineData(16, 13, 16)]
    [InlineData(17, 13, 16)]
    [InlineData(31, 19, 256)]
    [InlineData(32, 19, 256)]
    [InlineData(33, 19, 256)]
    [InlineData(127, 17, 256)]
    [InlineData(128, 17, 256)]
    [InlineData(129, 17, 256)]
    public void RowSpansMatchImageSharpForNarrowImagesAndBoundaries(int width, int height, int colors) {
        using Image<Rgba32> source = Source(width, height);
        AssertMatches(source, colors, 1f, 64f / 255f);
    }

    [Theory]
    [InlineData(0f, 0f)]
    [InlineData(0f, 1f)]
    [InlineData(0.5f, 0f)]
    [InlineData(0.5f, 64f / 255f)]
    [InlineData(1f, 0f)]
    [InlineData(1f, 1f)]
    public void AlphaThresholdAndDitherScaleMatchImageSharp(float scale, float threshold) {
        using Image<Rgba32> source = Source(97, 23);
        AssertMatches(source, 16, scale, threshold);
    }

    [Fact]
    public void TransparentRowsAndExactPaletteColorsMatchImageSharp() {
        using Image<Rgba32> source = new(97, 23);
        for (int y = 0; y < source.Height; y++) {
            for (int x = 0; x < source.Width; x++) {
                if (y % 3 != 0) {
                    source[x, y] = (x & 1) == 0 ? new Rgba32(255, 0, 0) : new Rgba32(0, 255, 0);
                }
            }
        }
        AssertMatches(source, 256, 1f, 64f / 255f);
    }

    [Fact]
    public void NonRgbaPixelsUseImageSharpFallback() {
        using Image<Rgb24> source = new(33, 17);
        Random random = new(483);
        for (int y = 0; y < source.Height; y++) {
            for (int x = 0; x < source.Width; x++) {
                source[x, y] = new Rgb24((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256));
            }
        }
        using Image<Rgb24> expected = source.Clone(ctx => ctx.Quantize(new HexadecatreeQuantizer(Options(false, 16, 1f, 0f))));
        using Image<Rgb24> actual = source.Clone(ctx => ctx.Quantize(new HexadecatreeQuantizer(Options(true, 16, 1f, 0f))));
        Rgb24[] expectedPixels = new Rgb24[source.Width * source.Height];
        Rgb24[] actualPixels = new Rgb24[expectedPixels.Length];
        expected.CopyPixelDataTo(expectedPixels);
        actual.CopyPixelDataTo(actualPixels);
        Assert.Equal(expectedPixels, actualPixels);
    }

    [Fact]
    public void SubrectanglesUseImageSharpFallback() {
        using Image<Rgba32> source = Source(19, 13);
        Rectangle bounds = new(2, 1, 7, 8);
        using Image<Rgba32> expected = source.Clone(ctx => ctx.Quantize(new HexadecatreeQuantizer(Options(false, 16, 1f, 0f)), bounds));
        using Image<Rgba32> actual = source.Clone(ctx => ctx.Quantize(new HexadecatreeQuantizer(Options(true, 16, 1f, 0f)), bounds));
        AssertPixelsEqual(expected, actual);
    }

    private static Image<Rgba32> Source(int width, int height) {
        Image<Rgba32> image = new(width, height);
        Random random = new(483);
        byte[] alpha = [0, 1, 63, 64, 127, 128, 254, 255];
        for (int y = 0; y < height; y++) {
            for (int x = 0; x < width; x++) {
                image[x, y] = new Rgba32((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256), alpha[(x + y) % alpha.Length]);
            }
        }
        return image;
    }

    private static void AssertMatches(Image<Rgba32> source, int colors, float scale, float threshold) {
        using Image<Rgba32> expected = source.Clone(ctx => ctx.Quantize(new HexadecatreeQuantizer(Options(false, colors, scale, threshold))));
        using Image<Rgba32> actual = source.Clone(ctx => ctx.Quantize(new HexadecatreeQuantizer(Options(true, colors, scale, threshold))));
        AssertPixelsEqual(expected, actual);
    }

    private static void AssertPixelsEqual(Image<Rgba32> expected, Image<Rgba32> actual) {
        Rgba32[] expectedPixels = new Rgba32[expected.Width * expected.Height];
        Rgba32[] actualPixels = new Rgba32[actual.Width * actual.Height];
        expected.CopyPixelDataTo(expectedPixels);
        actual.CopyPixelDataTo(actualPixels);
        Assert.Equal(expectedPixels, actualPixels);
    }

    private static QuantizerOptions Options(bool optimized, int colors, float scale, float threshold) {
        QuantizerOptions options = new() { MaxColors = colors, DitherScale = scale, TransparencyThreshold = threshold };
        if (optimized) {
            options.Dither = FloydSteinbergDither.Instance;
        }
        return options;
    }
}
