---
external help file: Sixel.dll-Help.xml
Module Name: Sixel
online version: https://github.com/trackd/Sixel/blob/main/docs/zh-CN/ConvertTo-Sixel.md
schema: 2.0.0
---

# ConvertTo-Sixel

## SYNOPSIS

将图像转换为 Sixel、Kitty、InlineImage、Blocks、Braille 或 Good Image Protocol（预览）。
用于在控制台中显示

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

将图像转换为可在终端中显示的内容，并自动选择受支持的图像协议。
也可以使用 Protocol 手动选择协议，包括文本方块或盲文。

指定 Width 或 Height 可在保持宽高比的前提下调整大小。
省略这两个参数时，保持图像的原始尺寸。

Windows PowerShell 5.1 支持 BMP、GIF、JPEG、PNG 和 TIFF 输入。内联动画图像需要
PowerShell 7；在 Windows PowerShell 5.1 中播放 GIF 时，请使用 ConvertTo-SixelGif
或 ConvertTo-Kitty -Animate。

## EXAMPLES

### -------------------------- 示例 1 --------------------------

```powershell
PS C:\> ConvertTo-Sixel -Url 'https://imgs.xkcd.com/comics/git_commit.png'
```

转换 xkcd 图像。

### -------------------------- 示例 2 --------------------------

```powershell
PS C:\> ConvertTo-Sixel -Path C:\files\smiley.png
```

转换本地文件。

### -------------------------- 示例 3 --------------------------

```powershell
PS C:\> ConvertTo-Sixel -Path C:\files\smiley.png -Width 20 -Protocol GoodImageProtocol
```

使用预览版 Good Image Protocol 在兼容的终端中显示图像。
在 Contour 的终端配置中启用 `images.good_image_protocol` 即可使用。

## PARAMETERS

### -Path

本地图像的路径。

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

图像的 URL。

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

图像的流。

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

来自管道的 InputObject，可以是文件路径或图像的 base64 编码字符串。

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

在 sixel 图像中使用的最大颜色数。
最大为 256 色。
（仅适用于 sixel 协议）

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

图像宽度（终端列数）。调整大小时保持宽高比。同时指定 Height 时，图像会适配两个参数限定的范围。省略这两个参数或将它们设为零时，保持原始尺寸。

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

图像高度（终端行数）。调整大小时保持宽高比。同时指定 Width 时，图像会适配两个参数限定的范围。省略这两个参数或将它们设为零时，保持原始尺寸。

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

跳过终端兼容性检查。仅当你确认终端支持所请求的协议或操作时使用。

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

选择 Sixel、InlineImageProtocol、KittyGraphicsProtocol、Blocks、Braille 或 GoodImageProtocol（预览）。默认自动选择受支持的协议。GoodImageProtocol 需要兼容的终端，且必须手动选择。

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

下载图像所允许的最长时间，默认为 15 秒。停止管道会取消正在进行的下载。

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

图像文件的路径、URL、Base64 字符串、流

## OUTPUTS

### System.String

一个 sixel 字符串

## NOTES

仅当你的终端支持 sixel 图像时，此命令才有效。

## RELATED LINKS
