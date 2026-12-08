using System.Management.Automation;
using System.Reflection;
using System.Runtime.CompilerServices;
using Sixel.Cmdlet;
using Sixel.Terminal.Models;
using Xunit;

namespace Sixel.Protocol.Tests;

public sealed class GifCmdletLifecycleTests {
    [Fact]
    public async Task PipelineStopCancelsPlaybackAndPreventsFollowingRecords() {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int played = 0;
        var cmdlet = new ShowSixelGifCmdlet {
            Gif = new SixelGif(),
            Play = (_, _, token) => {
                Interlocked.Increment(ref played);
                started.TrySetResult();
                if (!token.WaitHandle.WaitOne(5000)) throw new TimeoutException("Playback was not cancelled.");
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
        finally { Invoke(cmdlet, "StopProcessing"); }
    }

    [Fact]
    public void PipelineStoppedExceptionPropagatesFromPlayback() {
        var cmdlet = new ShowSixelGifCmdlet { Gif = new SixelGif(), Play = (_, _, _) => throw new PipelineStoppedException() };
        var error = Assert.Throws<TargetInvocationException>(() => Invoke(cmdlet, "ProcessRecord"));
        Assert.IsType<PipelineStoppedException>(error.InnerException);
    }

    [Fact]
    public void DisposingConversionReleasesItsConsoleHandlerWithoutEndProcessing() {
        WeakReference reference = CreateDisposedConversion();
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        Assert.False(reference.IsAlive);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference CreateDisposedConversion() {
        var cmdlet = new ConvertSixelGifCmdlet();
        Invoke(cmdlet, "BeginProcessing");
        var reference = new WeakReference(cmdlet);
        cmdlet.Dispose();
        cmdlet.Dispose();
        return reference;
    }

    private static void Invoke(PSCmdlet cmdlet, string method) =>
        cmdlet.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(cmdlet, null);
}
