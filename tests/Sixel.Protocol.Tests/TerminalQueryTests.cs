using System.Reflection;
using Sixel.Terminal;
using Sixel.Terminal.Models;
using Sixel.Cmdlet;
using Xunit;

namespace Sixel.Protocol.Tests;

public sealed class TerminalQueryTests : IDisposable {
    private readonly Dictionary<FieldInfo, object?> saved = [];
    private readonly Func<IQueryTransport> originalFactory = Compatibility.CreateQueryTransport;
    private readonly Func<(int Width, int Height)?> originalWindowSize = Compatibility.ReadWindowSize;

    public TerminalQueryTests() {
        foreach (string name in new[] { "_cellSize", "_terminalInfo", "_terminalSupportsKitty", "_terminalSupportsSixel", "_terminalSupportsGoodImageProtocol", "_lastWindowWidth", "_lastWindowHeight", "_runtimeProbeAttempted", "_runtimeProbeCompleted", "_terminalIdentity", "_kittyFeatureReplies" }) {
            FieldInfo field = typeof(Compatibility).GetField(name, BindingFlags.Static | BindingFlags.NonPublic)!;
            saved.Add(field, field.GetValue(null));
            field.SetValue(null, null);
        }
    }

    public void Dispose() {
        Compatibility.CreateQueryTransport = originalFactory;
        Compatibility.ReadWindowSize = originalWindowSize;
        foreach (KeyValuePair<FieldInfo, object?> entry in saved) entry.Key.SetValue(null, entry.Value);
    }

    [Fact]
    public void AutomaticDiscoveryNeverOpensQueryTransport() {
        Compatibility.CreateQueryTransport = () => throw new InvalidOperationException("Automatic terminal I/O");
        Assert.NotNull(Compatibility.GetTerminalInfo());
        _ = Compatibility.TerminalSupportsKitty();
        _ = Compatibility.TerminalSupportsSixel();
        Assert.Equal(10, Compatibility.GetCellSize().PixelWidth);
        Assert.Equal(20, Compatibility.GetCellSize().PixelHeight);
        Assert.NotNull(TerminalChecker.CheckTerminal());
        Assert.NotNull(Compatibility.GetKittyCapabilities());
        // Passive fallbacks must not cache negative probe results.
        Assert.Null(Compatibility._terminalSupportsKitty);
        Assert.Null(Compatibility._terminalSupportsSixel);
    }

    [Theory]
    [InlineData("\x1b_Gi=31;OK\x1b\\\x1b[?65;1;3;4;7;9;18;21;22;29;52;314c")]
    [InlineData("")]
    public void QueryAcquiresInputModeBeforeWritingAndRestoresIt(string response) {
        var terminal = new FakeTransport(response);
        terminal.OnWrite = () => Assert.True(terminal.ModeActive);
        TerminalQuery.Read(TerminalQuery.KittyAndDeviceAttributes, terminal);
        Assert.False(terminal.ModeActive);
        Assert.Equal(1, terminal.ModeEntries);
    }

    [Fact]
    public void InputModeIsRestoredWhenWritingFails() {
        var terminal = new FakeTransport("") { OnWrite = () => throw new IOException("Write failed") };
        Assert.Empty(TerminalQuery.Read(TerminalQuery.RuntimeProbe, terminal));
        Assert.False(terminal.ModeActive);
    }

    [Fact]
    public void SuccessfulReplySurvivesInputModeRestoreFailure() {
        var terminal = new FakeTransport("\x1b[6;24;12t") { FailRestore = true };
        Assert.Equal("\x1b[6;24;12t", TerminalQuery.Read("[16t", terminal));
        Assert.False(terminal.ModeActive);
    }

    [Fact]
    public void ResizeTimeoutRetainsMetricsAndAllowsOneAttemptAtTheNextResize() {
        (int Width, int Height) window = (80, 24);
        Compatibility.ReadWindowSize = () => window;
        Compatibility.CreateQueryTransport = () => new FakeTransport("\x1b[6;24;12t\x1b[?62;4c");
        Compatibility.EnsureRuntimeProbe();
        window = (100, 30);
        Assert.Equal(12, Compatibility.GetCellSize().PixelWidth);
        var timeout = new FakeTransport("");
        Compatibility.CreateQueryTransport = () => timeout;
        Compatibility.EnsureRuntimeProbe();
        Compatibility.EnsureRuntimeProbe();
        Assert.Single(timeout.Writes);
        Assert.Equal(12, Compatibility.GetCellSize().PixelWidth);
        Assert.Equal(24, Compatibility.GetCellSize().PixelHeight);
        Assert.False(Compatibility.RequiresRuntimeProbe);
        window = (120, 40);
        Assert.True(Compatibility.RequiresRuntimeProbe);
        Compatibility.CreateQueryTransport = () => new FakeTransport("\x1b[6;28;14t\x1b[?62;4c");
        Compatibility.EnsureRuntimeProbe();
        Assert.Equal(14, Compatibility.GetCellSize().PixelWidth);
        Assert.Equal(28, Compatibility.GetCellSize().PixelHeight);
    }

    [Fact]
    public void ExplicitCellSizeSurvivesResizeAndARefreshWithoutMetrics() {
        (int Width, int Height) window = (80, 24);
        Compatibility.ReadWindowSize = () => window;
        Compatibility.SetCellSize(13, 27);
        window = (100, 30);
        Assert.Equal(13, Compatibility.GetCellSize().PixelWidth);
        Compatibility.CreateQueryTransport = () => new FakeTransport("\x1b[?62;4c");
        Compatibility.RefreshTerminalInfo();
        Assert.Equal(13, Compatibility.GetCellSize().PixelWidth);
        Assert.Equal(27, Compatibility.GetCellSize().PixelHeight);
    }

    [Fact]
    public void ContourIdentityAndKittyAcknowledgementAreRecognizedSeparately() {
        Compatibility.CreateQueryTransport = () => new FakeTransport(
            "\x1b_Gi=31;OK\x1b\\\x1bP>|contour 0.7.0-main\x1b\\\x1b[?65;1;3;4;7;9;18;21;22;29;52;314c");
        TerminalInfo info = Compatibility.RefreshTerminalInfo();
        Assert.Equal(Terminals.Contour, info.Terminal);
        Assert.Contains(ImageProtocol.KittyGraphicsProtocol, info.Protocol);
        Assert.Equal("0.7.0-main", Compatibility.GetKittyCapabilities().Version);
    }

    [Fact]
    public void ContourDaExtensionsDoNotImplyKittySupport() {
        Compatibility.CreateQueryTransport = () => new FakeTransport("\x1b[?65;1;3;4;7;9;18;21;22;29;52;314c");
        Compatibility.RefreshTerminalInfo();
        Assert.True(Compatibility._terminalSupportsSixel);
        Assert.False(Compatibility._terminalSupportsKitty);
    }

    [Fact]
    public void SizeReportNumberFourDoesNotAdvertiseSixel() {
        Compatibility.CreateQueryTransport = () => new FakeTransport("\x1b[8;4;80t\x1b[?62;1c");
        Compatibility.RefreshTerminalInfo();
        Assert.False(Compatibility._terminalSupportsSixel);
    }

    [Fact]
    public void KittyReplyMayIncludePlacementIdentifier() {
        Compatibility.CreateQueryTransport = () => new FakeTransport("\x1b_Gp=0,i=31;OK\x1b\\\x1b[?62;1c");
        Compatibility.RefreshTerminalInfo();
        Assert.True(Compatibility._terminalSupportsKitty);
    }

    [Fact]
    public void RuntimeProbeAsksFeatureQueriesWithValidPlaceholders() {
        var ids = new HashSet<uint>();
        foreach (KittyCapabilities.FeatureQuery feature in KittyCapabilities.FeatureQueries) {
            Assert.True(ids.Add(feature.Id));
            Assert.NotEqual(31u, feature.Id);
            string packet = Sixel.Protocols.KittyProtocol.Encode(feature.Control);
            Assert.Contains(packet, TerminalQuery.RuntimeProbe);
            Assert.DoesNotContain(";", packet);
            // Contour drops a whole command whose values do not parse, so each must be valid for its key.
            string[] keys = [.. feature.Control.Where(entry => !entry.StartsWith("e=", StringComparison.Ordinal))];
            _ = Sixel.Protocols.KittyProtocol.Parse(keys);
            Assert.All(keys.Skip(2), entry => Assert.NotEqual("0", entry.Substring(2)));
        }
        string placement = Sixel.Protocols.KittyProtocol.Encode(KittyCapabilities.PlacementQuery.Control);
        foreach (string key in new[] { "x", "y", "w", "h", "X", "Y", "c", "r", "C", "U", "z" })
            Assert.Contains("," + key + "=1", placement);
        Assert.Contains("e=p,P=1,Q=1,H=1,V=1", TerminalQuery.RuntimeProbe);
        Assert.Contains("e=T,f=100,t=d,o=z", TerminalQuery.RuntimeProbe);
        // DA stays the last query: it fences every reply before them.
        Assert.EndsWith("\x1b[c", TerminalQuery.RuntimeProbe);
    }

    [Fact]
    public void ContourFeatureRepliesSetCapabilitiesWithoutForce() {
        Compatibility.CreateQueryTransport = () => new FakeTransport(
            "\x1b_Gi=31;OK\x1b\\" +
            "\x1b_Gi=32,e=p,p=1,c=1,r=1,C=1,U=1,z=1;OK\x1b\\\x1b_Gi=33,e=p;OK\x1b\\" +
            "\x1b_Gi=34,e=T,o=z,f=100,s=1,v=1,U=1;OK\x1b\\\x1b_Gi=35,e=a;OK\x1b\\\x1b_Gi=36,e=f;OK\x1b\\\x1b_Gi=37,e=c;OK\x1b\\" +
            "\x1bP>|contour 0.7.0-main\x1b\\\x1b[?65;1;3;4;7;9;18;21;22;29;52;314c");
        Compatibility.RefreshTerminalInfo();
        Assert.True(Compatibility._terminalSupportsKitty);
        KittyCapabilities capabilities = Compatibility.GetKittyCapabilities();
        Assert.Equal(Terminals.Contour, capabilities.Terminal);
        Assert.Equal(CapabilitySupport.Supported, capabilities.UnicodePlaceholders);
        Assert.Equal(CapabilitySupport.Unsupported, capabilities.SourceRectangle);
        Assert.Equal(CapabilitySupport.Unsupported, capabilities.RelativePlacements);
        Assert.Equal(CapabilitySupport.Supported, capabilities.Animation);
        Assert.Equal(CapabilitySupport.Supported, capabilities.FrameComposition);
        capabilities.Validate(["a=T", "U=1"], false, true, false);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\x1b_Gi=32;ENODATA:no data\x1b\\\x1b_Gi=33;EINVAL\x1b\\\x1b_Gi=35;OK\x1b\\")]
    [InlineData("\x1b_Gi=32,e=T,U=1;OK\x1b\\\x1b_Gi=99,e=p,U=1;OK\x1b\\")]
    public void RepliesWithoutFeatureEvidenceChangeNothing(string features) {
        const string identity = "\x1bP>|kitty(0.31.0)\x1b\\\x1b[?62;4c";
        Compatibility.CreateQueryTransport = () => new FakeTransport("\x1b_Gi=31;OK\x1b\\" + identity);
        Compatibility.RefreshTerminalInfo();
        KittyCapabilities expected = Compatibility.GetKittyCapabilities();

        Compatibility.CreateQueryTransport = () => new FakeTransport("\x1b_Gi=31;OK\x1b\\" + features + identity);
        Compatibility.RefreshTerminalInfo();
        Assert.True(Compatibility._terminalSupportsKitty);
        KittyCapabilities actual = Compatibility.GetKittyCapabilities();
        foreach (var property in typeof(KittyCapabilities).GetProperties())
            Assert.Equal(property.GetValue(expected), property.GetValue(actual));
    }

    [Fact]
    public void FeatureQueryErrorsDoNotDecideBasicSupport() {
        Compatibility.CreateQueryTransport = () => new FakeTransport("\x1b_Gi=32;EINVAL\x1b\\\x1b_Gi=31;OK\x1b\\\x1b_Gi=33;EINVAL\x1b\\\x1b[?62;4c");
        Compatibility.RefreshTerminalInfo();
        Assert.True(Compatibility._terminalSupportsKitty);
    }

    [Fact]
    public void ExplicitRefreshUpdatesCapabilitiesAndMetrics() {
        var transports = new Queue<FakeTransport>([
            new("\x1b_Gi=31;OK\x1b\\\x1bP>|kitty(0.31.0)\x1b\\\x1b[6;18;9t\x1b[?62;4c")
        ]);
        Compatibility.CreateQueryTransport = transports.Dequeue;
        TerminalInfo info = Compatibility.RefreshTerminalInfo();
        Assert.Contains(ImageProtocol.KittyGraphicsProtocol, info.Protocol);
        Assert.Contains(ImageProtocol.Sixel, info.Protocol);
        Assert.Equal(9, Compatibility.GetCellSize().PixelWidth);
        Assert.Equal(18, Compatibility.GetCellSize().PixelHeight);
        Assert.Empty(transports);
        Assert.Equal(CapabilitySupport.Supported, Compatibility.GetKittyCapabilities().UnicodePlaceholders);
        Assert.Equal("0.31.0", Compatibility.GetKittyCapabilities().Version);
    }

    [Fact]
    public void ExplicitMetricsNeedNoQueriesAndSurviveFailedRefresh() {
        Compatibility.SetCellSize(8, 16);
        Compatibility.CreateQueryTransport = () => new FakeTransport("") { IsRedirected = true };
        Compatibility.RefreshTerminalInfo();
        Assert.Equal(8, Compatibility.GetCellSize().PixelWidth);
        Assert.Equal(16, Compatibility.GetCellSize().PixelHeight);
        Assert.Throws<ArgumentOutOfRangeException>(() => Compatibility.SetCellSize(0, 16));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RedirectedOrPendingInputPreventsQuery(bool redirected) {
        var terminal = new FakeTransport("") { IsRedirected = redirected };
        if (!redirected) terminal.Enqueue("user input", 0);
        Assert.Empty(TerminalQuery.Read("[c", terminal));
        Assert.Empty(terminal.Writes);
        Assert.Equal(0, terminal.Reads);
        if (!redirected) Assert.Equal("user input", terminal.Remaining);
    }

    [Fact]
    public void KittyQueryConsumesDelayedDaButLeavesSubsequentKeys() {
        const string kitty = "\x1b_Gi=31;OK\x1b\\";
        const string da = "\x1b[?62;4c";
        var terminal = new FakeTransport(kitty);
        terminal.OnWrite = () => {
            terminal.Enqueue(da, 100);
            terminal.Enqueue("next command", 100);
        };
        Assert.Equal(kitty + da, TerminalQuery.Read(TerminalQuery.KittyAndDeviceAttributes, terminal));
        Assert.Equal(100, terminal.ElapsedMilliseconds);
        Assert.Equal("next command", terminal.Remaining);
        Assert.Single(terminal.Writes);
    }

    [Theory]
    [InlineData("\x1b[?62;4c")]
    [InlineData("\x1b_Gi=31;EINVAL\x1b\\\x1b[?62;4c")]
    public void UnsupportedKittyStillConsumesDaFence(string response) {
        var terminal = new FakeTransport(response);
        Assert.Equal(response, TerminalQuery.Read(TerminalQuery.KittyAndDeviceAttributes, terminal));
        Assert.Empty(terminal.Remaining);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\x1b[?62;")]
    [InlineData("\x1b_Gi=31;OK\x1b\\")]
    public void TimeoutDoesNotRetryOrReturnPartialResponse(string partial) {
        var terminal = new FakeTransport(partial);
        Assert.Empty(TerminalQuery.Read(TerminalQuery.KittyAndDeviceAttributes, terminal));
        Assert.Single(terminal.Writes);
        Assert.Equal(TerminalQuery.TimeoutMilliseconds, terminal.ElapsedMilliseconds);
    }

    [Fact]
    public void MetricsQueryMatchesReportTypeAndStopsAtItsTerminator() {
        var terminal = new FakeTransport("\x1b[?62;4c\x1b[4;800;1200t\x1b[6;20;10tinput");
        Assert.Equal("\x1b[6;20;10t", TerminalQuery.Read("[16t", terminal));
        Assert.Equal("input", terminal.Remaining);
    }

    private sealed class FakeTransport(string response) : IQueryTransport, IQueryInputMode, IDisposable {
        private readonly Queue<(char Character, long At)> input = new();
        internal List<string> Writes { get; } = [];
        internal int Reads { get; private set; }
        internal Action? OnWrite { get; set; }
        internal bool ModeActive { get; private set; }
        internal int ModeEntries { get; private set; }
        public IDisposable EnterQueryMode() { ModeEntries++; ModeActive = true; return this; }
        internal bool FailRestore { get; init; }
        public void Dispose() {
            ModeActive = false;
            if (FailRestore) throw new IOException("Restore failed");
        }
        internal string Remaining => new([.. input.Select(item => item.Character)]);
        public bool IsRedirected { get; init; }
        public bool KeyAvailable => input.Count > 0 && input.Peek().At <= ElapsedMilliseconds;
        public long ElapsedMilliseconds { get; private set; }
        internal void Enqueue(string text, long at) {
            foreach (char value in text) input.Enqueue((value, at));
        }
        public char Read() { Reads++; return input.Dequeue().Character; }
        public void Write(string text) { Writes.Add(text); Enqueue(response, 0); OnWrite?.Invoke(); }
        public void Wait() => ElapsedMilliseconds++;
    }

    [Fact]
    public void LazyProbeRunsOnceAndExplicitRefreshCanRepeatIt() {
        int opened = 0;
        Compatibility.CreateQueryTransport = () => {
            opened++;
            return new FakeTransport("\x1b_Gi=31;OK\x1b\\\x1b[6;24;12t\x1b[?62;4c");
        };
        Compatibility.EnsureRuntimeProbe();
        Compatibility.EnsureRuntimeProbe();
        Assert.Equal(1, opened);
        Assert.True(Compatibility.RuntimeProbeAttempted);
        Assert.Equal(12, Compatibility.GetCellSize().PixelWidth);
        Compatibility.RefreshTerminalInfo();
        Assert.Equal(2, opened);
    }

    [Fact]
    public void SkippedLazyProbeDoesNotPreventALaterEligibleAttempt() {
        var pending = new FakeTransport("");
        pending.Enqueue("typed ahead", 0);
        Compatibility.CreateQueryTransport = () => pending;
        Compatibility.EnsureRuntimeProbe();
        Assert.False(Compatibility.RuntimeProbeAttempted);
        Assert.Empty(pending.Writes);
        Assert.Equal("typed ahead", pending.Remaining);
        Compatibility.CreateQueryTransport = () => new FakeTransport("\x1b[?62;4c");
        Compatibility.EnsureRuntimeProbe();
        Assert.True(Compatibility.RuntimeProbeAttempted);
    }

    [Fact]
    public void SlowResponseWithinExtendedBudgetIsAccepted() {
        var terminal = new FakeTransport("");
        terminal.OnWrite = () => terminal.Enqueue("\x1b[?62;4c", 750);
        Assert.Equal("\x1b[?62;4c", TerminalQuery.Read(TerminalQuery.RuntimeProbe, terminal));
        Assert.Equal(750, terminal.ElapsedMilliseconds);
    }

    [Fact]
    public void TimedOutBatchIsNotRetriedAutomaticallyOrTreatedAsNegative() {
        var terminal = new FakeTransport("\x1b_Gi=31;OK\x1b\\");
        Compatibility.CreateQueryTransport = () => terminal;
        Compatibility.EnsureRuntimeProbe();
        Compatibility.EnsureRuntimeProbe();
        Assert.Single(terminal.Writes);
        Assert.Equal(TerminalQuery.TimeoutMilliseconds, terminal.ElapsedMilliseconds);
        Assert.Null(Compatibility._terminalSupportsKitty);
        Assert.Null(Compatibility._terminalSupportsSixel);
    }

    [Fact]
    public void BatchConsumesAllReportsThroughDaFenceAndLeavesFollowingInput() {
        const string reports = "\x1b_Gi=31;OK\x1b\\\x1bP>|WezTerm 20250320-1\x1b\\\x1b[6;20;10t\x1b[4;800;1200t\x1b[8;40;120t";
        var terminal = new FakeTransport(reports);
        terminal.OnWrite = () => terminal.Enqueue("\x1b[?62;4cnext command", 100);
        Assert.Equal(reports + "\x1b[?62;4c", TerminalQuery.Read(TerminalQuery.RuntimeProbe, terminal));
        Assert.Equal("next command", terminal.Remaining);
        Assert.Single(terminal.Writes);
    }

    [Fact]
    public void BatchCanDeriveCellMetricsFromWindowReports() {
        Compatibility.CreateQueryTransport = () => new FakeTransport("\x1b[4;800;1200t\x1b[8;40;120t\x1b[?62;4c");
        Compatibility.EnsureRuntimeProbe();
        Assert.Equal(10, Compatibility.GetCellSize().PixelWidth);
        Assert.Equal(20, Compatibility.GetCellSize().PixelHeight);
        Assert.False(Compatibility._terminalSupportsKitty);
    }

    [Fact]
    public void NegativeProbeOverridesInferredProtocolButKeepsFallback() {
        Compatibility._terminalIdentity = "kitty(0.31.0)";
        Compatibility._terminalSupportsKitty = false;
        Assert.DoesNotContain(ImageProtocol.KittyGraphicsProtocol, TerminalChecker.CheckTerminal().Protocol);
        Assert.Contains(ImageProtocol.Blocks, TerminalChecker.CheckTerminal().Protocol);
    }

    [Fact]
    public void CellReportTakesPrecedenceOverWindowEstimate() {
        Compatibility.CreateQueryTransport = () => new FakeTransport("\x1b[6;24;12t\x1b[4;800;1200t\x1b[8;40;120t\x1b[?62;4c");
        Compatibility.EnsureRuntimeProbe();
        Assert.Equal(12, Compatibility.GetCellSize().PixelWidth);
        Assert.Equal(24, Compatibility.GetCellSize().PixelHeight);
    }

    [Theory]
    [InlineData("\x1b[?65;1;3;4;90c", true)]
    [InlineData("\x1b[?64;90;4c", true)]
    [InlineData("\x1b[?65;1;4;190c", false)]
    [InlineData("\x1b[?90;1c", false)]
    [InlineData("\x1b[?62;1c", false)]
    public void DeviceAttributesAnnounceGoodImageProtocolWithCode90(string da1, bool supported) {
        Compatibility.CreateQueryTransport = () => new FakeTransport(da1);
        TerminalInfo info = Compatibility.RefreshTerminalInfo();
        Assert.Equal(supported, Compatibility.TerminalSupportsGoodImageProtocol());
        Assert.DoesNotContain(ImageProtocol.GoodImageProtocol, info.Protocol);
    }

    [Fact]
    public void SupportIsNeverGuessedWithoutAProbe() {
        Compatibility.CreateQueryTransport = () => throw new InvalidOperationException("Automatic terminal I/O");
        Assert.False(Compatibility.TerminalSupportsGoodImageProtocol());
        Assert.Null(Compatibility._terminalSupportsGoodImageProtocol);
    }

    [Fact]
    public void AutoNeverSelectsGoodImageProtocol() {
        Compatibility.CreateQueryTransport = () => new FakeTransport("\x1b[?65;1;90c");
        Compatibility.RefreshTerminalInfo();
        Assert.True(Compatibility.TerminalSupportsGoodImageProtocol());
        (ImageSize _, string data) = ConvertTo.ConsoleImage(ImageProtocol.Auto, Png(31, 21), 256);
        Assert.DoesNotContain("\x1bP!g", data, StringComparison.Ordinal);
    }

    [Fact]
    public void ConvertToRequiresAnnouncementOrForce() {
        var error = Assert.Throws<InvalidOperationException>(() =>
            ConvertTo.ConsoleImage(ImageProtocol.GoodImageProtocol, Png(31, 21), 256));
        Assert.Contains("DA1 90", error.Message, StringComparison.Ordinal);
    }

    private static MemoryStream Png(int width, int height) {
        using var image = new SixLabors.ImageSharp.Image<SixLabors.ImageSharp.PixelFormats.Rgba32>(width, height);
        var stream = new MemoryStream();
        SixLabors.ImageSharp.ImageExtensions.SaveAsPng(image, stream);
        stream.Position = 0;
        return stream;
    }

    [Theory]
    [InlineData("ConsoleHost", "TabExpansion2", false)]
    [InlineData("ConsoleHost", "prompt", false)]
    [InlineData("ConsoleHost", "PSConsoleHostReadLine", false)]
    [InlineData("ServerRemoteHost", "ConvertTo-Kitty", false)]
    [InlineData("ConsoleHost", "ConvertTo-Kitty", true)]
    public void OnlyOrdinaryConsoleExecutionIsEligible(string host, string caller, bool expected) =>
        Assert.Equal(expected, TerminalExecution.CanProbe(host, [caller]));
}
