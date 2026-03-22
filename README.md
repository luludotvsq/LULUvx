# LULUvx

<p align="center">
  <img src="legacy-assets/luluvx-icon-test.png" alt="LULUvx app artwork" width="240">
</p>

`LULUvx` is a desktop singing voice studio built around `LULU`, guided onboarding, and one-click personal singer setup.

## Download for Windows

- [Download LULUvx installer (Google Drive)](https://drive.google.com/file/d/1MMdx7ijbhCFxan2W0GlBKA6eIHATVIaU/view?usp=sharing)

GitHub is the public home for the source code, release notes, and project docs. The Windows installer is linked here and on the GitHub release page.

## What the installer includes

- built-in `LULU`
- `default.luluvx`
- guided onboarding inside the app
- bundled singer-training runtime
- the shipped `Starstruck` demo stems

## Windows install

Download `LULUvx-Setup-win-x64.exe` from the link above or from the same link on the GitHub release page.

The installer already contains the app payload, built-in `LULU`, `default.luluvx`, the bundled singer runtime, and the shipped demo stems. `LULUvx-win-x64.zip` is only the optional portable/manual artifact and is not the main public download.

## Local build

This repository contains the desktop app source, packaging scripts, and product assets.

If you are building locally and want the singer-training flow to work on a fresh machine, provide the packaged runtime from either:

- [bundled-runtime\Rvc](bundled-runtime/Rvc)
- `LULUVX_PACKAGED_RVC_RUNTIME_ROOT`

Primary local commands:

- stage the dev app with `& '.\Run-StageDefaultLuluFork.ps1'`
- build the Windows release with `& '.\Run-BuildLULUvxRelease.ps1'`
- smoke-test the one-click installer with `& '.\scripts\Run-LULUvxInstallerSmoke.ps1'`

Release binaries do not belong in source control. The public Windows installer is linked from GitHub and hosted externally on Google Drive.

## Project docs

- [AGENTS.md](AGENTS.md): implementation guardrails and current product rules
- [REDESIGN.md](REDESIGN.md): current product definition and architecture direction
- [NEXT_STEPS.md](NEXT_STEPS.md): milestone status and remaining follow-up
- [WORKLOG.md](WORKLOG.md): chronological handoff notes
- [NOTICE.md](NOTICE.md): licensing and release-input notes
