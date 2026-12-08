# Kitty graphics preview

`ConvertTo-Kitty` returns a string with raster and cell-size metadata. Conversion does not wrap
the payload in cursor save/restore sequences. Default interactive image display uses the PowerShell
format view; applications such as Fullscreen and TextMate should consume the string and own placement.

PNG, RGB and RGBA image conversion, compression, chunking, placements, deletion, native animation,
composition and Unicode placeholders are implemented. The raw control API additionally accepts
indexed color (`f=8` and `f=16`). It does not quantize decoded images into the terminal's palette.
Actual terminal implementations differ; protocol coverage is not a promise that every terminal
supports every operation.

## Queries

`[Sixel.Terminal.Compatibility]::GetKittyCapabilities()` is a passive snapshot. The first eligible
cmdlet execution, or an explicit `RefreshTerminalInfo()`, performs discovery when console input is
available and unowned. `-Force` skips discovery and compatibility gating, but still validates the wire
command. Importing the module never probes.

A plain successful `a=q` is evidence for basic transmission only. Feature queries use `a=q,i=<id>,e=<action>`;
inspect both `FeatureAction` and `FeatureKeys` on the reply. Supported non-default values must be
echoed exactly. An ordinary reply without `e` is not a positive feature result. Older terminals can
ignore feature queries, so missing replies retain Unknown/version-based evidence rather than proving
that the whole protocol is absent. Indexed color has a separate one-pixel format query.

Applications owning terminal I/O can use `KittySession.Execute` for feature queries, for example:

```powershell
# $session is the application's KittySession, using its own writer and exchange callbacks.
$reply = $session.Execute([string[]]@('a=q', 'i=12001', 'e=f', 'r=1', 'X=1'))
$overwrite = $reply.Success -and $reply.FeatureAction -eq 'f' -and $reply.FeatureKeys['X'] -eq '1'
```

The exchange callback must preserve unrelated input, respect the supplied timeout and return one
complete matching response. Sixel does not start a competing console reader. Queries do not add
images to session ownership. Disposal deletes only images successfully uploaded by that session.

## Indexed pixels

```powershell
# Two pixels: terminal foreground and background, both opaque.
ConvertTo-Kitty -Command 'a=T','f=8','s=2','v=1' -Payload ([byte[]]@(249,248)) -Force
```

`f=8` requires one palette-index byte per pixel; `f=16` requires index/alpha pairs. Both require positive
`s` and `v`, and cannot be animation-frame formats. Use `-Force` only when intentionally exercising
unknown support; it does not make the terminal implement the format.

## Resource transfers

Terminal identity does not prove that a terminal can open client-local files or shared memory,
particularly over SSH. The capability snapshot therefore does not enable these media from identity.
Use `KittySession.ExecuteTransfer` with a real resource, either as a query or as the acknowledged
upload itself. Keep the resource alive through the acknowledgement. Temporary resources may be
consumed by the terminal, so do not assume a queried temporary filename can be reused for an upload.

## Display constraints

Automatic animation requires both animation actions and frame overwrite support (`X=1`). Explicit
frame/control operations remain available for caller-managed playback and deliberate forced tests.
The tested Contour builds reject PNG animation frames while accepting compressed RGBA frames;
`-Format Rgba -Compress -Animate -Force` worked in the active test despite incomplete feature replies.

Unicode placeholder text requires a Unicode-preserving transport and intact SGR colors, which carry
the image IDs. `NO_COLOR=1` starts PowerShell in PlainText rendering mode and strips those IDs during
host display. Applications should send the returned string through their own UTF-8 terminal writer,
or preserve ANSI when displaying placeholders through PowerShell. The module does not override the
caller's global encoding or rendering preferences.

See [the dated terminal compatibility results](terminal-compatibility.md) for measured limitations.
