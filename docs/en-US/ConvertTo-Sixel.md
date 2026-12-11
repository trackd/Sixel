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

Converts images for display in the terminal, automatically choosing a supported
image protocol. Use Protocol to select one yourself, including text blocks or braille.

Specify Width or Height to resize an image while preserving its aspect ratio.
Omit both dimensions to keep its original size.

Windows PowerShell 5.1 supports BMP, GIF, JPEG, PNG, and TIFF input. Animated inline
images require PowerShell 7; use ConvertTo-SixelGif or ConvertTo-Kitty -Animate for
GIF animation on Windows PowerShell 5.1.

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

Displays the image using the preview Good Image Protocol in a compatible terminal.
In Contour, enable `images.good_image_protocol` in the terminal configuration.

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

Image width in terminal columns. Resizes while preserving aspect ratio. When Height is also specified, the image fits within both bounds. Omit both dimensions or set them to zero to keep the original size.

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

Image height in terminal rows. Resizes while preserving aspect ratio. When Width is also specified, the image fits within both bounds. Omit both dimensions or set them to zero to keep the original size.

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

Skips terminal compatibility checks. Use this when you know the terminal supports the requested protocol or operation.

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

Selects Sixel, InlineImageProtocol, KittyGraphicsProtocol, Blocks, Braille, or GoodImageProtocol (preview). By default, a supported protocol is selected automatically. GoodImageProtocol requires a compatible terminal and must be selected explicitly.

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

Maximum time allowed to download an image. The default is 15 seconds. Stopping the pipeline cancels a pending download.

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
