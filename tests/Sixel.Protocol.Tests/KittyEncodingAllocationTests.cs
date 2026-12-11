using System.Text;
using Sixel.Protocols;
using Sixel.Terminal.Models;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Xunit;

namespace Sixel.Protocol.Tests;

public sealed class KittyEncodingAllocationTests {
    [Fact]
    public void ControlParsingPreservesSinglePassInputAndErrorParameterNames() {
        string[] controls = ["a=p", "i=17"];
        int enumerations = 0;
        IEnumerable<string> Once() {
            if (++enumerations != 1) {
                throw new InvalidOperationException("Controls enumerated twice.");
            }
            foreach (string value in controls) {
                yield return value;
            }
        }
        Assert.Equal("\u001b_Ga=p,i=17,q=2\u001b\\", KittyProtocol.Encode(Once()));
        Assert.Equal(1, enumerations);
        Assert.Equal(2, controls.Length);
        Assert.Equal("a=p", controls[0]);
        Assert.Equal("i=17", controls[1]);
        ArgumentException error = Assert.Throws<ArgumentException>(() => KittyProtocol.Encode(["a=p", "i=17", "i=18"]));
        Assert.Equal("control", error.ParamName);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StreamedFramePacketsPreserveExactWireBytes(bool tmux) {
        const string expected = "\u001b_Ga=f,i=7,f=100,q=0,m=1;AQID\u001b\\" +
            "\u001b_Ga=f,q=0,m=1;BAUG\u001b\\" + "\u001b_Ga=f,q=0,m=0;Bw==\u001b\\";
        string wire = tmux ? string.Concat(expected.Split("\u001b\\", StringSplitOptions.RemoveEmptyEntries)
            .Select(packet => "\u001bPtmux;" + (packet + "\u001b\\").Replace("\u001b", "\u001b\u001b", StringComparison.Ordinal) + "\u001b\\")) : expected;
        using MemoryStream output = new MemoryStream();
        using (StreamWriter writer = new StreamWriter(output, new UTF8Encoding(false), 128, leaveOpen: true)) {
            KittyProtocol.WriteTo(writer, ["a=f", "i=7", "f=100", "q=0"], [1, 2, 3, 4, 5, 6, 7], tmux, 4);
            writer.Flush();
            Assert.Equal(Encoding.UTF8.GetBytes(wire), output.ToArray());
            writer.Write("still open");
        }
        Assert.EndsWith("still open", Encoding.UTF8.GetString(output.ToArray()));
    }

    [Fact]
    public void StreamingFailurePropagatesAndLaterEncodingStillWorks() {
        using FailingWriter writer = new FailingWriter();
        Assert.Throws<IOException>(() => KittyProtocol.WriteTo(writer, ["a=T", "f=100"], new byte[7000]));
        Assert.Equal("\u001b_Ga=T,f=100,q=2,m=0;AQ==\u001b\\", KittyProtocol.Encode(["a=T", "f=100"], [1]));
    }

    [Fact]
    public void LegacyKittyPreservesPngBytesAndChunkFraming() {
        using Image<Rgba32> image = new Image<Rgba32>(103, 77);
        Random random = new Random(429);
        image.ProcessPixelRows(rows => {
            for (int y = 0; y < rows.Height; y++) {
                Span<Rgba32> row = rows.GetRowSpan(y);
                for (int x = 0; x < row.Length; x++) {
                    row[x] = new Rgba32((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256), 255);
                }
            }
        });
        using MemoryStream png = new MemoryStream();
        image.SaveAsPng(png);
        string base64 = Convert.ToBase64String(png.ToArray());
        Assert.True(base64.Length > 8192);
        StringBuilder expected = new StringBuilder();
        for (int offset = 0; offset < base64.Length; offset += 4096) {
            int count = Math.Min(4096, base64.Length - offset);
            expected.Append(offset == 0 ? "\u001b_Ga=T,f=100,t=d,q=2,c=12,r=4," : "\u001b_Gq=2,");
            expected.Append(offset + count < base64.Length ? "m=1;" : "m=0;");
            expected.Append(base64, offset, count).Append("\u001b\\");
        }
        ArraySegment<byte> payload = new(png.GetBuffer(), 0, checked((int)png.Length));
        Assert.Equal(expected.ToString(), KittyGraphics.Encode(payload, new ImageSize(12, 4)));
    }

    private sealed class FailingWriter : TextWriter {
        public override Encoding Encoding => Encoding.UTF8;
        public override void Write(char value) => throw new IOException("Deliberate transport failure.");
    }
}
