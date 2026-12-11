---
external help file: Sixel.dll-Help.xml
Module Name: Sixel
online version: https://github.com/trackd/Sixel/blob/main/docs/en-US/ConvertTo-Sixel.md
schema: 2.0.0
---

# ConvertTo-Sixel

## SYNOPSIS

Converts an image to Sixel, Kitty, InlineImage, Blocks, Braille or the Good Image Protocol (preview).  
To display in the console  

## SYNTAX

### Path (Default)

```powershell
ConvertTo-Sixel [-Path] <String> [-MaxColors <int>] [-Width <int>] [-Height <int>] [-Force] [<CommonParameters>]
```

### Url

```powershell
ConvertTo-Sixel -Url <Uri> [-MaxColors <int>] [-Width <int>] [-Height <int>] [-Force] [-Timeout <TimeSpan>] [<CommonParameters>]
```

### Stream

```powershell
ConvertTo-Sixel -Stream <Stream> [-MaxColors <int>] [-Width <int>] [-Height <int>] [-Force] [<CommonParameters>]
```

### InputObject

```powershell
ConvertTo-Sixel -InputObject <String> [-MaxColors <int>] [-Width <int>] [-Height <int>] [-Force] [<CommonParameters>]
```

## DESCRIPTION

The `ConvertTo-Sixel` converts an image to display in the console.  

Windows PowerShell 5.1 uses System.Drawing for BMP, GIF, JPEG, PNG, and TIFF input.
Static Sixel, Kitty, and inline output are supported. Animated inline images require
PowerShell 7; use ConvertTo-SixelGif or ConvertTo-Kitty -Animate for GIF animation on
Windows PowerShell. PowerShell 7 retains ImageSharp and its additional input formats.

## EXAMPLES

### -------------------------- EXAMPLE 1 --------------------------

```powershell
PS C:\> ConvertTo-Sixel -Url 'https://imgs.xkcd.com/comics/git_commit.png'
```

Converts the xkcd.  

### -------------------------- EXAMPLE 2 --------------------------

```powershell
PS C:\> ConvertTo-Sixel -Path C:\files\smiley.png
```

Converts a local file.  

### -------------------------- EXAMPLE 3 --------------------------

```powershell
PS C:\> ConvertTo-Sixel -Path C:\files\smiley.png -Width 20 -Protocol GoodImageProtocol
```

Preview: draws the image with the Good Image Protocol (`DCS ! g`) in a terminal that lists
code 90 in its DA1 reply, such as Contour with `images: good_image_protocol: true`.  

## PARAMETERS

### -Path

A path to a local image.  

```yaml
Type: String
Parameter Sets: Path
Aliases: FullName

Required: True
Position: 0
Default value: None
Accept pipeline input: True (ByPropertyName)
Accept wildcard characters: False
```

### -Url

A URL of the image.  

```yaml
Type: Uri
Parameter Sets: Url
Aliases: Uri

Required: True
Position: Named
Default value: None
Accept pipeline input: True
Accept wildcard characters: False
```

### -Stream

A stream of an image.  

```yaml
Type: Stream
Parameter Sets: Stream
Aliases: RawContentStream, FileStream, InputStream, ContentStream

Required: True
Position: Named
Default value: None
Accept pipeline input: True
Accept wildcard characters: False
```

### -InputObject

InputObject from Pipeline, can be filepath or base64 encoded string of an image.  

```yaml
Type: String
Parameter Sets: InputObject
Aliases: 

Required: True
Position: Named
Default value: None
Accept pipeline input: True
Accept wildcard characters: False
```

### -MaxColors

The maximum number of colors to use in a sixel image.  
Max is 256 colors.  
(only applicable to sixel protocol)  

```yaml
Type: int
Parameter Sets: (All)
Aliases: None

Required: False
Position: Named
Default value: 256
Accept pipeline input: False
Accept wildcard characters: False
```

### -Width

Width of the image in character cells, the height will be scaled to maintain aspect ratio.  

An explicit positive dimension can enlarge or shrink the image. If Width and Height are both omitted or zero, the source keeps its native pixel size; occupied cells are rounded up without resizing the raster.

if both Width and Height are given then it will clamp to the smaller.  

```yaml
Type: int
Parameter Sets: (All)
Aliases: CellWidth

Required: False
Position: Named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Height

Height of the image in character cells, the width will be scaled to maintain aspect ratio.  
An explicit positive dimension can enlarge or shrink the image. If Width and Height are both omitted or zero, the source keeps its native pixel size.
if both Width and Height are given then it will clamp to the smaller.  

```yaml
Type: int
Parameter Sets: (All)
Aliases: CellWidth

Required: False
Position: Named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Force

Attempt conversion even if the terminal does not support the selected protocol, and skip automatic terminal probing. Uses cached/environment information and fallback cell sizing when measurements are unavailable. Does not consume the session's first probe attempt.

```yaml
Type: SwitchParameter
Parameter Sets: (All)
Aliases:

Required: False
Position: Named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Protocol

Select the image protocol to output.  
Supports Sixel, InlineImageProtocol, KittyGraphicsProtocol, Blocks, Braille and
GoodImageProtocol (preview)  

It will attempt to autoselect the supported image protocol for your terminal.  
GoodImageProtocol is a preview of an alpha specification and is never autoselected. It needs
the terminal to list code 90 in its DA1 reply, or -Force. The image is sent as one PNG
(o=s,f=4) with its cell size and top-left alignment. Native size is preserved by default; explicit dimensions enable fit-to-cell resizing.

```yaml
Type: ImageProtocol
Parameter Sets: (All)
Aliases:

Required: False
Position: Named
Default value: ImageProtocol.Auto
Accept pipeline input: False
Accept wildcard characters: False
```

### -Timeout

Timeout for webrequest

```yaml
Type: TimeSpan
Parameter Sets: Url
Aliases:

Required: False
Position: Named
Default value: 15
Accept pipeline input: False
Accept wildcard characters: False
```

## INPUTS

### System.String

Path, url, Base64 String, Stream of an image file  

## OUTPUTS

### System.String

A sixel string  

## NOTES

This will only work if your terminal supports sixel images.  

## RELATED LINKS
