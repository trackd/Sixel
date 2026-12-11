using System.Buffers.Binary;
using System.IO.Compression;
using Sixel.Protocols;
using Sixel.Terminal;
using Sixel.Terminal.Models;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Xunit;

namespace Sixel.Protocol.Tests;

public sealed class ReviewRegressionTests {
    [Theory]
    [InlineData(1)]
    [InlineData(5551)]
    [InlineData(5552)]
    [InlineData(5553)]
    [InlineData(11104)]
    [InlineData(262144)]
    public void BlockedAdlerChecksumMatchesIndependentZlibTrailer(int count) {
        byte[] bytes = new byte[count + 12];
        new Random(728).NextBytes(bytes);
        using MemoryStream buffer = new MemoryStream();
        using (ZLibStream zlib = new ZLibStream(buffer, CompressionLevel.Optimal, true)) {
            zlib.Write(bytes, 7, count);
        }
        uint expected = BinaryPrimitives.ReadUInt32BigEndian(buffer.ToArray().AsSpan()[^4..]);
        Assert.Equal(expected, KittyProtocol.Adler32(bytes, 7, count));
        Assert.Equal(0x11e60398u, KittyProtocol.Adler32("Wikipedia"u8.ToArray(), 0, 9));
    }

    [Fact]
    public void EmptyAdlerChecksumIsOne() => Assert.Equal(1u, KittyProtocol.Adler32([], 0, 0));

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void EmptyGifIsRejectedBeforeWritingAnyTerminalControls(int loops) {
        SixelGif gif = new SixelGif { Height = 1, Width = 1, LoopCount = loops };
        using StringWriter output = new StringWriter();
        using VTWriter writer = new VTWriter(output);
        Assert.Throws<ArgumentException>(() => GifToSixel.PlaySixelGif(gif, writer, CancellationToken.None));
        Assert.Equal(string.Empty, output.ToString());
    }

    [Fact]
    public void SixelReusesRgbPaletteEntryAcrossNonzeroAlphaValues() {
        using Image<Rgba32> image = new Image<Rgba32>(255, 1);
        for (int x = 0; x < 255; x++) {
            image[x, 0] = new Rgba32(255, 0, 0, (byte)(x + 1));
        }
        const string expected = "\u001bP0;1q\"1;1;255;1#0;2;0;0;0#0;2;100;0;0#0!255@\u001b\\";
        Assert.Equal(expected, Protocols.Sixel.FrameToSixelString(image.Frames.RootFrame));
    }

    [Fact]
    public void ProtocolHelperPrefersSixelAndNeverSelectsGoodImageAutomatically() {
        Assert.Equal(ImageProtocol.Sixel, ImageProtocolHelper.GetBestSupported(ImageProtocol.Sixel | ImageProtocol.KittyGraphicsProtocol));
        Assert.Equal(ImageProtocol.KittyGraphicsProtocol, ImageProtocolHelper.GetBestSupported(ImageProtocol.KittyGraphicsProtocol | ImageProtocol.InlineImageProtocol));
        Assert.Equal(ImageProtocol.Blocks, ImageProtocolHelper.GetBestSupported(ImageProtocol.GoodImageProtocol));
    }

    [Fact]
    public void BlockResizeKeepsOpaqueColorAtTransparentEdges() {
        using Image<Rgba32> image = new Image<Rgba32>(2, 2);
        image[0, 0] = image[0, 1] = new Rgba32(255, 0, 0);
        image[1, 0] = image[1, 1] = new Rgba32(0, 0, 255, 0);
        string text = Blocks.ImageToBlocks(image, new ImageSize(1, 1));
        Assert.Contains("38;2;255;0;0", text, StringComparison.Ordinal);
        Assert.DoesNotContain("38;2;128;0;128", text, StringComparison.Ordinal);
    }
}
