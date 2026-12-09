namespace Sixel.Terminal.Models;

public partial class Helpers {
#if NET472
    internal static readonly Terminals[] KnownTerminals = (Terminals[])Enum.GetValues(typeof(Terminals));
#else
    internal static readonly Terminals[] KnownTerminals = Enum.GetValues<Terminals>();
#endif

    // Terminal-owned session variables, checked for presence in this order. WT_SESSION comes
    // last: every terminal started from Windows Terminal inherits it, and Microsoft calls it
    // informative, not normative (microsoft/terminal#1040).
    private static readonly (string Name, Terminals Terminal)[] SessionVariables = [
        ("KITTY_WINDOW_ID", Terminals.Kitty),
        ("ITERM_SESSION_ID", Terminals.Iterm2),
        ("WEZTERM_PANE", Terminals.WezTerm),
        ("GHOSTTY_RESOURCES_DIR", Terminals.Ghostty),
        ("ALACRITTY_WINDOW_ID", Terminals.Alacritty),
        ("KONSOLE_VERSION", Terminals.Konsole),
        // VTE identifies the engine, shared by GNOME Terminal, Tilix, and others.
        ("VTE_VERSION", Terminals.Vte),
        ("WT_SESSION", Terminals.MicrosoftTerminal),
    ];

    // TERM_PROGRAM, TERMINAL_NAME and TERM values that differ from the enum names.
    private static readonly (string Name, Terminals Terminal)[] ProgramNames = [
        ("iTerm.app", Terminals.Iterm2),
        ("Apple_Terminal", Terminals.AppleTerminal),
        ("WarpTerminal", Terminals.Warp),
        ("xterm-kitty", Terminals.Kitty),
        ("xterm-ghostty", Terminals.Ghostty),
        ("xterm-rex", Terminals.Rex),
        ("foot-extra", Terminals.Foot),
        ("alacritty-direct", Terminals.Alacritty),
        ("mlterm-256color", Terminals.mlterm),
        ("rxvt-unicode", Terminals.Rxvt),
        ("rxvt-unicode-256color", Terminals.Rxvt),
    ];

    // Every name GetTerminal accepts: enum names, program names and session variable names.
    private static readonly Dictionary<string, Terminals> TerminalNames = CreateTerminalNames();

    private static Dictionary<string, Terminals> CreateTerminalNames() {
        Dictionary<string, Terminals> names = new(StringComparer.OrdinalIgnoreCase);
        foreach (Terminals terminal in KnownTerminals) {
            names[terminal.ToString()] = terminal;
        }
        foreach ((string name, Terminals terminal) in ProgramNames) {
            names[name] = terminal;
        }
        foreach ((string name, Terminals terminal) in SessionVariables) {
            names[name] = terminal;
        }
        return names;
    }

    public static string[] GetEnvironmentVariables() => [.. SessionVariables.Select(entry => entry.Name)];

    public static Terminals GetTerminal(string str) =>
        TerminalNames.TryGetValue(str, out Terminals terminal) ? terminal : Terminals.unknown;

    public static string GetEnvironmentVariable(Terminals terminal) {
        foreach ((string name, Terminals candidate) in SessionVariables) {
            if (candidate == terminal) {
                return name;
            }
        }
        return "TERM_PROGRAM";
    }
}
