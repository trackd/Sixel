using System.Collections.Concurrent;
using System.Net.Http;

namespace Sixel.Terminal;

/// <summary>Buffers one image body, with timeout and pipeline-stop cancellation covering headers and body.</summary>
internal sealed class ImageDownload {
    private static readonly HttpClient SharedClient = CreateClient();
    // One HTTP session (connection pool and cookies) per command, shared by every
    // invocation of that command and isolated from the other commands.
    private static readonly ConcurrentDictionary<string, HttpClient> s_sessions = new(StringComparer.Ordinal);
    private readonly object sync = new();
    private readonly HttpClient client;
    private CancellationTokenSource? active;
    private bool stopped;

    internal ImageDownload(HttpClient? client = null) {
        this.client = client ?? SharedClient;
    }

    /// <summary>A download that uses the named command's HTTP session.</summary>
    internal static ImageDownload ForSession(string session) =>
        new(s_sessions.GetOrAdd(session, static _ => CreateClient()));

    // Session clients outlive individual downloads; renew connections to refresh DNS.
    // Timeouts still come from each Read's cancellation, not the client.
    private static HttpClient CreateClient() {
#if NET472
        return new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
#else
        return new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) }) {
            Timeout = Timeout.InfiniteTimeSpan
        };
#endif
    }

    internal MemoryStream Read(Uri? uri, TimeSpan timeout) {
        using CancellationTokenSource cancellation = new CancellationTokenSource(timeout);
        lock (sync) {
            if (stopped) {
                throw new OperationCanceledException("The pipeline has stopped.");
            }
            active = cancellation;
        }
        try {
            return ReadAsync(uri, cancellation.Token).GetAwaiter().GetResult();
        }
        catch (OperationCanceledException exception) when (!IsStopped()) {
            // Only the timeout source can cancel a download that was not stopped.
            throw new TimeoutException("The download did not complete within " + timeout.ToString() + ".", exception);
        }
        finally {
            // Stop holds the same lock while cancelling, so it cannot race with CTS disposal.
            lock (sync) {
                active = null;
            }
        }
    }

    private bool IsStopped() {
        lock (sync) {
            return stopped;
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
        MemoryStream buffer = new MemoryStream();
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
