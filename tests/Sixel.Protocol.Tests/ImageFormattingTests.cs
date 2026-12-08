using Sixel.Terminal;
using Xunit;

namespace Sixel.Protocol.Tests;

public sealed class ImageFormattingTests {
    [Theory]
    [InlineData(24)]
    [InlineData(25)]
    public void OversizedNamedDisplayAddsScrollingOnlyToTheFinalRender(int rows) {
        const string upload = "\u001bP!go=u,n=preview,f=4;!AQID\u001b\\";
        string render = "\u001bP!go=r,n=preview,c=8,r=" + rows + "\u001b\\";
        string expected = upload + "\u001bP!go=r,u,l,n=preview,c=8,r=" + rows + "\u001b\\";
        Assert.Equal(expected, ImageFormatting.Place(upload + render, rows, 24));
        Assert.Equal(upload, ImageFormatting.Place(upload, rows, 24));
        Assert.Equal(upload + render, ImageFormatting.Place(upload + render, rows, 0));
    }
    [Theory]
    [InlineData(24)]
    [InlineData(25)]
    public void OversizedGoodImageDisplayEnablesNativeScrollingForInlineAndNamedRenders(int rows) {
        string inline = "\u001bP!go=s,f=4,c=8,r=" + rows + ";UE5H\u001b\\";
        string named = "\u001bP!go=r,n=preview,c=8,r=" + rows + "\u001b\\";
        foreach (string payload in new[] { inline, named }) {
            Assert.Equal("\u001bP!go=" + payload[6] + ",u,l" + payload.Substring(7),
                ImageFormatting.Place(payload, rows, 24));
            Assert.Equal(payload, ImageFormatting.Place(payload, rows, 0));
        }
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
        int row = start, column = 7, savedRow = -1, savedColumn = -1, imageRow = -1, imageColumn = -1;
        // Model the display controls, and both kinds of graphics terminals: the
        // protocol either leaves the cursor alone or moves it below the image.
        for (int index = 0; index < display.Length;) {
            if (display.AsSpan(index).StartsWith("IMAGE", StringComparison.Ordinal)) {
                imageRow = row;
                imageColumn = column;
                if (nativeMove) { row += height; column = 0; }
                index += 5;
                continue;
            }
            char value = display[index++];
            if (value == '\r') { column = 0; continue; }
            Assert.Equal('\u001b', value);
            char command = display[index++];
            switch (command) {
                case 'D': row = Math.Min(viewport - 1, row + 1); break;
                case '7': savedRow = row; savedColumn = column; break;
                case '8': row = savedRow; column = savedColumn; break;
                case '[':
                    int count = 0;
                    while (char.IsDigit(display[index])) count = count * 10 + display[index++] - '0';
                    char direction = display[index++];
                    Assert.True(direction is 'A' or 'B');
                    row += direction == 'A' ? -count : count;
                    break;
                default: Assert.Fail("Unexpected display control"); break;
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
