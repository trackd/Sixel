using System.Collections.Generic;

namespace Sixel.Terminal.Models;

/// <summary>
/// Provides mappings and helper methods for associating terminal types with supported image protocols.
/// </summary>
public sealed partial class Helpers {
    /// <summary>
    ///  mapping of terminals to the image protocol they support.
    /// </summary>
    public static readonly Dictionary<Terminals, ImageProtocol[]> SupportedProtocol = new()
    {
        { Terminals.MicrosoftTerminal, new[] { ImageProtocol.Sixel } },
        { Terminals.MicrosoftConhost, new[] { ImageProtocol.Blocks } },
        { Terminals.Contour, new[] { ImageProtocol.Sixel } },
        { Terminals.Kitty, new[] { ImageProtocol.KittyGraphicsProtocol } },
        { Terminals.Iterm2, new[] { ImageProtocol.InlineImageProtocol } },
        { Terminals.WezTerm, new[] { ImageProtocol.InlineImageProtocol } },
        { Terminals.Ghostty, new[] { ImageProtocol.KittyGraphicsProtocol } },
        { Terminals.VSCode, new[] { ImageProtocol.InlineImageProtocol } },
        { Terminals.Mintty, new[] { ImageProtocol.InlineImageProtocol } },
        { Terminals.Alacritty, new[] { ImageProtocol.Blocks } },
        { Terminals.Rio, new[] { ImageProtocol.Sixel, ImageProtocol.KittyGraphicsProtocol, ImageProtocol.InlineImageProtocol } },
        { Terminals.Foot, new[] { ImageProtocol.Sixel } },
        // Version/build/configuration-dependent support requires a successful VT probe.
        { Terminals.Konsole, new[] { ImageProtocol.Blocks } },
        { Terminals.Vte, new[] { ImageProtocol.Blocks } },
        { Terminals.AppleTerminal, new[] { ImageProtocol.Blocks } },
        { Terminals.Hyper, new[] { ImageProtocol.Blocks } },
        { Terminals.Tabby, new[] { ImageProtocol.Blocks } },
        { Terminals.Warp, new[] { ImageProtocol.Blocks } },
        { Terminals.Terminology, new[] { ImageProtocol.Blocks } },
        { Terminals.Rxvt, new[] { ImageProtocol.Blocks } },
        // Sixel is detected by DA; xterm does not imply iTerm2 OSC 1337 support.
        { Terminals.xterm, new[] { ImageProtocol.Blocks } },
        { Terminals.mlterm, new[] { ImageProtocol.Sixel } },
        { Terminals.unknown, new[] { ImageProtocol.Blocks } }
    };
}
