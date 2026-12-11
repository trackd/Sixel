using System;
using System.Globalization;
using System.Text.RegularExpressions;
using Sixel.Protocols;
using Sixel.Terminal.Models;


namespace Sixel.Terminal;

/// <summary>
/// Provides methods and cached properties for detecting terminal compatibility, supported protocols, and cell/window sizes.
/// </summary>
public static partial class Compatibility {
    // Terminal I/O and cached state have separate locks. A probe holds the I/O lock
    // for up to TerminalQuery.TimeoutMilliseconds; getters on other threads or
    // runspaces only take the state lock, which is never held across I/O.
    private static readonly object s_ioLock = new();
    private static readonly object s_stateLock = new();
    internal static Func<IQueryTransport> CreateQueryTransport { get; set; } = () => new ConsoleQueryTransport();
    internal static Func<(int Width, int Height)?> ReadWindowSize { get; set; } = ReadConsoleWindowSize;
    internal static bool _runtimeProbeAttempted;
    internal static bool _runtimeProbeCompleted;
    internal static string? _terminalIdentity;
    /// <summary>Whether a runtime probe has been attempted. Skipped/redirected calls do not count.</summary>
    public static bool RuntimeProbeAttempted {
        get {
            lock (s_stateLock) {
                return _runtimeProbeAttempted;
            }
        }
    }
    internal static bool RequiresRuntimeProbe {
        get {
            // Console size reads stay outside the lock.
            (int Width, int Height)? current = ReadWindowSize();
            lock (s_stateLock) {
                return !_runtimeProbeAttempted || HasWindowSizeChanged(current);
            }
        }
    }
    internal static (bool? Kitty, bool? Sixel) GetRuntimeCapabilities() {
        lock (s_stateLock) {
            return (_terminalSupportsKitty, _terminalSupportsSixel);
        }
    }

    /// <summary>
    /// Memory-caches the result of the terminal supporting sixel graphics.
    /// </summary>
    internal static bool? _terminalSupportsSixel;

    /// <summary>
    /// Check if the terminal supports kitty graphics
    /// </summary>
    internal static bool? _terminalSupportsKitty;

    /// <summary>Whether the last DA1 reply listed 90, the Good Image Protocol (preview).</summary>
    internal static bool? _terminalSupportsGoodImageProtocol;
    /// <summary>Replies to the runtime probe's Kitty feature queries (a=q,e=), by image id.</summary>
    internal static IReadOnlyDictionary<uint, Protocols.KittyResponse>? _kittyFeatureReplies;

    /// <summary>
    /// Memory-caches the result of the terminal cell size.
    /// </summary>
    private static CellSize? _cellSize;

    private static int? _lastWindowWidth;
    private static int? _lastWindowHeight;

    /// <summary>
    /// get the terminal info
    /// </summary>
    private static TerminalInfo? _terminalInfo;

    /// <summary>
    /// Explicitly queries the terminal. The caller must own console input (not a
    /// line editor, completion callback, or background runspace). Automatic
    /// capability and size getters never call this method.
    /// </summary>
    public static string GetControlSequenceResponse(string controlSequence) {
        lock (s_ioLock) {
            return TerminalQuery.Read(controlSequence, CreateQueryTransport());
        }
    }

    /// <summary>
    /// Explicitly refreshes capabilities and cell metrics while the caller owns
    /// console input. Do not call from module import, a prompt, or tab completion.
    /// </summary>
    public static TerminalInfo RefreshTerminalInfo() {
        lock (s_ioLock) {
            ProbeRuntime();
        }
        return GetTerminalInfo();
    }
    internal static void EnsureRuntimeProbe() {
        lock (s_ioLock) {
            if (RequiresRuntimeProbe) {
                ProbeRuntime();
            }
        }
    }

    /// <summary>Parsed runtime probe replies, committed to the cache in one step.</summary>
    private sealed class ProbeResult {
        internal bool Kitty;
        internal bool Sixel;
        internal bool? GoodImage;
        internal string? Identity;
        internal CellSize? Cell;
        internal Dictionary<uint, KittyResponse> Features = [];
    }

    // Callers hold s_ioLock.
    private static void ProbeRuntime() {
        IQueryTransport transport = CreateQueryTransport();
        try {
            if (transport.IsRedirected || transport.KeyAvailable) {
                return;
            }
        }
        catch (InvalidOperationException) {
            return;
        }
        catch (IOException) {
            return;
        }
        // Record this attempt even on timeout, so a failed refresh does not repeat on every command.
        (int Width, int Height)? before = ReadWindowSize();
        lock (s_stateLock) {
            _runtimeProbeAttempted = true;
            _runtimeProbeCompleted = false;
            SetWindowSizeSnapshot(before);
        }
        string response = TerminalQuery.Read(TerminalQuery.RuntimeProbe, transport);
        // A timeout is not a negative capability result. Preserve prior evidence.
        if (response.Length == 0) {
            return;
        }
        ProbeResult result = ParseProbe(response);
        (int Width, int Height)? after = ReadWindowSize();
        lock (s_stateLock) {
            _runtimeProbeCompleted = true;
            _terminalSupportsKitty = result.Kitty;
            _terminalSupportsSixel = result.Sixel;
            if (result.GoodImage.HasValue) {
                _terminalSupportsGoodImageProtocol = result.GoodImage;
            }
            if (result.Identity is not null) {
                _terminalIdentity = result.Identity;
            }
            _kittyFeatureReplies = result.Features;
            if (result.Cell is not null) {
                _cellSize = result.Cell;
            }
            SetWindowSizeSnapshot(after);
            _terminalInfo = TerminalChecker.CheckTerminal();
        }
    }

    private static ProbeResult ParseProbe(string response) {
        ProbeResult result = new();
        int pixelWidth = 0;
        int pixelHeight = 0;
        int columns = 0;
        int rows = 0;
        foreach (string segment in response.Split('\x1b')) {
            if (segment.Length == 0) {
                continue;
            }
            string report = "\x1b" + segment;
            if (segment.StartsWith("_G", StringComparison.Ordinal) &&
                TerminalQuery.IsKittyQueryResponse(report + "\x1b\\", out bool kittySuccess, out KittyResponse? reply)) {
                if (reply!.ImageId == 31) {
                    result.Kitty = kittySuccess;
                }
                // Only a reply naming the queried action is feature evidence; KittyCapabilities checks that.
                else if (reply.FeatureAction.HasValue || reply.ImageId == KittyCapabilities.IndexedQueryId) {
                    result.Features[reply.ImageId] = reply;
                }
            }
            else if (segment.StartsWith("[?", StringComparison.Ordinal) && segment[segment.Length - 1] == 'c') {
                string[] attributes = ParseDeviceAttributes(report);
                result.Sixel = attributes.Contains("4");
                result.GoodImage = attributes.Contains(GoodImageProtocolAttribute);
            }
            else if (TryParseSizeReport(report, 6, out int width, out int height)) {
                result.Cell = new CellSize { PixelWidth = width, PixelHeight = height };
            }
            else if (TryParseSizeReport(report, 4, out width, out height)) {
                pixelWidth = width;
                pixelHeight = height;
            }
            else if (TryParseSizeReport(report, 8, out width, out height)) {
                columns = width;
                rows = height;
            }
            else if (segment.StartsWith("P>|", StringComparison.Ordinal)) {
                result.Identity = segment.Substring(3);
            }
        }
        if (result.Cell is null && columns > 0 && rows > 0 && pixelWidth >= columns && pixelHeight >= rows) {
            result.Cell = new CellSize { PixelWidth = pixelWidth / columns, PixelHeight = pixelHeight / rows };
        }
        return result;
    }
    /// <summary>Returns a passive snapshot of independently assessed Kitty features.</summary>
    public static KittyCapabilities GetKittyCapabilities() {
        lock (s_stateLock) {
            Terminals terminal = GetTerminalInfo().Terminal;
            Terminals reported = GetReportedTerminal(out string? version);
            if (reported != Terminals.unknown) {
                terminal = reported;
            }
            else if (Helpers.GetTerminal(Environment.GetEnvironmentVariable("TERM_PROGRAM") ?? string.Empty) == terminal) {
                version = Environment.GetEnvironmentVariable("TERM_PROGRAM_VERSION");
            }
            return KittyCapabilities.Detect(terminal, version, _terminalSupportsKitty, _kittyFeatureReplies);
        }
    }
    internal static Terminals GetReportedTerminal(out string? version) {
        lock (s_stateLock) {
            version = null;
            if (_terminalIdentity is null) {
                return Terminals.unknown;
            }
            foreach (Terminals terminal in Helpers.KnownTerminals) {
                if (terminal == Terminals.unknown) {
                    continue;
                }
                string name = terminal.ToString();
                if (!_terminalIdentity.StartsWith(name + "(", StringComparison.OrdinalIgnoreCase) &&
                    !_terminalIdentity.StartsWith(name + " ", StringComparison.OrdinalIgnoreCase)) {
                    continue;
                }
                version = _terminalIdentity.Substring(name.Length).Trim('(', ')', ' ');
                return terminal;
            }
            return Terminals.unknown;
        }
    }

    /// <summary>Sets known cell metrics without writing queries or reading console input.</summary>
    public static void SetCellSize(int pixelWidth, int pixelHeight) {
        if (!IsValidCellSize(pixelWidth, pixelHeight)) {
            throw new ArgumentOutOfRangeException(nameof(pixelWidth), "Cell dimensions must be positive.");
        }
        (int Width, int Height)? current = ReadWindowSize();
        lock (s_stateLock) {
            _cellSize = new CellSize { PixelWidth = pixelWidth, PixelHeight = pixelHeight };
            SetWindowSizeSnapshot(current);
        }
    }
    /// <summary>
    /// Gets cached cell metrics, or the 10 by 20 fallback, without terminal I/O.
    /// Call RefreshTerminalInfo explicitly to query metrics, or SetCellSize to supply them.
    /// </summary>
    /// <returns>The number of pixel sixels that will fit in a single character cell.</returns>
    public static CellSize GetCellSize() {
        lock (s_stateLock) {
            if (_cellSize is not null) {
                // A caller may edit the returned public model; do not let it mutate
                // the cached metrics used by subsequent conversions.
                return new CellSize { PixelWidth = _cellSize.PixelWidth, PixelHeight = _cellSize.PixelHeight };
            }

            // Unknown metrics must not initiate terminal I/O during completion or import.
            return GetPlatformDefaultCellSize();
        }
    }

    /// <summary>
    /// Minimal validation: only ensures positive integer values.
    /// Terminal-reported cell sizes are treated as ground truth.
    /// </summary>
    private static bool IsValidCellSize(int width, int height)
        => width > 0 && height > 0;

    internal static bool TryParseSizeReport(string response, int report, out int width, out int height) {
        width = height = 0;
        string prefix = "\x1b[" + report.ToString(CultureInfo.InvariantCulture) + ";";
        if (!response.StartsWith(prefix, StringComparison.Ordinal) || response[response.Length - 1] != 't') {
            return false;
        }
        string[] parts = response.Substring(prefix.Length, response.Length - prefix.Length - 1).Split(';');
        return parts.Length == 2
            && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out height)
            && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out width)
            && IsValidCellSize(width, height);
    }


    /// <summary>
    /// Returns platform-specific default cell size as fallback.
    /// </summary>
    private static CellSize GetPlatformDefaultCellSize() {
        // Common terminal default sizes by platform
        // macOS terminals (especially with Retina) often use 10x20
        // Windows Terminal: 10x20
        // Linux varies: 8x16 to 10x20

        return new CellSize {
            PixelWidth = 10,
            PixelHeight = 20
        };
    }

    // Callers hold s_stateLock and read the console size before taking it.
    private static bool HasWindowSizeChanged((int Width, int Height)? current) {
        return current.HasValue && _lastWindowWidth.HasValue && _lastWindowHeight.HasValue &&
            (_lastWindowWidth.Value != current.Value.Width || _lastWindowHeight.Value != current.Value.Height);
    }

    private static (int Width, int Height)? ReadConsoleWindowSize() {
        if (Console.IsOutputRedirected || Console.IsInputRedirected) {
            return null;
        }

        try {
            return (Console.WindowWidth, Console.WindowHeight);
        }
        catch {
            return null;
        }
    }

    private static void SetWindowSizeSnapshot((int Width, int Height)? current) {
        _lastWindowWidth = current?.Width;
        _lastWindowHeight = current?.Height;
    }

    /// <summary>
    /// Checks cached or environment-derived sixel support without terminal I/O.
    /// Use RefreshTerminalInfo explicitly for active capability detection.
    /// </summary>
    /// <returns>True if the terminal supports sixel graphics, false otherwise.</returns>
    public static bool TerminalSupportsSixel() {
        lock (s_stateLock) {
            if (_terminalSupportsSixel.HasValue) {
                return _terminalSupportsSixel.Value;
            }
            return GetTerminalInfo().Protocol.Contains(ImageProtocol.Sixel);
        }
    }

    /// <summary>
    /// Checks cached or environment-derived Kitty support without terminal I/O.
    /// Use RefreshTerminalInfo explicitly for active capability detection.
    /// </summary>
    /// <returns>True if the terminal supports kitty graphics, false otherwise.</returns>
    public static bool TerminalSupportsKitty() {
        lock (s_stateLock) {
            if (_terminalSupportsKitty.HasValue) {
                return _terminalSupportsKitty.Value;
            }
            return GetTerminalInfo().Protocol.Contains(ImageProtocol.KittyGraphicsProtocol);
        }
    }

    /// <summary>The DA1 code that announces the Good Image Protocol.</summary>
    internal const string GoodImageProtocolAttribute = "90";

    /// <summary>The attribute codes of a DA1 reply (<c>ESC [ ? Ps ; … c</c>) after its leading class code.</summary>
    internal static string[] ParseDeviceAttributes(string response) {
        if (response is null || !response.StartsWith("\x1b[?", StringComparison.Ordinal) || response.Length < 4 ||
            response[response.Length - 1] != 'c') {
            return [];
        }
        return response.Substring(3, response.Length - 4).Split(';').Skip(1).ToArray();
    }

    /// <summary>
    /// Whether the terminal announced the Good Image Protocol (DA1 code 90) in the runtime probe.
    /// No environment guess: Contour, for one, enables it only by configuration. The protocol is a
    /// preview of an alpha specification and is never selected automatically.
    /// </summary>
    public static bool TerminalSupportsGoodImageProtocol() {
        lock (s_stateLock) {
            return _terminalSupportsGoodImageProtocol ?? false;
        }
    }

    /// <summary>
    /// Get the terminal info
    /// </summary>
    /// <returns>The terminal protocol</returns>
    public static TerminalInfo GetTerminalInfo() {
        lock (s_stateLock) {
            if (_terminalInfo is not null) {
                return _terminalInfo;
            }
            _terminalInfo = TerminalChecker.CheckTerminal();
            return _terminalInfo;
        }
    }

#if NET7_0_OR_GREATER
    [GeneratedRegex(@"^data:image/\w+;base64,", RegexOptions.IgnoreCase, 1000)]
    internal static partial Regex Base64Image();
    internal static string TrimBase64(string b64)
        => Base64Image().Replace(b64, string.Empty);
#else
    // The framework cache also keys by culture, preserving IgnoreCase behavior
    // when an application changes CurrentCulture between pipeline records.
    internal static string TrimBase64(string b64) => Regex.Replace(b64, @"^data:image/\w+;base64,", string.Empty,
        RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromSeconds(1));
#endif

    internal static byte[] DecodeBase64(string b64) {
#if NET472
        return Convert.FromBase64String(TrimBase64(b64));
#else
        ArgumentNullException.ThrowIfNull(b64);
        Regex.ValueMatchEnumerator matches = Base64Image().EnumerateMatches(b64);
        ReadOnlySpan<char> source = b64.AsSpan(matches.MoveNext() ? matches.Current.Length : 0);
        // IsValid requires zero unused padding bits; Convert historically accepts nonzero bits.
        // Preserve that decoder contract, including its format errors, on the uncommon fallback.
        if (!System.Buffers.Text.Base64.IsValid(source, out int decodedLength)) {
            return Convert.FromBase64String(TrimBase64(b64));
        }
        byte[] result = decodedLength == 0 ? [] : new byte[decodedLength];
        if (!Convert.TryFromBase64Chars(source, result, out _)) {
            throw new FormatException("The input is not a valid Base-64 string.");
        }
        return result;
#endif
    }

}
