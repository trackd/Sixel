# Active terminal compatibility check — 2026-12-07

These are snapshots of native Windows PowerShell 7 runs, not guarantees about every version of a
terminal. Query replies, image visibility and cursor reports are separate evidence.

Final validation: `build.ps1` published net472 and net8.0, regenerated help and passed 2,243 .NET tests
and 95 Pester tests with no failures or skips. The consumer tests loaded the actual local TextMate and
Fullscreen builds. A Windows PowerShell 5.1 smoke test also passed indexed transfer encoding and
acknowledged session feature querying without acquiring image ownership.

## Environments

| Terminal | Version/build | Evidence obtained |
|---|---|---|
| Contour local build | `0.9.0-master-6adc5717c` | Queries, cursor reports and visual inspection |
| Contour PR candidate, `D:/Code/contour-bin` | `0.9.0-contour-rebuild-remote-master-039b6a-98f3d60eb` | Queries, cursor reports, raster-fix probe and visual inspection |
| Windows Terminal Stable | `1.25.3131.0` | Active queries and cursor reports; window unavailable to screenshot tool |
| Windows Terminal Preview | `1.26.3133.0` | Active queries and cursor reports; window unavailable to screenshot tool |
| WezTerm nightly | `20261206-155656-c2c5f3ed` | Active queries and cursor reports; desktop tool explicitly blocked app access |
| Rio portable | `0.5.32` | Queries, cursor reports and visual inspection |
| Zellij native terminal GUI | `0.46.1` | Queries, cursor reports and visual inspection |
| Zellij inside Rio | `0.46.1` inside `0.5.32` | Queries, cursor reports and visual inspection |
| Git for Windows Mintty | `3.8.3` | Attempted; native PowerShell transport left pending input after a DA fence, so further queries stopped |

The Contour PR describes Windows testing from the `98f3d60eb` base before its rebase. The version
string alone cannot identify uncommitted changes compiled into an executable. The `contour-bin`
candidate paints the complete 36-pixel test column despite a declared height of one, matching a
central PR #2439 behavior. Its exact source revision remains uncertified. The PR head's CI run had
no Windows executable artifact available; its AppImage does not validate the native Windows path.

## Queries and forced protocol attempts

Sixel, legacy Kitty, the new Kitty encoder, inline images, Good Image Protocol, Blocks and Braille were
attempted even when discovery did not advertise them. Tests covered consecutive images with text
before/between/after, bottom-of-screen scrolling, raw writes, explicit `C=1`, and alternate-screen output.

Contour and WezTerm acknowledged the direct RGB query. WezTerm answered feature queries with
ordinary `OK` replies without `e`, which does not establish support for the requested extensions.
Windows Terminal returned the DA fence without Kitty acknowledgements in this path.
None of these runs established indexed-format support. Contour's real shared-memory query returned
`EBADF:file not readable`; its temporary-file query succeeded. WezTerm acknowledged both resource
queries; acknowledgements alone are not visual verification of those transfers.

Measured cells were 11x23 for Contour, 10x20 for Windows Terminal and 10x22 for WezTerm.

## Visual observations

Contour displayed Sixel, Kitty, inline and Good Image Protocol images with intact mixed-text markers
and the final cursor below them. The Sixel metadata reserved four rows for the six-pixel-band footprint
of a 68-pixel source with 23-pixel cells; the other formats occupied three. This conservative Sixel
reservation is distinct from the number of rows containing visible painted pixels.

PNG native animation displayed its first frame, then returned `EINVAL:frame format does not match
the image` when a following frame was sent with acknowledgements enabled. Compressed RGBA animation
was acknowledged and visibly alternated a red and blue test frame. The feature reply nevertheless
omitted `X=1`, confirming the need to distinguish discovery from forced execution.

Direct UTF-8 Unicode placeholder output displayed correctly. Initial PowerShell host tests inherited
`NO_COLOR=1` and PlainText rendering from the automation environment: the SGR colors carrying image
IDs were stripped, leaving blank placeholder areas and monochrome fallback output. UTF-8 alone could
not fix that. The diagnostic now records and explicitly sets both UTF-8 and ANSI presentation for its
dedicated process. The module does not change the caller's encoding or rendering preferences.
Repeating the visual tests with UTF-8 and ANSI intact confirmed consecutive placeholder images,
colored Blocks and colored Braille, intact mixed-text markers and correct bottom scrolling.

Image visibility in Windows Terminal, WezTerm and Mintty is **not visually verified**.

## Cursor measurements

Raw tests started at row 3, column 1. The recorded position below includes the 11-character
`RAW-CURSOR>` marker written after the image; this makes ignored packets distinguishable from native
image cursor movement, but does not independently prove raster visibility.

| Path | Sixel | Kitty | Inline | Good Image Protocol |
|---|---|---|---|---|
| Contour | `(5,12)` | `(5,24)` | Native movement observed | Native movement observed |
| Windows Terminal Stable/Preview | `(5,12)` | `(3,12)` | `(3,12)` | `(3,12)` |
| WezTerm nightly | `(5,12)` | `(5,24)` | `(5,24)` | `(3,12)` |

Explicit Kitty `C=1` kept the cursor at the origin on Contour and WezTerm: after the marker, `(3,12)`.
The formatted mixed-output tests ended at column 1 below the images, including bottom scrolling and
alternate-screen runs. Thus raw payloads retain terminal-native behavior, and presentation owns the
cursor placement needed for ordinary PowerShell display.

## Rio, Zellij and GIF follow-up

Rio and both Zellij configurations loaded the isolated portable ConPTY build
`1.25.2611.09001`. No installed terminal configuration was changed. Measured cells were
8x17 in Rio, 8x20 in Zellij's own GUI, and 8x17 in Zellij nested in Rio.

Rio visibly displayed Sixel, Kitty static images, inline images and Kitty Unicode placeholders,
including consecutive images, mixed text and bottom scrolling. Its forced Good Image Protocol
attempt left a blank image area. Zellij's own GUI visibly displayed Sixel and static Kitty images;
its forced inline and Unicode-placeholder attempts did not render the images. Sixel also rendered
inside Zellij nested in Rio; Unicode placeholders did not.

Zellij initially returned partial startup query replies without the DA fence. Those runs stopped
querying rather than consuming later user input. Display-only fixtures used the measured cell size.
Repeating normal discovery after display completed successfully in all three configurations, with
the measured sizes above and no pending input. This does not establish that the startup timing
problem is fixed.

`GifCursorCheck.ps1` exercised a two-frame opaque red/blue GIF in these seven configurations:
Contour PR candidate, Windows Terminal Stable and Preview, WezTerm nightly, Rio, Zellij's own GUI,
and Zellij inside Rio. **All seven recorded zero cursor drift failures**, including 63 Sixel
playback/placement checks in total. Each run checked:

- Sixel playback with 1, 3 and 7 loops from the same origin: the final position stayed `(9,1)`.
- The same loop counts at the viewport bottom: the final position stayed at the last row, column 1.
- Three consecutive formatted GIFs interspersed with text: each subsequent image advanced exactly
  its three-row height plus the formatter's newline.
- Eight cursor samples during a forced Kitty RGBA animation attempt with `C=1`: each stayed `(5,20)`.

Visual inspection confirmed red/blue Sixel frames at the same origin in Zellij, and Contour's native
Kitty RGBA playback. Rio rejected native animation with `EINVAL:unsupported action`; both Zellij
configurations returned `ENOTSUPPORTED:animation is not supported`. Their stationary first frame
and stable cursor are **not** evidence of working native animation. Windows Terminal returned no
Kitty acknowledgement; absence of an error is also not evidence of support. WezTerm's native
animation attempt returned no errors, but remains visually unverified.

GIF reports are `artifacts/gif-<name>-report.json`; they contain every expected and measured cursor
position, native protocol errors and the post-display query result. Windows Terminal and WezTerm
GIF results remain active measurements only: the screenshot tool still cannot access those windows.

### Visual access retry

A fresh retry launched dedicated Windows Terminal Stable, Preview and WezTerm fixtures and
recorded the mixed-text Sixel bottom-scroll cursor reports again. All three reached column 1 on
the final viewport row. None appeared in the desktop tool's targetable window inventory.
Direct app access returned `product policy blocks this app` for Windows Terminal Stable and
WezTerm. Preview's app-ID launch succeeded, but still exposed no targetable window. Consequently
this retry did not produce visual confirmation; no alternate capture method was used to bypass
the tool's explicit app restriction.

## Visual follow-up after the allocation and logic changes

The current built module was inspected in the Contour PR candidate, Rio 0.5.32 and Zellij's own
0.46.1 GUI, using dedicated `pwsh.exe -NoProfile` fixtures. Initial Contour/Rio processes inherited
a non-VT host environment: their text fallback colours were stripped despite Ansi output rendering.
Relaunching the dedicated processes with `TERM=xterm-256color` and without inherited `NO_COLOR`
made HostSupportsVirtualTerminal true and restored the colours. This changed only test-process
environment settings. The initial reports are preserved under `artifacts/performance/logic`.

Observed results:

| Case | Contour candidate | Rio | Zellij native GUI |
|---|---|---|---|
| Sixel, consecutive images and mixed text on the main screen | Correct | Correct | Correct |
| Static Kitty PNG, including compressed PNG | Correct | Correct | Correct |
| Inline Images, consecutive images with bottom scrolling | Correct | Correct | Images absent, consistent with earlier forced attempts |
| Good Image Protocol with bottom scrolling | Correct | Not repeated | Not repeated |
| Coloured Blocks and Braille with bottom scrolling | Correct | Correct | Correct |
| Alternate-screen images without bottom overflow | Not separately repeated | Not separately repeated | Sixel and compressed Kitty correct |
| Alternate-screen bottom scrolling | Sixel and compressed Kitty correct | Sixel and compressed Kitty correct | Visual failure for both formats |

**Zellij alternate-screen exception:** bottom-overflow runs lost the first image and overlapped
the second image with the final text, even though the recorded cursor ended at the expected last
row/column. The same formats rendered correctly without overflow and on the main screen. This
must not be reported as a successful fullscreen scrolling case. The latest shortcuts do not change
these image payloads or placement sequences; the underlying alternate-screen behavior remains
unresolved. No terminal-specific cursor workaround was added to conversion output.

Sixel GIF playback was also inspected and the active 1/3/7-loop, bottom and consecutive-image
checks repeated: all 27 Sixel cursor checks passed across the three terminals. Contour's native
Kitty RGBA animation visibly changed frames; Rio and Zellij again rejected native animation.
Rio showed residual Sixel rectangles across the multi-stage fixture's screen clears. A fresh
window running a single seven-loop GIF displayed the complete frame at the bottom and finished
at `(26,1)` from `(23,1)` for a three-row GIF. Thus the residuals are recorded separately from
cursor drift; this is not a blanket assertion that every Rio image-clearing case works.

Post-display refresh completed without pending input in Contour and Rio. Zellij's refresh ended
with pending input in this run, so no additional queries were attempted there. Forced rendering
and discovery remain separate evidence. Windows Terminal and WezTerm remain visually unverified
under the desktop tool restrictions described above.

Current reports: `artifacts/compat-Logic*-report.json`, `artifacts/gif-Logic*-report.json` and
`artifacts/performance/logic/single-rio-report.json`. The fixture now also supports
`kitty-new-compressed` (with the existing `-scroll`/`-alt` suffixes) for the compressed PNG path.

### Running the diagnostics

Launch `tests/diagnostics/TerminalCompatibility.ps1 -Name <unique-name>` in a dedicated terminal with
`pwsh.exe -NoProfile -File`. The script makes UTF-8 explicit for its own transport, records the original
code page, rendering policy and host VT support, and writes `artifacts/compat-<name>-report.json`.

Write a stage name to `artifacts/compat-<name>-control.txt`: `sixel`, `kitty-new`, `kitty`, `inline`,
`good`, `blocks`, or `braille`; append `-scroll` or `-raw` for those cases. Use `kitty-no-move-raw` for
explicit cursor suppression, and append `-alt` for alternate-screen operation. `kitty-placeholder`
and `kitty-animation` are additional forced feature cases. Write `done` to stop and restore the screen.
`-SkipDiscovery` isolates the explicit transport probes from the module's initial discovery.
`-DisplayOnly -CellWidth <pixels> -CellHeight <pixels>` skips startup discovery and uses explicitly
measured cells. The `gif-drift` stage runs `GifCursorCheck.ps1` against
`artifacts/compat-colour.gif`, then holds the native image for inspection until the stage changes.
Supply a small two-frame GIF at that path before running this stage; the standalone helper also
accepts an explicit `-Path`. These diagnostics intentionally own terminal input while probing.
