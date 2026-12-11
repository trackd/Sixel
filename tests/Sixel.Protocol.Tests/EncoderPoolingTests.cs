using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using Sixel.Protocols;
using Sixel.Terminal;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Xunit;

namespace Sixel.Protocol.Tests;

public sealed class EncoderPoolingTests {
    [Theory]
    [InlineData(192, true, false)]
    [InlineData(4000, false, true)]
    [InlineData(100000, false, true)]
    [InlineData(200000, false, false)]
    public void FlatFrameCacheAccountsForArraysAndReusesEligibleWorkspace(int width, bool threadLocal, bool shared) {
        Type encoderType = typeof(Protocols.Sixel).GetNestedType("FrameEncoder", BindingFlags.NonPublic)!;
        FieldInfo localCache = encoderType.GetField("cached", BindingFlags.Static | BindingFlags.NonPublic)!;
        FieldInfo sharedCache = encoderType.GetField("shared", BindingFlags.Static | BindingFlags.NonPublic)!;
        object? previousLocal = localCache.GetValue(null);
        object? previousShared = sharedCache.GetValue(null);
        localCache.SetValue(null, null);
        sharedCache.SetValue(null, null);
        try {
            using Image<Rgba32> image = new(width, 1, new Rgba32(255, 0, 0));
            string expected = SolidSixel(width, 1, "100;0;0");
            Assert.Equal(expected, Protocols.Sixel.FrameToSixelString(image.Frames.RootFrame));
            object? retainedLocal = localCache.GetValue(null);
            object? retainedShared = sharedCache.GetValue(null);
            Assert.Equal(threadLocal, retainedLocal is not null);
            Assert.Equal(shared, retainedShared is not null);
            Assert.Equal(expected, Protocols.Sixel.FrameToSixelString(image.Frames.RootFrame));
            Assert.Same(retainedLocal, localCache.GetValue(null));
            Assert.Same(retainedShared, sharedCache.GetValue(null));
        }
        finally {
            localCache.SetValue(null, previousLocal);
            sharedCache.SetValue(null, previousShared);
        }
    }

    [Fact]
    public void WarmSixelFramesAvoidAllocatingFreshEncoderWorkspace() {
        using Image<Rgba32> image = new(192, 96, new Rgba32(255, 0, 0));
        _ = EncodeBatch(image.Frames.RootFrame, 40);
        (string output, long allocated) = EncodeBatch(image.Frames.RootFrame, 20);
        Assert.Equal(SolidSixel(192, 96, "100;0;0"), output);
        // Includes the returned string and normal callback overhead; an uncached
        // builder/palette workspace exceeded 20 KB per frame on this workload.
        Assert.InRange(allocated, 0, 20 * 4096);
    }

    [Theory]
    [InlineData(24, 1)]
    [InlineData(24, 17)]
    [InlineData(24, 257)]
    [InlineData(32, 1)]
    [InlineData(32, 17)]
    [InlineData(32, 257)]
    public void RentedPixelsMatchOwnedFramesAndNeverEncodeDirtyTail(int format, int width) {
        using Image<Rgba32> image = new(width, 3);
        image.ProcessPixelRows(rows => {
            for (int y = 0; y < rows.Height; y++) {
                Span<Rgba32> row = rows.GetRowSpan(y);
                for (int x = 0; x < row.Length; x++) {
                    row[x] = new Rgba32((byte)x, (byte)(x * 3), (byte)y, (byte)(x + y));
                }
            }
        });
        using MemoryStream png = new();
        image.SaveAsPng(png);
        png.Position = 0;
        using ImageBackend backend = ImageBackend.Load(png);
        byte[] expected = backend.FrameBytes(0, format);
        ImagePixelBuffer pixels = backend.RentFrameBytes(0, format);
        ArraySegment<byte> range = pixels.Range;
        Assert.Equal(width * 3 * (format / 8), range.Count);
        Assert.Equal(expected, range.AsSpan().ToArray());
        // The pool can hand out a larger, previously used array. Only Count is payload.
        range.Array!.AsSpan(range.Count).Fill(0xee);
        string[] controls = ["a=T", "f=" + format, "s=" + width, "v=3"];
        using StringWriter writer = new();
        try {
            KittyProtocol.WriteRange(writer, controls, range, false, 4);
        }
        finally {
            pixels.Dispose();
        }
        string actual = writer.ToString();
        Assert.Equal(KittyProtocol.Encode(controls, expected, chunkSize: 4), actual);
        pixels.Dispose();
        Assert.Throws<ObjectDisposedException>(() => pixels.Range);
        using ImagePixelBuffer reused = new(expected.Length);
        reused.Range.AsSpan().Fill(0x44);
        Assert.Equal(KittyProtocol.Encode(controls, expected, chunkSize: 4), actual);
        Assert.Equal(expected, backend.FrameBytes(0, format));
    }

    [Fact]
    public void RentedPixelsAreReleasedWhenWritingThrows() {
        ImagePixelBuffer pixels = new(7);
        using FailingWriter writer = new();
        Assert.Throws<IOException>(() => {
            using (pixels) {
                KittyProtocol.WriteRange(writer, ["a=T", "f=100"], pixels.Range, false, 4);
            }
        });
        Assert.Throws<ObjectDisposedException>(() => pixels.Range);
        using ImagePixelBuffer next = new(7);
        next.Range.AsSpan().Fill(1);
        Assert.Equal("\x1b_Ga=T,f=100,q=2,m=0;AQEBAQEBAQ==\x1b\\", KittyProtocol.Encode(["a=T", "f=100"], next.Range.AsSpan().ToArray()));
    }

    [Fact]
    public void ReusedSixelWorkspaceResetsDimensionsPaletteAndRowState() {
        using Image<Rgba32> first = new(3, 7, new Rgba32(255, 0, 0));
        using Image<Rgba32> second = new(5, 2, new Rgba32(0, 0, 255));
        string retained = Protocols.Sixel.FrameToSixelString(first.Frames.RootFrame);
        for (int repeat = 0; repeat < 3; repeat++) {
            Assert.Equal(SolidSixel(5, 2, "0;0;100"), Protocols.Sixel.FrameToSixelString(second.Frames.RootFrame));
            Assert.Equal(SolidSixel(3, 7, "100;0;0"), Protocols.Sixel.FrameToSixelString(first.Frames.RootFrame));
        }
        Assert.Equal(SolidSixel(3, 7, "100;0;0"), retained);
    }

    [Fact]
    public void ParallelSixelFramesDoNotShareMutableWorkspace() {
        Parallel.For(0, 32, index => {
            int width = index + 1;
            int height = index % 8 + 1;
            bool red = (index & 1) == 0;
            using Image<Rgba32> image = new(width, height, red ? new Rgba32(255, 0, 0) : new Rgba32(0, 0, 255));
            Assert.Equal(SolidSixel(width, height, red ? "100;0;0" : "0;0;100"), Protocols.Sixel.FrameToSixelString(image.Frames.RootFrame));
        });
    }

    [Fact]
    public void ParallelLargeSixelFramesBorrowSharedWorkspaceExclusively() {
        // Diagonal stripes of four colours keep every band and colour busy, so the
        // output exceeds the per-thread workspace even with band encoding.
        Rgba32[] firstColors = [new(255, 0, 0), new(0, 255, 0), new(0, 0, 255), new(255, 255, 255)];
        Rgba32[] secondColors = [new(0, 0, 255), new(255, 255, 0), new(0, 255, 255), new(128, 128, 128)];
        using Image<Rgba32> first = new(768, 384);
        using Image<Rgba32> second = new(768, 384);
        for (int y = 0; y < first.Height; y++) {
            for (int x = 0; x < first.Width; x++) {
                first[x, y] = firstColors[(x + y) & 3];
                second[x, y] = secondColors[(x + y) & 3];
            }
        }
        string expectedFirst = Protocols.Sixel.FrameToSixelString(first.Frames.RootFrame);
        string expectedSecond = Protocols.Sixel.FrameToSixelString(second.Frames.RootFrame);
        Assert.True(expectedFirst.Length > 65536);
        Parallel.For(0, 16, index => {
            bool useFirst = (index & 1) == 0;
            Image<Rgba32> image = useFirst ? first : second;
            Assert.Equal(useFirst ? expectedFirst : expectedSecond, Protocols.Sixel.FrameToSixelString(image.Frames.RootFrame));
        });
        Assert.Equal(expectedFirst, Protocols.Sixel.FrameToSixelString(first.Frames.RootFrame));
        Assert.Equal(expectedSecond, Protocols.Sixel.FrameToSixelString(second.Frames.RootFrame));
    }

    [Fact]
    public void UnquantizedPaletteCannotContaminateFollowingSixelFrame() {
        using Image<Rgba32> manyColors = new(257, 1);
        for (int x = 0; x < manyColors.Width; x++) {
            manyColors[x, 0] = new Rgba32((byte)x, (byte)(x >> 8), 0);
        }
        string first = Protocols.Sixel.FrameToSixelString(manyColors.Frames.RootFrame);
        Assert.Contains("#256;2;0;0;0", first);
        using Image<Rgba32> single = new(1, 1, new Rgba32(255, 0, 0));
        Assert.Equal(SolidSixel(1, 1, "100;0;0"), Protocols.Sixel.FrameToSixelString(single.Frames.RootFrame));
        Assert.Equal(first, Protocols.Sixel.FrameToSixelString(manyColors.Frames.RootFrame));
    }

    private static string SolidSixel(int width, int height, string rgb) => SixelText.Solid(width, height, rgb);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (string Output, long Allocated) EncodeBatch(ImageFrame<Rgba32> frame, int count) {
        long start = GC.GetAllocatedBytesForCurrentThread();
        string output = string.Empty;
        for (int index = 0; index < count; index++) {
            output = Protocols.Sixel.FrameToSixelString(frame);
            GC.KeepAlive(output);
        }
        return (output, GC.GetAllocatedBytesForCurrentThread() - start);
    }

    private sealed class FailingWriter : TextWriter {
        public override Encoding Encoding => Encoding.UTF8;
        public override void Write(char value) => throw new IOException("Deliberate transport failure.");
    }
}
