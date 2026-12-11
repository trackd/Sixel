# Sixel

Display images and animated GIFs in your PowerShell terminal. Sixel supports Sixel,
Kitty graphics, iTerm2 inline images, and text blocks or braille, and automatically
chooses a protocol supported by your terminal.

## Install

```powershell
Install-PSResource Sixel
# or
Install-Module Sixel
```

Requires PowerShell 7.6 or newer, or Windows PowerShell 5.1. Image support depends
on your terminal; text blocks are available as a fallback.

## Usage

```powershell
# Display an image 40 columns wide
ConvertTo-Sixel ./photo.png -Width 40

# Display images from the pipeline
Get-ChildItem ./*.png | ConvertTo-Sixel -Width 20

# Load an image from a URL
ConvertTo-Sixel -Url https://raw.githubusercontent.com/trackd/Sixel/main/assets/cog.png

# Choose a text renderer
ConvertTo-Sixel ./photo.png -Protocol Braille -Width 40

# Play an animated GIF; Ctrl+C stops playback
ConvertTo-SixelGif ./animation.gif -Width 30 -LoopCount 2
```

Omit `-Width` and `-Height` to keep the image's original size. Set either to resize
while preserving its aspect ratio. `cts` and `gif` are aliases for
`ConvertTo-Sixel` and `ConvertTo-SixelGif`.

You can also save converted images and display them later:

```powershell
ConvertTo-Sixel ./photo.png -Protocol Sixel | Set-Content photo.six -NoNewline
Get-Content photo.six -Raw
```

For Kitty animation and placements, see
[ConvertTo-Kitty](./docs/en-US/ConvertTo-Kitty.md). The preview
[ConvertTo-GoodImage](./docs/en-US/ConvertTo-GoodImage.md) command supports the
Good Image Protocol in compatible terminals.

Use `Get-Help ConvertTo-Sixel -Examples` for more examples, or
`Get-Help ConvertTo-Sixel -Full` for parameter help.

## Examples

![Images displayed in the terminal](./assets/combo_example.png)
![An image and comic displayed in the terminal](./assets/cog_xkcd.png)

## Authors

- [@trackd](https://github.com/trackd)
- [@ShaunLawrie](https://github.com/ShaunLawrie)

## Libraries

- [SixLabors.ImageSharp](https://github.com/SixLabors/ImageSharp)
- [PowerShell-ALC](https://github.com/jborean93/PowerShell-ALC)
