using System.Collections;
using Sixel.Terminal.Models;

namespace Sixel.Terminal;
/// <summary>
/// Provides methods to detect and check terminal compatibility and supported image protocols based on environment variables.
/// </summary>
public static class TerminalChecker {
    /// <summary>
    /// Combines passive environment hints with cached VT identity and capability replies.
    /// Runtime replies take precedence; this method never initiates terminal I/O.
    /// </summary>
    internal static TerminalInfo CheckTerminal() => CheckTerminal(Environment.GetEnvironmentVariables());
    internal static TerminalInfo CheckTerminal(IDictionary env) {
        Terminals detectedTerminal = Terminals.unknown;
        ImageProtocol[] detectedProtocols = [ImageProtocol.Blocks];

        // 1. Explicit checks for VSCode/WezTerm with version logic
        if (env["TERM_PROGRAM_VERSION"] is string termProgramVersion && env["TERM_PROGRAM"] is string termProgram) {
            Terminals terminal = Helpers.GetTerminal(termProgram);
            if (terminal is Terminals.VSCode && termProgramVersion is not null) {
                int dashIdx = termProgramVersion.IndexOf('-');
#if NET8_0_OR_GREATER
                string versionPart = dashIdx > 0 ? termProgramVersion[..dashIdx] : termProgramVersion;
#else
                // net472 cant do range syntax..
                string versionPart = dashIdx > 0 ? termProgramVersion.Substring(0, dashIdx) : termProgramVersion;
#endif
                if (Version.TryParse(versionPart, out Version? parsedVersion)) {
                    Version minVSCodeVersion = new Version(1, 102, 0);
                    if (parsedVersion >= minVSCodeVersion) {
                        detectedTerminal = terminal;
                        detectedProtocols = [ImageProtocol.Sixel, ImageProtocol.InlineImageProtocol];
                    }
                }
            }
            else if (terminal is Terminals.WezTerm && termProgramVersion is not null) {
                string[] parts = termProgramVersion.Split('-');
                if (parts.Length > 0 && DateTime.TryParseExact(parts[0], "yyyyMMdd", null, System.Globalization.DateTimeStyles.None, out DateTime buildDate)) {
                    DateTime minWezTermDate = new DateTime(2025, 3, 20);
                    if (buildDate >= minWezTermDate) {
                        detectedTerminal = terminal;
                        detectedProtocols = [ImageProtocol.KittyGraphicsProtocol, ImageProtocol.Sixel, ImageProtocol.InlineImageProtocol];
                    }
                }
            }
            // Fallback to supported protocol if not matched by version
            if (detectedTerminal is Terminals.unknown && Helpers.SupportedProtocol.TryGetValue(terminal, out ImageProtocol[]? protocol)) {
                detectedTerminal = terminal;
                detectedProtocols = protocol;
            }
        }

        // Contour also advertises TERMINAL_NAME, including versions without TERM_PROGRAM.
        foreach (string key in new[] { "TERM_PROGRAM", "TERMINAL_NAME" }) {
            if (detectedTerminal is not Terminals.unknown || env[key] is not string program) {
                continue;
            }
            Terminals terminal = Helpers.GetTerminal(program);
            if (terminal is not Terminals.unknown && Helpers.SupportedProtocol.TryGetValue(terminal, out ImageProtocol[]? protocols)) {
                detectedTerminal = terminal;
                detectedProtocols = protocols;
            }
        }

        // 2. Check for other well-known env variables (e.g., WT_SESSION for Windows Terminal)
        if (detectedTerminal is Terminals.unknown) {
            foreach (string known in Helpers.GetEnvironmentVariables()) {
                if (env[known] is string value && !string.IsNullOrEmpty(value)) {
                    Terminals terminal = Helpers.GetTerminal(known);
                    if (Helpers.SupportedProtocol.TryGetValue(terminal, out ImageProtocol[]? protocol)) {
                        detectedTerminal = terminal;
                        detectedProtocols = protocol;
                        break;
                    }
                }
            }
        }

        // TERM is a terminal identifier. Arbitrary environment values (including
        // numeric values accepted by Enum.TryParse) are not capability evidence.
        if (detectedTerminal is Terminals.unknown && env["TERM"] is string term) {
            Terminals terminal = Helpers.GetTerminal(term);
            if (terminal is not Terminals.unknown && Helpers.SupportedProtocol.TryGetValue(terminal, out ImageProtocol[]? protocols)) {
                detectedTerminal = terminal;
                detectedProtocols = protocols;
            }
        }
        // A reported identity is stronger evidence than inherited environment variables.
        Terminals reported = Compatibility.GetReportedTerminal(out _);
        if (reported != Terminals.unknown) {
            detectedTerminal = reported;
            if (Helpers.SupportedProtocol.TryGetValue(reported, out ImageProtocol[]? reportedProtocols)) {
                detectedProtocols = reportedProtocols;
            }
        }
        // Reading cached probe results is passive; discovery never initiates I/O.
        List<ImageProtocol>? protocolList = [.. detectedProtocols];
        (bool? Kitty, bool? Sixel) runtime = Compatibility.GetRuntimeCapabilities();
        if (runtime.Kitty == false) {
            protocolList.Remove(ImageProtocol.KittyGraphicsProtocol);
        }
        if (runtime.Sixel == false) {
            protocolList.Remove(ImageProtocol.Sixel);
            // VS Code shows Sixel and inline images only with terminal.integrated.enableImages
            // (off by default); without Sixel in its DA1 reply, inline images are off too.
            if (detectedTerminal is Terminals.VSCode) {
                protocolList.Remove(ImageProtocol.InlineImageProtocol);
            }
        }
        bool kittySupported = runtime.Kitty == true;
        bool sixelSupported = runtime.Sixel == true;
        if (kittySupported && !protocolList.Contains(ImageProtocol.KittyGraphicsProtocol)) {
            protocolList.Insert(0, ImageProtocol.KittyGraphicsProtocol);
        }
        if (sixelSupported && !protocolList.Contains(ImageProtocol.Sixel)) {
            protocolList.Insert(0, ImageProtocol.Sixel);
        }
        if (protocolList.Count == 0) {
            protocolList.Add(ImageProtocol.Blocks);
        }

        return new TerminalInfo {
            Terminal = detectedTerminal,
            Protocol = [.. protocolList]
        };
    }
}
