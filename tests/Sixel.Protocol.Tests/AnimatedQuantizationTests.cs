using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using SixLabors.ImageSharp.Processing.Processors.Quantization;
using Sixel.Terminal;
using Xunit;

namespace Sixel.Protocol.Tests;

public sealed class AnimatedQuantizationTests {
    [Theory]
    [InlineData(64, 64, 4, 16)]
    [InlineData(128, 127, 4, 16)]
    [InlineData(128, 128, 4, 16)]
    [InlineData(128, 129, 4, 256)]
    [InlineData(128, 128, 1, 16)]
    [InlineData(128, 128, 2, 2)]
    public void AnimatedQuantizationMatchesSerialPixelsAndMetadata(int width, int height, int workers, int colors) {
        Configuration configuration = Configuration.Default.Clone();
        configuration.MaxDegreeOfParallelism = workers;
        using Image<Rgba32> actual = new(configuration, width, height);
        actual.Metadata.GetGifMetadata().RepeatCount = 7;
        Random random = new(483);
        for (int index = 0; index < 3; index++) {
            using Image<Rgba32> frame = new(width, height);
            for (int y = 0; y < height; y++) {
                for (int x = 0; x < width; x++) {
                    frame[x, y] = new Rgba32((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256),
                        (x + y + index) % 17 == 0 ? (byte)0 : (byte)255);
                }
            }
            frame.Frames.RootFrame.Metadata.GetGifMetadata().FrameDelay = index * 3;
            actual.Frames.AddFrame(frame.Frames.RootFrame);
        }
        actual.Frames.RemoveFrame(0);
        using Image<Rgba32> expected = actual.Clone();
        expected.Mutate(ctx => ctx.Quantize(new HexadecatreeQuantizer(new() { MaxColors = colors })));

        Assert.Same(actual, Resizer.ResizeToPixels(actual, new Size(width, height), colors));

        Assert.Equal(3, actual.Frames.Count);
        Assert.Equal(7, actual.Metadata.GetGifMetadata().RepeatCount);
        for (int index = 0; index < actual.Frames.Count; index++) {
            Assert.Equal(index * 3, actual.Frames[index].Metadata.GetGifMetadata().FrameDelay);
            Rgba32[] expectedPixels = new Rgba32[width * height];
            Rgba32[] actualPixels = new Rgba32[width * height];
            expected.Frames[index].CopyPixelDataTo(expectedPixels);
            actual.Frames[index].CopyPixelDataTo(actualPixels);
            Assert.Equal(expectedPixels, actualPixels);
        }
    }
}
