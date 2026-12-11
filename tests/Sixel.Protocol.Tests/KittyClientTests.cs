using System.IO.Compression;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
using Sixel.Protocols;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Xunit;

namespace Sixel.Protocol.Tests;

public sealed class KittyClientTests {
    [Theory]
    [InlineData(8, 1)]
    [InlineData(16, 2)]
    public void IndexedFormatsValidatePixelLengthsAndRejectFrames(int format, int bytesPerPixel) {
        byte[] pixels = Enumerable.Range(0, 6 * bytesPerPixel).Select(value => (byte)value).ToArray();
        string packet = KittyProtocol.Encode(["a=T", $"f={format}", "s=2", "v=3"], pixels);
        Assert.StartsWith($"\u001b_Ga=T,f={format},s=2,v=3,", packet);
        Assert.Contains(Convert.ToBase64String(pixels), packet);
        Assert.Throws<ArgumentException>(() => KittyProtocol.Encode(["a=T", $"f={format}", "s=2", "v=3"], pixels[..^1]));
        Assert.Throws<ArgumentException>(() => KittyProtocol.Encode(["a=T", $"f={format}", "s=2", "v=3"], [.. pixels, 0]));
        Assert.Throws<ArgumentException>(() => KittyProtocol.Encode(["a=f", "i=42", $"f={format}", "s=2", "v=3"], pixels));
    }

    [Theory]
    [InlineData("I=42")]
    [InlineData("i=42,I=42")]
    [InlineData("i=0")]
    [InlineData("i=4294967296")]
    public void QueriesRequireOneValidImageId(string ids) {
        string[] controls = ["a=q", .. ids.Split(',')];
        Assert.Throws<ArgumentException>(() => KittyProtocol.Encode([.. controls, "f=24", "s=1", "v=1"], [0, 0, 0]));
        Assert.Throws<ArgumentException>(() => KittyProtocol.Encode(controls.Append("e=p")));
    }

    [Fact]
    public void SessionFeatureQueriesCorrelateWithoutPlacementOrOwnership() {
        List<string> written = new List<string>();
        using (KittySession session = new KittySession(written.Add, (request, _) => {
            Assert.Contains("a=q,i=42,e=p,p=1,q=0", request);
            return "\u001b_Gi=42,e=p;OK\u001b\\";
        })) {
            KittyResponse reply = session.Execute(["a=q", "i=42", "e=p", "p=1"]);
            Assert.Equal('p', reply.FeatureAction);
            Assert.Empty(reply.FeatureKeys);
            Assert.Empty(session.OwnedImageIds);
        }
        Assert.Empty(written);
    }

    [Fact]
    public void SessionRejectsFeatureReplyForAnotherAction() {
        using KittySession session = new KittySession(_ => {
        }, (_, _) => "\u001b_Gi=42,e=f;OK\u001b\\");
        Assert.Throws<IOException>(() => session.Execute(["a=q", "i=42", "e=p"]));
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("3")]
    public void FeatureQueriesRejectInvalidQuietValues(string quiet) =>
        Assert.Throws<ArgumentException>(() => KittyProtocol.Encode(["a=q", "i=42", "e=p", "q=" + quiet]));

    [Theory]
    [InlineData(4)]
    [InlineData(84)]
    [InlineData(680)]
    [InlineData(4096)]
    public void SmallerPacketsAndWriterRoundTrip(int chunkSize) {
        byte[] payload = Enumerable.Range(0, 4000).Select(value => (byte)value).ToArray();
        using StringWriter writer = new StringWriter();
        KittyProtocol.WriteTo(writer, ["a=f", "i=42", "f=100"], payload, chunkSize: chunkSize);
        string[] packets = writer.ToString().Split("\u001b\\", StringSplitOptions.RemoveEmptyEntries);
        StringBuilder encoded = new System.Text.StringBuilder();
        foreach (string packet in packets) {
            Assert.Contains("a=f", packet);
            string data = packet.Substring(packet.IndexOf(';') + 1);
            Assert.InRange(data.Length, 1, chunkSize);
            encoded.Append(data);
        }
        Assert.Equal(payload, Convert.FromBase64String(encoded.ToString()));
        writer.Write("still open");
    }

    [Fact]
    public void InvalidChunkSizeWritesNothing() {
        using StringWriter writer = new StringWriter();
        Assert.Throws<ArgumentOutOfRangeException>(() => KittyProtocol.WriteTo(writer, ["f=100"], [1], chunkSize: 7));
        Assert.Equal(string.Empty, writer.ToString());
    }

    [Fact]
    public void CompressedReferenceCarriesOriginalPngLength() {
        byte[] payload = Enumerable.Repeat((byte)17, 1000).ToArray();
        using KittyTransfer transfer = KittyTransfer.CreateTemporaryFile(payload, compress: true);
        Assert.Contains("S=1000,o=z", transfer.Encode(["f=100"]));
        using FileStream compressed = File.OpenRead(transfer.Reference);
        using ZLibStream inflater = new System.IO.Compression.ZLibStream(compressed, System.IO.Compression.CompressionMode.Decompress);
        using MemoryStream decoded = new MemoryStream();
        inflater.CopyTo(decoded);
        Assert.Equal(payload, decoded.ToArray());
    }

    [Fact]
    public void ApngPosterIsNotIncludedInAnimation() {
        using Image<Rgba32> image = new Image<Rgba32>(1, 1);
        image.Frames.AddFrame(image.Frames.RootFrame);
        image.Frames.AddFrame(image.Frames.RootFrame);
        image.Metadata.GetPngMetadata().AnimateRootFrame = false;
        for (int index = 0; index < 3; index++) {
            image.Frames[index].Metadata.GetPngMetadata().FrameDelay = new Rational((uint)(index + 1), 10);
        }
        using MemoryStream stream = new MemoryStream();
        image.SaveAsPng(stream);
        stream.Position = 0;
        string encoded = KittyImage.Encode(stream, new KittyImageOptions { Animate = true, ImageId = 42 }).Text;
        Assert.Contains("r=1,z=200", encoded);
        Assert.Contains("X=1,z=300", encoded);
        Assert.DoesNotContain("z=100", encoded);
    }

    [Theory]
    [InlineData("i=4294967295,I=23,p=9;OK", true, null)]
    [InlineData("i=3;ENOENT:No such image", false, "ENOENT")]
    public void ParsesAcknowledgements(string body, bool success, string? error) {
        Assert.True(KittyResponse.TryParse("\u001b_G" + body + "\u001b\\", out KittyResponse? reply));
        Assert.Equal(success, reply!.Success);
        Assert.Equal(error, reply.ErrorCode);
    }

    [Theory]
    [InlineData("\u001b_Gi=1;OK")]
    [InlineData("\u001b_Gi=1,i=2;OK\u001b\\")]
    [InlineData("\u001b_Gi=4294967296;OK\u001b\\")]
    [InlineData("\u001b_Gi=1;OK\n\u001b\\")]
    [InlineData("\u001b_Gi=1;\u001b\\")]
    [InlineData("\u001b_Gq=2;OK\u001b\\")]
    public void RejectsMalformedReplies(string packet) => Assert.False(KittyResponse.TryParse(packet, out _));

    [Fact]
    public void ParsesFeatureQueryReplies() {
        Assert.True(KittyResponse.TryParse("\u001b_Gi=32,e=p,p=1,c=1,r=1,C=1,U=1,z=-1;OK\u001b\\", out KittyResponse? reply));
        Assert.True(reply!.Success);
        Assert.Equal(32u, reply.ImageId);
        Assert.Equal('p', reply.FeatureAction);
        Assert.Equal(1u, reply.PlacementId);
        Assert.Equal("pcrCUz", string.Concat(reply.FeatureKeys.Keys));
        Assert.Equal("-1", reply.FeatureKeys['z']);

        Assert.True(KittyResponse.TryParse("\u001b_Gi=34,e=T,o=z,f=100;OK\u001b\\", out reply));
        Assert.Equal("z", reply!.FeatureKeys['o']);
        Assert.True(KittyResponse.TryParse("\u001b_Gi=35,e=a;OK\u001b\\", out reply));
        Assert.Equal('a', reply!.FeatureAction);
        Assert.Empty(reply.FeatureKeys);

        // Without e= a reply is an ordinary acknowledgement and keeps its strict keys.
        Assert.True(KittyResponse.TryParse("\u001b_Gi=32;OK\u001b\\", out reply));
        Assert.Null(reply!.FeatureAction);
        Assert.Empty(reply.FeatureKeys);
        Assert.False(KittyResponse.TryParse("\u001b_Gi=32,o=z;OK\u001b\\", out _));
        Assert.False(KittyResponse.TryParse("\u001b_Gi=32,e=pp;OK\u001b\\", out _));
        Assert.False(KittyResponse.TryParse("\u001b_Gi=32,e=p,c=1,c=2;OK\u001b\\", out _));
        Assert.False(KittyResponse.TryParse("\u001b_Ge=p,c=1;OK\u001b\\", out _));
    }

    [Fact]
    public void SessionTracksAssignedIdsAndDeletesOnlyOwnedImages() {
        List<string> written = new List<string>();
        using (KittySession session = new KittySession(written.Add, (request, timeout) => {
            Assert.Contains("q=0", request);
            Assert.True(timeout > TimeSpan.Zero);
            return "\u001b_Gi=77,I=5;OK\u001b\\";
        })) {
            Assert.True(session.Execute(["a=t", "I=5", "f=100"], [1]).Success);
            Assert.Equal(new uint[] { 77 }, session.OwnedImageIds);
            session.Send(["a=p", "i=99"]);
        }
        Assert.Equal(2, written.Count);
        Assert.Contains("a=d,d=I,i=77", written[1]);
        Assert.DoesNotContain("i=99", written[1]);
    }

    [Theory]
    [InlineData("\u001b_Gi=42;ENOENT:missing\u001b\\", false)]
    [InlineData("\u001b_Gi=43;OK\u001b\\", true)]
    [InlineData("", true)]
    public void FailedOrMismatchedRepliesDoNotAcquireOwnership(string reply, bool throws) {
        List<string> written = new List<string>();
        using KittySession session = new KittySession(written.Add, (_, _) => reply);
        if (throws) {
            Assert.Throws<IOException>(() => session.Execute(["a=t", "i=42", "f=100"], [1]));
        }
        else {
            Assert.False(session.Execute(["a=t", "i=42", "f=100"], [1]).Success);
        }
        Assert.Empty(session.OwnedImageIds);
    }

    [Fact]
    public void ReleasedImagesSurviveSessionDisposal() {
        List<string> written = new List<string>();
        KittySession session = new KittySession(written.Add, (_, _) => "\u001b_Gi=42;OK\u001b\\");
        session.Execute(["a=t", "i=42", "f=100"], [1]);
        Assert.True(session.Release(42));
        session.Dispose();
        session.Dispose();
        Assert.Empty(written);
        Assert.Throws<ObjectDisposedException>(() => session.Send(["a=d"]));
    }

    [Fact]
    public void TemporaryResourceSurvivesEncodingAndIsRemovedOnDisposal() {
        KittyTransfer transfer = KittyTransfer.CreateTemporaryFile([1, 2, 3]);
        string path = transfer.Reference;
        try {
            Assert.Contains("tty-graphics-protocol", path);
            Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(path));
            Assert.Contains("t=t,S=3", transfer.Encode(["a=t", "f=100"]));
            Assert.True(File.Exists(path));
            Assert.Throws<ArgumentException>(() => transfer.Encode(["a=t", "f=100", "O=1"]));
        }
        finally {
            transfer.Dispose();
        }
        Assert.False(File.Exists(path));
        transfer.Dispose();
        Assert.Throws<ObjectDisposedException>(() => transfer.Encode(["f=100"]));
    }

    [Fact]
    public void TerminalMayDeleteTemporaryResourceBeforeClientDisposal() {
        using KittyTransfer transfer = KittyTransfer.CreateTemporaryFile([1]);
        using KittySession session = new KittySession(_ => {
        }, (request, _) => {
            Assert.Contains("t=t", request);
            Assert.True(File.Exists(transfer.Reference));
            File.Delete(transfer.Reference);
            return "\u001b_Gi=42;OK\u001b\\";
        });
        Assert.True(session.ExecuteTransfer(["a=q", "i=42", "f=100"], transfer).Success);
        Assert.Empty(session.OwnedImageIds);
    }

    [Fact]
    public void SharedMemoryHasExactPayloadAndSurvivesEncoding() {
        using KittyTransfer transfer = KittyTransfer.CreateSharedMemory([17, 29, 41]);
        Assert.Contains("t=s,S=3", transfer.Encode(["f=24", "s=1", "v=1"]));
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) {
            using MemoryMappedFile memory = MemoryMappedFile.OpenExisting(transfer.Reference);
            using MemoryMappedViewAccessor view = memory.CreateViewAccessor();
            Assert.Equal((byte)17, view.ReadByte(0));
            Assert.Equal((byte)41, view.ReadByte(2));
        }
        else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux)) {
            Assert.Equal(new byte[] { 17, 29, 41 }, File.ReadAllBytes("/dev/shm" + transfer.Reference));
        }
        else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX)) {
            using SafeFileHandle handle = new Microsoft.Win32.SafeHandles.SafeFileHandle((IntPtr)MacOpenReadOnly(transfer.Reference, 0), true);
            Assert.False(handle.IsInvalid);
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(handle));
            byte[] bytes = new byte[3];
            // Darwin shared-memory descriptors support mapped I/O, not read(2).
            IntPtr address = MacMap(IntPtr.Zero, 3, 1, 1, handle, 0);
            Assert.NotEqual(new IntPtr(-1), address);
            try {
                Marshal.Copy(address, bytes, 0, bytes.Length);
            }
            finally {
                Assert.Equal(0, MacUnmap(address, 3));
            }
            Assert.Equal(new byte[] { 17, 29, 41 }, bytes);
        }
    }

#pragma warning disable SYSLIB1054, CA2101
    [DllImport("/usr/lib/libSystem.B.dylib", EntryPoint = "shm_open", SetLastError = true)]
    private static extern int MacOpenReadOnly(string name, int flags);
    [DllImport("/usr/lib/libSystem.B.dylib", EntryPoint = "mmap", SetLastError = true)]
    private static extern IntPtr MacMap(IntPtr address, nuint length, int protection, int flags, Microsoft.Win32.SafeHandles.SafeFileHandle handle, long offset);
    [DllImport("/usr/lib/libSystem.B.dylib", EntryPoint = "munmap")]
    private static extern int MacUnmap(IntPtr address, nuint length);
#pragma warning restore SYSLIB1054, CA2101

    [Fact]
    public void UnixTemporaryTransferHasOnlyOwnerPermissions() {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) {
            return;
        }
        using KittyTransfer transfer = KittyTransfer.CreateTemporaryFile([1, 2, 3]);
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(transfer.Reference));
        Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(transfer.Reference));
    }

    [Theory]
    [InlineData("png")]
    [InlineData("webp")]
    public void ZeroDelayAnimationFramesRemainVisible(string format) {
        using Image<Rgba32> image = new Image<Rgba32>(1, 1, new Rgba32(255, 0, 0));
        image.Frames.AddFrame(image.Frames.RootFrame);
        foreach (ImageFrame<Rgba32> frame in image.Frames) {
            frame.Metadata.GetPngMetadata().FrameDelay = new Rational(0, 100);
            frame.Metadata.GetWebpMetadata().FrameDelay = 0;
        }
        using MemoryStream stream = new MemoryStream();
        if (format == "png") {
            image.SaveAsPng(stream);
        }
        else {
            image.SaveAsWebp(stream);
        }
        stream.Position = 0;
        string encoded = KittyImage.Encode(stream, new KittyImageOptions { Animate = true, ImageId = 42 }).Text;
        Assert.Contains("r=1,z=100", encoded);
        Assert.Contains("X=1,z=100", encoded);
        Assert.DoesNotContain("z=-1", encoded);
    }

    [Theory]
    [InlineData("png")]
    [InlineData("webp")]
    public void AnimationPreservesNonGifTimingAndLoops(string format) {
        using Image<Rgba32> image = new Image<Rgba32>(1, 1, new Rgba32(255, 0, 0));
        image.Frames.AddFrame(image.Frames.RootFrame);
        image.Metadata.GetPngMetadata().RepeatCount = 3;
        image.Metadata.GetWebpMetadata().RepeatCount = 3;
        for (int index = 0; index < 2; index++) {
            image.Frames[index].Metadata.GetPngMetadata().FrameDelay = new Rational((uint)(index + 1), 10);
            image.Frames[index].Metadata.GetWebpMetadata().FrameDelay = (uint)((index + 1) * 100);
        }
        using MemoryStream stream = new MemoryStream();
        if (format == "png") {
            image.SaveAsPng(stream);
        }
        else {
            image.SaveAsWebp(stream);
        }
        stream.Position = 0;
        string encoded = KittyImage.Encode(stream, new KittyImageOptions { Animate = true, ImageId = 42 }).Text;
        Assert.Contains("r=1,z=100", encoded);
        Assert.Contains("X=1,z=200", encoded);
        Assert.Contains("s=3,v=4", encoded);
    }
}
