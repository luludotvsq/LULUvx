# Next Steps

This file is the ordered milestone list for future threads.

Important rule: each fresh thread should implement one milestone only, verify it, update the handoff docs if needed, and then stop.

## Completed: Move onboarding onto the real editor shell

Completed work:
- clean startup now lands on the real editor shell backed by `default.luluvx`
- no-argument launches now always show the onboarding overlay, while recovery restores and explicit file-open launches bypass onboarding
- `MainWindow` now hosts a blocking `Hello LULU! 💜` overlay above the live editor
- `File > Hello LULU! 💜` now replays onboarding after the normal save prompt and a fresh empty `LULU` project reset
- editor key handling, playback hotkeys, drag/drop, and import entry points are blocked while the overlay is active
- staged and release outputs now scrub persisted runtime state like `prefs.json`, `SingerSetup`, `Backups`, `Cache`, and `Logs` before handoff
- focused tests now cover the startup shell and overlay state in `MainWindowViewModelTest`
- focused tests now also cover the replay menu item in `MainWindowTest`

## Completed: Build the dialogue presentation and onboarding audio layer

Completed work:
- the temporary shell card is replaced with a dialogue-first `Hello LULU! 💜` overlay presentation
- intro steps 1-4, the exact `Yes, please!` / `Maybe later!` choice prompt, the updated step 3 copy, the post-upload Stage 1 lead-in line, and the updated `Maybe later!` farewell now run inside a timer-driven state machine
- dialogue text now reveals manually with click-or-key advance semantics and no auto-advance
- the portrait is now composed outside the top-left of the dialogue box and the dialogue shell is centered in the app window with a neutral dim scrim, a white card, and LULUvx purple accents
- onboarding music now starts only when the blocking overlay appears, not during splash startup
- dialogue reveal now stays silent so the `Starstruck` bed carries the onboarding audio by itself
- focused tests now cover the dialogue progression and branching rules in `HelloLuluOnboardingViewModelTest`

## Completed: Add the upload panel, validation surface, and session persistence upgrades

Completed work:
- the `Yes, please!` branch now stays inside the overlay through the authored upload panel, then the Stage 1 lead-in line, with no separate `Upload` / `Cancel` branch
- the overlay now collects voicebank name, portrait image, and audio input with inline validation instead of jumping straight into the old dialog
- upload sessions now persist copied portrait and audio assets inside the singer-setup working directory for resume safety
- the session model now stores original upload paths, copied upload paths, authored onboarding stage, and placeholder generated-demo paths
- image file picking support now exists alongside audio file, zip, and folder selection
- voice input validation now reports a soft short-duration warning when total measurable audio is under five minutes
- pending setup sessions now prefill the upload panel and surface `Continue where we left off`
- portrait paths now flow through the package-build request path so later milestones do not drop the uploaded image
- focused tests now cover upload persistence, short-duration validation, and the expanded onboarding state machine

## Completed: Implement Stage 1 orchestration and the `Starstruck` demo reveal

Completed work:
- the authored upload save now lands on the Stage 1 lead-in line, and once that line fully reveals it auto-starts in-overlay `Stage 1: Voice model creation`
- the existing dataset, training-workspace, voice-model, and representative-subset checkpoints are now remapped into public Stage 1 card states while keeping the representative subset internal-only for checkpointing and resume
- Stage 1 now generates a `Starstruck` demo by converting only `Starstruck acapella.wav` through the trained model and mixing that vocal with `Starstruck INST.wav`
- the overlay now shows authored Stage 1 working, ready, and failure cards with `Continue`, `Retry`, and `Details`
- the step 7 reveal now swaps onboarding audio from the quiet loop to the generated demo and keeps that demo looping into the temporary Stage 2 bridge
- focused tests now cover the Stage 1 demo service, Stage 1 orchestration flow, and the updated onboarding state machine

## Completed: Auto-provision bundled singer setup tools during onboarding

Completed work:
- the shared personal-singer orchestrator now checks runtime readiness before any runtime-dependent training, checkpoint, demo, or package-build step
- if the local singer runtime is missing but a packaged runtime is available, LULUvx now prepares it automatically with no extra prompt before continuing
- runtime preparation now reports through the existing Stage 1 and Stage 2 progress surface instead of failing as a raw startup error
- onboarding runtime failures now use a friendlier saved-work message while preserving the raw technical error inside the singer setup session diagnostics
- focused tests now cover automatic runtime provisioning for Stage 1 and Stage 2 continuation paths, plus the friendly onboarding failure presentation
- release-hardening follow-through now packages the curated training runtime payload into staged/dev and release outputs so fresh-machine auto-provisioning can succeed

## Completed: Implement Stage 2 voicebank creation and completion handoff

Completed work:
- the Stage 1 reveal now auto-starts in-overlay `Stage 2: Voicebank creation` once the full reveal line is shown, instead of reopening `PersonalSingerSetupDialog`
- the existing package-build chain is now remapped into authored Stage 2 progress and failure states inside the `Hello LULU!` overlay
- Stage 2 now keeps representative-subset work internal-only and surfaces only full voicebank packaging progress
- singer registration now refreshes the in-app singer list before onboarding ends
- the step 8 completion dialogue now appears only after Stage 2 finishes successfully
- finishing onboarding now returns cleanly to the same real project, with successful singer creation ending in the user's installed singer on track 1 and `LULU` on track 2
- singer-package sessions now persist `Stage2InProgress` and `Completed` onboarding stages so resumed packaging stays coherent
- focused tests now cover the Stage 2 overlay state machine and package-build onboarding-stage persistence

## Completed: Fix WAV drag/drop to create audio-only tracks

Completed work:
- dropped and imported WAVs now continue to create `UWavePart` parts on dedicated tracks
- audio-only tracks now hide `LULU` singer chrome, including the avatar, singer picker, phonemizer, renderer, and overflow entry points
- normal singer-track defaults remain unchanged for real vocal tracks
- track-header presentation now refreshes when part composition changes so imported audio updates the UI immediately
- focused tests now cover audio import track creation and audio-only track-header presentation

## Completed: Retire stale wizard surfaces and wording

Completed work:
- removed the legacy `Tools > Personal Singer Setup...` entry so the public singer-creation entry point remains the blocking onboarding overlay and `File > Hello LULU!`
- removed the stale welcome-page singer-setup card, its old `Use LULU Now` / `Build My Own Singer` / `Resume Setup` actions, and the unused view-model plumbing behind that dead surface
- kept unfinished singer-work resume flowing through the overlay itself instead of a parallel legacy wizard surface
- focused tests now cover the absence of the legacy Tools-menu entry and welcome-page singer prompt in `MainWindowTest`

## Completed: Tighten stage waiting UX and playback startup

Completed work:
- Stage 1 and Stage 2 now auto-start as soon as their lead-in dialogue fully reveals, with no extra click step in between
- the onboarding overlay now suppresses generic advance hints and ignores generic advance input while a stage is running
- Stage 1 and Stage 2 working cards now show honest progress with checkpoint-based determinate bars where available and indeterminate bars for long-running spans
- stage success and failure now auto-transition to the next success or failure surface instead of leaving the user on a dead waiting line
- playback startup now validates voice render readiness before transport start so native `LULUvx` projects and opened projects no longer fail as silent dead playback when voice content is not ready
- missing external wave references now degrade without blocking voice playback startup, and render-start failures now surface as explicit user-facing errors instead of doing nothing
- focused tests now cover stage auto-start behavior, stage-card progress presentation, and playback startup failure handling in `PlaybackManagerTest`

## Completed: Restore stock editor playback boundaries and targeted LULU compatibility

Completed work:
- opening existing projects no longer rewrites every loaded track to `LULU` plus the LULU-specific phonemizer
- shared editor playback no longer uses the custom playback-start blocker; outside onboarding, playback is back on the stock OpenUtau render-start path
- legacy `LULULTEV2` project references now normalize to the shipped `LULU` singer only as a compatibility fix
- loaded `LULU` tracks that still reference the old stock default phonemizer now upgrade narrowly to the LULU compatibility phonemizer instead of staying on an unrenderable default
- the `LULUvx.Core.DefaultPhonemizer` compatibility alias now delegates to the stock English X-SAMPA phonemizer behavior so `LULU` tracks stay renderable without changing the shared editor path
- the onboarding upload form now hides the portrait while dialogue and stage screens continue to show it
- focused tests now cover product-default compatibility normalization, the LULU phonemizer compatibility alias, the upload-form portrait rule, and the restored playback-manager boundary

## Completed: Package the bundled singer runtime and final Starstruck stems

Completed work:
- staged and release packaging now mirror only `Starstruck acapella.wav` and `Starstruck INST.wav` into `OnboardingAssets\Audio`, and the onboarding intro loop no longer depends on a separate shipped `Starstruck.wav` asset
- the Stage 1 demo path remains locked to converting only `Starstruck acapella.wav` and mixing that result back with `Starstruck INST.wav`
- staged and release packaging now copy a curated bundled singer runtime payload into `Dependencies\Rvc`, so fresh-machine onboarding can auto-provision the local runtime before Stage 1 or Stage 2 runtime-dependent work starts
- the packaged runtime now strips the vendor runtime's hardcoded local-path append from `extract_f0_print.py` during packaging while otherwise preserving the reusable offline training and batch-conversion pieces
- focused tests now cover exact Starstruck asset resolution and bundled runtime provisioning, in addition to the existing Stage 1 demo and onboarding runtime checks

## Completed: Restore the full-song onboarding loop and harden single-file Stage 1 prep

Completed work:
- the onboarding intro loop now reconstructs full `Starstruck` live from `Starstruck acapella.wav` plus `Starstruck INST.wav`, while staged/dev packaging still ships only those two stems
- Stage 1 still converts only `Starstruck acapella.wav`, then mixes that converted vocal with `Starstruck INST.wav` for the personalized demo reveal
- single-file uploads are now rejected up front when the selected audio cannot actually be decoded
- single-file dataset preparation now slices a usable recording into numbered training clips before the external RVC preprocess stage runs
- silent or otherwise unusable single-file recordings now fail during dataset preparation with a friendly saved-work Stage 1 message instead of reaching the old `no training clips were created` preprocess error
- focused tests now cover the two-stem onboarding loop mixer, unreadable single-file upload rejection, single-file dataset slicing, and the updated upload copy
- focused verification now includes the expanded test filter and a staged/dev build check confirming only the two shipped stems plus the bundled runtime payload

## Completed: Patch packaged-runtime Stage 1 preprocess compatibility

Completed work:
- runtime resolution, runtime provisioning, and staged/release packaging now normalize the vendor `my_utils.py` helper so bundled preprocess and pitch extraction no longer depend on the upstream broken SQLite formant-cache path
- Stage 1 preprocess now preserves the `preprocess.log` tail in session diagnostics and throws a friendlier saved-work failure if Python finishes with zero generated clips again
- focused tests now cover runtime normalization in `RvcTrainingRuntimeResolverTest`, packaged-runtime normalization in `SingerSetupRuntimeProvisioningServiceTest`, and the friendly zero-output preprocess failure path in `PersonalSingerTrainingServiceTest`
- staged verification now includes a direct packaged-runtime repro against real clipped audio from `Ayu Voice.wav`, producing 20 `0_gt_wavs` clips and 20 `2a_f0` / `2b-f0nsf` pitch files with the staged bundled runtime

## Completed: Patch packaged-runtime Stage 1 train startup and checkpoint-save compatibility

Completed work:
- staged and release packaging now preserve the runtime `i18n` payload and create the packaged `Dependencies\Rvc\weights` directory expected by the vendor training script
- runtime provisioning now also ensures the target flat runtime has a writable `weights` directory even when the packaged bundle is copied to a fresh local dependency root
- packaged runtime normalization now patches the vendor train startup script away from the broken in-memory SQLite cache path while keeping the flat Windows runtime layout intact
- focused tests now cover the provisioned `weights` directory and the normalized train startup script in `SingerSetupRuntimeProvisioningServiceTest` and `RvcTrainingRuntimeResolverTest`
- staged verification now includes a direct packaged-runtime Stage 1 repro against `Ayu Voice.wav` that reached preprocess, pitch extraction, feature extraction, and a one-epoch training run, then wrote `weights\ayutestv1-manual-002.pth` successfully

## Completed: Harden onboarding completion, resume, and final project handoff

Completed work:
- stale Stage 1 and Stage 2 progress callbacks are now guarded so late updates cannot repaint the overlay back to a working card after a later terminal state is visible
- saved upload, `Stage1InProgress`, `Stage1Reveal`, and `Stage2InProgress` sessions now resume directly from their real saved point instead of restarting from intro
- Stage 1 continuation now persists `stage-1-in-progress` before long-running work begins so resume can re-enter the correct waiting state
- successful onboarding completion now hands the live project back with the user's installed singer on `Track1` and `LULU` on `Track2`
- a shared singer-assignment helper now keeps onboarding handoff and normal manual singer selection on the same assignment, phonemizer, renderer, and validation path
- focused tests plus staged/dev build verification were completed for the new resume, stale-progress, and project-handoff paths

## Completed: Fix Stage 2 progress visibility, Stage 1 reveal advance, and Stage 1 demo mix matching

Completed work:
- Stage 2 full-singer conversion now reports real batch progress during packaged builds instead of leaving the user on a visually static long-running card
- resumed `stage-2-in-progress` sessions now read saved manifest counts immediately so the progress card reflects real `X of Y` conversion status before the worker continues
- the Stage 1 reveal dialogue no longer auto-starts Stage 2; it now waits for explicit user advance just like the rest of the dialogue flow
- Stage 1 still converts only `Starstruck acapella.wav`, but the generated demo mix now matches the original Starstruck stem balance instead of relying on the older fixed vocal/instrumental gain offsets
- focused tests now cover per-item batch conversion progress, resumed Stage 2 manifest progress, manual Stage 1 reveal advance, and reference-matched Stage 1 demo mixing
- focused verification completed with `123` passing tests

## Completed: Fix onboarding performance, demo loudness, and portrait fidelity

Completed work:
- Stage 1 onboarding training now defaults to `100` epochs with `-se 100`, and Stage 1 retries clear prior experiment-local `G_*.pth`, `D_*.pth`, and exported singer snapshots so model training restarts from epoch 0 instead of resuming from a midpoint checkpoint
- the onboarding workflow no longer spends extra time on the representative-subset proof-of-concept conversion before revealing the Stage 1 Starstruck demo; that subset path remains available only for explicit dev/POC use
- runtime normalization and staged packaging now patch `extract_feature_print.py` so packaged CUDA feature extraction stays on float32 instead of dropping NaN features on real onboarding clips
- Stage 2 batch conversion now uses one manifest-aware Python inference session per run, keeps live `X of Y` progress flowing from a JSONL progress file, and preserves manifest-based resume/cancel semantics without reloading HuBERT and the RVC model once per file
- the staged/runtime batch-helper manifest contract now writes snake_case request keys and the packaged Python helper accepts both snake_case and older PascalCase manifests, preventing the packaged `KeyError: 'progress_jsonl_path'` crash on saved or newly generated conversion requests
- the Stage 1 demo mixer now envelope-matches the converted vocal back to the original Starstruck acapella and uses final soft limiting instead of the older whole-song peak-throttle path, bringing the packaged demo mix back toward original-song loudness
- singer-package metadata refresh is now rerun on reused package roots, the uploaded portrait file keeps its original extension, and missing portrait files now fail Stage 2 with a recoverable saved-work error instead of silently falling back to LULU art
- focused tests now cover the updated 100-epoch training defaults, training-retry artifact cleanup, early feature-collapse failure, runtime feature-extraction patching, single-process batch conversion progress/cancel semantics, stricter Stage 1 demo loudness matching, and reused-package portrait refresh
- focused verification completed with `109` passing onboarding/release-hardening tests, and the rebuilt staged app now ships the patched runtime plus the new `Tools\Rvc\run-rvc-batch-infer.py` helper

## Completed: Final pre-GitHub publish cleanup and Windows installer

Completed work:
- the workspace root now has a public-facing `README.md`, root `LICENSE`, root `NOTICE.md`, and a source-only `.gitignore` that excludes staged builds, release outputs, local runtime/session state, generated reports, and other workspace junk
- built-in product assets are now repo-controlled under `product-assets\Singers\LULU` and `product-assets\Templates\default.luluvx`, so staged/dev and release packaging no longer depend on private desktop paths
- the bundled singer runtime no longer falls back to a private machine path; staged/dev and release packaging now require the curated runtime from `bundled-runtime\Rvc` or `LULUVX_PACKAGED_RVC_RUNTIME_ROOT`
- the Windows release pipeline now produces both `LULUvx-win-x64.zip` and `LULUvx-Setup-win-x64.exe`
- because the bundled-runtime payload exceeds NSIS' single-file installer limit, the Windows installer now acts as a bootstrap that installs from the matching `LULUvx-win-x64.zip` sitting beside it
- dead legacy conversion scripts and generated data files were removed, and tracked docs/scripts/source comments/tests no longer contain the banned old-name literals
- focused verification completed with `125` passing tests, a clean staged/dev rebuild, a clean Windows release payload rebuild, a working bootstrap installer build, and a zero-hit banned-string scan across tracked docs/scripts/source

## Completed: Replace the bootstrap sidecar installer with a real one-click Windows install flow

Completed work:
- the Windows release pipeline now builds `LULUvx-Setup-win-x64.exe` as a single-file Inno Setup installer directly from the published payload, so normal users install from one download instead of juggling a companion zip
- `LULUvx-win-x64.zip` remains available only as the optional portable/manual artifact from the same publish root; the installer no longer depends on it
- the release build now resolves a pinned `ISCC.exe` compiler from the local machine or a pinned `Tools.InnoSetup` package under `.tools`, and the build now hard-fails if the installer compiler exits nonzero
- installer packaging now carries the app payload, built-in `LULU`, `default.luluvx`, the bundled singer runtime, the shipped `Starstruck` stems, VC redist setup, file association registration, uninstall support, and cleanup for the legacy NSIS uninstall key
- added `scripts\Run-LULUvxInstallerSmoke.ps1` so release verification can install from a folder containing only `LULUvx-Setup-win-x64.exe`, assert the critical payload, Start Menu shortcut, and file association registration, then uninstall and confirm cleanup
- focused verification completed with a fresh `Run-BuildLULUvxRelease.ps1 -SkipPublish` release rebuild, installer-only rebuilds via `-SkipZip`, a final `2,378,428,933` byte one-file installer build, and a passing no-sidecar installer smoke run

## Completed: Re-root the workspace as the publishable GitHub source repo

Completed work:
- initialized the actual source repo at the workspace root so the product docs, release scripts, and `OpenUtau-source` content publish together
- moved the old nested `OpenUtau-source\.git` directory into ignored backup storage under `.repo-backup` instead of deleting it, so the old metadata can still be recovered locally if needed
- tightened the root `.gitignore` so only root-local app state and workspace outputs are ignored; real source under `OpenUtau-source\...\SingerSetup` is no longer accidentally hidden by broad ignore patterns
- sanitized the public root docs to use repo-relative links and commands instead of machine-local `D:\...` paths, and removed private machine-only art references from `AGENTS.md`
- confirmed the root repo now sees `OpenUtau-source` as ordinary source content while still ignoring `.dotnet`, `.tools`, `.repo-backup`, `dist`, `legacy-dist`, scratch output, logs, local app state, and the external bundled runtime payload

## Completed: Create the first real macOS app-bundle shipping path

Completed work:
- the shared packaging helper now resolves bundled singer runtimes by target RID, validates platform-appropriate Python/`ffmpeg`/`ffprobe` layouts, and avoids Windows-only path composition so the same packaging logic can run on a Mac host
- added `Run-StageLULUvxMacBundle.ps1` to publish `osx-arm64` or `osx-x64`, assemble a real unsigned `LULUvx.app`, and verify the resulting bundle layout
- added `Run-BuildLULUvxMacRelease.ps1` to produce `dist\LULUvx-osx-*\LULUvx.app` plus `dist\releases\LULUvx-osx-*.tar.gz` from the same published payload
- macOS bundle assembly now writes the branded `Info.plist`, `PkgInfo`, and `LULUvx.icns`, keeps the app payload under `Contents\MacOS`, and carries the same built-in `LULU`, `default.luluvx`, `Starstruck acapella.wav`, `Starstruck INST.wav`, `Tools\Rvc`, and bundled-runtime payload expected on Windows
- added `scripts\Run-LULUvxMacBundleSmoke.ps1` so bundle layout verification can assert the critical macOS payload from this environment
- verification completed here with a real cross-published `osx-arm64` bundle build plus passing smoke checks; actual launch/runtime behavior, Finder integration, and any codesign/notarization still require a real Mac host

## Milestone List Status

The tracked engineering milestone list is currently complete again.

The remaining publish follow-up is:

- creating the empty GitHub repo, adding the new remote to this top-level repo, and pushing the source snapshot
- attaching the final Windows installer and any future macOS archive to a GitHub Release
- running real-host macOS launch/runtime QA against the unsigned `LULUvx.app`
- deciding later whether codesign, notarization, quarantine handling, or DMG packaging should become their own milestone
