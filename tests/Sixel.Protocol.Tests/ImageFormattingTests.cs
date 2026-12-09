using Sixel.Protocols;
using Sixel.Terminal;
using Sixel.Terminal.Models;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Xunit;

namespace Sixel.Protocol.Tests;

public sealed class ImageFormattingTests {
    [Theory]
    [InlineData(false, 23)]
    [InlineData(false, 24)]
    [InlineData(false, 25)]
    [InlineData(true, 23)]
    [InlineData(true, 24)]
    [InlineData(true, 25)]
    public void GoodImageDisplayUsesEncoderMetadataAtViewportBoundary(bool named, int rows) {
        using MemoryStream source = PixelImage();
        GoodImageOptions options = new() {
            Name = named ? "preview" : null,
            Width = 8,
            Height = rows,
            Format = GoodImageFormat.Rgb,
            Render = new GoodImageRender { Resize = GoodImageResize.StretchToFill }
        };
        (string Text, ImageSize Cells, Size Pixels) encoded = GoodImage.Encode(source, options, out int scrollOffset);
        const string upload = "\u001bP!go=u,n=preview,f=2,w=1,h=1;!AAAA\u001b\\";
        string render = "\u001bP!go=r,n=preview,c=8,r=" + rows + ",z=3,a=1\u001b\\";
        string inline = "\u001bP!go=s,f=2,w=1,h=1,c=8,r=" + rows + ",z=3,a=1;!AAAA\u001b\\";
        string payload = named ? upload + render : inline;
        Assert.Equal(payload, encoded.Text);
        Assert.Equal(rows, encoded.Cells.Height);
        string display = ImageFormatting.Place(encoded.Text, encoded.Cells.Height, 24, scrollOffset);
        if (rows < 24) {
            Assert.EndsWith(payload + "\u001b8\u001b[22B\r", display, StringComparison.Ordinal);
            Assert.DoesNotContain(",u,l", display, StringComparison.Ordinal);
        }
        else {
            string expected = named
                ? upload + "\u001bP!go=r,u,l,n=preview,c=8,r=" + rows + ",z=3,a=1\u001b\\"
                : "\u001bP!go=s,u,l,f=2,w=1,h=1,c=8,r=" + rows + ",z=3,a=1;!AAAA\u001b\\";
            Assert.Equal(expected, display);
            Assert.Equal(payload, ImageFormatting.Place(encoded.Text, rows, 24));
        }
        Assert.Equal(payload, ImageFormatting.Place(encoded.Text, rows, 0, scrollOffset));
    }

    [Fact]
    public void NamedUploadHasNoDisplayScrollingMetadata() {
        using MemoryStream source = PixelImage();
        (string Text, ImageSize Cells, Size Pixels) encoded = GoodImage.Encode(source, new GoodImageOptions {
            Name = "preview",
            Action = GoodImageAction.Upload,
            Format = GoodImageFormat.Rgb,
            Passthrough = true
        }, out int scrollOffset);
        Assert.Equal(-1, scrollOffset);
        Assert.Equal("\u001bP!go=u,n=preview,f=2,w=1,h=1;!AAAA\u001b\\", encoded.Text);
        Assert.Equal(encoded.Text, ImageFormatting.Place(encoded.Text, 24, 24, scrollOffset));
    }

    [Theory]
    [InlineData(24)]
    [InlineData(25)]
    public void StandaloneGoodImageRenderUsesKnownCommandBoundary(int rows) {
        string payload = GoodImage.Render(new GoodImageOptions { Name = "preview", Width = 8, Height = rows });
        Assert.Equal("\u001bP!go=r,n=preview,c=8,r=" + rows + ",z=1,a=1\u001b\\", payload);
        Assert.Equal("\u001bP!go=r,u,l,n=preview,c=8,r=" + rows + ",z=1,a=1\u001b\\",
            ImageFormatting.Place(payload, rows, 24, GoodImageProtocol.OperationEnd));
        Assert.Equal(payload, ImageFormatting.Place(payload, rows, 0, GoodImageProtocol.OperationEnd));
    }

    private static MemoryStream PixelImage() {
        using Image<Rgba32> image = new(1, 1, new Rgba32(0, 0, 0, 255));
        MemoryStream source = new();
        image.SaveAsPng(source);
        source.Position = 0;
        return source;
    }

    [Theory]
    [InlineData(0, 1, false)]
    [InlineData(0, 2, true)]
    [InlineData(20, 3, false)]
    [InlineData(23, 3, true)]
    [InlineData(23, 12, false)]
    public void DisplayEndsBelowTheImageRegardlessOfNativeCursorMovement(int start, int height, bool nativeMove) {
        const int viewport = 24;
        string display = ImageFormatting.Place("IMAGE", height, viewport);
        int row = start;
        int column = 7;
        int savedRow = -1;
        int savedColumn = -1;
        int imageRow = -1;
        int imageColumn = -1;
        // Model the display controls, and both kinds of graphics terminals: the
        // protocol either leaves the cursor alone or moves it below the image.
        for (int index = 0; index < display.Length;) {
            if (display.AsSpan(index).StartsWith("IMAGE", StringComparison.Ordinal)) {
                imageRow = row;
                imageColumn = column;
                if (nativeMove) {
                    row += height;
                    column = 0;
                }
                index += 5;
                continue;
            }
            char value = display[index++];
            if (value == '\r') {
                column = 0;
                continue;
            }
            Assert.Equal('\u001b', value);
            char command = display[index++];
            switch (command) {
                case 'D':
                    row = Math.Min(viewport - 1, row + 1);
                    break;
                case '7':
                    savedRow = row;
                    savedColumn = column;
                    break;
                case '8':
                    row = savedRow;
                    column = savedColumn;
                    break;
                case '[':
                    int count = 0;
                    while (char.IsDigit(display[index])) {
                        count = count * 10 + display[index++] - '0';
                    }
                    char direction = display[index++];
                    Assert.True(direction is 'A' or 'B');
                    row += direction == 'A' ? -count : count;
                    break;
                default:
                    Assert.Fail("Unexpected display control");
                    break;
            }
            Assert.InRange(row, 0, viewport - 1);
        }
        Assert.Equal(Math.Min(start, viewport - height - 1), imageRow);
        Assert.Equal(7, imageColumn);
        Assert.Equal(imageRow + height - 1, row);
        Assert.Equal(0, column);
        // The PowerShell OutOfBand view supplies one newline to reach the next row.
        Assert.InRange(row + 1, 1, viewport - 1);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(24, 24)]
    [InlineData(25, 24)]
    [InlineData(0, 24)]
    public void UnknownViewportsAndOversizedImagesStayUnwrapped(int rows, int viewport) =>
        Assert.Equal("IMAGE", ImageFormatting.Place("IMAGE", rows, viewport));
}
