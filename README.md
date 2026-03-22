# LULUvx

`LULUvx` is a desktop singing editor built on the OpenUtau foundation, reworked around `LULU` as the built-in default singer and a guided onboarding flow that can train and install a personal singer from the user's own voice.

## Download for Windows

- [Download LULUvx installer (Google Drive)](https://drive.google.com/file/d/1MMdx7ijbhCFxan2W0GlBKA6eIHATVIaU/view?usp=sharing)

GitHub is the public home for the source code, release notes, and project docs. The full Windows installer is linked from GitHub but hosted on Google Drive because the bundled installer payload is too large for normal GitHub release asset hosting.

## What ships

Public Windows installs and macOS app bundles are expected to ship the same core product payload:

- built-in `LULU`
- `default.luluvx`
- only the two locked onboarding stems:
  - `Starstruck acapella.wav`
  - `Starstruck INST.wav`
- a bundled singer-training runtime
  - Windows: `Dependencies\Rvc`
  - macOS: `LULUvx.app/Contents/MacOS/Dependencies/Rvc`

The onboarding flow stays inside the real editor, trains the Stage 1 voice model, plays the personalized `Starstruck` demo, then builds and installs the final voicebank in Stage 2.

## Windows install

The Windows release pipeline now produces two assets from the same clean publish root:

- `LULUvx-Setup-win-x64.exe`
- `LULUvx-win-x64.zip`

Normal Windows users should download only `LULUvx-Setup-win-x64.exe` using the Google Drive link above or the same link on the GitHub release page. It is a real single-file installer that already contains the app payload, built-in `LULU`, `default.luluvx`, the bundled singer runtime, and the two shipped `Starstruck` stems.

`LULUvx-win-x64.zip` is now only the optional portable/manual alternative built from the same publish root. It is not required beside the installer and is not part of the main public download flow.

## macOS install

The repo now has a real unsigned macOS app-bundle path:

- `Run-StageLULUvxMacBundle.ps1` writes `dist\LULUvx-dev-osx-arm64\LULUvx.app` or `dist\LULUvx-dev-osx-x64\LULUvx.app`
- `Run-BuildLULUvxMacRelease.ps1` writes `dist\LULUvx-osx-arm64\LULUvx.app` or `dist\LULUvx-osx-x64\LULUvx.app`
- the release script also writes `dist\releases\LULUvx-osx-arm64.tar.gz` or `dist\releases\LULUvx-osx-x64.tar.gz`

These Mac outputs are intentionally unsigned in this milestone. They do not yet include codesigning, notarization, or a DMG wrapper.

The `.app` bundle keeps the publish payload under `Contents/MacOS` so the same built-in `LULU`, `default.luluvx`, onboarding stems, `Tools\Rvc`, and bundled runtime path resolution continue to work without editor/onboarding redesign.

For an actual public Mac release, run the Mac release script on a real Mac host so the resulting bundle/archive can be launch-tested there before upload.

Real publish/release verification still needs a Mac host:

- launch the built `LULUvx.app`
- confirm Finder double-click and `.luluvx` file-open behavior
- confirm bundled-runtime auto-provisioning and Stage 1/Stage 2 on macOS
- decide later whether to add codesign, notarization, quarantine handling, and DMG packaging

## Source build

This repository publishes from the workspace root. Product docs, release scripts, and packaging inputs live at the top level, and the OpenUtau-derived app source stays under [OpenUtau-source](OpenUtau-source).

Repo-controlled product assets live under [product-assets](product-assets).

The bundled singer runtime is intentionally not checked in by default. To build staged/dev or Windows release outputs that can auto-provision training on a fresh machine, provide the curated runtime from:

- [bundled-runtime\Rvc](bundled-runtime/Rvc)
- `LULUVX_PACKAGED_RVC_RUNTIME_ROOT`

For macOS bundles, provide a Mac runtime payload either:

- directly under `bundled-runtime\Rvc\osx-arm64` or `bundled-runtime\Rvc\osx-x64`
- or through `LULUVX_PACKAGED_RVC_RUNTIME_ROOT` pointing to the RID root or a parent folder that contains RID-specific subfolders

Primary local commands:

- stage the dev app:
  - `& '.\Run-StageDefaultLuluFork.ps1'`
- stage the dev macOS app bundle:
  - `pwsh ./Run-StageLULUvxMacBundle.ps1 -RuntimeIdentifier osx-arm64`
- build the Windows release:
  - `& '.\Run-BuildLULUvxRelease.ps1'`
- build the macOS release bundle:
  - `pwsh ./Run-BuildLULUvxMacRelease.ps1 -RuntimeIdentifier osx-arm64`
- smoke-test the one-click installer from an installer-only folder:
  - `& '.\scripts\Run-LULUvxInstallerSmoke.ps1'`
- smoke-test a built macOS app bundle layout:
  - `pwsh ./scripts/Run-LULUvxMacBundleSmoke.ps1 -RuntimeIdentifier osx-arm64 -BundlePath ./dist/LULUvx-osx-arm64/LULUvx.app`

Release binaries do not belong in source control. The public Windows installer is linked from GitHub and hosted externally on Google Drive; `LULUvx-win-x64.zip` remains only the optional portable/manual artifact.

## Platform status

`LULUvx` is still Windows-first for validated shipping, but the workspace now also has a real macOS `.app` build/release path. The Windows installer is still the most verified public delivery route; macOS still needs real-host launch QA and any future signing/notarization work.

## Project docs

- [AGENTS.md](AGENTS.md): implementation guardrails and current product rules
- [REDESIGN.md](REDESIGN.md): current product definition and architecture direction
- [NEXT_STEPS.md](NEXT_STEPS.md): milestone status and remaining follow-up
- [WORKLOG.md](WORKLOG.md): chronological handoff notes
- [NOTICE.md](NOTICE.md): licensing and release-input notes
