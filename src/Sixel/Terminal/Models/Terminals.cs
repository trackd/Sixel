namespace Sixel.Terminal.Models;

/// <summary>
/// known terminals
/// not all terminals are supported.
/// </summary>
public enum Terminals {
    MicrosoftTerminal,
    MicrosoftConhost,
    Kitty,
    Iterm2,
    WezTerm,
    Ghostty,
    VSCode,
    Mintty,
    Alacritty,
    Rio,
    xterm,
    mlterm,
    Contour,
    unknown,
    // Append new identities to preserve the numeric values of existing members.
    Foot,
    Konsole,
    Vte,
    AppleTerminal,
    Hyper,
    Tabby,
    Warp,
    Terminology,
    Rxvt,
    // Built on libghostty (TERM_PROGRAM=rex, XTVERSION "rex <version>").
    Rex,
    // Multiplexer, also a standalone terminal since 0.46; programs always run in its panes.
    Zellij
};
