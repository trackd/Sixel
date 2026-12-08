# Encoding performance check — 2026-12-07

## Verification of the external review against PR 82

The external review was source-only and based on main at `c80e907` (PR 81), before the
.NET 10 changes. Account-memory notices, cloning progress and source-line counts describe that
other session and cannot establish the state of this repository or the user's account here.

| Claim | Verification and disposition |
|---|---|
| Darwin arm64 `shm_open` mode argument | Confirmed ABI mismatch: Darwin declares the mode variadically and Apple arm64 passes variadic arguments on the stack. Supply the promoted mode in the stack slot on arm64; retain the ordinary x64 call. The suggested fchmod workaround is incorrect for this descriptor: ARM64 CI returned EINVAL, so it was removed. A chmod-only fix would not repair the creation-time ABI either. |
| macOS tests only check the encoded name | Confirmed. The test now independently opens the object, checks 0600 permissions and reads all payload bytes. This branch requires macOS execution. |
| Cell metrics lost after resize/failed refresh | Confirmed. Keep last known metrics, record attempted window snapshots even on timeout, and permit a fresh attempt at the next resize without repeated queries at the same size. Explicitly supplied metrics survive resizing and metric-less replies. |
| Tall named Good Image upload + render | Confirmed. Apply native cursor/scroll flags to the final render packet, preserving the upload packet and protocol-only redirected output. |
| Conversion's Ctrl+C handler leaks when EndProcessing is skipped | Confirmed lifecycle gap. Implement idempotent IDisposable cleanup; a collection test proves the event no longer roots a disposed conversion. |
| GIF playback lacks StopProcessing cancellation | Confirmed. Own cancellation for the active playback, handle races with disposal, and stop later records. |
| Cmdlets catch PipelineStoppedException | Confirmed. Exclude it from their general error handlers; the original pipeline stop propagates. |
| Zero-delay APNG/WebP frames become hidden Kitty frames | Confirmed negative-gap encoding. Map non-positive source delay to 100 ms. Preserve positive APNG/WebP delays rather than applying GIF's special 0–10 ms browser rule to other formats. |
| Empty infinitely looping GIF spins | Confirmed. Reject a zero-frame GIF before any terminal output, for both finite and infinite loops. |
| Temporary file permission window | Confirmed on Unix. Set UnixCreateMode when opening, rather than chmod after creation. Retain the Windows/net472 path. |
| librt-only imports exclude musl | Confirmed portability issue. Try libc first, retaining librt fallback for older glibc. |
| Input-mode restore IOException discards a successful reply | Confirmed. Keep the completed reply outside the cleanup scope while still returning no partial data on read failure/timeout. |
| VS Code README/code version mismatch | Confirmed. Align README and module description to the detector's 1.102 threshold. |
| Sixel six-row-band/per-colour encoding | Valid larger compression proposal, not a correctness fix. Deferred: it changes the encoder strategy and needs decoded-output comparisons and workload measurements. Existing row encoding is valid. |
| Omit trailing transparent Sixel runs | Wire-level no-op, but currently needed by HasTransparentPixels for GIF erasure. Deferred rather than silently breaking frame clearing; first decouple transparency metadata from encoded '?' characters. |
| RGB at different alpha consumes duplicate Sixel palette entries | Confirmed for nonzero alpha. Use an RGB key because Sixel treats these pixels as opaque; retain alpha-zero transparency. |
| net472 Adler checksum does modulo per byte | Confirmed. Reduce modulo once per bounded 5552-byte block, tested against independent zlib trailers and a known checksum. |
| Palette comparer allocated at each tree node | Confirmed. Reuse three axis comparers per dither instance; each reads the current palette after ChangePalette. No numeric speedup claimed. |
| GoodImage.ReadAll copies twice | Already fixed earlier in this PR by retaining buffer ranges and the exact MemoryStream fast path. |
| Presize placeholder and placement builders | Applied with checked sizes, including variable UTF-16 combining-mark lengths. Existing exact packet/cursor tests protect output. |
| Blocks alpha-resize edges; Resizer already uses true | First part confirmed with transparent-colour pixels and fixed in Blocks. The comparison is incorrect: current Resizer also explicitly uses false. No blanket change to unrelated resize paths. |
| KittyImage raw-format if always true | Confirmed after the PNG early return. Remove the redundant branch. |
| ImageProtocolHelper unused and priority disagrees | Confirmed. Retain the public API, align it to Sixel > Kitty > Inline > Blocks and use it in automatic conversion. Good Image remains opt-in. |
| Compatibility cache has unsynchronized reads/writes | Confirmed. Lock public cache getters/setters and use a coherent runtime-capability snapshot in TerminalChecker. |

Native references: [Darwin shm_open declaration](https://github.com/apple-oss-distributions/xnu/blob/main/bsd/sys/mman.h),
[Apple arm64 calling convention](https://developer.apple.com/documentation/xcode/writing-arm64-code-for-apple-platforms),
and [Kitty animation gaps](https://sw.kovidgoyal.net/kitty/graphics-protocol/#animation).
The exact claims about random permissions and their frequency were not reproduced on Windows;
native payload/permission tests are the verification requirement for macOS CI.

Local validation of this review pass: the Windows Release build passed 2,411 protocol tests
and 102 Pester tests (two optional consumer checks skipped). The protocol suite also passed
all 2,411 tests in an Ubuntu .NET 10 SDK container. Windows PowerShell 5.1 passed 75 tests
with two optional skips (build and terminal-input tests excluded). An Alpine/musl smoke check
loaded the shared native-transfer code from the net472 assembly into its .NET 8 PowerShell host:
raw and compressed 12,000-byte objects had exact payloads, 0600 permissions and successful
unlink; zlib decompression also validated the net472 Adler trailer. This is native-path
coverage, not a claim that the .NET 10 module supports PowerShell 7.4/Alpine.

## .NET 10 buffer and download follow-up — 2026-12-08

Good Image Protocol now carries encoded inputs as buffer ranges. Exact, exposed `MemoryStream`
inputs reuse their backing array, including nonzero offsets and excluding unused capacity.
Other streams are copied into an owned buffer without a final `ToArray()` copy. Stream subclasses
still run their read/copy behavior, and caller-owned streams remain open. Base64 inputs created
by `ConvertTo-GoodImage` expose their decoded buffer to this path.

Kitty and Good Image URL downloads request headers first and copy the response body once into
a seekable buffer. Timeout and pipeline-stop cancellation cover headers and body. On net472,
cancellation also disposes the HTTP response because framework HTTP streams can ignore a token
while a body read is pending. PowerShell output remains on the pipeline thread. Core Base64
decoding uses `Base64.IsValid` to calculate the exact decoded length instead of manual whitespace
and padding counting. When validation fails, it falls back to `Convert.FromBase64String` to retain
decoder compatibility with nonzero unused padding bits; malformed input still throws. The net472
fallback remains unchanged.

A dependency-free diagnostic compared six zlib settings across eight encoded/decoded image
inputs, including three GIF frames. Every compressed result roundtripped to identical bytes.
Representative output sizes in bytes:

| RGBA input | Optimal (current) | Fastest | Level 1 RLE |
|---|---:|---:|---:|
| cog_xkcd.png | 645,025 | 1,090,559 | 2,783,217 |
| nord-apple.jpg | 99,030 | 164,642 | 1,424,596 |
| ricky.gif, frame 0 | 118,989 | 258,586 | 560,714 |

Retain `CompressionLevel.Optimal`: faster settings increased transfer size substantially on
the raw image samples. Timing samples were indicative diagnostics, not controlled BenchmarkDotNet
measurements, and do not establish terminal rendering speed. The temporary evaluator and raw
results are under `artifacts/net10-evaluation/`; no new dependency was added.

Regression coverage includes exact passthrough PNG bytes, buffer identity/ranges, forward-only
short reads, subclass behavior, headers/body cancellation, timeout, response disposal, subsequent
records after errors, and public cmdlet stopping through stalled loopback HTTP responses.
The full Release build passed 2,388 protocol tests and 102 Pester tests (two optional consumer
checks skipped). The Windows PowerShell 5.1 compatibility suite passed 75 tests with the same
two optional skips. These checks verify output and cancellation behavior; no new visual
terminal-rendering verification was performed.

This pass inspected Kitty framing, Sixel pixel/run encoding, GIF playback, inline images,
Good Image Protocol and text fallbacks. Changes concentrate on two demonstrated Kitty allocation
hotspots. Cursor handling, sizing, image quality and protocol controls are unchanged.

## Changes and measurements

`KittyProtocol.WriteTo` previously allocated a base64 string, packet builder and packet string for
each chunk. Tmux wrapping allocated additional copies. It now writes framing directly and reuses
one base64 character buffer per command. .NET 8 rents that buffer and returns it in `finally`,
including writer failures; net472 uses one command-local array without adding dependencies.

The legacy ImageSharp Kitty encoder now reads the PNG stream's existing buffer and writes base64
chunks directly into the final string. It no longer copies the PNG array, creates a full base64
string, allocates substring chunks or builds another full output buffer.

Measured allocations per operation on .NET 8.0.34:

| Scenario | Before | After | Reduction |
|---|---:|---:|---:|
| Write 256 KiB payload to a sink | 2,836,819 B | 1,211 B | >99.9% |
| Same transfer with tmux wrapping | 4,246,003 B | 1,211 B | >99.9% |
| Return encoded 256 KiB payload as a string | 4,246,882 B | 1,411,087 B | 66.8% |
| Same returned string with tmux wrapping | 5,657,740 B | 1,413,358 B | 75.0% |
| Legacy Kitty conversion of a 512x256 PNG | 7,878,648 B | 3,787,472 B | 51.9% |

The temporary dependency-free diagnostic is in `artifacts/performance/Perf.csproj` with
`before.json` and `after.json`. Inputs were generated with fixed random seeds before measurement;
five warmed batches recorded process-wide allocated bytes and elapsed time, reporting medians.
It also checked 4 KiB and 4 MiB payloads. SHA-256 hashes of all encoded outputs matched before and
after. Streaming measurements exclude terminal I/O and do not establish terminal drawing speed.
Elapsed times improved in this run, but are indicative only: this was not a BenchmarkDotNet run
with statistical confidence intervals. No benchmark dependency was added to the module.

## Validation

- `StreamedFramePacketsPreserveExactWireBytes`: fixed expected frame packets, minimum chunk size,
  a padded final chunk, ordinary/tmux transport, UTF-8 stream output and continued writer use.
- `StreamingFailurePropagatesAndLaterEncodingStillWorks`: a failing transport throws its original
  exception and a later encoding still returns the exact expected packet.
- `LegacyKittyPreservesPngBytesAndChunkFraming`: independently generated PNG/base64 output matches
  all legacy packet bytes across multiple chunks.
- Existing protocol tests cover compression, references, control-only commands and chunk boundaries.
- `build.ps1` passed 2,247 .NET tests and 93 Pester tests, with the two optional consumer checks
  skipped because their manifest environment variables were unset. Those two checks then passed
  separately with the actual local TextMate and Fullscreen manifests, in both import orders.
- Both net472 and net8.0 built with zero warnings/errors. An explicit Windows PowerShell
  `-NoProfile` smoke test passed exact normal and tmux frame-packet comparisons against net472.

These are output-equivalence tests; the allocation measurements establish the performance change.
No additional visual terminal tests were run for this byte-preserving optimization.

## Scan checklist

The following source-wide recipe hits were recorded before classifying findings. Counts are
signals requiring inspection, not counts of defects; generated `bin`/`obj` files were excluded.

| Recipe | Hits |
|---|---:|
| Literal IndexOf without comparison | 0 |
| Substring calls | 14 |
| Literal StartsWith/EndsWith without comparison | 0 |
| Literal Contains without comparison | 2 |
| Parameterless ToLower/ToUpper | 0 |
| Three chained Replace calls | 0 |
| params declarations | 1 |
| All/Any with char predicate | 0 |
| Static Dictionary / FrozenDictionary | 3 / 0 |
| Explicit List / Dictionary allocations | 13 / 7 |
| CurrentCulture comparer | 0 |
| Select/Where/Cast/Take/Aggregate calls | 9 |
| Sealed / unsealed non-static class declarations | 28 / 7 |

Two moderate findings were addressed: per-chunk intermediate allocations and legacy whole-image
copies. No critical finding was established. Small query-parser allocations were left alone;
they do not repeat per pixel or per frame. Public classes were not sealed merely to satisfy a
scan recipe, since that could break dependent modules. No speculative pooling or output changes
were added to the Sixel/GIF paths.

## Span and accelerated pixel follow-up

Sixel now identifies identical RGBA runs before palette lookup, using `IndexOfAnyExcept` on uint
row spans for long runs. Only equality uses the packed representation; channel extraction remains
independent of endianness. The framework supplies SIMD dispatch and remainder handling, with no
custom intrinsics or unsafe loads. A scalar .NET Framework run scanner feeds the same shared encoder.
Adjacent transparent runs with different hidden RGB values still coalesce exactly as before.

Blocks and Braille read ImageSharp row spans instead of repeatedly using the frame indexer.
The initial Sixel palette buffer is capped at 8,192 characters, and still grows when necessary.
Raw RGB extraction uses ImageSharp's `PixelOperations<Rgba32>.ToRgb24` over row spans instead of
writing three channels per pixel. RGBA extraction keeps the existing bulk-copy path. These changes
do not alter alpha thresholds, alpha-weighted colour averaging, sizing, formatting or cursor control.

Paired measurements of 640x360 inputs, in microseconds per encoding/conversion:

| Isolated stage | Before | After | Ratio (before/after) |
|---|---:|---:|---:|
| Sixel, solid | 1,933.2 | 56.4 | 34.3x |
| Sixel, 32-pixel stripes | 2,907.4 | 420.5 | 6.9x |
| Sixel, seeded 16-colour noise | 7,667.7 | 7,847.2 | 0.98x |
| Blocks, seeded noise | 22,035.4 | 18,090.2 | 1.22x |
| Braille, seeded noise | 7,048.1 | 6,473.3 | 1.09x |
| RGB packing, seeded noise | 999.2 | 272.7 | 3.66x |

Run detection is a trade-off: noisy and mixed-alpha Sixel inputs were approximately 2–3% slower,
while long runs benefited substantially. At 640x360 the palette capacity change saved 41,216 bytes
per Sixel frame in these cases. Row-span traversal adds small delegate/closure allocations; it is a
CPU optimization, not an allocation reduction. The isolated RGB conversion allocated the same
output buffer as before. These timings do not predict complete cmdlet or terminal rendering speed.

`artifacts/performance/pixels/Paired.csproj` compiled the saved scalar encoders beside the current
ones and alternated their execution order over nine warmed measurement batches, with tiered
compilation disabled. It covered both 192x96 and 640x360 solid, striped, noisy and mixed-alpha inputs.
All 32 paired outputs matched exactly, including RGB bytes. This remains a dependency-free
diagnostic rather than a statistical BenchmarkDotNet result.

Validation adds exact packet expectations at run/vector boundaries, interruptions within runs,
palette order and transparent-run merging; partial Blocks/Braille cells and alpha-weighted colours;
and RGB/RGBA channel preservation across 16 widths and 13 alpha values. Test names are in
`PixelLoopTests.cs`. The full 2,309-test .NET suite also passed in separate x64 processes with AVX2
disabled and with all hardware intrinsics disabled, both with ReadyToRun disabled. Windows
PowerShell/net472 passed exact Sixel output comparisons at 16 run lengths. No ARM execution or
new visual terminal tests were performed for this output-equivalent pixel-loop change.

## Remaining-loop audit

Read-only sampled pixels in Blocks and Braille now use `ref readonly`, matching Sixel. `Rgba32`
is only four bytes, and the JIT can already eliminate copies; this consistency change has no
separately established speedup. RGB/RGBA already use bulk conversion/copy APIs. Packed integer
loops do not benefit from mechanically replacing integer locals with references. Histogram
updates already use `ref`, and the error-diffusion loop retains its order-dependent traversal.

The audit found two actual allocation sources in Windows PowerShell's text fallback: an eight-int
dot-index array allocated for every Braille cell, and interpolated ANSI strings built per cell.
Dot positions now come from the same scalar bit mapping, and ANSI components append directly to
the output builder. The wire text and transparency behavior are unchanged.

A Windows PowerShell paired diagnostic loaded the saved and current net472 assemblies together.
Opaque and mixed-alpha 120x40-cell output matched exactly for both Blocks and Braille. Across
seven alternating warmed batches, allocated bytes per conversion changed as follows:

| Framework fallback | Before | After |
|---|---:|---:|
| Blocks, opaque | 3,094,851 | 1,784,935 |
| Blocks, mixed alpha | 3,076,217 | 1,766,391 |
| Braille, opaque | 2,009,552 | 1,085,904 |
| Braille, mixed alpha | 2,009,320 | 1,085,672 |

This is about 42% less allocation for Blocks and 46% less for Braille, including the unchanged
resize/raster stages. The diagnostic uses AppDomain allocation monitoring and is stored in
`artifacts/performance/ref-loops/DrawingMeasure.ps1`. New Windows PowerShell fixture assertions
cover all eight individual Braille dots and all four top/bottom transparency combinations with
exact ANSI output, rather than only testing that a glyph or colour sequence is present.

## Full protocol and cmdlet hot-path audit

The audit inventoried all 24 files under `Protocols` and `Cmdlet`, including the new shared
base64 framer, and followed their calls into image backends, formatting, sizing and terminal probing.

### Scan execution

Source-wide matching-line counts, excluding generated `bin`/`obj` files, before classification:

| Recipe | Matching lines |
|---|---:|
| Substring / ToArray | 14 / 12 |
| Case-normalization calls / parameterless culture-sensitive calls | 5 / 0 |
| params / character-predicate LINQ | 1 / 0 |
| Select, Where, Cast, Take, Aggregate, Any or All | 19 |
| Explicit List / Dictionary allocations | 13 / 7 |
| Static Dictionary / FrozenDictionary | 3 / 0 |
| Sealed / unsealed non-static class declarations | 28 / 6 |
| Literal IndexOf / StartsWith / EndsWith without comparison | 0 / 0 / 0 |
| Literal Contains without comparison | 2 |
| Three chained Replace calls / CurrentCulture comparer | 0 / 0 |
| Per-call explicit Regex construction / GeneratedRegex | 0 / 1 |
| GetAwaiter().GetResult / Task.Run | 8 / 0 |
| Stream async operations / stackalloc / string.Format | 2 / 0 / 1 |

These are inspection signals, not demonstrated defects. HttpClient instances use static fields
with target-typed construction; none is created per request. Synchronous PowerShell cmdlet lifecycle
methods account for the blocking network calls; this pass did not introduce async wrappers or
change timeout behavior. The full recipe output is `artifacts/performance/all/scan.json`.

### Changes kept

Three moderate allocation findings were addressed:

1. **Inline Images:** encode into the final string, use the existing PNG/GIF stream buffer, and
   remove the intermediate PNG array/readback in the conversion path. Exposed MemoryStream slices
   retain their origin offsets. Custom subclasses still execute their own Read implementation.
2. **Good Image Protocol:** frame the payload directly into the final string instead of creating
   a full base64 string and another output builder. The framework target uses a bounded character
   buffer and preserves the same wire output without adding dependencies.
3. **Base64 cmdlet input:** all four conversion cmdlets share decoding that avoids copying the
   data-URI suffix on .NET 8. MIME whitespace is counted before allocation so it does not cause a
   second decoded array. Prefix matching uses allocation-free regex match enumeration. On net472,
   the framework's culture-aware regex cache replaces per-call compiled-regex construction.

Allocation measurements for a 256 KiB payload, in bytes per isolated operation:

| Stage | Before | After | Reduction |
|---|---:|---:|---:|
| Good Image framing | 2,115,115 | 699,516 | 66.9% |
| Inline framing, exposed stream buffer | 2,376,783 | 699,684 | 70.6% |
| Inline framing, private stream buffer | 2,376,783 | 962,909 | 59.5% |
| Inline framing, forward-only short reads | 2,903,302 | 1,224,221 | 57.8% |
| Decode data URI | 961,387 | 262,252 | 72.7% |
| Decode MIME-wrapped data URI | 979,787 | 262,252 | 73.2% |

Plain and MIME-wrapped base64 without a URI prefix keep approximately the same allocation as the
framework decoder. Measurements covered 3-byte, 4 KiB and 256 KiB inputs, with setup outside the
measured operations. All measured payload hashes matched. The temporary diagnostic is
`artifacts/performance/all/All.csproj`; its `reference` argument compares decoding with the original
TrimBase64 + Convert.FromBase64String expression. Timing remains diagnostic, not a statistical
benchmark or a claim about complete cmdlet/terminal throughput.

### Per-path conclusions

| Path | Result |
|---|---|
| Sixel, both backends | Existing run aggregation, row spans and palette-capacity improvements retained; final strings remain owned outputs. |
| Sixel GIF conversion/playback | Retained frame strings are the public playback data. Playback reuses encoded frames and its frame-start string; no new per-frame builder was found. |
| Legacy Kitty | Previous direct final-string encoding retained. |
| Kitty commands, animation, compression | Previous reusable chunk buffer retained. PNG frame cloning and compressed-buffer copies remain candidates requiring separate profiling and lifetime validation. |
| Kitty placeholders, replies, sessions and transfers | Per-cell marks are cached. Small header/parser allocations and defensive ownership snapshots retained; resource ownership and acknowledgements unchanged. |
| Inline Images | Removed full intermediate strings and conversion-buffer copies; animation and caller stream ownership tested. |
| Good Image Protocol | Removed full base64 intermediate. Original-source buffering remains for exact PNG passthrough and backend lifetime handling. |
| Blocks and Braille | Previous row-span/reference and framework-allocation improvements retained. No further measured SIMD opportunity established. |
| ConvertTo-Sixel, ConvertTo-SixelGif, ConvertTo-Kitty, ConvertTo-GoodImage | Shared source decoding improved. Output metadata remains independent per object. Small case-normalization allocations are lower priority than image buffers. |
| Show-SixelGif and TerminalExecution | Cancellation handlers, terminal ownership checks and lazy probe guards retained. They do not allocate a new encoder per displayed frame. |

No additional handwritten vectors were justified. Base64 conversion, span searches and ImageSharp
pixel conversion already provide accelerated implementations. Variable-length framing and palette
dictionaries are poor targets for extra SIMD; diffusion traversal has ordering dependencies.
HTTP response buffering was identified as a follow-up, but switching completion modes without
preserving body-download timeouts and response lifetimes would change behavior.

Validation includes fixed expected framing, chunk/padding boundaries, nonzero MemoryStream origins,
nonseekable short reads, custom stream overrides, animated inline frame delays, malformed base64,
MIME line breaks and data-URI equality through every conversion cmdlet. Windows PowerShell checks
also cover en-US/tr-TR culture changes against the original prefix-matching behavior.

Final full build: both target frameworks published with zero warnings/errors; 2,356 .NET tests
and 98 Pester tests passed with no skips, including actual TextMate/Fullscreen imports. The .NET
suite also passed with all hardware intrinsics and ReadyToRun disabled. TRX and Pester XML reports
were parsed successfully. The module output artifact is updated; no new terminal visual checks
were needed to establish the encoder byte equivalence measured here.

## PNG frame-copy follow-up

The single-frame pixel clone is retained. ImageSharp's public PNG encoder accepts an image, not
an arbitrary frame; that clone preserves frame selection, metadata isolation and support for
segmented pixel storage. This pass does not replace it with a borrowed pixel-memory wrapper or
temporarily remove frames from their owner.

The redundant **encoded PNG byte copy** is removed instead. `FramePngBuffer` returns an internal
managed-array range containing only the bytes written to the stream. The array is ordinary
MemoryStream storage, not a rented ImageSharp buffer. The range keeps it alive after the temporary
stream and cloned/rendered frame are disposed, without keeping the image or stream alive.

Kitty's internal range writer validates payload counts, chunks only the specified range, and
records the valid PNG count in `S` before compression. Compression likewise consumes its completed
stream buffer directly. Existing byte-array APIs and transfer resources still receive independent,
exact-length arrays when their contracts require them. Good Image encoding and the affected
net472 legacy Kitty/inline paths also use the internal PNG range. Original PNG passthrough remains
unchanged.

End-to-end new-Kitty conversion measurements for 512x256 inputs, including decode and PNG encode:

| Source/output | Before allocated bytes | After | Reduction |
|---|---:|---:|---:|
| Static PNG, uncompressed transfer | 5,434,149 | 4,984,013 | 8.3% |
| Static PNG, compressed transfer | 6,932,027 | 6,025,589 | 13.1% |
| Three-frame GIF, PNG frame transfers | 4,426,728 | 4,041,096 | 8.7% |
| Three-frame GIF, compressed PNG transfers | 5,577,688 | 4,806,400 | 13.8% |

All four encoded-output hashes matched the saved baseline. These figures come from the temporary
dependency-free diagnostic `artifacts/performance/png/Png.csproj`, with setup outside measurement
and five warmed batches; they are not a statistical throughput guarantee.

`PngFrameBufferTests` compares returned PNG bytes against the original CloneFrame + SaveAsPng path,
checks single-frame output for PNG/GIF/APNG sources, retains animation/poster metadata, and verifies
that earlier buffers survive later frames, image mutation, resize, backend disposal and garbage
collection. Range tests cover nonzero offsets, unused capacity, raw byte validation, compression,
tmux and Good Image/inline framing. A Windows PowerShell fixture additionally decodes both compressed
PNG animation frames and verifies their colours and reported uncompressed lengths.

Final PNG follow-up validation: net472 and net8.0 published with zero warnings/errors; all 2,366
.NET tests and 99 Pester tests passed with no skips, including TextMate/Fullscreen integration.
The TRX/Pester reports parsed successfully. Network request and timeout behavior was outside this
PNG-buffer change.

## Logic shortcuts and visual recheck

Blocks, Braille and the framework text renderer now return opaque immediately for alpha >= 240.
Every existing transparency clause requires alpha < 240, so this skips luminance calculation
without changing classification or alpha-weighted colour. Tests compare all 256 alpha values
across dark threshold colours and saturated colours against the previous rules.

Kitty's writer now parses its already-materialized controls directly rather than copying the
private list again. The general parser still takes its own snapshot, and single-pass input,
duplicate-control errors and the `control` error parameter name remain tested.

Paired warmed 640x360 measurements showed 10.2% less Blocks encoding time and 13.7% less Braille
encoding time for opaque input, and 5.5%/2.2% less for mixed alpha. A small Kitty command allocated
1,121 rather than 1,201 bytes, saving 80 bytes per command. Outputs matched exactly. Measurements
are in `artifacts/performance/logic/results.json` and remain diagnostic rather than statistical
throughput guarantees. The full build passed 2,368 .NET tests and 99 Pester tests, including consumers.

Visual output was rechecked in the Contour PR candidate, Rio 0.5.32 and Zellij's native 0.46.1 GUI.
See the follow-up in [terminal compatibility](terminal-compatibility.md) for the observed passing
cases and terminal-specific rendering exceptions; a passing cursor report is not a blanket visual pass.
