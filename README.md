# Sixel

A PowerShell module that shows images in the terminal. It converts images to
Sixel, the Kitty graphics protocol, iTerm2 inline images, or plain-text blocks
and braille, and picks the best protocol your terminal supports.

Reads bmp, gif, jpeg, pbm, png, tiff, tga and webp on PowerShell 7, and bmp, gif,
jpeg, png and tiff on Windows PowerShell 5.1.

## Install

```powershell
Install-Module Sixel
# or
Install-PSResource Sixel
```

## Requirements

- PowerShell 7.6 or newer (.NET 10), or Windows PowerShell 5.1.
- A terminal with image support for anything beyond text blocks; see below.

## Usage

```powershell
# Best protocol for this terminal
ConvertTo-Sixel ./assets/cog.png -Width 40

# A specific protocol
ConvertTo-Sixel ./assets/cog.png -Protocol KittyGraphicsProtocol -Width 40
ConvertTo-Sixel ./assets/cog.png -Protocol Braille -Width 40

# From a URL or the pipeline
ConvertTo-Sixel -Url https://raw.githubusercontent.com/trackd/Sixel/main/assets/cog.png
Get-ChildItem ./assets/*.png | ConvertTo-Sixel -Width 20

# Animated GIF, played as Sixel frames (Ctrl+C stops it)
ConvertTo-SixelGif ./assets/excited.gif -Width 30 -LoopCount 2
```

`cts` and `gif` are aliases for `ConvertTo-Sixel` and `ConvertTo-SixelGif`.
Use `-Force` to emit a protocol the terminal did not report.

The output is a string, so it can be saved and replayed:

```powershell
ConvertTo-Sixel ./assets/cog.png -Protocol Sixel | Set-Content cog.six -NoNewline
Get-Content cog.six -Raw
```

There is a ready-made Sixel file for a quick test:

```powershell
Invoke-RestMethod https://raw.githubusercontent.com/trackd/Sixel/main/assets/chibi.six
```

## Terminal support

The first conversion in a session asks the terminal what it supports. The answer
decides the protocol and the cell size, so images get the right footprint. Before
that, environment variables give a best guess. Auto prefers Kitty when the terminal
confirms it, then Sixel, then inline images, then text blocks.

| Terminal | Protocol used |
| --- | --- |
| Windows Terminal 1.22+ | Sixel |
| WezTerm | Kitty, Sixel, inline |
| Contour | Kitty, Sixel, Good Image (when enabled) |
| Rio | Kitty, Sixel, inline |
| kitty, Ghostty, Rex | Kitty |
| foot, mlterm, xterm (with Sixel) | Sixel |
| iTerm2 | Kitty, Sixel, inline |
| VS Code | Sixel and inline, with `terminal.integrated.enableImages` on |
| mintty | Sixel, inline (inline only for Windows programs in Git Bash) |
| Konsole | Kitty, Sixel |
| VTE terminals (GNOME Terminal and others) | Sixel when the build enables it |
| conhost, others | Text blocks |

In Zellij (including its own terminal window), Zellij answers the queries and
offers Sixel and Kitty when the terminal behind it supports them. In tmux, expect
blocks unless it passes images through.

## More protocols

- `ConvertTo-Kitty` covers the rest of the Kitty graphics protocol: native GIF
  animation, placements, deletion and Unicode placeholders.
- `ConvertTo-GoodImage` emits the
  [Good Image Protocol](https://github.com/contour-terminal/terminal-good-image-protocol)
  preview. It is never picked automatically; in Contour enable it with
  `images: good_image_protocol: true`.

See `Get-Help <command> -Full` for parameters and examples.

## Using Sixel from another module

`Width` and `Height` on the output give its size in cells. Cast the output to
`[string]` to get the raw protocol text. If your module owns terminal input, call
`[Sixel.Terminal.Compatibility]::SetCellSize(width, height)` rather than letting
Sixel query the terminal.

Without `Width` or `Height` (or with both set to zero), Sixel, Kitty, inline images
and Good Image keep their native
pixel size. Explicit dimensions can upscale or downscale while preserving aspect
ratio; when both are supplied, the image fits within both bounds. Output cell
dimensions round up to include partial cells and Sixel's six-row bands; that
rounding does not resize or pad the source raster.
For example, a 21-pixel-high Sixel image occupies 24 pixels in sixel bands and
reserves two 20-pixel terminal rows for cursor placement, without padding the
bitmap to 40 pixels.

Kitty and Good Image fit bounded previews before encoding, avoiding a full-resolution
transfer for a small display. Native-size and enlarged displays retain source pixels.
Good Image keeps named uploads and `-Passthrough` sources intact. Inline images retain
supported original payloads and delegate scaling to the terminal. Sixel, blocks and
braille need local raster sizing.

On PowerShell 7, small Sixel and Kitty previews of large JPEGs use reduced decoding,
retaining at least four times the final width and height before resizing. This
improves speed but can produce slightly different pixels from decoding the
full-resolution JPEG first.

## Authors

**[@trackd](https://github.com/trackd)**  
**[@ShaunLawrie](https://github.com/ShaunLawrie)**  

## Libraries

- [SixLabors.ImageSharp](https://github.com/SixLabors/ImageSharp) on PowerShell 7
- [PowerShell-ALC](https://github.com/jborean93/PowerShell-ALC) for dependency isolation

## Examples

![Example](./assets/combo_example.png)  
![Example](./assets/cog_xkcd.png)  
