# Sixel

A module that lets you convert images to Sixel, Inline Images Protocol, Kitty Graphics Protocol.  

PowerShell 7 uses ImageSharp for bmp, gif, jpeg, pbm, png, tiff, tga, and webp input.
Windows PowerShell 5.1 uses the built-in System.Drawing/GDI+ codecs for bmp, gif,
jpeg, png, and tiff. Its runtime dependencies are provided by .NET Framework and
Windows PowerShell; no additional dependency DLLs are bundled for Windows PowerShell.

## Install

```powershell
Install-Module Sixel
# or
Install-PSResource Sixel
```

## Requirements

This module supports Windows PowerShell 5.1 and PowerShell 7.6 or newer (.NET 10).

Both engines support static Sixel, Kitty, and inline images. Windows PowerShell
also supports GIF frames through `ConvertTo-SixelGif` and `ConvertTo-Kitty -Animate`.
Animated inline images and APNG/WebP decoding require PowerShell 7. Resampling and
palette quantization differ between the two image backends, so encoded bytes and
some edge pixels can differ. On .NET Framework, image-taking helper overloads use
System.Drawing types instead of ImageSharp types; cmdlet parameters are unchanged.

Windows Terminal supports Sixel from version 1.22.  

VSCode 1.101+, also requires "Enable Images","Windows Enable Conpty", "Windows Use Conpty Dll" enabled.  

There is an example sixel file in the ./assets folder that can be used for testing  

```powershell
# test sixel
Invoke-RestMethod https://raw.githubusercontent.com/trackd/Sixel/refs/heads/main/assets/chibi.six
```

## Using Sixel from another module

Image converters return strings with size metadata. Assignment, string casts,
pipeline consumers, and `Set-Content -NoNewline` receive the unwrapped protocol
content. TextMate and Fullscreen can place that content using their own renderer.

For default PowerShell 7 display, an image format view reserves space and positions
the cursor after the image. This happens at formatting time, without terminal
queries or mode changes. Redirected output and images that do not fit the current
viewport use the original payload and the protocol's native scrolling behavior.
`Out-String` and `Out-File` invoke formatting; use a string cast or `Set-Content`
when saving the original protocol content. Explicit cursor controls, raw commands,
uploads, Kitty references, tmux passthrough and Unicode placeholders retain their
own behavior and are not given automatic display placement.
Windows PowerShell 5.1 retains native string display because its custom formatter
can split image escape sequences as if they were printable text.

`Width` and `Height` report the output footprint in cells, using the cell metrics
available during conversion. Sixel height conservatively includes its final
six-pixel band; the visible painted area can be smaller. Pixel sizing uses exact
integer ratios to fit the requested bounds. A terminal probe measures cell size;
`[Sixel.Terminal.Compatibility]::SetCellSize(width, height)` supplies it when a
parent renderer owns terminal input. With no measurement, the fallback is 10x20
pixels per cell. After a viewport change, an eligible standalone conversion can
refresh a previously completed probe. After a font change that keeps the same
cell grid, explicitly refresh while owning input. A parent renderer can instead
supply updated metrics before converting. A fallback
cannot guarantee the physical footprint in a terminal with different cell sizes.

## Kitty preview

`ConvertTo-Kitty` provides a separate preview of the Kitty wire protocol,
including native GIF animation (plus APNG/WebP on PowerShell 7), placements, deletion,
composition, and Unicode placeholders. Explicit client APIs provide reply parsing,
disposable local transfers, and cleanup of session-owned images.
The existing `ConvertTo-Sixel` Kitty path remains available for comparison.

```powershell
ConvertTo-Kitty ./assets/cog.png -Width 20 -ImageId 42
```

See `Get-Help ConvertTo-Kitty -Full` for parameters and examples.
See the [Kitty guide](docs/kitty-preview.md) and [active terminal compatibility results](docs/terminal-compatibility.md)
for query contracts, resource ownership and measured terminal limitations.

## Good Image Protocol preview

`ConvertTo-Sixel -Protocol GoodImageProtocol` emits the
[Good Image Protocol](https://github.com/contour-terminal/terminal-good-image-protocol)
(`DCS ! g`): a cell-bound PNG with fit, alignment and layer policies. The specification
is alpha and may change, so it is never chosen automatically; it is used only when asked
for, after the terminal lists code 90 in its DA1 reply (or with `-Force`). In Contour it
must be enabled with `images: good_image_protocol: true`.
`ConvertTo-GoodImage` exposes the rest of the protocol: named upload, render and release,
crop, alignment, resize policy, layer, raw RGB/RGBA, PNG passthrough and the limits query.
`[Sixel.Protocols.GoodImageSession]` does the same for applications that read status replies.

```powershell
[Sixel.Terminal.Compatibility]::RefreshTerminalInfo() | Out-Null
[Sixel.Terminal.Compatibility]::TerminalSupportsGoodImageProtocol()
ConvertTo-Sixel ./assets/cog.png -Width 20 -Protocol GoodImageProtocol
ConvertTo-GoodImage ./assets/cog.png -Name cog -Width 8 -Height 4 -Alignment MiddleCenter -Layer Below
```

See `Get-Help ConvertTo-GoodImage -Full` for parameters and examples.

## Authors

**[@trackd](https://github.com/trackd)**  
**[@ShaunLawrie](https://github.com/ShaunLawrie)**  

## Libraries

- [Sixlabors.Imagesharp](https://github.com/SixLabors/ImageSharp) [Apache2.0](https://github.com/SixLabors/ImageSharp/blob/main/LICENSE)  

## ALC

[PowerShell-ALC](https://github.com/jborean93/PowerShell-ALC)  

## examples

![Example](./assets/combo_example.png)  
![Example](./assets/cog_xkcd.png)  
