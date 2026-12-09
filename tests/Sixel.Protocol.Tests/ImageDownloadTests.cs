using System.Net;
using System.Net.Http;
using Sixel.Terminal;
using Xunit;

namespace Sixel.Protocol.Tests;

public sealed class ImageDownloadTests {
    private static readonly Uri Address = new("https://example.invalid/image.png");

    [Fact]
    public void DownloadReturnsExactBodyAtStartAndDisposesResponse() {
        using MemoryStream body = new MemoryStream([1, 2, 3, 4, 5]);
        using HttpClient client = Client((_, _) => Task.FromResult(Response(body)));
        ImageDownload download = new ImageDownload(client);

        using MemoryStream result = download.Read(Address, TimeSpan.FromSeconds(5));

        Assert.Equal(new byte[] { 1, 2, 3, 4, 5 }, result.ToArray());
        Assert.Equal(0, result.Position);
        Assert.True(result.TryGetBuffer(out _));
        Assert.False(body.CanRead);
    }

    [Fact]
    public void HttpFailureDisposesResponseAndDoesNotReturnBody() {
        using MemoryStream body = new MemoryStream([1, 2, 3]);
        using HttpClient client = Client((_, _) => Task.FromResult(Response(body, HttpStatusCode.NotFound)));
        ImageDownload download = new ImageDownload(client);

        Assert.Throws<HttpRequestException>(() => download.Read(Address, TimeSpan.FromSeconds(5)));
        Assert.False(body.CanRead);
    }

    [Fact]
    public void BodyReadFailureDisposesResponseAndPreservesOriginalError() {
        using FailingStream body = new FailingStream();
        using HttpClient client = Client((_, _) => Task.FromResult(Response(body)));
        ImageDownload download = new ImageDownload(client);

        IOException error = Assert.Throws<IOException>(() => download.Read(Address, TimeSpan.FromSeconds(5)));

        Assert.Equal("Body read failed", error.Message);
        Assert.False(body.CanRead);
    }

    [Fact]
    public async Task StopCancelsPendingHeadersAndFutureRecords() {
        TaskCompletionSource started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using HttpClient client = Client(async (_, token) => {
            started.SetResult();
            await Task.Delay(Timeout.Infinite, token);
            throw new InvalidOperationException("Cancelled request resumed.");
        });
        ImageDownload download = new ImageDownload(client);
        Task<MemoryStream> pending = Task.Run(() => download.Read(Address, Timeout.InfiniteTimeSpan));
        try {
            await started.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            download.Stop();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
            Assert.Throws<OperationCanceledException>(() => download.Read(Address, TimeSpan.FromSeconds(5)));
        }
        finally {
            download.Stop();
        }
    }

    [Fact]
    public async Task StopCancelsBodyReadAfterHeadersAndDisposesResponse() {
        using WaitingStream body = new WaitingStream();
        using HttpClient client = Client((_, _) => Task.FromResult(Response(body)));
        ImageDownload download = new ImageDownload(client);
        Task<MemoryStream> pending = Task.Run(() => download.Read(Address, Timeout.InfiniteTimeSpan));
        try {
            await body.Started.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            download.Stop();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
            Assert.True(body.Disposed);
        }
        finally {
            download.Stop();
        }
    }

    [Fact]
    public async Task TimeoutCoversBodyReadAfterHeaders() {
        using WaitingStream body = new WaitingStream();
        using HttpClient client = Client((_, _) => Task.FromResult(Response(body)));
        ImageDownload download = new ImageDownload(client);
        Task<MemoryStream> pending = Task.Run(() => download.Read(Address, TimeSpan.FromSeconds(1)));
        try {
            await body.Started.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            await Assert.ThrowsAsync<TimeoutException>(() => pending.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
            Assert.True(body.Disposed);
        }
        finally {
            download.Stop();
        }
    }

    [Fact]
    public void FailedRecordDoesNotPreventFollowingDownload() {
        int requests = 0;
        using HttpClient client = Client((_, _) => Task.FromResult(++requests == 1
            ? Response(new MemoryStream(), HttpStatusCode.InternalServerError)
            : Response(new MemoryStream([4, 5, 6]))));
        ImageDownload download = new ImageDownload(client);
        Assert.Throws<HttpRequestException>(() => download.Read(Address, TimeSpan.FromSeconds(5)));
        using MemoryStream next = download.Read(Address, TimeSpan.FromSeconds(5));
        Assert.Equal(new byte[] { 4, 5, 6 }, next.ToArray());
    }

    private static HttpResponseMessage Response(Stream body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StreamContent(body) };

    private static HttpClient Client(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) =>
        new(new Handler(send)) { Timeout = Timeout.InfiniteTimeSpan };

    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => send(request, cancellationToken);
    }

    private sealed class FailingStream : MemoryStream {
        public override Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken) =>
            Task.FromException(new IOException("Body read failed"));
    }

    private sealed class WaitingStream : Stream {
        internal TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal bool Disposed { get; private set; }
        public override bool CanRead => !Disposed;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) {
            return await ReadAsync(buffer.AsMemory(offset, count), cancellationToken);
        }
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) {
            Started.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) {
            Disposed = true;
            base.Dispose(disposing);
        }
    }
}
