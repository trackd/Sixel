namespace Sixel.Terminal.Models;

public partial class Helpers {
#if NET472
    internal static readonly Terminals[] KnownTerminals = (Terminals[])Enum.GetValues(typeof(Terminals));
#else
    internal static readonly Terminals[] KnownTerminals = Enum.GetValues<Terminals>();
#endif
    // Presence checks are only for terminal-owned session variables. Program names
    // (TERM_PROGRAM / TERMINAL_NAME) are matched by value in TerminalChecker.
    // Checked in order. WT_SESSION comes last: every terminal started from Windows Terminal
    // inherits it, and Microsoft calls it informative, not normative (microsoft/terminal#1040).
    private static readonly KeyValuePair<string, Terminals>[] EnvironmentTerminals = [
        new("KITTY_WINDOW_ID", Terminals.Kitty),
        new("ITERM_SESSION_ID", Terminals.Iterm2),
        new("WEZTERM_PANE", Terminals.WezTerm),
        new("GHOSTTY_RESOURCES_DIR", Terminals.Ghostty),
        new("ALACRITTY_WINDOW_ID", Terminals.Alacritty),
        new("KONSOLE_VERSION", Terminals.Konsole),
        // VTE identifies the engine, shared by GNOME Terminal, Tilix, and others.
        new("VTE_VERSION", Terminals.Vte),
        new("WT_SESSION", Terminals.MicrosoftTerminal),
    ];
    private static readonly Dictionary<string, Terminals> TerminalNames = new(StringComparer.OrdinalIgnoreCase) {
        ["iTerm.app"] = Terminals.Iterm2,
        ["Apple_Terminal"] = Terminals.AppleTerminal,
        ["WarpTerminal"] = Terminals.Warp,
        ["xterm-kitty"] = Terminals.Kitty,
        ["xterm-ghostty"] = Terminals.Ghostty,
        ["foot-extra"] = Terminals.Foot,
        ["alacritty-direct"] = Terminals.Alacritty,
        ["mlterm-256color"] = Terminals.mlterm,
        ["rxvt-unicode"] = Terminals.Rxvt,
        ["rxvt-unicode-256color"] = Terminals.Rxvt,
    };
    static Helpers() {
        foreach (Terminals terminal in KnownTerminals) {
            TerminalNames[terminal.ToString()] = terminal;
        }
        foreach (KeyValuePair<string, Terminals> entry in EnvironmentTerminals) {
            TerminalNames[entry.Key] = entry.Value;
        }
    }
    public static string[] GetEnvironmentVariables() => [.. EnvironmentTerminals.Select(entry => entry.Key)];
    public static Terminals GetTerminal(string str) =>
        TerminalNames.TryGetValue(str, out Terminals terminal) ? terminal : Terminals.unknown;
    public static string GetEnvironmentVariable(Terminals terminal) {
        foreach (KeyValuePair<string, Terminals> entry in EnvironmentTerminals) {
            if (entry.Value == terminal) {
                return entry.Key;
            }
        }
        return "TERM_PROGRAM";
    }
}
