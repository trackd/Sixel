using System.Management.Automation;
using System.Reflection;
using System.Runtime.CompilerServices;
using Sixel.Cmdlet;
using Sixel.Terminal;
using Sixel.Terminal.Models;
using Xunit;

namespace Sixel.Protocol.Tests;

public sealed class GifCmdletLifecycleTests {
    [Fact]
    public void ConsoleCancellationStopsConversionAndItsDownloader() {
        using ConvertSixelGifCmdlet cmdlet = new();
        cmdlet.GetType().GetMethod("OnCancelKeyPress", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(cmdlet, [null, null]);
        ImageDownload download = (ImageDownload)typeof(ImageInputCmdletBase)
            .GetField("download", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(cmdlet)!;
        // A null URI would fail immediately if cancellation were not wired to the downloader.
        Assert.Throws<OperationCanceledException>(() => download.Read(null, Timeout.InfiniteTimeSpan));
        // No terminal probing, conversion or output after cancellation.
        Invoke(cmdlet, "ProcessImageRecord");
    }

    [Fact]
    public async Task PipelineStopCancelsPlaybackAndPreventsFollowingRecords() {
        TaskCompletionSource started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int played = 0;
        ShowSixelGifCmdlet cmdlet = new ShowSixelGifCmdlet {
            Gif = new SixelGif(),
            Play = (_, _, token) => {
                _ = Interlocked.Increment(ref played);
                _ = started.TrySetResult();
                if (!token.WaitHandle.WaitOne(5000)) {
                    throw new TimeoutException("Playback was not cancelled.");
                }
            }
        };
        Task playing = Task.Run(() => Invoke(cmdlet, "ProcessRecord"), TestContext.Current.CancellationToken);
        try {
            await started.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            Invoke(cmdlet, "StopProcessing");
            await playing.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            Invoke(cmdlet, "ProcessRecord");
            Assert.Equal(1, played);
        }
        finally {
            Invoke(cmdlet, "StopProcessing");
        }
    }

    [Fact]
    public void PipelineStoppedExceptionPropagatesFromPlayback() {
        ShowSixelGifCmdlet cmdlet = new ShowSixelGifCmdlet { Gif = new SixelGif(), Play = (_, _, _) => throw new PipelineStoppedException() };
        TargetInvocationException error = Assert.Throws<TargetInvocationException>(() => Invoke(cmdlet, "ProcessRecord"));
        _ = Assert.IsType<PipelineStoppedException>(error.InnerException);
    }

    [Fact]
    public void DisposingConversionReleasesItsConsoleHandlerWithoutEndProcessing() {
        WeakReference reference = CreateDisposedConversion();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.False(reference.IsAlive);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference CreateDisposedConversion() {
        ConvertSixelGifCmdlet cmdlet = new ConvertSixelGifCmdlet();
        Invoke(cmdlet, "BeginProcessing");
        WeakReference reference = new WeakReference(cmdlet);
        cmdlet.Dispose();
        cmdlet.Dispose();
        return reference;
    }

    private static void Invoke(PSCmdlet cmdlet, string method) =>
        cmdlet.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(cmdlet, null);
}
