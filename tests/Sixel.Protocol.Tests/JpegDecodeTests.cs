using Sixel.Terminal;
using Sixel.Terminal.Models;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Metadata.Profiles.Exif;
using SixLabors.ImageSharp.PixelFormats;
using Xunit;

namespace Sixel.Protocol.Tests;

public sealed class JpegDecodeTests {
    private static readonly CellSize Cell = new() { PixelWidth = 10, PixelHeight = 20 };

    [Theory]
    [InlineData(319, 319, 160)]
    [InlineData(320, 160, 80)]
    [InlineData(321, 161, 80)]
    public void ReductionBoundaryKeepsLayoutFromOriginalDimensions(int width, int decodedWidth, int decodedHeight) {
        using MemoryStream stream = Jpeg(width, 160);
        using ImageBackend image = ImageBackend.LoadSixel(stream, 4, 0, Cell, out ImageLayout layout);
        ImageLayout expected = ImageLayout.Calculate(width, 160, 4, 0, Cell, sixel: true);
        Assert.Equal(expected.Pixels, layout.Pixels);
        Assert.Equal(expected.Cells.Width, layout.Cells.Width);
        Assert.Equal(expected.Cells.Height, layout.Cells.Height);
        Assert.Equal(new Size(decodedWidth, decodedHeight), image.NativeImage.Size);
        image.Resize(layout.Pixels.Width, layout.Pixels.Height, 16);
        Assert.Equal(layout.Pixels, image.NativeImage.Size);
        Assert.Contains($"\"1;1;{layout.Pixels.Width};{layout.Pixels.Height}", image.SixelFrame(0), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(64, 0)]
    [InlineData(0, 32)]
    public void UnconstrainedAndEnlargedLoadsKeepFullRaster(int columns, int rows) {
        using MemoryStream stream = Jpeg(320, 160);
        using ImageBackend image = ImageBackend.LoadSixel(stream, columns, rows, Cell, out ImageLayout layout);
        Assert.Equal(new Size(320, 160), image.NativeImage.Size);
        Assert.Equal(ImageLayout.Calculate(320, 160, columns, rows, Cell, sixel: true).Pixels, layout.Pixels);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(4, 1)]
    public void HeightConstraintsUseOriginalAspectRatioAndSixelBands(int columns, int rows) {
        using MemoryStream stream = Jpeg(320, 160);
        using ImageBackend image = ImageBackend.LoadSixel(stream, columns, rows, Cell, out ImageLayout layout);
        Assert.Equal(new Size(36, 18), layout.Pixels);
        Assert.Equal(new Size(160, 80), image.NativeImage.Size);
        Assert.Equal(4, layout.Cells.Width);
        Assert.Equal(1, layout.Cells.Height);
    }

    [Theory]
    [InlineData(0, 1, 9, 18)]
    [InlineData(1, 0, 10, 20)]
    public void PortraitJpegPreservesRequestedAxisAndAspectRatio(int columns, int rows, int width, int height) {
        using MemoryStream stream = Jpeg(160, 320);
        using ImageBackend image = ImageBackend.LoadSixel(stream, columns, rows, Cell, out ImageLayout layout);
        Assert.Equal(new Size(width, height), layout.Pixels);
        Assert.Equal(new Size(40, 80), image.NativeImage.Size);
        image.Resize(width, height, 16);
        Assert.Equal(layout.Pixels, image.NativeImage.Size);
    }

    [Fact]
    public void PositionedStreamRemainsOpenAndStartsAtCurrentPosition() {
        using MemoryStream jpeg = Jpeg(320, 160);
        using MemoryStream stream = new();
        stream.Write(new byte[17]);
        jpeg.CopyTo(stream);
        stream.Position = 17;
        using (ImageBackend image = ImageBackend.LoadSixel(stream, 4, 0, Cell, out ImageLayout layout)) {
            Assert.Equal(new Size(160, 80), image.NativeImage.Size);
            Assert.Equal(new Size(40, 20), layout.Pixels);
        }
        Assert.True(stream.CanRead);
        stream.Position = 17;
        Assert.Equal(0xff, stream.ReadByte());
    }

    [Fact]
    public void ForwardOnlyStreamUsesFullDecodeAndRemainsOpen() {
        using MemoryStream jpeg = Jpeg(320, 160);
        using ForwardOnlyStream stream = new(jpeg.ToArray());
        using (ImageBackend image = ImageBackend.LoadSixel(stream, 4, 0, Cell, out ImageLayout layout)) {
            Assert.Equal(new Size(320, 160), image.NativeImage.Size);
            Assert.Equal(new Size(40, 20), layout.Pixels);
        }
        Assert.True(stream.CanRead);
    }

    [Fact]
    public void PngPixelsAndTransparencyArePreservedBeforeResizing() {
        using Image<Rgba32> original = new(320, 160, new Rgba32(12, 34, 56, 78));
        original[319, 159] = default;
        using MemoryStream stream = new();
        original.SaveAsPng(stream);
        stream.Position = 0;
        using ImageBackend image = ImageBackend.LoadSixel(stream, 4, 0, Cell, out ImageLayout layout);
        Assert.Equal(original.Size, image.NativeImage.Size);
        Assert.Equal(original[0, 0], image.NativeImage[0, 0]);
        Assert.Equal(original[319, 159], image.NativeImage[319, 159]);
        Assert.Equal(new Size(40, 20), layout.Pixels);
    }

    [Fact]
    public void NativeInlineProtocolPreservesJpegPayload() {
        using MemoryStream stream = Jpeg(320, 160);
        byte[] source = stream.ToArray();
        (ImageSize Size, string Data) result = ConvertTo.ConsoleImage(ImageProtocol.InlineImageProtocol, stream, 256, 4, 0, true);
        string payload = result.Data[(result.Data.IndexOf(':') + 1)..^1];
        Assert.Equal(source, Convert.FromBase64String(payload));
        using Image<Rgba32> decoded = Image.Load<Rgba32>(Convert.FromBase64String(payload));
        Assert.Equal(new Size(320, 160), decoded.Size);
    }

    [Fact]
    public void TruncatedJpegReportsInvalidDataAndKeepsCallerStreamOpen() {
        using MemoryStream stream = new([0xff, 0xd8, 0xff, 0xe0, 0, 16]);
        Assert.Throws<InvalidDataException>(() => ImageBackend.LoadSixel(stream, 4, 0, Cell, out _));
        Assert.True(stream.CanRead);
    }

    [Fact]
    public void HeaderProbeDoesNotDropJpegMetadata() {
        using Image<Rgba32> original = new(320, 160, new Rgba32(12, 34, 56));
        ExifProfile profile = new();
        profile.SetValue(ExifTag.ImageDescription, "source metadata");
        original.Metadata.ExifProfile = profile;
        using MemoryStream stream = new();
        original.SaveAsJpeg(stream);
        stream.Position = 0;
        using ImageBackend image = ImageBackend.LoadSixel(stream, 4, 0, Cell, out _);
        Assert.Equal(new Size(160, 80), image.NativeImage.Size);
        ExifProfile metadata = Assert.IsType<ExifProfile>(image.NativeImage.Metadata.ExifProfile);
        Assert.True(metadata.TryGetValue(ExifTag.ImageDescription, out IExifValue<string>? description));
        Assert.Equal("source metadata", description.Value);
    }

    private static MemoryStream Jpeg(int width, int height) {
        using Image<Rgba32> image = new(width, height, new Rgba32(120, 160, 200));
        MemoryStream stream = new();
        image.SaveAsJpeg(stream);
        stream.Position = 0;
        return stream;
    }
    private sealed class ForwardOnlyStream : Stream {
        private readonly MemoryStream source;
        internal ForwardOnlyStream(byte[] data) {
            source = new(data, false);
        }
        public override bool CanRead => source.CanRead;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }
        public override int Read(byte[] buffer, int offset, int count) => source.Read(buffer, offset, Math.Min(count, 7));
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) {
            if (disposing) {
                source.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
