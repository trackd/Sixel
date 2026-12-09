using Sixel.Protocols;
using Sixel.Terminal;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Xunit;

namespace Sixel.Protocol.Tests;

public sealed class PngFrameBufferTests {
    [Theory]
    [InlineData("png")]
    [InlineData("gif")]
    [InlineData("apng")]
    public void PngFrameRangesMatchIsolatedCloneBytesWithoutMutatingSource(string format) {
        using MemoryStream source = Source(format);
        using ImageBackend backend = ImageBackend.Load(source);
        int frames = backend.FrameCount;
        uint repeat = backend.RepeatCount;
        int first = backend.FirstAnimationFrame;
        double horizontal = backend.NativeImage.Metadata.HorizontalResolution;
        double vertical = backend.NativeImage.Metadata.VerticalResolution;
        for (int index = 0; index < frames; index++) {
            // Static PNGs and an APNG poster have no animation delay.
            int? delay = format == "gif" || (format == "apng" && index >= first) ? backend.FrameDelay(index) : null;
            using MemoryStream expected = new MemoryStream();
            using (Image<Rgba32> clone = backend.NativeImage.Frames.CloneFrame(index)) {
                clone.SaveAsPng(expected);
            }
            byte[] pixels = backend.FrameBytes(index, 32);
            ArraySegment<byte> range = backend.FramePngBuffer(index);
            Assert.Equal(expected.ToArray(), range.AsSpan().ToArray());
            using Image<Rgba32> decoded = Image.Load<Rgba32>(range.AsSpan());
            Assert.Single(decoded.Frames);
            Assert.Equal(backend.Width, decoded.Width);
            Assert.Equal(backend.Height, decoded.Height);
            Assert.Equal(pixels, backend.FrameBytes(index, 32));
            if (delay.HasValue) {
                Assert.Equal(delay.Value, backend.FrameDelay(index));
            }
        }
        Assert.Equal(frames, backend.FrameCount);
        Assert.Equal(repeat, backend.RepeatCount);
        Assert.Equal(first, backend.FirstAnimationFrame);
        Assert.Equal(horizontal, backend.NativeImage.Metadata.HorizontalResolution);
        Assert.Equal(vertical, backend.NativeImage.Metadata.VerticalResolution);
        Assert.True(source.CanRead);
    }

    [Fact]
    public void PngFrameRangesSurviveReuseMutationAndBackendDisposal() {
        using MemoryStream source = Source("apng");
        ImageBackend backend = ImageBackend.Load(source);
        ArraySegment<byte> first;
        ArraySegment<byte> second;
        byte[] expectedFirst;
        byte[] expectedSecond;
        try {
            first = backend.FramePngBuffer(1);
            expectedFirst = first.AsSpan().ToArray();
            second = backend.FramePngBuffer(2);
            expectedSecond = second.AsSpan().ToArray();
            backend.NativeImage.Frames[1][0, 0] = new Rgba32(12, 34, 56, 78);
            backend.Resize(2, 2, 0);
            _ = backend.FramePngBuffer(1);
        }
        finally {
            backend.Dispose();
        }
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.Equal(expectedFirst, first.AsSpan().ToArray());
        Assert.Equal(expectedSecond, second.AsSpan().ToArray());
        Assert.NotSame(first.Array, second.Array);
        using Image<Rgba32> decoded = Image.Load<Rgba32>(first.AsSpan());
        Assert.Equal(new Rgba32(0, 255, 0), decoded[0, 0]);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void KittyPngRangesPreserveOffsetsCompressionAndTmux(bool compress, bool tmux) {
        byte[] bytes = new byte[9023];
        new Random(728).NextBytes(bytes);
        ArraySegment<byte> range = new ArraySegment<byte>(bytes, 11, 9001);
        byte[] exact = range.AsSpan().ToArray();
        string[] controls = compress ? ["a=f", "i=17", "f=100", "o=z"] : ["a=f", "i=17", "f=100"];
        using StringWriter writer = new StringWriter();
        KittyProtocol.WriteRange(writer, controls, range, tmux);
        Assert.Equal(KittyProtocol.Encode(controls, exact, tmux), writer.ToString());
        if (compress) {
            Assert.Contains("S=9001", writer.ToString(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void KittyRawRangesValidateCountInsteadOfBackingArrayCapacity() {
        using StringWriter writer = new StringWriter();
        KittyProtocol.WriteRange(writer, ["a=T", "f=24", "s=1", "v=1"], new ArraySegment<byte>([99, 1, 2, 3, 99], 1, 3));
        Assert.Equal("\u001b_Ga=T,f=24,s=1,v=1,q=2,m=0;AQID\u001b\\", writer.ToString());
        Assert.Throws<ArgumentException>(() => KittyProtocol.WriteRange(writer, ["a=T", "f=24", "s=1", "v=1"], new ArraySegment<byte>(new byte[3], 0, 2)));
    }

    [Fact]
    public void GoodImageAndInlineRangesExcludeUnusedPngBufferBytes() {
        ArraySegment<byte> range = new ArraySegment<byte>(new byte[] { 99, 1, 2, 3, 99, 99 }, 1, 3);
        Assert.Equal("\u001bP!go=s,f=4;!AQID\u001b\\", GoodImageProtocol.EncodeRange(["o=s", "f=4"], range));
        Assert.Equal("\u001b]1337;File=inline=1;size=3;width=2;height=1;preserveAspectRatio=0:AQID\a", InlineImage.ImageToInline(range, 2, 1));
        string upload = GoodImageProtocol.UploadRange("sample", range, GoodImageFormat.Rgb, 1, 1);
        Assert.EndsWith(";!AQID\u001b\\", upload, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => GoodImageProtocol.UploadRange("sample", range, GoodImageFormat.Rgb, 2, 1));
    }

    private static MemoryStream Source(string format) {
        using Image<Rgba32> image = new Image<Rgba32>(7, 5, new Rgba32(255, 0, 0));
        image.Metadata.HorizontalResolution = 144;
        image.Metadata.VerticalResolution = 288;
        image.Frames.RootFrame.Metadata.GetGifMetadata().FrameDelay = 7;
        image.Metadata.GetGifMetadata().RepeatCount = 3;
        if (format != "png") {
            using Image<Rgba32> green = new Image<Rgba32>(7, 5, new Rgba32(0, 255, 0));
            using Image<Rgba32> blue = new Image<Rgba32>(7, 5, new Rgba32(0, 0, 255));
            green.Frames.RootFrame.Metadata.GetGifMetadata().FrameDelay = 11;
            blue.Frames.RootFrame.Metadata.GetGifMetadata().FrameDelay = 13;
            image.Frames.AddFrame(green.Frames.RootFrame);
            image.Frames.AddFrame(blue.Frames.RootFrame);
        }
        if (format == "apng") {
            image.Metadata.GetPngMetadata().AnimateRootFrame = false;
            image.Metadata.GetPngMetadata().RepeatCount = 3;
            for (int index = 0; index < image.Frames.Count; index++) {
                image.Frames[index].Metadata.GetPngMetadata().FrameDelay = new Rational((uint)(index + 7), 100);
            }
        }
        MemoryStream stream = new MemoryStream();
        if (format == "gif") {
            image.SaveAsGif(stream);
        }
        else {
            image.SaveAsPng(stream);
        }
        stream.Position = 0;
        return stream;
    }
}
