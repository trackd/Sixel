using System.Reflection;
using System.Text.RegularExpressions;
using Sixel.Protocols;
using Sixel.Terminal;
using Sixel.Terminal.Models;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.PixelFormats;
using Xunit;

namespace Sixel.Protocol.Tests;

public sealed partial class NativeSizingTests : IDisposable {
    [Theory]
    [InlineData(59, 30, 4, 0, 4, 2, "c=4")]
    [InlineData(60, 30, 4, 0, 4, 1, "c=4")]
    [InlineData(61, 30, 4, 0, 4, 1, "c=4")]
    [InlineData(30, 59, 0, 2, 3, 2, "r=2")]
    [InlineData(30, 60, 0, 2, 2, 2, "r=2")]
    [InlineData(30, 61, 0, 2, 2, 2, "r=2")]
    [InlineData(31, 21, 0, 0, 4, 2, "")]
    public void KittyUsesOneScaleAxisAndRoundsFractionalCellOccupancyUp(int sourceWidth, int sourceHeight,
        int width, int height, int columns, int rows, string controls) {
        byte[] png = Source("png", sourceWidth, sourceHeight);
        using MemoryStream genericInput = new(png, false);
        (ImageSize Size, string Data) generic = ConvertTo.ConsoleImage(ImageProtocol.KittyGraphicsProtocol,
            genericInput, 256, width, height, true);
        Assert.Equal(columns, generic.Size.Width);
        Assert.Equal(rows, generic.Size.Height);
        Assert.Equal(controls, CellControls(generic.Data));
        using Image<Rgba32> genericRaster = Image.Load<Rgba32>(Payload(ImageProtocol.KittyGraphicsProtocol, generic.Data));
        ImageLayout layout = ImageLayout.CalculateKitty(sourceWidth, sourceHeight, width, height,
            new CellSize { PixelWidth = 10, PixelHeight = 20 });
        Size expected = layout.ShouldDownscale(sourceWidth, sourceHeight) ? layout.Pixels : new Size(sourceWidth, sourceHeight);
        Assert.Equal(expected, genericRaster.Size);
        using MemoryStream dedicatedInput = new(png, false);
        (string Text, ImageSize Cells, Size Pixels) dedicated = KittyImage.Encode(dedicatedInput,
            new KittyImageOptions { Width = width, Height = height });
        Assert.Equal(columns, dedicated.Cells.Width);
        Assert.Equal(rows, dedicated.Cells.Height);
        Assert.Equal(controls, CellControls(dedicated.Text));
        Assert.Equal(expected, dedicated.Pixels);
        using Image<Rgba32> dedicatedRaster = Image.Load<Rgba32>(Payload(ImageProtocol.KittyGraphicsProtocol, dedicated.Text));
        Assert.Equal(expected, dedicatedRaster.Size);
    }

    [Fact]
    public void KittyPreviewDownscalesWithoutMutatingCallerImage() {
        using Image<Rgba32> image = new(400, 200, new Rgba32(12, 34, 56, 78));
        string text = KittyGraphics.ImageToKitty(image, new ImageSize(4, 0));
        Assert.Equal(new Size(400, 200), image.Size);
        Assert.Equal("c=4", CellControls(text));
        using Image<Rgba32> decoded = Image.Load<Rgba32>(Payload(ImageProtocol.KittyGraphicsProtocol, text));
        Assert.Equal(new Size(40, 20), decoded.Size);
        Assert.Equal(image[399, 199], decoded[39, 19]);
    }

    [Fact]
    public void KittyPlaceholderKeepsBothAxesAndItsFixedCellFootprint() {
        using MemoryStream input = new(Source("png", 59, 30), false);
        (string Text, ImageSize Cells, Size Pixels) result = KittyImage.Encode(input,
            new KittyImageOptions { Width = 4, Placeholder = true, ImageId = 42 });
        Assert.Equal("c=4,r=1", CellControls(result.Text));
        Assert.Equal(4, result.Cells.Width);
        Assert.Equal(1, result.Cells.Height);
        Assert.Equal(new Size(40, 20), result.Pixels);
    }

    [Theory]
    [InlineData(ImageProtocol.KittyGraphicsProtocol)]
    [InlineData(ImageProtocol.InlineImageProtocol)]
    [InlineData(ImageProtocol.GoodImageProtocol)]
    public void BoundedPreviewsDownscaleWithoutChangingInlinePassThrough(ImageProtocol protocol) {
        byte[] png = Source("png", 400, 200);
        using MemoryStream input = new(png, false);
        (ImageSize Size, string Data) result = ConvertTo.ConsoleImage(protocol, input, 256, 4, 0, true);
        using Image<Rgba32> decoded = Image.Load<Rgba32>(Payload(protocol, result.Data));
        Size expected = protocol == ImageProtocol.InlineImageProtocol ? new Size(400, 200) : new Size(40, 20);
        Assert.Equal(expected, decoded.Size);
        if (protocol == ImageProtocol.InlineImageProtocol) {
            Assert.Equal(png, Payload(protocol, result.Data));
        }
        Assert.Equal(4, result.Size.Width);
        Assert.Equal(1, result.Size.Height);
    }

    [Fact]
    public void NamedGoodImageDisplayKeepsSourcePixelsForLaterRenders() {
        byte[] png = Source("png", 400, 200);
        using MemoryStream input = new(png, false);
        using ImageBackend image = ImageBackend.Load(input);
        (string Text, ImageSize Cells, Size Pixels) result = GoodImage.Encode(image, png,
            new GoodImageOptions { Name = "photo", Width = 4 });
        int end = result.Text.IndexOf("\x1b\\", StringComparison.Ordinal);
        string upload = result.Text[..(end + 2)];
        Assert.StartsWith("\x1bP!go=u,n=photo,f=4;!", upload, StringComparison.Ordinal);
        Assert.Equal(png, Payload(ImageProtocol.GoodImageProtocol, upload));
        Assert.Equal(new Size(400, 200), result.Pixels);
        Assert.Contains("\x1bP!go=r,n=photo,c=4,r=1", result.Text, StringComparison.Ordinal);
    }

    [GeneratedRegex(";([^\u001b]*)\u001b\\\\")]
    private static partial Regex KittyData();
    private readonly FieldInfo cellField = typeof(Compatibility).GetField("_cellSize", BindingFlags.NonPublic | BindingFlags.Static)!;
    private readonly object? previousCell;

    public NativeSizingTests() {
        previousCell = cellField.GetValue(null);
        cellField.SetValue(null, new CellSize { PixelWidth = 10, PixelHeight = 20 });
    }

    public void Dispose() => cellField.SetValue(null, previousCell);

    public static TheoryData<ImageProtocol, int, int, int, int, string> PlacementCases {
        get {
            TheoryData<ImageProtocol, int, int, int, int, string> cases = new();
            foreach (ImageProtocol protocol in new[] { ImageProtocol.KittyGraphicsProtocol, ImageProtocol.InlineImageProtocol, ImageProtocol.GoodImageProtocol }) {
                cases.Add(protocol, 0, 0, 4, 2, "");
                cases.Add(protocol, 4, 0, 4, 2, "c=4");
                cases.Add(protocol, 0, 3, 9, 3, "r=3");
                cases.Add(protocol, 4, 1, 3, 1, "r=1");
                cases.Add(protocol, 120, 0, 120, 41, "c=120");
            }
            return cases;
        }
    }

    [Theory]
    [MemberData(nameof(PlacementCases))]
    public void NativeProtocolsPreservePixelsAndDeclareDisplayCells(ImageProtocol protocol, int width, int height, int columns, int rows, string kittyControls) {
        byte[] png = Source("png");
        using MemoryStream source = new(png, false);
        (ImageSize Size, string Data) result = ConvertTo.ConsoleImage(protocol, source, 256, width, height, true);
        if (width == 4 && height == 1 && protocol != ImageProtocol.InlineImageProtocol) {
            using Image<Rgba32> decoded = Image.Load<Rgba32>(Payload(protocol, result.Data));
            Size expected = protocol == ImageProtocol.KittyGraphicsProtocol ? new Size(30, 20) : new Size(29, 20);
            Assert.Equal(expected, decoded.Size);
        }
        else if (protocol == ImageProtocol.KittyGraphicsProtocol) {
            AssertOriginalPixels(png, Payload(protocol, result.Data));
        }
        else {
            Assert.Equal(png, Payload(protocol, result.Data));
        }
        Assert.Equal(columns, result.Size.Width);
        Assert.Equal(rows, result.Size.Height);
        if (protocol == ImageProtocol.InlineImageProtocol) {
            if (width == 0 && height == 0) {
                Assert.Contains("width=auto;height=auto;preserveAspectRatio=1:", result.Data, StringComparison.Ordinal);
            }
            else {
                Assert.Contains("width=" + columns + ";height=" + rows + ";preserveAspectRatio=1:", result.Data, StringComparison.Ordinal);
            }
        }
        else if (protocol == ImageProtocol.KittyGraphicsProtocol) {
            Assert.Equal(kittyControls, CellControls(result.Data));
        }
        else {
            Assert.Contains(",c=" + columns + ",r=" + rows, result.Data, StringComparison.Ordinal);
            string resize = width == 0 && height == 0 ? ",z=0," : ",z=1,";
            Assert.Contains(resize, result.Data, StringComparison.Ordinal);
        }
        Assert.True(source.CanRead);
    }

    [Theory]
    [InlineData(ImageProtocol.KittyGraphicsProtocol, true)]
    [InlineData(ImageProtocol.KittyGraphicsProtocol, false)]
    [InlineData(ImageProtocol.InlineImageProtocol, true)]
    [InlineData(ImageProtocol.InlineImageProtocol, false)]
    [InlineData(ImageProtocol.GoodImageProtocol, true)]
    [InlineData(ImageProtocol.GoodImageProtocol, false)]
    public void OriginalPayloadExcludesOffsetAndUnusedCapacity(ImageProtocol protocol, bool exposed) {
        byte[] png = Source("png", 63, 33);
        Assert.True(png.Length > 6144, "The payload must span multiple Kitty chunks.");
        byte[] padded = new byte[png.Length + 19];
        png.CopyTo(padded, 7);
        using MemoryStream source = new(padded, 7, png.Length, false, exposed);
        source.Position = 5;
        (ImageSize Size, string Data) result = ConvertTo.ConsoleImage(protocol, source, 256, 120, 0, true);
        if (protocol == ImageProtocol.KittyGraphicsProtocol) {
            AssertOriginalPixels(png, Payload(protocol, result.Data));
        }
        else {
            Assert.Equal(png, Payload(protocol, result.Data));
        }
        Assert.Equal(120, result.Size.Width);
        Assert.True(source.CanRead);
        Assert.Equal(source.Length, source.Position);
    }

    [Theory]
    [InlineData(ImageProtocol.KittyGraphicsProtocol)]
    [InlineData(ImageProtocol.InlineImageProtocol)]
    [InlineData(ImageProtocol.GoodImageProtocol)]
    public void ForwardOnlyInputPreservesPixelsAndCallerStream(ImageProtocol protocol) {
        byte[] png = Source("png");
        using ForwardOnlyStream source = new(png);
        (ImageSize Size, string Data) result = ConvertTo.ConsoleImage(protocol, source, 256, 4, 0, true);
        if (protocol == ImageProtocol.KittyGraphicsProtocol) {
            AssertOriginalPixels(png, Payload(protocol, result.Data));
        }
        else {
            Assert.Equal(png, Payload(protocol, result.Data));
        }
        Assert.True(source.CanRead);
    }

    [Theory]
    [InlineData("jpeg")]
    [InlineData("gif")]
    public void InlinePreservesPortableSourceFormats(string format) {
        byte[] bytes = Source(format);
        using MemoryStream source = new(bytes, false);
        (ImageSize Size, string Data) result = ConvertTo.ConsoleImage(ImageProtocol.InlineImageProtocol, source, 256, 120, 0, true);
        Assert.Equal(bytes, Payload(ImageProtocol.InlineImageProtocol, result.Data));
        Assert.Equal(120, result.Size.Width);
    }

    [Fact]
    public void InlineConvertsAnimatedPngToPortableGifWithoutResizing() {
        using MemoryStream source = new(Source("apng"), false);
        (ImageSize Size, string Data) result = ConvertTo.ConsoleImage(ImageProtocol.InlineImageProtocol, source, 256, 120, 0, true);
        byte[] bytes = Payload(ImageProtocol.InlineImageProtocol, result.Data);
        Assert.Equal("GIF", System.Text.Encoding.ASCII.GetString(bytes, 0, 3));
        using Image<Rgba32> decoded = Image.Load<Rgba32>(bytes);
        Assert.Equal(2, decoded.Frames.Count);
        Assert.Equal(31, decoded.Width);
        Assert.Equal(21, decoded.Height);
        Assert.Equal(120, result.Size.Width);
    }

    [Theory]
    [InlineData(ImageProtocol.KittyGraphicsProtocol)]
    [InlineData(ImageProtocol.InlineImageProtocol)]
    [InlineData(ImageProtocol.GoodImageProtocol)]
    public void OtherFormatsConvertToPngAtSourceResolution(ImageProtocol protocol) {
        using MemoryStream source = new(Source("bmp"), false);
        (ImageSize Size, string Data) result = ConvertTo.ConsoleImage(protocol, source, 256, 120, 0, true);
        using Image<Rgba32> decoded = Image.Load<Rgba32>(Payload(protocol, result.Data));
        Assert.Equal(31, decoded.Width);
        Assert.Equal(21, decoded.Height);
        Assert.Equal(120, result.Size.Width);
        Assert.Equal(41, result.Size.Height);
    }

    [Theory]
    [InlineData(24)]
    [InlineData(32)]
    [InlineData(100)]
    public void KittyDisplaySeparatesSourcePixelsFromPlacementForEveryFormat(int format) {
        byte[] png = Source("png");
        using MemoryStream source = new(png, false);
        (string Text, ImageSize Cells, Size Pixels) result = KittyImage.Encode(source, new KittyImageOptions { Width = 120, Format = format });
        Assert.Equal(new Size(31, 21), result.Pixels);
        Assert.Equal(120, result.Cells.Width);
        Assert.Equal(41, result.Cells.Height);
        Assert.Equal("c=120", CellControls(result.Text));
        byte[] bytes = Payload(ImageProtocol.KittyGraphicsProtocol, result.Text);
        if (format == 100) {
            AssertOriginalPixels(png, bytes);
        }
        else {
            Assert.Equal(31 * 21 * (format / 8), bytes.Length);
            Assert.Contains(",s=31,v=21", result.Text, StringComparison.Ordinal);
            Assert.Equal(new byte[] { 12, 34, 56 }, bytes.Take(3));
        }
    }

    private static void AssertOriginalPixels(byte[] original, byte[] encoded) {
        using Image<Rgba32> expected = Image.Load<Rgba32>(original);
        using Image<Rgba32> actual = Image.Load<Rgba32>(encoded);
        Assert.Equal(expected.Size, actual.Size);
        Rgba32[] expectedPixels = new Rgba32[expected.Width * expected.Height];
        Rgba32[] actualPixels = new Rgba32[actual.Width * actual.Height];
        expected.CopyPixelDataTo(expectedPixels);
        actual.CopyPixelDataTo(actualPixels);
        Assert.Equal(expectedPixels, actualPixels);
    }

    private static string CellControls(string text) {
        string header = text[..text.IndexOf(';')];
        return string.Join(",", header.Split(',').Where(entry =>
            entry.StartsWith("c=", StringComparison.Ordinal) || entry.StartsWith("r=", StringComparison.Ordinal)));
    }

    private static byte[] Source(string format, int width = 31, int height = 21) {
        using Image<Rgba32> image = new(width, height, new Rgba32(12, 34, 56, 78));
        using MemoryStream source = new();
        switch (format) {
            case "jpeg":
                image.SaveAsJpeg(source);
                break;
            case "gif":
                image.Frames.AddFrame(image.Frames.RootFrame);
                image.SaveAsGif(source);
                break;
            case "bmp":
                image.SaveAsBmp(source);
                break;
            case "apng":
                image.Frames.AddFrame(image.Frames.RootFrame);
                image.SaveAsPng(source);
                break;
            default:
                // Different from the default encoder, so re-encoding cannot pass byte equality accidentally.
                image.SaveAsPng(source, new PngEncoder { CompressionLevel = PngCompressionLevel.NoCompression });
                break;
        }
        return source.ToArray();
    }

    private static byte[] Payload(ImageProtocol protocol, string text) {
        if (protocol == ImageProtocol.KittyGraphicsProtocol) {
            return Convert.FromBase64String(string.Concat(KittyData().Matches(text).Select(match => match.Groups[1].Value)));
        }
        if (protocol == ImageProtocol.InlineImageProtocol) {
            return Convert.FromBase64String(text[(text.IndexOf(':') + 1)..^1]);
        }
        return Convert.FromBase64String(text[(text.IndexOf(';') + 2)..^2]);
    }

    private sealed class ForwardOnlyStream : Stream {
        private readonly MemoryStream source;
        internal ForwardOnlyStream(byte[] bytes) {
            source = new(bytes, false);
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
