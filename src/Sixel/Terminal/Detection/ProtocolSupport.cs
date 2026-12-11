using System.Collections.Generic;

namespace Sixel.Terminal.Models;

/// <summary>
/// Provides mappings and helper methods for associating terminal types with supported image protocols.
/// </summary>
public sealed partial class Helpers {
    /// <summary>
    /// What each terminal supports in current releases, used before the runtime probe has run.
    /// The probe then adds or removes Sixel (DA1) and Kitty (a=q) from the terminal's own replies.
    /// Inline images (OSC 1337) have no query, so this table is their only evidence.
    /// </summary>
    public static readonly Dictionary<Terminals, ImageProtocol[]> SupportedProtocol = new() {
        // Sixel since 1.22; no Kitty graphics or OSC 1337.
        { Terminals.MicrosoftTerminal, [ImageProtocol.Sixel] },
        { Terminals.MicrosoftConhost, [ImageProtocol.Blocks] },
        // README: "Sixel inline images, the kitty graphics protocol"; both measured in 0.8.0.
        { Terminals.Contour, [ImageProtocol.KittyGraphicsProtocol, ImageProtocol.Sixel] },
        { Terminals.Kitty, [ImageProtocol.KittyGraphicsProtocol] },
        // documentation-images.html: OSC 1337 File, Sixel and "the Kitty graphics protocol".
        { Terminals.Iterm2, [ImageProtocol.InlineImageProtocol, ImageProtocol.KittyGraphicsProtocol, ImageProtocol.Sixel] },
        // features.html: Sixel, Kitty graphics and the iTerm2 protocol; all three measured.
        { Terminals.WezTerm, [ImageProtocol.KittyGraphicsProtocol, ImageProtocol.Sixel, ImageProtocol.InlineImageProtocol] },
        { Terminals.Ghostty, [ImageProtocol.KittyGraphicsProtocol] },
        // Built on libghostty, so the same support as Ghostty.
        { Terminals.Rex, [ImageProtocol.KittyGraphicsProtocol] },
        // Zellij answers DA1 and Kitty queries for its panes with what the window behind it
        // supports, so only the probe adds protocols. OSC 1337 is not documented as passed on.
        { Terminals.Zellij, [ImageProtocol.Blocks] },
        // Below 1.102 (or without a version): inline only. TerminalChecker adds Sixel from 1.102.
        // Both require terminal.integrated.enableImages; DA1 without Sixel removes inline too.
        { Terminals.VSCode, [ImageProtocol.InlineImageProtocol] },
        // Sixel and OSC 1337 natively. Under the inbox ConPTY only OSC 1337 arrives, and the
        // pseudo console's DA1 (no Sixel) removes Sixel once the probe runs.
        { Terminals.Mintty, [ImageProtocol.InlineImageProtocol, ImageProtocol.Sixel] },
        { Terminals.Alacritty, [ImageProtocol.Blocks] },
        { Terminals.Rio, [ImageProtocol.Sixel, ImageProtocol.KittyGraphicsProtocol, ImageProtocol.InlineImageProtocol] },
        { Terminals.Foot, [ImageProtocol.Sixel] },
        // Sixel (DCS q) and Kitty (APC G) are both parsed in current Vt102Emulation.cpp.
        { Terminals.Konsole, [ImageProtocol.Sixel, ImageProtocol.KittyGraphicsProtocol] },
        { Terminals.mlterm, [ImageProtocol.Sixel] },
        // Sixel is a VTE build option; the probe adds it when DA1 reports it.
        { Terminals.Vte, [ImageProtocol.Blocks] },
        // xterm draws Sixel only as a VT340 (-ti vt340); the probe adds it from DA1.
        { Terminals.xterm, [ImageProtocol.Blocks] },
        // No documented image protocol support.
        { Terminals.AppleTerminal, [ImageProtocol.Blocks] },
        { Terminals.Hyper, [ImageProtocol.Blocks] },
        { Terminals.Tabby, [ImageProtocol.Blocks] },
        { Terminals.Warp, [ImageProtocol.Blocks] },
        { Terminals.Terminology, [ImageProtocol.Blocks] },
        { Terminals.Rxvt, [ImageProtocol.Blocks] },
        { Terminals.unknown, [ImageProtocol.Blocks] }
    };
}
