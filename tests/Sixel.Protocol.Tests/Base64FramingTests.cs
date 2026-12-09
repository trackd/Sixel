using Sixel.Protocols;
using Sixel.Terminal;
using Sixel.Terminal.Models;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Xunit;

namespace Sixel.Protocol.Tests;

public sealed class Base64FramingTests {
    [Fact]
    public void Base64DecodeRejectsNullInput() =>
        Assert.Throws<ArgumentNullException>(() => Compatibility.DecodeBase64(null!));

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(3071)]
    [InlineData(3072)]
    [InlineData(3073)]
    [InlineData(4096)]
    [InlineData(6144)]
    public void GoodImageBodyFramingPreservesExactBytes(int length) {
        byte[] body = new byte[length];
        new Random(728).NextBytes(body);
        string expected = "\u001bP!go=s,f=4,c=12,r=3;!" + Convert.ToBase64String(body) + "\u001b\\";
        Assert.Equal(expected, GoodImageProtocol.Encode(["o=s", "f=4", "c=12", "r=3"], body));
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    [InlineData(3072, true)]
    [InlineData(3073, true)]
    [InlineData(6144, true)]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, false)]
    [InlineData(3072, false)]
    [InlineData(3073, false)]
    [InlineData(6144, false)]
    public void InlineBufferRangesPreservePayloadAndCallerStream(int length, bool exposed) {
        byte[] bytes = new byte[length + 16];
        new Random(451).NextBytes(bytes);
        using MemoryStream stream = new MemoryStream(bytes, 8, length, false, exposed);
        stream.Position = Math.Min(1, length);
        string expected = $"\u001b]1337;File=inline=1;size={length};width=12;height=3;preserveAspectRatio=1:" +
            Convert.ToBase64String(bytes, 8, length) + "\a";
        Assert.Equal(expected, InlineImage.ImageToInline(stream, 12, 3));
        Assert.True(stream.CanRead);
        Assert.Equal(stream.Length, stream.Position);
    }

    [Fact]
    public void InlineForwardOnlyShortReadsPreserveAutomaticDimensions() {
        using ForwardStream stream = new ForwardStream([1, 2, 3, 4, 5]);
        Assert.Equal("\u001b]1337;File=inline=1;size=5;width=auto;height=auto;preserveAspectRatio=1:AQIDBAU=\a",
            InlineImage.ImageToInline(stream));
        Assert.True(stream.CanRead);
    }

    [Fact]
    public void InlineMemoryStreamSubclassStillRunsItsReadOverride() {
        using TransformingMemoryStream stream = new TransformingMemoryStream([1, 2, 3]);
        Assert.Equal("\u001b]1337;File=inline=1;size=3;width=auto;height=auto;preserveAspectRatio=1:/v38\a",
            InlineImage.ImageToInline(stream));
        Assert.True(stream.ReadCalls > 0);
    }

    [Fact]
    public void InlineAnimatedImagePreservesFramesAndDelays() {
        CellSize cell = Compatibility.GetCellSize();
        try {
            Compatibility.SetCellSize(1, 1);
            using Image<Rgba32> image = new Image<Rgba32>(2, 2, new Rgba32(255, 0, 0));
            image.Frames.RootFrame.Metadata.GetGifMetadata().FrameDelay = 7;
            using Image<Rgba32> second = new Image<Rgba32>(2, 2, new Rgba32(0, 255, 0));
            second.Frames.RootFrame.Metadata.GetGifMetadata().FrameDelay = 11;
            _ = image.Frames.AddFrame(second.Frames.RootFrame);
            using MemoryStream source = new MemoryStream();
            image.SaveAsGif(source);
            source.Position = 0;
            (ImageSize Size, string Data) output = ConvertTo.ConsoleImage(ImageProtocol.InlineImageProtocol, source, 256, Force: true);
            int start = output.Data.IndexOf(':') + 1;
            byte[] bytes = Convert.FromBase64String(output.Data.Substring(start, output.Data.Length - start - 1));
            using Image<Rgba32> decoded = Image.Load<Rgba32>(bytes);
            Assert.Equal(2, decoded.Frames.Count);
            Assert.Equal(new Rgba32(255, 0, 0), decoded.Frames[0][0, 0]);
            Assert.Equal(new Rgba32(0, 255, 0), decoded.Frames[1][0, 0]);
            Assert.Equal(7, decoded.Frames[0].Metadata.GetGifMetadata().FrameDelay);
            Assert.Equal(11, decoded.Frames[1].Metadata.GetGifMetadata().FrameDelay);
            Assert.True(source.CanRead);
        }
        finally {
            Compatibility.SetCellSize(cell.PixelWidth, cell.PixelHeight);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData(" \t\r\n")]
    [InlineData("AQ==")]
    [InlineData("AQI=")]
    [InlineData("AQID")]
    [InlineData(" A Q I D \r\n")]
    [InlineData("AQI = \n")]
    [InlineData("data:image/png;base64,AQID")]
    [InlineData("DATA:IMAGE/PNG;BASE64,AQI=")]
    [InlineData("data:image/png;base64,\r\n A Q I D \t")]
    public void Base64DecodePreservesPaddingWhitespaceAndDataUris(string input) {
        byte[] expected = Convert.FromBase64String(Compatibility.TrimBase64(input));
        Assert.Equal(expected, Compatibility.DecodeBase64(input));
    }

    [Theory]
    [InlineData("AR==", "01")]
    [InlineData("AQJ=", "0102")]
    [InlineData(" A R = = \r\n", "01")]
    [InlineData("AQJ = \n", "0102")]
    [InlineData("data:image/png;base64,AR==", "01")]
    [InlineData("DATA:IMAGE/PNG;BASE64,\r\nAQJ=", "0102")]
    public void Base64DecodeAcceptsNoncanonicalPaddingLikeConvert(string input, string expectedHex) {
        byte[] expected = Convert.FromHexString(expectedHex);
        Assert.Equal(expected, Convert.FromBase64String(Compatibility.TrimBase64(input)));
        Assert.Equal(expected, Compatibility.DecodeBase64(input));
    }

    [Theory]
    [InlineData(4097)]
    [InlineData(262144)]
    public void Base64DecodePreservesLargeMimeLineBreaksAndPadding(int length) {
        byte[] source = new byte[length];
        new Random(721).NextBytes(source);
        string encoded = Convert.ToBase64String(source, Base64FormattingOptions.InsertLineBreaks);
        Assert.Equal(source, Compatibility.DecodeBase64(encoded));
        Assert.Equal(source, Compatibility.DecodeBase64("data:image/png;base64," + encoded));
    }

    [Theory]
    [InlineData("A")]
    [InlineData("AQ")]
    [InlineData("AQI")]
    [InlineData("=")]
    [InlineData("AQ===")]
    [InlineData("AQ!D")]
    [InlineData("data:text/plain;base64,AQID")]
    [InlineData("data:image/svg+xml;base64,AQID")]
    [InlineData("\ndata:image/png;base64,AQID")]
    public void Base64DecodeRetainsFormatErrors(string input) =>
        Assert.Throws<FormatException>(() => Compatibility.DecodeBase64(input));

    private sealed class ForwardStream(byte[] data) : Stream {
        private readonly MemoryStream source = new(data, false);
        public override bool CanRead => source.CanRead;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => source.Read(buffer, offset, Math.Min(1, count));
        public override void Flush() {
        }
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

    private sealed class TransformingMemoryStream(byte[] bytes) : MemoryStream(bytes, 0, bytes.Length, false, true) {
        internal int ReadCalls { get; private set; }
        public override int Read(byte[] buffer, int offset, int count) {
            ReadCalls++;
            int read = base.Read(buffer, offset, count);
            for (int index = offset; index < offset + read; index++) {
                buffer[index] ^= 255;
            }

            return read;
        }
        public override int Read(Span<byte> buffer) {
            byte[] temporary = new byte[buffer.Length];
            int read = Read(temporary, 0, temporary.Length);
            temporary.AsSpan(0, read).CopyTo(buffer);
            return read;
        }
    }
}
