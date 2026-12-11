---
external help file: Sixel.dll-Help.xml
Module Name: Sixel
online version: https://github.com/trackd/Sixel/blob/main/docs/zh-CN/ConvertTo-GoodImage.md
schema: 2.0.0
---

# ConvertTo-GoodImage

## SYNOPSIS

将图像转换为 Good Image Protocol 转义序列，并提供所有渲染选项（预览）。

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

将图像转换为 Good Image Protocol（预览）格式，以便在兼容的终端中显示。
ConvertTo-Sixel 不会自动选择此协议。在 Contour 的终端配置中启用
images.good_image_protocol 即可使用。使用 Force 可跳过兼容性检查。

省略 Width 和 Height 时，保持图像的原始尺寸。指定其中一个参数可按比例调整大小；
使用 Resize 可选择其他缩放方式。使用 Name 上传图像以便重复使用，
Render 再次显示已上传的图像，Release 删除图像。

返回的字符串可以显示、使用 Set-Content 保存或传递给其他命令。
Out-String 和 Out-File 会将输出格式化后显示。

## EXAMPLES

### 示例 1：显示指定大小的图像

```powershell
ConvertTo-GoodImage ./assets/cog.png -Width 20
```

生成 20 列宽图像的协议内容。使用 UpdateCursor 可请求终端移动光标。

### 示例 2：上传一次，以多种方式渲染

```powershell
ConvertTo-GoodImage ./assets/cog.png -Name cog -Action Upload
ConvertTo-GoodImage -Name cog -Render -Width 8 -Height 4
ConvertTo-GoodImage -Name cog -Render -Width 16 -Height 4 -Resize StretchToFill
ConvertTo-GoodImage -Name cog -Release
```

以某个名称上传图像，分别以适配和拉伸方式渲染，然后释放该名称。

### 示例 3：裁剪、居中并绘制在文本下方

```powershell
ConvertTo-GoodImage ./assets/cog.png -Name cog -Crop 130,130,210,210 -Width 8 -Height 4 -Alignment MiddleCenter -Layer Below
```

在这些单元格中已有的文本下方显示图像的中间部分。

### 示例 4：由终端缩放原始 PNG

```powershell
ConvertTo-GoodImage ./photo.png -Width 40
```

原样发送 PNG；由终端将其适配到 40 列。

## PARAMETERS
### -Path

本地图像路径。FileInfo.FullName 可从管道绑定。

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

可读取的图像流。可定位的流会被重置到开头；调用方拥有的流不会被释放。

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

HTTP 或 HTTPS 图像 URL。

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

下载图像所允许的最长时间，默认为 15 秒。停止管道会取消正在进行的下载。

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

Base64 编码的图像文件，可带 data URI 前缀。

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

图像名称：1 到 512 个 A-Z、a-z、0-9 和 _ 字符。与图像来源一起使用时，图像以此名称上传（o=u），并在 Display 时按名称渲染（o=r），而不是作为一次性操作（o=s）发送。Render 和 Release 需要此参数。名称由调用方管理；再次上传同一名称会替换原图像。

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

在光标位置显示之前使用 Name 上传的图像。使用 Width 和 Height 选择显示尺寸。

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

释放以 Name 存储的图像（o=d）。已经显示该图像的单元格会保留它。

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

生成用于查询终端图像限制的命令。此 cmdlet 不读取终端回复。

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

一个 DCS ! g 序列的原始头部，例如 'o=r','n=cog','c=8','r=4'。布尔头部是不带值的名称，例如 'u' 或 's'。除封装外不做任何校验。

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

原始 Command 的主体，以 Base64 编码后放在 ;! 之后发送。最大 16 MB。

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

Display（默认）显示图像：一次性操作（o=s），或在指定 Name 时按名称上传并渲染。Upload 只以 Name 存储图像（o=u），供之后的 -Render 调用使用，不移动光标。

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

主体的像素格式：Png（f=4，默认）、Rgb（f=2）或 Rgba（f=3）。原始格式会附加像素宽度和高度（w、h），且数据更大。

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

图像占用的列数（c）。使用默认的 ResizeToFit 时，Width 和 Height 限定图像范围，由宽高比决定另一个轴；其他缩放策略按给定值使用。0 表示该轴由宽高比决定，与 Render 一起使用时由终端决定。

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

图像占用的行数（r）。转换使用请求的边界，不根据当前终端视口高度进行限制。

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

计算尺寸时使用的单元格像素宽度，覆盖探测值或后备值。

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

计算尺寸时使用的单元格像素高度，覆盖探测值或后备值。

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

图像在其单元格内的位置（a）：TopStart、TopCenter、TopEnd、MiddleStart、MiddleCenter、MiddleEnd、BottomStart、BottomCenter 或 BottomEnd。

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

控制图像如何适配请求的显示区域：NoResize、ResizeToFit（默认）、ResizeToFill 或 StretchToFill。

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

Below（L=0）将图像绘制在其单元格中的文本下方，Replace（默认）取代文本，Above（L=2）绘制在文本上方。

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

以像素表示的源矩形 x、y、宽度、高度（x、y、w、h）。只有按名称渲染才能裁剪，因此裁剪需要 Name。宽度或高度为 0 表示延伸到图像边缘。单元格按裁剪后的尺寸计算。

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

显示较小的预览时仍保留图像的原始分辨率。命名图像和上传操作已默认保留原始分辨率。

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

要求终端将光标移到图像下方（u）。默认不请求移动光标。Contour 保持图像所在的列；规范规定为第 1 列。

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

当图像超出页面底部时，允许终端滚动页面（l）。与页面等高的放置图像会自动获得 u 和 l。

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

请求在显示图像后保持光标位置不变。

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

为每个操作请求成功或错误回复。回复以终端输入的形式到达，不会由此 cmdlet 返回。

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

追加到最后一个操作的额外原始头部。后出现的头部会覆盖先前的头部，因此可以替换任何计算出的值。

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

跳过终端兼容性检查。仅当你确认终端支持所请求的协议或操作时使用。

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


此 cmdlet 支持以下通用参数：Debug、ErrorAction、ErrorVariable、InformationAction、InformationVariable、OutBuffer、OutVariable、PipelineVariable、Verbose、WarningAction 和 WarningVariable。

## INPUTS

### System.IO.FileInfo

FullName 绑定到 Path。

### System.IO.Stream

绑定到 Stream。

## OUTPUTS

### System.String

Good Image Protocol 转义序列。图像输出还带有 Width、Height（单元格）、PixelWidth、PixelHeight 和 Name 注释属性。

## NOTES

此命令支持的协议仍处于预览阶段，可能发生变化，且不会被自动选择。

## RELATED LINKS

[Good Image Protocol 规范](https://github.com/contour-terminal/terminal-good-image-protocol)

[ConvertTo-Sixel](ConvertTo-Sixel.md)
