# Notice

`LULUvx` is built on the OpenUtau foundation and keeps the upstream MIT license at the repo root in [LICENSE](LICENSE) and in [LICENSE.txt](OpenUtau-source/LICENSE.txt).

Public Windows releases and macOS app bundles are expected to contain:

- the built-in `LULU` singer from [product-assets](product-assets)
- `default.luluvx` from [product-assets](product-assets)
- the curated onboarding stems `Starstruck acapella.wav` and `Starstruck INST.wav`
- a bundled singer runtime
  - Windows: `Dependencies\Rvc`
  - macOS: `LULUvx.app/Contents/MacOS/Dependencies/Rvc`

The bundled singer runtime is intentionally not tracked in this source tree by default. Supply it from one of these inputs when building releases:

- [bundled-runtime\Rvc](bundled-runtime/Rvc)
- `LULUVX_PACKAGED_RVC_RUNTIME_ROOT`

For macOS, that runtime input should be a Mac payload for the target RID, either directly at the RID root or under a RID-specific subfolder such as `bundled-runtime\Rvc\osx-arm64`.

Local singer-training attempts, staged outputs, caches, session state, and release artifacts are workspace outputs and should not be committed to the source repo.

`LULUvx-Setup-win-x64.exe` is now a single-file Windows installer built directly from the published payload. `LULUvx-win-x64.zip` remains an optional portable/manual artifact from the same payload, but the installer no longer depends on it.

The first macOS shipping path in this repo is now an unsigned `LULUvx.app` plus `LULUvx-osx-*.tar.gz` archive created by `Run-BuildLULUvxMacRelease.ps1`. Codesigning, notarization, quarantine handling, and DMG packaging are intentionally left for a later thread.

Public source should be pushed from the workspace root. Release binaries should be attached to GitHub Releases instead of being committed into the repo.
