using System.Net.Http;

namespace Sixel.Terminal;

/// <summary>Buffers one image body, with timeout and pipeline-stop cancellation covering headers and body.</summary>
internal sealed class ImageDownload {
    private static readonly HttpClient SharedClient = new() { Timeout = Timeout.InfiniteTimeSpan };
    private readonly object sync = new();
    private readonly HttpClient client;
    private CancellationTokenSource? active;
    private bool stopped;

    internal ImageDownload(HttpClient? client = null) {
        this.client = client ?? SharedClient;
    }

    internal MemoryStream Read(Uri? uri, TimeSpan timeout) {
        using var cancellation = new CancellationTokenSource(timeout);
        lock (sync) {
            if (stopped) throw new OperationCanceledException("The pipeline has stopped.");
            active = cancellation;
        }
        try {
            return ReadAsync(uri, cancellation.Token).GetAwaiter().GetResult();
        }
        finally {
            // Stop holds the same lock while cancelling, so it cannot race with CTS disposal.
            lock (sync) { active = null; }
        }
    }

    internal void Stop() {
        lock (sync) {
            stopped = true;
            active?.Cancel();
        }
    }

    private async Task<MemoryStream> ReadAsync(Uri? uri, CancellationToken cancellationToken) {
        using HttpResponseMessage response = await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
#if NET472
        // Framework's HTTP response stream can ignore cancellation once a read is pending.
        // Abort that read by closing the response when timeout or StopProcessing fires.
        using CancellationTokenRegistration abort = cancellationToken.Register(response.Dispose);
        using Stream source = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
#else
        using Stream source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
#endif
        var buffer = new MemoryStream();
        try {
            await source.CopyToAsync(buffer, 81920, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            buffer.Position = 0;
            return buffer;
        }
        catch (Exception) when (cancellationToken.IsCancellationRequested) {
            buffer.Dispose();
            throw new OperationCanceledException(cancellationToken);
        }
        catch {
            buffer.Dispose();
            throw;
        }
    }
}
