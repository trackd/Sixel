using System.Reflection;
using Sixel.Cmdlet;
using Sixel.Terminal;
using Sixel.Terminal.Models;
using SixLabors.ImageSharp.PixelFormats;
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
        foreach (KeyValuePair<FieldInfo, object?> entry in saved) {
            entry.Key.SetValue(null, entry.Value);
        }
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
    [InlineData("TERM_PROGRAM", "contour", Terminals.Contour, ImageProtocol.Sixel)]
    [InlineData("TERMINAL_NAME", "contour", Terminals.Contour, ImageProtocol.Sixel)]
    [InlineData("TERM_PROGRAM", "RIO", Terminals.Rio, ImageProtocol.Sixel)]
    [InlineData("TERM", "foot", Terminals.Foot, ImageProtocol.Sixel)]
    [InlineData("TERM", "foot-extra", Terminals.Foot, ImageProtocol.Sixel)]
    [InlineData("KONSOLE_VERSION", "260801", Terminals.Konsole, ImageProtocol.Sixel)]
    [InlineData("VTE_VERSION", "8200", Terminals.Vte, ImageProtocol.Blocks)]
    [InlineData("TERM_PROGRAM", "Apple_Terminal", Terminals.AppleTerminal, ImageProtocol.Blocks)]
    [InlineData("TERM_PROGRAM", "Hyper", Terminals.Hyper, ImageProtocol.Blocks)]
    [InlineData("TERM_PROGRAM", "Tabby", Terminals.Tabby, ImageProtocol.Blocks)]
    [InlineData("TERM_PROGRAM", "WarpTerminal", Terminals.Warp, ImageProtocol.Blocks)]
    [InlineData("TERM", "terminology", Terminals.Terminology, ImageProtocol.Blocks)]
    [InlineData("TERM", "rxvt-unicode-256color", Terminals.Rxvt, ImageProtocol.Blocks)]
    [InlineData("TERM", "xterm-kitty", Terminals.Kitty, ImageProtocol.KittyGraphicsProtocol)]
    [InlineData("TERM", "xterm-ghostty", Terminals.Ghostty, ImageProtocol.KittyGraphicsProtocol)]
    [InlineData("WEZTERM_PANE", "0", Terminals.WezTerm, ImageProtocol.InlineImageProtocol)]
    [InlineData("WEZTERM_PANE", "0", Terminals.WezTerm, ImageProtocol.KittyGraphicsProtocol)]
    [InlineData("TERM_PROGRAM", "iTerm.app", Terminals.Iterm2, ImageProtocol.KittyGraphicsProtocol)]
    [InlineData("TERM_PROGRAM", "mintty", Terminals.Mintty, ImageProtocol.Sixel)]
    [InlineData("TERM_PROGRAM", "mintty", Terminals.Mintty, ImageProtocol.InlineImageProtocol)]
    [InlineData("ALACRITTY_WINDOW_ID", "123", Terminals.Alacritty, ImageProtocol.Blocks)]
    public void EnvironmentFallbackRecognizesTerminalIdentity(string key, string value, Terminals expected, ImageProtocol protocol) {
        Compatibility.CreateQueryTransport = () => throw new InvalidOperationException("Passive detection must not query");
        TerminalInfo detected = TerminalChecker.CheckTerminal(new Dictionary<string, string> { [key] = value });
        Assert.Equal(expected, detected.Terminal);
        Assert.Contains(protocol, detected.Protocol);
        Assert.DoesNotContain(ImageProtocol.GoodImageProtocol, detected.Protocol);
    }
    [Theory]
    [InlineData("0.8.0.9335")]
    [InlineData("0.9.0-contour-rebuild-remote-master-039b6a-98f3d60eb")]
    public void ContourSessionVariablesDoNotRequireProfileMarker(string version) {
        TerminalInfo detected = TerminalChecker.CheckTerminal(new Dictionary<string, string> {
            ["TERM_PROGRAM"] = "contour",
            ["TERM_PROGRAM_VERSION"] = version,
            ["TERMINAL_NAME"] = "contour",
            ["TERMINAL_VERSION_STRING"] = version,
            ["COLORTERM"] = "truecolor"
        });
        Assert.Equal(Terminals.Contour, detected.Terminal);
        Assert.Equal([ImageProtocol.KittyGraphicsProtocol, ImageProtocol.Sixel], detected.Protocol);
    }
    [Theory]
    [InlineData("CONTOUR_PROFILE", "main")]
    [InlineData("VSCODE_GIT_ASKPASS_MAIN", "vscode/git/askpass.js")]
    [InlineData("ALACRITTY_LOG", "alacritty.log")]
    [InlineData("WT_SESSION", "")]
    [InlineData("TERM_PROGRAM", "0")]
    [InlineData("TERM_PROGRAM", "999")]
    [InlineData("TERM", "xterm-256color")]
    [InlineData("UNRELATED_SETTING", "kitty")]
    public void WeakOrUnrecognizedHintsDoNotInventTerminalCapabilities(string key, string value) {
        TerminalInfo detected = TerminalChecker.CheckTerminal(new Dictionary<string, string> { [key] = value });
        Assert.Equal(Terminals.unknown, detected.Terminal);
        Assert.Equal([ImageProtocol.Blocks], detected.Protocol);
    }
    [Fact]
    public void TerminalNameSurvivesUnrecognizedProgramAndOverridesInheritedMarkers() {
        TerminalInfo detected = TerminalChecker.CheckTerminal(new Dictionary<string, string> {
            ["TERM_PROGRAM"] = "unrecognized",
            ["TERMINAL_NAME"] = "contour",
            ["WT_SESSION"] = "outer-session"
        });
        Assert.Equal(Terminals.Contour, detected.Terminal);
    }
    [Theory]
    [InlineData("ALACRITTY_WINDOW_ID", "1", Terminals.Alacritty)]
    [InlineData("WEZTERM_PANE", "0", Terminals.WezTerm)]
    [InlineData("KONSOLE_VERSION", "260801", Terminals.Konsole)]
    public void InheritedWindowsTerminalSessionLosesToTerminalMarkers(string key, string value, Terminals expected) {
        TerminalInfo detected = TerminalChecker.CheckTerminal(new Dictionary<string, string> {
            ["WT_SESSION"] = "outer-session",
            [key] = value
        });
        Assert.Equal(expected, detected.Terminal);
    }
    [Theory]
    [InlineData("TERM_PROGRAM", "rex")]
    [InlineData("TERM", "xterm-rex")]
    public void RexHasGhosttySupport(string key, string value) {
        TerminalInfo detected = TerminalChecker.CheckTerminal(new Dictionary<string, string> { [key] = value });
        Assert.Equal(Terminals.Rex, detected.Terminal);
        Assert.Equal([ImageProtocol.KittyGraphicsProtocol], detected.Protocol);
        Assert.Equal(CapabilitySupport.Supported, KittyCapabilities.Detect(Terminals.Rex, "0.1.0-preview.25", null).DirectTransmission);
    }
    [Fact]
    public void RexIdentityFromXtVersion() {
        Compatibility.CreateQueryTransport = () => new FakeTransport("\x1bP>|rex 0.1.0-preview.25\x1b\\\x1b_Gi=31;OK\x1b\\\x1b[?62;22c");
        Compatibility.EnsureRuntimeProbe();
        Assert.Equal(Terminals.Rex, TerminalChecker.CheckTerminal(new Dictionary<string, string>()).Terminal);
    }
    [Fact]
    public void ZellijIgnoresInheritedHintsAndTrustsOnlyTheProbe() {
        Dictionary<string, string> pane = new() {
            ["ZELLIJ"] = "0",
            ["TERM_PROGRAM"] = "WezTerm",
            ["WEZTERM_PANE"] = "0",
            ["WT_SESSION"] = "outer"
        };
        TerminalInfo before = TerminalChecker.CheckTerminal(pane);
        Assert.Equal(Terminals.Zellij, before.Terminal);
        Assert.Equal([ImageProtocol.Blocks], before.Protocol);
        // Zellij forwards Kitty and advertises Sixel when its window supports them; a passed-on
        // host identity does not bring back protocols such as OSC 1337.
        Compatibility.CreateQueryTransport = () => new FakeTransport("\x1bP>|WezTerm 20251111\x1b\\\x1b_Gi=31;OK\x1b\\\x1b[?62;4c");
        Compatibility.EnsureRuntimeProbe();
        TerminalInfo after = TerminalChecker.CheckTerminal(pane);
        Assert.Equal(Terminals.Zellij, after.Terminal);
        Assert.Contains(ImageProtocol.Sixel, after.Protocol);
        Assert.Contains(ImageProtocol.KittyGraphicsProtocol, after.Protocol);
        Assert.DoesNotContain(ImageProtocol.InlineImageProtocol, after.Protocol);
    }
    [Fact]
    public void VsCodeWithoutSixelInDaHasNoInlineImagesEither() {
        Dictionary<string, string> vscode = new() { ["TERM_PROGRAM"] = "vscode", ["TERM_PROGRAM_VERSION"] = "1.107.0" };
        Assert.Contains(ImageProtocol.InlineImageProtocol, TerminalChecker.CheckTerminal(vscode).Protocol);
        Compatibility.CreateQueryTransport = () => new FakeTransport("\x1b[?62;22c");
        Compatibility.EnsureRuntimeProbe();
        Assert.Equal([ImageProtocol.Blocks], TerminalChecker.CheckTerminal(vscode).Protocol);
    }
    [Fact]
    public void ProbeConfirmedKittyOutranksSixel() {
        ImageProtocol both = ImageProtocol.Sixel | ImageProtocol.KittyGraphicsProtocol;
        Assert.Equal(ImageProtocol.KittyGraphicsProtocol, ImageProtocolHelper.GetBestSupported(both, kittyConfirmed: true));
        Assert.Equal(ImageProtocol.Sixel, ImageProtocolHelper.GetBestSupported(both, kittyConfirmed: false));
        Assert.Equal(ImageProtocol.Sixel, ImageProtocolHelper.GetBestSupported(ImageProtocol.Sixel, kittyConfirmed: true));
    }
    [Theory]
    [InlineData("foot(1.21.0)", Terminals.Foot)]
    [InlineData("Konsole 26.08.1", Terminals.Konsole)]
    [InlineData("rio(0.3.0)", Terminals.Rio)]
    [InlineData("contour(0.9.0)", Terminals.Contour)]
    public void VtIdentityAndCapabilitiesOverrideEnvironmentFallback(string identity, Terminals expected) {
        Compatibility.CreateQueryTransport = () => new FakeTransport(
            "\x1bP>|" + identity + "\x1b\\\x1b_Gi=31;OK\x1b\\\x1b[?62;1c");
        Compatibility.EnsureRuntimeProbe();
        TerminalInfo detected = TerminalChecker.CheckTerminal(new Dictionary<string, string> { ["TERM_PROGRAM"] = "contour" });
        Assert.Equal(expected, detected.Terminal);
        Assert.DoesNotContain(ImageProtocol.Sixel, detected.Protocol);
        Assert.Contains(ImageProtocol.KittyGraphicsProtocol, detected.Protocol);
    }
    [Theory]
    [InlineData("WarpTerminal")]
    [InlineData("Konsole")]
    [InlineData("Vte")]
    [InlineData("unrecognized")]
    public void PositiveVtCapabilityEnablesImagesDespiteConservativeEnvironment(string program) {
        Compatibility.CreateQueryTransport = () => new FakeTransport("\x1b[?62;4c");
        Compatibility.EnsureRuntimeProbe();
        TerminalInfo detected = TerminalChecker.CheckTerminal(new Dictionary<string, string> { ["TERM_PROGRAM"] = program });
        Assert.Contains(ImageProtocol.Sixel, detected.Protocol);
        Assert.DoesNotContain(ImageProtocol.KittyGraphicsProtocol, detected.Protocol);
    }
    [Theory]
    [InlineData("\x1b_Gi=31;OK\x1b\\\x1b[?65;1;3;4;7;9;18;21;22;29;52;314c")]
    [InlineData("")]
    public void QueryAcquiresInputModeBeforeWritingAndRestoresIt(string response) {
        FakeTransport terminal = new FakeTransport(response);
        terminal.OnWrite = () => Assert.True(terminal.ModeActive);
        TerminalQuery.Read(TerminalQuery.KittyAndDeviceAttributes, terminal);
        Assert.False(terminal.ModeActive);
        Assert.Equal(1, terminal.ModeEntries);
    }

    [Fact]
    public void InputModeIsRestoredWhenWritingFails() {
        FakeTransport terminal = new FakeTransport("") { OnWrite = () => throw new IOException("Write failed") };
        Assert.Empty(TerminalQuery.Read(TerminalQuery.RuntimeProbe, terminal));
        Assert.False(terminal.ModeActive);
    }

    [Fact]
    public void SuccessfulReplySurvivesInputModeRestoreFailure() {
        FakeTransport terminal = new FakeTransport("\x1b[6;24;12t") { FailRestore = true };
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
        FakeTransport timeout = new FakeTransport("");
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
        HashSet<uint> ids = new HashSet<uint>();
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
        foreach (string key in new[] { "x", "y", "w", "h", "X", "Y", "c", "r", "C", "U", "z" }) {
            Assert.Contains("," + key + "=1", placement);
        }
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
        foreach (PropertyInfo property in typeof(KittyCapabilities).GetProperties()) {
            Assert.Equal(property.GetValue(expected), property.GetValue(actual));
        }
    }
    [Fact]
    public void FeatureQueryErrorsDoNotDecideBasicSupport() {
        Compatibility.CreateQueryTransport = () => new FakeTransport("\x1b_Gi=32;EINVAL\x1b\\\x1b_Gi=31;OK\x1b\\\x1b_Gi=33;EINVAL\x1b\\\x1b[?62;4c");
        Compatibility.RefreshTerminalInfo();
        Assert.True(Compatibility._terminalSupportsKitty);
    }
    [Fact]
    public void ExplicitRefreshUpdatesCapabilitiesAndMetrics() {
        Queue<FakeTransport> transports = new Queue<FakeTransport>([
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
        FakeTransport terminal = new FakeTransport("") { IsRedirected = redirected };
        if (!redirected) {
            terminal.Enqueue("user input", 0);
        }
        Assert.Empty(TerminalQuery.Read("[c", terminal));
        Assert.Empty(terminal.Writes);
        Assert.Equal(0, terminal.Reads);
        if (!redirected) {
            Assert.Equal("user input", terminal.Remaining);
        }
    }

    [Fact]
    public void KittyQueryConsumesDelayedDaButLeavesSubsequentKeys() {
        const string kitty = "\x1b_Gi=31;OK\x1b\\";
        const string da = "\x1b[?62;4c";
        FakeTransport terminal = new FakeTransport(kitty);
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
        FakeTransport terminal = new FakeTransport(response);
        Assert.Equal(response, TerminalQuery.Read(TerminalQuery.KittyAndDeviceAttributes, terminal));
        Assert.Empty(terminal.Remaining);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\x1b[?62;")]
    [InlineData("\x1b_Gi=31;OK\x1b\\")]
    public void TimeoutDoesNotRetryOrReturnPartialResponse(string partial) {
        FakeTransport terminal = new FakeTransport(partial);
        Assert.Empty(TerminalQuery.Read(TerminalQuery.KittyAndDeviceAttributes, terminal));
        Assert.Single(terminal.Writes);
        Assert.Equal(TerminalQuery.TimeoutMilliseconds, terminal.ElapsedMilliseconds);
    }

    [Fact]
    public void MetricsQueryMatchesReportTypeAndStopsAtItsTerminator() {
        FakeTransport terminal = new FakeTransport("\x1b[?62;4c\x1b[4;800;1200t\x1b[6;20;10tinput");
        Assert.Equal("\x1b[6;20;10t", TerminalQuery.Read("[16t", terminal));
        Assert.Equal("input", terminal.Remaining);
    }

    private sealed class FakeTransport(string response) : IQueryTransport, IQueryInputMode, IQueryInputPeek, IDisposable {
        private readonly Queue<(char Character, long At)> input = new();
        internal List<string> Writes { get; } = [];
        internal int Reads { get; private set; }
        internal Action? OnWrite { get; set; }
        internal bool ModeActive { get; private set; }
        internal int ModeEntries { get; private set; }
        public IDisposable EnterQueryMode() {
            ModeEntries++;
            ModeActive = true;
            return this;
        }
        internal bool FailRestore { get; init; }
        public void Dispose() {
            ModeActive = false;
            if (FailRestore) {
                throw new IOException("Restore failed");
            }
        }
        internal string Remaining => new([.. input.Select(item => item.Character)]);
        public bool IsRedirected { get; init; }
        public bool KeyAvailable => input.Count > 0 && input.Peek().At <= ElapsedMilliseconds;
        public long ElapsedMilliseconds { get; private set; }
        internal void Enqueue(string text, long at) {
            foreach (char value in text) {
                input.Enqueue((value, at));
            }
        }
        public char Read() {
            Reads++;
            return input.Dequeue().Character;
        }
        public bool CanPeek { get; init; } = true;
        public bool TryPeek(out char value) {
            value = KeyAvailable ? input.Peek().Character : '\0';
            return KeyAvailable;
        }
        public void Write(string text) {
            Writes.Add(text);
            Enqueue(response, 0);
            OnWrite?.Invoke();
        }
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
        FakeTransport pending = new FakeTransport("");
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
        FakeTransport terminal = new FakeTransport("");
        terminal.OnWrite = () => terminal.Enqueue("\x1b[?62;4c", 750);
        Assert.Equal("\x1b[?62;4c", TerminalQuery.Read(TerminalQuery.RuntimeProbe, terminal));
        // The fence arrives at 750 ms; late replies are then drained until input is idle.
        Assert.Equal(750 + TerminalQuery.FenceDrainMilliseconds, terminal.ElapsedMilliseconds);
    }

    [Fact]
    public void TimedOutBatchIsNotRetriedAutomaticallyOrTreatedAsNegative() {
        FakeTransport terminal = new FakeTransport("\x1b_Gi=31;OK\x1b\\");
        Compatibility.CreateQueryTransport = () => terminal;
        Compatibility.EnsureRuntimeProbe();
        Compatibility.EnsureRuntimeProbe();
        Assert.Single(terminal.Writes);
        Assert.Equal(TerminalQuery.TimeoutMilliseconds, terminal.ElapsedMilliseconds);
        Assert.Null(Compatibility._terminalSupportsKitty);
        Assert.Null(Compatibility._terminalSupportsSixel);
    }
    [Fact]
    public void RepliesArrivingAfterAnEarlyDaFenceAreStillConsumed() {
        // Inbox ConPTY (mintty) answers DA itself; the terminal's own replies follow it.
        const string late = "\x1bP>|mintty 3.8.3\x1b\\\x1b[6;14;7t\x1b[4;378;700t";
        FakeTransport terminal = new FakeTransport("\x1b[8;27;100t\x1b[?61;6;7;21;22;23;24;28;32;42c");
        terminal.OnWrite = () => {
            terminal.Enqueue(late, 20);
            terminal.Enqueue("typed", 40);
        };
        string reply = TerminalQuery.Read(TerminalQuery.RuntimeProbe, terminal);
        Assert.EndsWith(late, reply, StringComparison.Ordinal);
        Assert.Equal("typed", terminal.Remaining);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(20)]
    public void WithoutPeekTheQueryStopsAtTheFenceAndLeavesFollowingInput(int arrival) {
        FakeTransport terminal = new("\x1b[?62;4c") { CanPeek = false };
        terminal.OnWrite = () => terminal.Enqueue("\x1b[6;20;10ttyped", arrival);
        Assert.Equal("\x1b[?62;4c", TerminalQuery.Read(TerminalQuery.RuntimeProbe, terminal));
        Assert.Equal(0, terminal.ElapsedMilliseconds);
        Assert.Equal("\x1b[6;20;10ttyped", terminal.Remaining);
    }

    [Fact]
    public void DrainEndsWhenInputStaysIdle() {
        FakeTransport terminal = new FakeTransport("\x1b[?62;4c");
        terminal.OnWrite = () => terminal.Enqueue("\x1b[6;20;10t", 500);
        Assert.Equal("\x1b[?62;4c", TerminalQuery.Read(TerminalQuery.RuntimeProbe, terminal));
        Assert.Equal(TerminalQuery.FenceDrainMilliseconds, terminal.ElapsedMilliseconds);
    }

    [Fact]
    public void BatchConsumesAllReportsThroughDaFenceAndLeavesFollowingInput() {
        const string reports = "\x1b_Gi=31;OK\x1b\\\x1bP>|WezTerm 20250320-1\x1b\\\x1b[6;20;10t\x1b[4;800;1200t\x1b[8;40;120t";
        FakeTransport terminal = new FakeTransport(reports);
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
        InvalidOperationException error = Assert.Throws<InvalidOperationException>(() =>
            ConvertTo.ConsoleImage(ImageProtocol.GoodImageProtocol, Png(31, 21), 256));
        Assert.Contains("DA1 90", error.Message, StringComparison.Ordinal);
    }
    private static MemoryStream Png(int width, int height) {
        using SixLabors.ImageSharp.Image<Rgba32> image = new SixLabors.ImageSharp.Image<SixLabors.ImageSharp.PixelFormats.Rgba32>(width, height);
        MemoryStream stream = new MemoryStream();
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

    [Fact]
    public async Task GettersDoNotWaitForAProbeInProgress() {
        CancellationToken token = TestContext.Current.CancellationToken;
        using BlockingTransport transport = new();
        Compatibility.CreateQueryTransport = () => transport;
        Compatibility.ReadWindowSize = () => (80, 24);
        Task probe = Task.Run(Compatibility.RefreshTerminalInfo, token);
        try {
            Assert.True(transport.Started.Wait(TimeSpan.FromSeconds(5), token), "The probe never wrote its query.");
            Task<CellSize> getter = Task.Run(() => {
                _ = Compatibility.GetTerminalInfo();
                _ = Compatibility.TerminalSupportsSixel();
                _ = Compatibility.RuntimeProbeAttempted;
                return Compatibility.GetCellSize();
            }, token);
            // Throws TimeoutException if a getter waits for the probe's terminal I/O.
            _ = await getter.WaitAsync(TimeSpan.FromSeconds(1), token);
            Assert.False(probe.IsCompleted);
        }
        finally {
            transport.Release();
            await probe.WaitAsync(TimeSpan.FromSeconds(5), token);
        }
    }

    private sealed class BlockingTransport : IQueryTransport, IDisposable {
        private readonly ManualResetEventSlim released = new(false);
        internal ManualResetEventSlim Started { get; } = new(false);
        public bool IsRedirected => false;
        public bool KeyAvailable => false;
        // Time stands still until released, then the query times out without a reply.
        public long ElapsedMilliseconds => released.IsSet ? long.MaxValue / 2 : 0;
        public char Read() => throw new InvalidOperationException("No input is available.");
        public void Write(string text) => Started.Set();
        public void Wait() => released.Wait(TimeSpan.FromMilliseconds(10));
        internal void Release() => released.Set();
        public void Dispose() {
            released.Dispose();
            Started.Dispose();
        }
    }
}
