---
external help file: Sixel.dll-Help.xml
Module Name: Sixel
online version: https://github.com/trackd/Sixel/blob/main/docs/en-US/ConvertTo-GoodImage.md
schema: 2.0.0
---

# ConvertTo-GoodImage

## SYNOPSIS

Converts images to Good Image Protocol escape sequences, with every render option (preview).

## SYNTAX

### Path (Default)

```powershell
ConvertTo-GoodImage [-Path] <String> [-Name <String>] [-Action <String>] [-Format <String>] [-Width <Int32>] [-Height <Int32>] [-CellWidth <Int32>] [-CellHeight <Int32>] [-Alignment <GoodImageAlignment>] [-Resize <GoodImageResize>] [-Layer <GoodImageLayer>] [-Crop <Int32[]>] [-Passthrough] [-UpdateCursor] [-AutoScroll] [-NoCursorMove] [-RequestStatus] [-Header <String[]>] [-Force] [<CommonParameters>]
```

### Stream

```powershell
ConvertTo-GoodImage -Stream <Stream> [-Name <String>] [-Action <String>] [-Format <String>] [-Width <Int32>] [-Height <Int32>] [-CellWidth <Int32>] [-CellHeight <Int32>] [-Alignment <GoodImageAlignment>] [-Resize <GoodImageResize>] [-Layer <GoodImageLayer>] [-Crop <Int32[]>] [-Passthrough] [-UpdateCursor] [-AutoScroll] [-NoCursorMove] [-RequestStatus] [-Header <String[]>] [-Force] [<CommonParameters>]
```

### Url

```powershell
ConvertTo-GoodImage -Url <Uri> [-Timeout <TimeSpan>] [-Name <String>] [-Action <String>] [-Format <String>] [-Width <Int32>] [-Height <Int32>] [-CellWidth <Int32>] [-CellHeight <Int32>] [-Alignment <GoodImageAlignment>] [-Resize <GoodImageResize>] [-Layer <GoodImageLayer>] [-Crop <Int32[]>] [-Passthrough] [-UpdateCursor] [-AutoScroll] [-NoCursorMove] [-RequestStatus] [-Header <String[]>] [-Force] [<CommonParameters>]
```

### Base64

```powershell
ConvertTo-GoodImage -Base64 <String> [-Name <String>] [-Action <String>] [-Format <String>] [-Width <Int32>] [-Height <Int32>] [-CellWidth <Int32>] [-CellHeight <Int32>] [-Alignment <GoodImageAlignment>] [-Resize <GoodImageResize>] [-Layer <GoodImageLayer>] [-Crop <Int32[]>] [-Passthrough] [-UpdateCursor] [-AutoScroll] [-NoCursorMove] [-RequestStatus] [-Header <String[]>] [-Force] [<CommonParameters>]
```

### Render

```powershell
ConvertTo-GoodImage -Name <String> -Render [-Width <Int32>] [-Height <Int32>] [-Alignment <GoodImageAlignment>] [-Resize <GoodImageResize>] [-Layer <GoodImageLayer>] [-Crop <Int32[]>] [-UpdateCursor] [-AutoScroll] [-NoCursorMove] [-RequestStatus] [-Header <String[]>] [-Force] [<CommonParameters>]
```

### Release

```powershell
ConvertTo-GoodImage -Name <String> -Release [-Force] [<CommonParameters>]
```

### Query

```powershell
ConvertTo-GoodImage -QueryLimits [-Force] [<CommonParameters>]
```

### Command

```powershell
ConvertTo-GoodImage -Command <String[]> [-Payload <Byte[]>] [-Force] [<CommonParameters>]
```

## DESCRIPTION

Converts images for display with the Good Image Protocol (preview). This protocol
requires a compatible terminal and is never selected automatically by ConvertTo-Sixel.
In Contour, enable images.good_image_protocol in the terminal configuration.
Use Force to skip compatibility checks.

Omit Width and Height to keep the image's original size. Specify either dimension
to resize while preserving aspect ratio; use Resize to choose a different sizing behavior.
Use Name to upload an image for reuse, Render to display it again, and Release to remove it.

Returns a string that can be displayed, saved with Set-Content, or passed to another command.
Out-String and Out-File format the output for display.

## EXAMPLES

### Example 1: Display a sized image

```powershell
ConvertTo-GoodImage ./assets/cog.png -Width 20
```

Writes the image protocol content for a 20-column image. Use UpdateCursor to request terminal cursor movement.

### Example 2: Upload once and render several ways

```powershell
ConvertTo-GoodImage ./assets/cog.png -Name cog -Action Upload
ConvertTo-GoodImage -Name cog -Render -Width 8 -Height 4
ConvertTo-GoodImage -Name cog -Render -Width 16 -Height 4 -Resize StretchToFill
ConvertTo-GoodImage -Name cog -Release
```

Uploads the image under a name, renders it fitted and stretched, then releases the name.

### Example 3: Crop, center and draw below the text

```powershell
ConvertTo-GoodImage ./assets/cog.png -Name cog -Crop 130,130,210,210 -Width 8 -Height 4 -Alignment MiddleCenter -Layer Below
```

Shows the middle of the image under any text already in those cells.

### Example 4: Let the terminal scale the original PNG

```powershell
ConvertTo-GoodImage ./photo.png -Width 40
```

Sends the PNG unchanged; the terminal fits it into 40 columns.

## PARAMETERS
### -Path

Local image path. FileInfo.FullName binds from the pipeline.

```yaml
Type: String
Parameter Sets: Path
Aliases:FullName

Required: True
Position: 0
Default value: None
Accept pipeline input: True (ByPropertyName)
Accept wildcard characters: False
```

### -Stream

Readable image stream. Seekable streams are rewound; caller-owned streams are never disposed.

```yaml
Type: Stream
Parameter Sets: Stream
Aliases:

Required: True
Position: Named
Default value: None
Accept pipeline input: True (ByValue)
Accept wildcard characters: False
```

### -Url

HTTP or HTTPS image URL.

```yaml
Type: Uri
Parameter Sets: Url
Aliases:Uri

Required: True
Position: Named
Default value: None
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
Default value: 00:00:15
Accept pipeline input: False
Accept wildcard characters: False
```

### -Base64

Base64 encoded image file, optionally with a data URI prefix.

```yaml
Type: String
Parameter Sets: Base64
Aliases:

Required: True
Position: Named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Name

Image name: 1-512 characters of A-Z, a-z, 0-9 and _. With an image source, the image is uploaded under this name (o=u) and, for Display, rendered by it (o=r) instead of sent as a oneshot (o=s). Required with Render and Release. Names are caller-managed; uploading a name again replaces it.

```yaml
Type: String
Parameter Sets: Path, Stream, Url, Base64, Render, Release
Aliases:

Required: False
Position: Named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Render

Displays an image previously uploaded with Name at the cursor position. Use Width and Height to choose its display size.

```yaml
Type: SwitchParameter
Parameter Sets: Render
Aliases:

Required: True
Position: Named
Default value: False
Accept pipeline input: False
Accept wildcard characters: False
```

### -Release

Releases the image stored under Name (o=d). Cells already showing it keep it.

```yaml
Type: SwitchParameter
Parameter Sets: Release
Aliases:

Required: True
Position: Named
Default value: False
Accept pipeline input: False
Accept wildcard characters: False
```

### -QueryLimits

Produces a command that asks the terminal for its image limits. This cmdlet does not read the terminal reply.

```yaml
Type: SwitchParameter
Parameter Sets: Query
Aliases:

Required: True
Position: Named
Default value: False
Accept pipeline input: False
Accept wildcard characters: False
```

### -Command

Raw headers for one DCS ! g sequence, for example 'o=r','n=cog','c=8','r=4'. Boolean headers are names without a value, such as 'u' or 's'. Nothing is validated except the framing.

```yaml
Type: String[]
Parameter Sets: Command
Aliases:

Required: True
Position: Named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Payload

Body for a raw Command, sent Base64 encoded after ;!. At most 16 MB.

```yaml
Type: Byte[]
Parameter Sets: Command
Aliases:

Required: False
Position: Named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Action

Display (default) shows the image: a oneshot (o=s), or upload and render by name when Name is given. Upload only stores it under Name (o=u), for later -Render calls, and moves no cursor.

```yaml
Type: String
Parameter Sets: Path, Stream, Url, Base64
Aliases:

Required: False
Position: Named
Default value: Display
Accept pipeline input: False
Accept wildcard characters: False
```

### -Format

Pixel format of the body: Png (f=4, default), Rgb (f=2) or Rgba (f=3). Raw formats add the pixel width and height (w, h) and are larger.

```yaml
Type: String
Parameter Sets: Path, Stream, Url, Base64
Aliases:

Required: False
Position: Named
Default value: Png
Accept pipeline input: False
Accept wildcard characters: False
```

### -Width

Columns the image occupies (c). With the default ResizeToFit, Width and Height bound the image and the aspect ratio decides the other axis; other resize policies use them as given. 0 leaves the axis to the aspect ratio, or, with Render, to the terminal.

```yaml
Type: Int32
Parameter Sets: Path, Stream, Url, Base64, Render
Aliases:

Required: False
Position: Named
Default value: 0
Accept pipeline input: False
Accept wildcard characters: False
```

### -Height

Rows the image occupies (r). Conversion uses the requested bounds without clamping them to the current terminal viewport.

```yaml
Type: Int32
Parameter Sets: Path, Stream, Url, Base64, Render
Aliases:

Required: False
Position: Named
Default value: 0
Accept pipeline input: False
Accept wildcard characters: False
```

### -CellWidth

Cell width in pixels for sizing, overriding the probed or fallback value.

```yaml
Type: Int32
Parameter Sets: Path, Stream, Url, Base64
Aliases:

Required: False
Position: Named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -CellHeight

Cell height in pixels for sizing, overriding the probed or fallback value.

```yaml
Type: Int32
Parameter Sets: Path, Stream, Url, Base64
Aliases:

Required: False
Position: Named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Alignment

Where the image sits inside its cells (a): TopStart, TopCenter, TopEnd, MiddleStart, MiddleCenter, MiddleEnd, BottomStart, BottomCenter or BottomEnd.

```yaml
Type: GoodImageAlignment
Parameter Sets: Path, Stream, Url, Base64, Render
Aliases:

Required: False
Position: Named
Default value: TopStart
Accept pipeline input: False
Accept wildcard characters: False
```

### -Resize

Controls how the image fits the requested display area: NoResize, ResizeToFit (default), ResizeToFill, or StretchToFill.

```yaml
Type: GoodImageResize
Parameter Sets: Path, Stream, Url, Base64, Render
Aliases:

Required: False
Position: Named
Default value: ResizeToFit
Accept pipeline input: False
Accept wildcard characters: False
```

### -Layer

Below (L=0) draws the image under the text in its cells, Replace (default) instead of it, Above (L=2) over it.

```yaml
Type: GoodImageLayer
Parameter Sets: Path, Stream, Url, Base64, Render
Aliases:

Required: False
Position: Named
Default value: Replace
Accept pipeline input: False
Accept wildcard characters: False
```

### -Crop

Source rectangle x, y, width, height in pixels (x, y, w, h). Only rendering by name can crop, so a crop needs Name. Width or height 0 means to the edge of the image. The cells follow the cropped size.

```yaml
Type: Int32[]
Parameter Sets: Path, Stream, Url, Base64, Render
Aliases:

Required: False
Position: Named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Passthrough

Keeps the original image resolution when displaying a smaller preview. Named images and upload operations already keep their original resolution.

```yaml
Type: SwitchParameter
Parameter Sets: Path, Stream, Url, Base64
Aliases:

Required: False
Position: Named
Default value: False
Accept pipeline input: False
Accept wildcard characters: False
```

### -UpdateCursor

Asks the terminal to move the cursor below the image (u). No cursor movement is requested by default. Contour keeps the image's column; the specification says column 1.

```yaml
Type: SwitchParameter
Parameter Sets: Path, Stream, Url, Base64, Render
Aliases:

Required: False
Position: Named
Default value: False
Accept pipeline input: False
Accept wildcard characters: False
```

### -AutoScroll

Lets the terminal scroll the page when the image extends below it (l). Placed images as tall as the page get u and l automatically.

```yaml
Type: SwitchParameter
Parameter Sets: Path, Stream, Url, Base64, Render
Aliases:

Required: False
Position: Named
Default value: False
Accept pipeline input: False
Accept wildcard characters: False
```

### -NoCursorMove

Requests that displaying the image leave the cursor in place.

```yaml
Type: SwitchParameter
Parameter Sets: Path, Stream, Url, Base64, Render
Aliases:

Required: False
Position: Named
Default value: False
Accept pipeline input: False
Accept wildcard characters: False
```

### -RequestStatus

Requests a success or error reply for each operation. Replies arrive as terminal input and are not returned by this cmdlet.

```yaml
Type: SwitchParameter
Parameter Sets: Path, Stream, Url, Base64, Render
Aliases:

Required: False
Position: Named
Default value: False
Accept pipeline input: False
Accept wildcard characters: False
```

### -Header

Extra raw headers appended to the last operation. A later header overrides an earlier one, so this can replace any computed value.

```yaml
Type: String[]
Parameter Sets: Path, Stream, Url, Base64, Render
Aliases:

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
Default value: False
Accept pipeline input: False
Accept wildcard characters: False
```

### CommonParameters


This cmdlet supports the common parameters: Debug, ErrorAction, ErrorVariable, InformationAction, InformationVariable, OutBuffer, OutVariable, PipelineVariable, Verbose, WarningAction, and WarningVariable.

## INPUTS

### System.IO.FileInfo

FullName binds to Path.

### System.IO.Stream

Binds to Stream.

## OUTPUTS

### System.String

Good Image Protocol escape sequences. Image output also has Width, Height (cells), PixelWidth, PixelHeight and Name note properties.

## NOTES

This command supports a preview protocol that may change. It is never selected automatically.

## RELATED LINKS

[Good Image Protocol specification](https://github.com/contour-terminal/terminal-good-image-protocol)

[ConvertTo-Sixel](ConvertTo-Sixel.md)
