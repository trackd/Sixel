using Sixel.Protocols;
using Sixel.Terminal;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.PixelFormats;
using Xunit;

namespace Sixel.Protocol.Tests;

public sealed class PreviewEncodingTests {
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PngEncodingPreservesEveryRgbaPixel(bool transparent) {
        using Image<Rgba32> image = new(97, 61);
        Random random = new(32);
        image.ProcessPixelRows(rows => {
            for (int y = 0; y < rows.Height; y++) {
                Span<Rgba32> row = rows.GetRowSpan(y);
                for (int x = 0; x < row.Length; x++) {
                    row[x] = new Rgba32((byte)random.Next(256), (byte)random.Next(256),
                        (byte)random.Next(256), transparent ? (byte)random.Next(256) : byte.MaxValue);
                }
            }
        });
        using MemoryStream encoded = new();
        // A resized indexed source may contain many more colors than its old palette.
        image.Metadata.GetPngMetadata().ColorType = PngColorType.Palette;
        PngEncoding.Save(image, encoded);
        using Image<Rgba32> decoded = Image.Load<Rgba32>(encoded.ToArray());
        Assert.Equal(transparent ? PngColorType.RgbWithAlpha : PngColorType.Rgb, decoded.Metadata.GetPngMetadata().ColorType);
        Rgba32[] expected = new Rgba32[image.Width * image.Height];
        Rgba32[] actual = new Rgba32[expected.Length];
        image.CopyPixelDataTo(expected);
        decoded.CopyPixelDataTo(actual);
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void PngEncodingKeepsAlphaInLaterAnimationFrames() {
        using Image<Rgba32> image = new(2, 1, new Rgba32(255, 0, 0));
        using Image<Rgba32> transparent = new(2, 1);
        image.Frames.AddFrame(transparent.Frames.RootFrame);
        image.Metadata.GetPngMetadata().AnimateRootFrame = true;
        image.Frames[1].Metadata.GetPngMetadata().BlendMode = SixLabors.ImageSharp.Formats.FrameBlendMode.Source;
        using MemoryStream encoded = new();
        PngEncoding.Save(image, encoded);
        using Image<Rgba32> decoded = Image.Load<Rgba32>(encoded.ToArray());
        Assert.Equal(2, decoded.Frames.Count);
        Assert.Equal(byte.MaxValue, decoded.Frames[0][0, 0].A);
        Assert.Equal(0, decoded.Frames[1][0, 0].A);
    }

    [Theory]
    [InlineData(false, null)]
    [InlineData(true, null)]
    [InlineData(false, "reusable")]
    public void GoodImagePreviewHonorsPassthroughAndNamedPixels(bool passthrough, string? name) {
        using Image<Rgba32> image = new(400, 200, new Rgba32(12, 34, 56, 78));
        using MemoryStream source = new();
        image.SaveAsPng(source);
        byte[] original = source.ToArray();
        source.Position = 0;
        (string Text, Terminal.Models.ImageSize Cells, Size Pixels) result = GoodImage.Encode(source,
            new GoodImageOptions { Width = 4, Passthrough = passthrough, Name = name });
        bool preserve = passthrough || name is not null;
        Assert.Equal(preserve ? new Size(400, 200) : new Size(40, 20), result.Pixels);
        int bodyStart = result.Text.IndexOf(";!", StringComparison.Ordinal) + 2;
        int bodyEnd = result.Text.IndexOf("\x1b\\", bodyStart, StringComparison.Ordinal);
        byte[] body = Convert.FromBase64String(result.Text[bodyStart..bodyEnd]);
        using Image<Rgba32> decoded = Image.Load<Rgba32>(body);
        Assert.Equal(result.Pixels, decoded.Size);
        Assert.Equal(4, result.Cells.Width);
        Assert.Equal(1, result.Cells.Height);
        if (preserve) {
            Assert.Equal(original, body);
        }
    }

    [Fact]
    public void GoodImageSmallRawPreviewDoesNotHitSourceSizedBodyLimit() {
        using Image<Rgba32> image = new(2050, 2050, new Rgba32(1, 2, 3, 4));
        using MemoryStream source = new();
        image.SaveAsPng(source);
        source.Position = 0;
        (string Text, Terminal.Models.ImageSize Cells, Size Pixels) result = GoodImage.Encode(source,
            new GoodImageOptions { Width = 4, Format = GoodImageFormat.Rgba });
        Assert.Equal(new Size(40, 40), result.Pixels);
        int start = result.Text.IndexOf(";!", StringComparison.Ordinal) + 2;
        byte[] raw = Convert.FromBase64String(result.Text[start..^2]);
        Assert.Equal(40 * 40 * 4, raw.Length);
        Assert.Contains(",w=40,h=40,", result.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void AdvancedHeadersKeepTheirSourceCoordinateSpace() {
        using Image<Rgba32> image = new(400, 200);
        using MemoryStream source = new();
        image.SaveAsPng(source);
        source.Position = 0;
        (string Text, Terminal.Models.ImageSize Cells, Size Pixels) good = GoodImage.Encode(source,
            new GoodImageOptions { Width = 4, Headers = ["z=0"] });
        Assert.Equal(new Size(400, 200), good.Pixels);
        source.Position = 0;
        (string Text, Terminal.Models.ImageSize Cells, Size Pixels) kitty = KittyImage.Encode(source,
            new KittyImageOptions { Width = 4, Control = ["x=10"] });
        Assert.Equal(new Size(400, 200), kitty.Pixels);
        Assert.Contains(",x=10,", kitty.Text, StringComparison.Ordinal);
    }
}
