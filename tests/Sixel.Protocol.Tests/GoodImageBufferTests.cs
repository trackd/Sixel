using Sixel.Protocols;
using Sixel.Terminal;
using Sixel.Terminal.Models;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Xunit;

namespace Sixel.Protocol.Tests;

public sealed class GoodImageBufferTests {
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PassthroughPreservesOffsetPngAndCallerStream(bool exposed) {
        using Image<Rgba32> image = new Image<Rgba32>(3, 2, new Rgba32(12, 34, 56));
        using MemoryStream encoded = new MemoryStream();
        image.SaveAsPng(encoded);
        byte[] png = encoded.ToArray();
        byte[] padded = new byte[png.Length + 19];
        png.CopyTo(padded, 7);
        using MemoryStream source = new MemoryStream(padded, 7, png.Length, false, exposed);
        source.Position = 5;

        (string Text, ImageSize Cells, Size Pixels) result = GoodImage.Encode(source, new GoodImageOptions { Passthrough = true });

        int start = result.Text.IndexOf(";!", StringComparison.Ordinal) + 2;
        Assert.Equal(png, Convert.FromBase64String(result.Text[start..^2]));
        Assert.Equal(3, result.Pixels.Width);
        Assert.Equal(2, result.Pixels.Height);
        Assert.True(source.CanRead);
        Assert.Equal(source.Length, source.Position);
    }

    [Fact]
    public void ExposedBufferIsReusedWithoutCopyingOrIncludingSpareCapacity() {
        byte[] bytes = [99, 1, 2, 3, 99];
        using MemoryStream source = new MemoryStream(bytes, 1, 3, false, true);

        ArraySegment<byte> result = GoodImage.ReadBuffer(source);

        Assert.Same(bytes, result.Array);
        Assert.Equal(1, result.Offset);
        Assert.Equal(3, result.Count);
        Assert.Equal(new byte[] { 1, 2, 3 }, result.AsSpan().ToArray());
    }

    [Fact]
    public void ForwardOnlyShortReadsAreCopiedExactlyAndRemainOpen() {
        using ShortReadStream source = new ShortReadStream();
        ArraySegment<byte> result = GoodImage.ReadBuffer(source);
        Assert.Equal(new byte[] { 1, 2, 3, 4, 5 }, result.AsSpan().ToArray());
        Assert.True(source.CanRead);
    }

    [Fact]
    public void MemoryStreamSubclassReadBehaviorIsNotBypassed() {
        using TransformingStream source = new TransformingStream();
        ArraySegment<byte> result = GoodImage.ReadBuffer(source);
        Assert.Equal(new byte[] { 9, 8, 7 }, result.AsSpan().ToArray());
        Assert.True(source.WasRead);
        Assert.True(source.CanRead);
    }

    private sealed class TransformingStream : MemoryStream {
        internal bool WasRead { get; private set; }
        internal TransformingStream() : base([1, 2, 3], 0, 3, false, true) {
        }
        public override void CopyTo(Stream destination, int bufferSize) {
            WasRead = true;
            destination.Write(new byte[] { 9, 8, 7 });
        }
    }

    private sealed class ShortReadStream : Stream {
        private int position;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) {
            if (position == 5 || count == 0) {
                return 0;
            }
            buffer[offset] = (byte)++position;
            return 1;
        }
        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
