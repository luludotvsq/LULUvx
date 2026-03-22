# Worklog

## What Has Already Been Built

- `Lulu X` has already been reoriented away from live render-time RVC as the main product direction.
- `LULU` already exists as the built-in default singer.
- `default.luluvx` already provides the correct empty `LULU` project state for the onboarding background.
- `MainWindow` already creates a new project at startup.
- clean startup now lands on the real editor shell instead of the welcome page.
- no-argument launches now always show onboarding above that fresh editor shell.
- crash recovery and explicit file-open launches now bypass onboarding and go straight into the requested project state.
- a blocking `Hello LULU!` overlay now exists above the live editor.
- the overlay now runs the authored intro dialogue sequence through the `Maybe later!` branch with manual-only advance.
- `File > Hello LULU!` now replays the onboarding shell after the normal save prompt and a fresh empty `LULU` project reset.
- editor key handling, drag/drop, playback hotkeys, and import entry points are blocked while the onboarding shell is active.
- onboarding music now starts only when the overlay appears, not during splash startup.
- onboarding portraits plus the final `Starstruck acapella.wav` and `Starstruck INST.wav` stems now ship in `OnboardingAssets`, and the intro loop now reconstructs full `Starstruck` from those two stems at runtime.
- a resumable personal-singer wizard already exists.
- the current setup flow already supports:
  - onboarding choice persistence
  - saved-session resume
  - voice input validation for single file, folder, and zip
  - dataset preparation
  - single-file dataset slicing before RVC preprocess
  - training workspace preparation
  - local training
  - representative subset conversion
  - full singer package build
  - singer registration
- the overlay now runs public `Stage 1: Voice model creation` directly after the authored step 6 lead-in and upload save.
- Stage 1 now produces and reveals a generated `Starstruck` demo before Stage 2 starts, and Stage 2 now waits for explicit user advance from that reveal dialogue.
- the overlay now runs public `Stage 2: Voicebank creation` directly after the Stage 1 reveal and ends with the authored completion dialogue.
- stale Stage 1 and Stage 2 progress callbacks are now guarded so late updates cannot repaint the overlay back to a working card after a later terminal state is visible.
- saved upload, `Stage1InProgress`, `Stage1Reveal`, and `Stage2InProgress` sessions now resume directly from their real saved point instead of replaying intro.
- Stage 2 full-singer conversion progress now surfaces real `X of Y` batch progress and saved-manifest resume counts instead of appearing frozen during long packaged builds.
- Stage 2 full-singer conversion now also runs through one manifest-aware Python batch session instead of reloading the RVC model once per WAV.
- successful singer-creation completion now hands back the live project with the user's installed singer on `Track1` and `LULU` on `Track2`.
- cross-platform-oriented foundations already exist for:
  - product/data paths
  - process execution
  - ffmpeg discovery
  - GPU backend detection
  - singer-setup path management
  - packaged RVC dependency paths
  - external file/folder/url opening
- staged and release outputs now strip persisted runtime state before handoff so packaged builds start clean.
- staged and release outputs now also ship a curated bundled singer runtime payload under `Dependencies\Rvc` so onboarding can auto-provision it on a fresh machine.

## What Is Locked By Product Direction

- first-run onboarding must happen above the real editor, not a fake background
- the background must be the real empty `LULU` project
- onboarding must be a fully controlled overlay that blocks editor interaction
- the public long-running flow has two stages only:
  - `Stage 1: Voice model creation`
  - `Stage 2: Voicebank creation`
- replay must be available under `File > Hello LULU!`
- replay replaces the current project with a fresh empty `LULU` project after the normal save prompt
- successful singer-creation handoff should end with the user's installed singer on `Track1` and `LULU` on `Track2`; skipped or unsuccessful onboarding should still leave the empty `LULU` project intact
- the WAV drag/drop bug is tracked separately from the onboarding work

## What Is Still Partially Built

- no known code milestone remains partially built right now
- the remaining work is release QA on fresh-machine runtime provisioning, packaged 100-epoch Stage 1 training performance, restored full-song onboarding-loop playback, reference-matched Stage 1 demo playback, manual Stage 1 reveal advance, live Stage 2 single-process full-conversion progress on packaged builds, uploaded-portrait fidelity on the installed singer, onboarding replay and bypass behavior, the larger bundled-runtime package size, and real-host macOS bundle launch/runtime validation

## What Changed In This Thread

- changed the shared packaging helper in `scripts\LULUvx-BuildPackaging.ps1` so bundled singer runtimes now resolve by target RID, validate platform-appropriate Python/`ffmpeg`/`ffprobe` layout, and avoid Windows-only path joins when assembling cross-platform packaging outputs
- changed `OpenUtau\OpenUtau.csproj` and `OpenUtau.Test\OpenUtau.Test.csproj` so an explicit `TargetFramework` override can publish `net8.0` on Windows hosts for `osx-*` bundle builds without disturbing the normal Windows default
- added `Run-StageLULUvxMacBundle.ps1` to cross-publish `osx-arm64` / `osx-x64`, assemble a real unsigned `LULUvx.app`, and verify the resulting bundle layout under `dist\LULUvx-dev-osx-*`
- added `Run-BuildLULUvxMacRelease.ps1` to build `dist\LULUvx-osx-*\LULUvx.app` plus `dist\releases\LULUvx-osx-*.tar.gz` from the same published payload
- added `scripts\Run-LULUvxMacBundleSmoke.ps1` so the critical Mac bundle layout can be verified from this Windows environment without pretending launch/runtime behavior was actually exercised
- changed macOS bundle assembly so the branded `Info.plist`, `PkgInfo`, and `LULUvx.icns` live under `Contents`, while the product payload stays under `Contents\MacOS` with the same built-in `LULU`, `default.luluvx`, onboarding stems, `Tools\Rvc`, and bundled singer runtime layout expected by the app today
- changed the bundled-runtime input contract so Mac builds can consume `bundled-runtime\Rvc\osx-arm64` / `osx-x64` or an env-root parent containing RID-specific payloads, instead of assuming the checked-in flat Windows runtime shape for every platform
- verified the new Mac path from this environment by cross-publishing `osx-arm64`, staging `dist\LULUvx-dev-osx-arm64\LULUvx.app`, passing `scripts\Run-LULUvxMacBundleSmoke.ps1` against both staged and release bundles, and producing `dist\releases\LULUvx-osx-arm64.tar.gz` with a temporary stand-in Mac runtime payload
- reran the focused redesign/runtime regression suite and confirmed `125` passing tests after the build-system and packaging changes
- replaced the old NSIS sidecar-zip delivery with a single-file Inno Setup installer definition in `scripts\LULUvxInstaller.iss`, so `LULUvx-Setup-win-x64.exe` now carries the real Windows install payload directly
- changed `Run-BuildLULUvxRelease.ps1` to resolve a pinned `ISCC.exe` compiler from the machine or a pinned `Tools.InnoSetup` package under `.tools`, normalize Windows version metadata for Inno, fail hard on compiler errors, and optionally reuse the existing portable zip via `-SkipZip` for installer-only rebuilds
- kept `LULUvx-win-x64.zip` as the optional portable/manual release artifact, but removed it from the normal installer flow so users no longer need to place a companion zip beside the installer
- added `scripts\Run-LULUvxInstallerSmoke.ps1` to verify install and uninstall from a temp folder that contains only the installer exe, including the app payload, bundled runtime, `default.luluvx`, the `LULU` singer, the two shipped `Starstruck` stems, the Start Menu shortcut, and file association registration/cleanup
- rebuilt the release outputs and verified a final `2,378,428,933` byte `dist\releases\LULUvx-Setup-win-x64.exe`, plus a passing no-sidecar current-user installer smoke
- changed the onboarding intro loop so it now mixes `Starstruck acapella.wav` plus `Starstruck INST.wav` live instead of playing the instrumental stem by itself
- kept the Stage 1 reveal path locked to converting only `Starstruck acapella.wav` and mixing that result back with `Starstruck INST.wav`
- tightened single-file upload validation so unreadable audio is rejected before the upload is accepted
- changed single-file dataset preparation to decode, resample, slice, and write numbered training clips before the external RVC preprocess stage runs
- changed the old zero-clip single-file failure path into a friendly saved-work Stage 1 error that stops during dataset preparation
- updated onboarding upload copy so a single-file recording clearly implies automatic clip splitting
- added focused regressions for the two-stem onboarding loop mixer, single-file dataset slicing, unreadable upload rejection, and the updated upload preview copy
- verified the expanded focused test pass and the staged/dev build, including the staged two-stem payload and bundled runtime payload
- normalized the vendor `my_utils.py` helper during runtime resolution, runtime provisioning, and staged/release packaging so bundled preprocess and pitch extraction no longer fail on the upstream SQLite formant-cache path
- changed zero-output Stage 1 preprocess failures to save the `preprocess.log` tail into session diagnostics and throw a friendlier saved-work runtime error instead of only surfacing `no training clips were created`
- verified the staged bundled runtime directly against real clipped audio from `Ayu Voice.wav`: packaged preprocess created 20 `0_gt_wavs` clips and packaged `extract_f0_print.py` created 20 pitch files in both `2a_f0` and `2b-f0nsf`
- fixed the packaged Stage 1 training startup/runtime path so the staged bundled runtime now preserves `i18n\en_US.json`, patches the vendor train startup script away from the broken SQLite cache path, and creates the flat `weights` directory the vendor checkpoint saver expects
- verified the rebuilt staged bundled runtime directly against `Ayu Voice.wav` end-to-end through packaged preprocess, packaged pitch extraction, packaged feature extraction, and a one-epoch packaged train run that successfully wrote `Dependencies\Rvc\weights\ayutestv1-manual-002.pth`
- added a shared singer-assignment helper so onboarding handoff and normal manual singer selection now use the same singer, phonemizer, renderer, and refresh path
- hardened Stage 1 and Stage 2 presentation against stale progress callbacks so late updates cannot repaint a finished card back to working
- changed onboarding startup to resume saved upload, `Stage1InProgress`, `Stage1Reveal`, and `Stage2InProgress` sessions from their real saved point instead of replaying intro
- changed successful onboarding completion so it now hands back the live project with the user's installed singer on `Track1` and `LULU` on `Track2`
- changed the Stage 1 reveal dialogue so it now waits for explicit user advance before Stage 2 begins
- changed Stage 2 full-singer conversion so it now reports real `X of Y` batch progress, including saved-manifest resume counts
- replaced the older fixed-gain Stage 1 demo mixer with reference-matched Starstruck stem mixing so the converted vocal follows the original song balance more closely
- changed Stage 1 onboarding training defaults to `100` epochs with no meaningful midpoint retry checkpoint, and changed Stage 1 training retry so it clears prior experiment-local resume artifacts and restarts model training from epoch 0
- removed the hidden representative-subset proof-of-concept conversion from the onboarding Stage 1 path so the Starstruck reveal no longer waits on that extra conversion gate
- patched runtime normalization and staged packaging so `extract_feature_print.py` now stays on float32 during packaged CUDA feature extraction instead of producing collapsed NaN feature output on real onboarding clips
- replaced the per-file Stage 2 converter launch pattern with a single manifest-aware batch inference helper that streams JSONL progress events, preserves manifest-based resume/cancel semantics, and avoids repeated HuBERT/model startup cost on large singer builds
- fixed the staged/runtime batch-helper manifest contract so new requests now serialize in snake_case and the packaged `run-rvc-batch-infer.py` helper accepts both snake_case and older PascalCase manifests, resolving the reported packaged Stage 1 `KeyError: 'progress_jsonl_path'` crash
- tightened Stage 1 demo loudness matching with envelope-based vocal gain matching plus soft limiting so the packaged Starstruck reveal tracks the original song balance more closely than the old global gain-plus-attenuation path
- fixed reused singer-package metadata so Stage 2 now refreshes singer name and uploaded portrait on existing package roots, preserves the uploaded image extension, and fails safely if the portrait file is missing instead of silently keeping LULU's portrait
- verified the expanded onboarding/release-hardening test pass with `109` passing tests, rebuilt staged/dev app at `dist\LULUvx-dev`, confirmed only `Starstruck acapella.wav` and `Starstruck INST.wav` ship in staged onboarding audio, confirmed the staged app ships `Tools\Rvc\run-rvc-batch-infer.py`, and confirmed the staged bundled runtime now ships the patched float32 `extract_feature_print.py`
- backed up the old nested `OpenUtau-source\.git` directory into ignored storage under `.repo-backup`, then initialized the real source repo at the workspace root on `main`
- tightened the root `.gitignore` after the first root `git status` exposed that the old unanchored `SingerSetup/` ignore would have hidden real source under `OpenUtau-source`
- sanitized the public root docs for GitHub publication by switching the main commands and links to repo-relative paths and removing the private machine-only art references from `AGENTS.md`
- confirmed the new root repo now stages the top-level docs/scripts plus `OpenUtau-source` as ordinary content while continuing to ignore `.dotnet`, `.tools`, `.repo-backup`, `dist`, `legacy-dist`, scratch output, local app state, logs, and the external bundled runtime payload
- `gh` is not installed in this environment, so creating the empty GitHub repo, adding the remote, pushing, and uploading release assets still need to be done outside this session

## What Is Blocked

- no hard technical blocker is known right now; the previously reported packaged-runtime Stage 1 preprocess and train-start/save blockers are resolved in the repo and verified on the staged runtime
- the main process constraint is discipline: future threads should complete one milestone from [NEXT_STEPS.md](NEXT_STEPS.md), verify it, update docs if needed, and stop

## Deprecated / Frozen Areas

- the old live per-render RVC playback/export path is deprecated as product direction
- public per-track live RVC model selection should not be restored
- the old wizard remains usable code, but it should no longer be treated as the target first-run surface
- redesigning the core OpenUtau editor is out of scope for this onboarding work

## Recommended Next Work

No tracked milestones remain in [NEXT_STEPS.md](NEXT_STEPS.md).

The highest-value follow-up is manual release QA:

- validate fresh-machine runtime auto-provisioning from the packaged `Dependencies\Rvc` payload in both staged/dev and Windows release outputs
- validate the unsigned `LULUvx.app` on a real Mac host, including launch, Finder file-open behavior, bundled-runtime auto-provisioning, onboarding, and full Stage 1 / Stage 2 completion
- run clean launch, replay, recovery bypass, file-open bypass, restored full-song onboarding-loop playback, packaged 100-epoch Stage 1 training, reference-matched Stage 1 demo playback, saved-state resume behavior, manual Stage 1 reveal advance, live Stage 2 single-process full-conversion progress, final successful `Track1` = user / `Track2` = `LULU` handoff, stock editor playback, uploaded-portrait fidelity, and full Stage 1 to Stage 2 completion checks on the packaged builds
- run both single-file Stage 1 cases on the packaged build: a usable recording that reaches training, and a silent/unusable recording that fails early with the saved-work message
- confirm distribution expectations for the larger Windows release zip now that the bundled singer runtime is included
- confirm clean-machine one-click install, launch, upgrade, and uninstall behavior with the final single-file `LULUvx-Setup-win-x64.exe`
- decide separately whether codesign, notarization, quarantine handling, and DMG packaging should become the next Mac-specific milestone

Latest publish-hardening pass:

- added a root `.gitignore`, public-facing `README.md`, root `LICENSE`, and root `NOTICE.md` so the workspace can be published as a source-only repo instead of an internal workbench
- moved staged/dev and release packaging off private desktop paths by sourcing `LULU` and `default.luluvx` from repo-controlled `product-assets`
- removed the private-machine bundled-runtime fallback and now require the curated runtime from `bundled-runtime\Rvc` or `LULUVX_PACKAGED_RVC_RUNTIME_ROOT`
- removed dead legacy conversion scripts plus generated manifest/report clutter, and purged the remaining banned old-name literals from tracked docs/scripts/source comments/tests
- verified `125` passing focused tests, rebuilt a clean staged/dev app, rebuilt a clean Windows release payload, and produced `dist\releases\LULUvx-win-x64.zip`
- replaced the old sidecar-zip bootstrap with a one-file Inno Setup installer, verified a fresh `dist\releases\LULUvx-Setup-win-x64.exe` rebuild, and passed the scripted no-sidecar installer smoke in `scripts\Run-LULUvxInstallerSmoke.ps1`
