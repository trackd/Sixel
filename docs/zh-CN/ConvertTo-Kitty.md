---
external help file: Sixel.dll-Help.xml
Module Name: Sixel
online version: https://github.com/trackd/Sixel/blob/main/docs/zh-CN/ConvertTo-Kitty.md
schema: 2.0.0
---

# ConvertTo-Kitty

## SYNOPSIS

将图像和控制操作转换为 Kitty 图形转义序列（预览）。

## SYNTAX

### Path (Default)

```powershell
ConvertTo-Kitty [-Path] <String> [-Action <String>] [-Format <String>] [-Width <Int32>] [-Height <Int32>] [-ImageId <UInt32>] [-ImageNumber <UInt32>] [-PlacementId <UInt32>] [-Quiet <Int32>] [-NoCursorMove] [-Tmux] [-ChunkSize <Int32>] [-Control <String[]>] [-CellWidth <Int32>] [-CellHeight <Int32>] [-Compress] [-Animate] [-UnicodePlaceholder] [-Force] [<CommonParameters>]
```

### Stream

```powershell
ConvertTo-Kitty -Stream <Stream> [-Action <String>] [-Format <String>] [-Width <Int32>] [-Height <Int32>] [-ImageId <UInt32>] [-ImageNumber <UInt32>] [-PlacementId <UInt32>] [-Quiet <Int32>] [-NoCursorMove] [-Tmux] [-ChunkSize <Int32>] [-Control <String[]>] [-CellWidth <Int32>] [-CellHeight <Int32>] [-Compress] [-Animate] [-UnicodePlaceholder] [-Force] [<CommonParameters>]
```

### Url

```powershell
ConvertTo-Kitty -Url <Uri> [-Timeout <TimeSpan>] [-Action <String>] [-Format <String>] [-Width <Int32>] [-Height <Int32>] [-ImageId <UInt32>] [-ImageNumber <UInt32>] [-PlacementId <UInt32>] [-Quiet <Int32>] [-NoCursorMove] [-Tmux] [-ChunkSize <Int32>] [-Control <String[]>] [-CellWidth <Int32>] [-CellHeight <Int32>] [-Compress] [-Animate] [-UnicodePlaceholder] [-Force] [<CommonParameters>]
```

### Base64

```powershell
ConvertTo-Kitty -Base64 <String> [-Action <String>] [-Format <String>] [-Width <Int32>] [-Height <Int32>] [-ImageId <UInt32>] [-ImageNumber <UInt32>] [-PlacementId <UInt32>] [-Quiet <Int32>] [-NoCursorMove] [-Tmux] [-ChunkSize <Int32>] [-Control <String[]>] [-CellWidth <Int32>] [-CellHeight <Int32>] [-Compress] [-Animate] [-UnicodePlaceholder] [-Force] [<CommonParameters>]
```

### Command

```powershell
ConvertTo-Kitty -Command <String[]> [-Payload <Byte[]>] [-Tmux] [-ChunkSize <Int32>] [-Force] [<CommonParameters>]
```

### Reference

```powershell
ConvertTo-Kitty -Reference <String> [-Medium <String>] [-Action <String>] [-Format <String>] [-Width <Int32>] [-Height <Int32>] [-ImageId <UInt32>] [-ImageNumber <UInt32>] [-PlacementId <UInt32>] [-Quiet <Int32>] [-NoCursorMove] [-Tmux] [-ChunkSize <Int32>] [-Control <String[]>] [-Force] [<CommonParameters>]
```

## DESCRIPTION

将图像转换为 Kitty 图形序列，以便在兼容的终端中显示。
支持图像上传、放置、动画、Unicode 占位符和原始协议命令。
可用功能取决于终端；使用 Force 可跳过兼容性检查。

省略 Width 和 Height 时，按图像的原始尺寸显示。指定其中一个参数可按比例调整大小；
同时指定两个参数时，图像会在保持宽高比的前提下适配指定范围。
输出的 Width 和 Height 表示显示尺寸（终端单元格），
PixelWidth 和 PixelHeight 表示转换后图像的像素尺寸。

返回的字符串可以显示、保存或传递给其他命令。
使用 Command 可放置或删除已上传的图像等。

## EXAMPLES

### 示例 1：显示指定大小的图像

```powershell
ConvertTo-Kitty ./assets/cog.png -Width 20 -CellWidth 10 -CellHeight 20
```

以 20 列宽显示图像。

### 示例 2：上传一次，放置两次

```powershell
ConvertTo-Kitty ./assets/cog.png -Action Transmit -ImageId 42
ConvertTo-Kitty -Command 'a=p','i=42','p=1','c=10'
ConvertTo-Kitty -Command 'a=p','i=42','p=2','c=20'
```

为同一个已上传的图像创建两个独立的放置。

### 示例 3：原生 GIF 动画

```powershell
ConvertTo-Kitty ./animation.gif -ImageId 42 -Width 30 -Animate
ConvertTo-Kitty -Command 'a=a','i=42','s=1'
ConvertTo-Kitty -Command 'a=d','d=I','i=42'
```

启动动画、停止动画，然后删除其放置和图像数据。

### 示例 4：通过 tmux 使用 Unicode 占位符

```powershell
ConvertTo-Kitty ./assets/cog.png -ImageId 42 -Width 20 -UnicodePlaceholder -Tmux
```

需要终端支持占位符，并配置 tmux 透传。

## PARAMETERS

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

### -Command

完整的、区分大小写的传输控制，例如 'a=p','i=42','c=20'。编码器负责分块封装，并默认使用 q=2（a=q 时为 q=0）。Contour 功能查询（带 e=<action> 的 a=q，例如 'a=q','i=1','e=p','c=1','z=1'）以占位值列出键，不携带负载，并跳过值检查。可与 Payload、Tmux 和 Force 一起使用。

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

直接原始命令的未压缩图像字节，或引用命令的 UTF-8 文件名/共享内存名称。如果直接传输指定了 o=z，编码器会压缩这些字节。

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

### -Reference

终端侧的文件名或共享内存名称。不会创建、读取、检查或删除本地文件。临时文件和共享内存传输允许终端删除所引用的资源。

```yaml
Type: String
Parameter Sets: Reference
Aliases:
Required: True
Position: Named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Medium

引用传输介质：File（默认）、TemporaryFile 或 SharedMemory。

```yaml
Type: String
Parameter Sets: Reference
Aliases:
Required: False
Position: Named
Default value: File
Accept pipeline input: False
Accept wildcard characters: False
```

### -Action

图像/引用操作：TransmitAndDisplay（默认）、Transmit、Query 或 Frame。其他操作请使用 Command。Query 需要图像 ID，并默认使用 Quiet 0，以便终端回复。

```yaml
Type: String
Parameter Sets: Path, Stream, Url, Base64, Reference
Aliases:
Required: False
Position: Named
Default value: TransmitAndDisplay
Accept pipeline input: False
Accept wildcard characters: False
```

### -Format

Png、Rgb（24 位）或 Rgba（32 位）。RGB 丢弃 alpha；RGBA 为每个像素携带红、绿、蓝和透明度字节。省略时，解码后的图像使用 PNG。引用数据必须已是该格式，默认为 PNG。

```yaml
Type: String
Parameter Sets: Path, Stream, Url, Base64, Reference
Aliases:
Required: False
Position: Named
Default value: Png
Accept pipeline input: False
Accept wildcard characters: False
```

### -Width

请求的图像宽度（终端列数）。与 Height 一起使用时，在保持宽高比的前提下适配两个参数限定的范围。对于 Reference，设置显示宽度。

```yaml
Type: Int32
Parameter Sets: Path, Stream, Url, Base64, Reference
Aliases:
Required: False
Position: Named
Default value: 0
Accept pipeline input: False
Accept wildcard characters: False
```

### -Height

请求的图像高度（终端行数）。与 Width 一起使用时，在保持宽高比的前提下适配两个参数限定的范围。对于 Reference，设置显示高度。

```yaml
Type: Int32
Parameter Sets: Path, Stream, Url, Base64, Reference
Aliases:
Required: False
Position: Named
Default value: 0
Accept pipeline input: False
Accept wildcard characters: False
```

### -CellWidth

计算尺寸时使用的单元格像素宽度。默认使用缓存的被动终端尺寸或模块后备值。不会查询终端。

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

计算尺寸时使用的单元格像素高度。默认使用缓存的被动终端尺寸或模块后备值。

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

### -ImageId

显式的图像标识符。Animate 和 UnicodePlaceholder 需要它。与 ImageNumber 互斥。

```yaml
Type: UInt32
Parameter Sets: Path, Stream, Url, Base64, Reference
Aliases:
Required: False
Position: Named
Default value: 0
Accept pipeline input: False
Accept wildcard characters: False
```

### -ImageNumber

客户端图像编号 I。终端会分配自己的 ID。与 ImageId 互斥。

```yaml
Type: UInt32
Parameter Sets: Path, Stream, Url, Base64, Reference
Aliases:
Required: False
Position: Named
Default value: 0
Accept pipeline input: False
Accept wildcard characters: False
```

### -PlacementId

放置标识符。占位符文本仅支持低 24 位范围。

```yaml
Type: UInt32
Parameter Sets: Path, Stream, Url, Base64, Reference
Aliases:
Required: False
Position: Named
Default value: 0
Accept pipeline input: False
Accept wildcard characters: False
```

### -Quiet

2 抑制对编码后图像命令的回复（默认值，Query 除外，其默认值为 0）；1 允许错误回复；0 允许所有回复。转换器会读取它自己的延迟探测回复，但不会读取对返回的图像/控制序列的回复。只有在你的应用程序拥有终端输入时才请求这些回复。

```yaml
Type: Int32
Parameter Sets: Path, Stream, Url, Base64, Reference
Aliases:
Required: False
Position: Named
Default value: 2
Accept pipeline input: False
Accept wildcard characters: False
```

### -Compress

在直接传输前应用 RFC 1950 zlib 压缩。引用则改用 Control 'o=z' 传递已压缩的数据。

```yaml
Type: SwitchParameter
Parameter Sets: Path, Stream, Url, Base64
Aliases:
Required: False
Position: Named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Animate

将合并后的动画帧转换为原生 Kitty 动画，保留帧延迟和循环次数。两种运行时都支持 GIF，PowerShell 7 还支持动画 PNG/WebP。需要 ImageId。其他来源可通过 Frame/Command 提交。

```yaml
Type: SwitchParameter
Parameter Sets: Path, Stream, Url, Base64
Aliases:
Required: False
Position: Named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -UnicodePlaceholder

创建虚拟放置并追加其 Unicode 文本网格。需要 ImageId。结束于网格下方的第一列，并重置前景色/下划线颜色。最多 297 行和 297 列。

```yaml
Type: SwitchParameter
Parameter Sets: Path, Stream, Url, Base64
Aliases:
Required: False
Position: Named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -NoCursorMove

为放置设置 C=1。不能与 UnicodePlaceholder 组合使用。否则普通放置遵循终端的光标移动规则。

```yaml
Type: SwitchParameter
Parameter Sets: Path, Stream, Url, Base64, Reference
Aliases:
Required: False
Position: Named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Tmux

将每个图形数据包包装在 tmux 透传中。占位符文本保留在包装之外。tmux 会话必须允许透传。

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

### -ChunkSize

每个直接传输数据包中 base64 字符的最大数量。必须是 4 到 4096 之间的 4 的倍数。较小的值可适应传输限制；引用名称始终是单个数据包。这不会启用 GNU Screen 透传。

```yaml
Type: Int32
Parameter Sets: (All)
Aliases:
Required: False
Position: Named
Default value: 4096
Accept pipeline input: False
Accept wildcard characters: False
```

### -Control

图像/引用命令的附加控制，区分大小写的 key=value。重复、格式错误以及对该操作无效的控制会被拒绝。可使用协议中描述的裁剪、放置、帧、相对放置和临时键。

```yaml
Type: String[]
Parameter Sets: Path, Stream, Url, Base64, Reference
Aliases:
Required: False
Position: Named
Default value: None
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

Kitty 转义序列。解码图像的输出还带有 Width、Height、PixelWidth、PixelHeight 和 ImageId 注释属性。

## NOTES

在终端中保留多个图像时，请为它们使用不同的非零 ImageId。

## RELATED LINKS

[Kitty 图形协议](https://sw.kovidgoyal.net/kitty/graphics-protocol/)
