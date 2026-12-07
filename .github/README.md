# Build and release

Run `pwsh -NoProfile -File ./build.ps1 -Configuration Release` from the repository
root to build both backends, generate help, and run the protocol and Pester tests.
Missing pinned build dependencies are installed under `.tools/Modules`.

`Build and test` runs on pushes, pull requests, and manual requests, on Windows,
Linux, and macOS. Windows also runs Windows PowerShell 5.1 compatibility tests.

From Actions on `main`, run **Release** for the next minor version, or
**Release bugfix (+1 build)** for the next patch version. Both choose a version
above the manifest and stable published versions, validate it on all three
platforms, and publish the tested package to PSGallery and a GitHub release.
For example, with a highest stable version of 0.7.2, these select 0.8.0 and
0.7.3 respectively. Prerelease package versions are ignored.

Validation requires the `SIXLABORS_LICENSE_KEY` repository secret; publishing
requires `NUGETAPIKEY`. Releases run only when manually requested on the default
branch of `trackd/Sixel`. Neither validation nor building publishes a release.

## Consumer integration checks

To include the optional real-module tests in a local build, set
`SIXEL_TEST_TEXTMATE_MANIFEST` and `SIXEL_TEST_FULLSCREEN_MANIFEST` to the built
modules' manifest paths before running `build.ps1`. The checks launch fresh
PowerShell 7 processes in both import orders. They exercise TextMate image parsing
and Out-Page, and Fullscreen's ImagePreview conversion path. Without those paths,
the two integration cases are skipped; neither consumer is a build dependency.

The regular Windows test run also exercises the image view inside an isolated
ConPTY session. It checks display-time placement, intact packets, and the absence
of terminal probing and mode changes. This is a protocol check, not a visual
comparison of rendered pixels across terminal applications.
