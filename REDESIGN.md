# Lulu X Redesign

## Current Product Definition

`Lulu X` is one standalone desktop product and one codebase built on the OpenUtau foundation.

The main custom product surface is the onboarding and singer-creation front door. After onboarding is completed or skipped, the app should behave like normal OpenUtau with `LULU` branding. Treat unnecessary editor-level deviation as a bug.

The required first-run background is the real empty project from `default.luluvx`:

- real editor, not a screenshot
- `LULU` preloaded on track 1
- no note data entered

## Locked Onboarding Experience

The onboarding is a fully controlled modal-style overlay above the dimmed live editor.

Requirements:

- the user must not be able to manipulate the real project while onboarding is active
- the editor remains visible behind the overlay
- no-argument launches should enter onboarding immediately above the fresh `LULU` project
- opening an existing project from the OS/CLI or restoring crash recovery should bypass onboarding
- opening an existing project must preserve that project's own singer and phonemizer state; only targeted legacy `LULU` compatibility normalization is allowed on load
- intro and completion dialogue advance only through user input
- the Stage 1 and Stage 2 lead-in dialogue steps auto-start their corresponding stage as soon as the full line is revealed
- the presentation should feel character-led, not like a tool installer

The replay entry point is:

- `File > Hello LULU!`

If replay is triggered while a project is open, the app should use the normal save prompt, then replace the current project with a fresh empty `LULU` project and restart the onboarding story from the beginning. Unfinished singer-creation work should remain resumable where appropriate.

## Dialogue Flow

The authored dialogue flow is:

1. `lulu1`: `Hi! I'm LULU! It's nice to meet you!`
2. `lulu2`: `I can help turn your voice into a voicebank all your own!`
3. `lulu3`: `Or if you'd like, you can play with my voice here!`
4. `lulu2`: `Would you like me to help turn your voice into a voicebank?`
5. branch:
   - `Yes, please!`
   - `Maybe later!`
6. `Maybe later!` path:
   - `lulu3`: `Ok! If you want to do it later, you can always find me under File > Hello LULU!`
   - onboarding ends and the user remains in the current empty `LULU` project
7. `Yes, please!` path opens the overlay upload panel for:
   - voicebank name
   - image upload
   - audio upload
8. after upload confirmation:
   - `lulu1`: `Ok! I'm going to make your voice model first! This part can take a little while, so stay with me!`
9. once that line finishes revealing, Stage 1 starts automatically and the overlay remains blocked on an honest waiting card until success or failure
10. Stage 1 completes:
   - `lulu4`: `Your voice model is ready! Next, I'm going to turn it into your voicebank. But first... here's your cover of Starstruck!`
11. once that reveal line finishes revealing, the user can manually advance into Stage 2
12. Stage 2 completes:
   - `lulu4`: `Your voicebank is ready! I can't wait to hear what you make with it. Until we meet again!`
13. after the user advances past the completion line:
   - successful singer creation ends in the same real project with the user's singer on `Track1` and `LULU` on `Track2`
   - skipped or unsuccessful onboarding keeps the empty `LULU` project behavior

## Stage Model

The public workflow has two stages only.

### Stage 1: Voice model creation

Stage 1 starts from the uploaded user audio and includes:

1. prepare the dataset and training workspace
2. train the RVC voice model
3. convert `Starstruck acapella.wav` into the user's voice
4. mix the converted vocal with `Starstruck INST.wav`

Stage 1 is not complete until the generated demo song exists and is ready to play.
Do not expand this into additional stem separation work; the product contract is acapella plus instrumental only.

### Stage 2: Voicebank creation

Stage 2 starts only after the Stage 1 voice model is ready and includes:

1. convert the `LULU` source voicebank assets into the user's voice
2. package the result with the user-provided singer name and image
3. register the finished singer in the app

If the existing representative subset conversion remains useful for checkpoints, it should stay internal-only. It must not remain a public stage or public label.

## Audio Direction

Audio behavior is part of the product definition:

1. when onboarding begins, start a quiet full-song `Starstruck` loop reconstructed from `Starstruck acapella.wav` plus `Starstruck INST.wav`
2. do not play onboarding music during splash startup before the overlay is visible
3. at step 7, replace the quiet loop with the generated user-voice demo
4. keep the generated demo looping through Stage 2 and the completion dialogue
5. stop onboarding audio when onboarding ends
6. keep the dialogue shell itself silent so `Starstruck` carries the onboarding audio alone

## UX And Recovery Rules

- keep the long-running work honest
- show stage progress and current subphase
- show a progress bar when checkpoint progress is measurable, and use an indeterminate bar when the backend can only honestly report that work is still running
- do not invent ETAs
- hide raw runtime, path, and process details unless the user needs failure diagnostics
- if the local singer setup runtime is missing and a packaged runtime is available, onboarding should prepare it automatically before continuing
- save enough state to resume from the last successful checkpoint
- replaying the intro story should not discard resumable singer-creation state
- saved upload, Stage 1 in-progress, Stage 1 reveal, and Stage 2 in-progress sessions should resume from their true saved point instead of replaying intro
- successful singer creation should hand back the live project with the user's singer on Track1 and `LULU` on Track2

## Current Implementation Baseline

The current codebase already contains pieces that should be reused:

- `default.luluvx` already provides the required empty `LULU` project
- `MainWindow` already creates a new project at startup
- clean startup now lands on the real editor shell instead of the welcome page
- clean launches now always enter the blocking onboarding overlay regardless of any previously saved onboarding choice
- only crash recovery and explicit project-open launches bypass onboarding at startup
- `MainWindow` now hosts a blocking `Hello LULU!` overlay above the live editor
- `File > Hello LULU!` now replays the onboarding shell after resetting to a fresh empty `LULU` project
- the intro dialogue sequence and `Maybe later!` branch now run inside the overlay with portrait switching and manual advance
- the dialogue shell now stays centered in the window, keeps the portrait overlapping the upper-left corner, limits replay guidance to the farewell dialogue instead of a persistent footer, and uses a neutral dim scrim with a white card and LULUvx purple accents
- the upload form intentionally hides the portrait so only dialogue and stage screens carry the character treatment
- staged and release outputs now scrub persisted runtime state before packaging so QA builds behave like fresh first launches
- onboarding music now starts only when the blocking overlay appears, never during splash startup
- onboarding portraits plus the final `Starstruck acapella.wav` and `Starstruck INST.wav` stems now ship in `OnboardingAssets`
- the current wizard already has resumable singer-creation services and session storage
- validation, dataset preparation, local training, batch conversion, singer packaging, and singer installation already exist in code

The current implementation for the locked product now includes:

- the overlay now covers the intro, the upload panel, the post-upload Stage 1 lead-in line, Stage 1 progress, the Stage 1 reveal, Stage 2 progress, and the final completion dialogue
- the Stage 1 lead-in dialogue now auto-starts Stage 1 once fully revealed, while the Stage 1 reveal dialogue now waits for explicit user advance into Stage 2
- singer-setup sessions now persist original and copied upload assets for resume-safe prefill
- the trained voice model now drives a generated `Starstruck` reveal demo, and the onboarding audio swaps from the quiet loop to that generated demo at step 7 using source-referenced Starstruck mix matching instead of the older fixed gain offsets
- Stage 1 onboarding training now targets 100 epochs by default, does not spend time on the old representative-subset sample-singer gate before the reveal, and clears any previous model-training resume artifacts so a retry restarts model training from epoch 0
- the shared singer-setup orchestrator now auto-prepares bundled singer setup tools before runtime-dependent Stage 1 and Stage 2 work when a packaged runtime is available
- staged and release builds now copy a curated bundled singer runtime payload into `Dependencies\Rvc` so fresh-machine onboarding can auto-provision the local runtime before Stage 1 or Stage 2 work starts
- the packaged runtime now reuses only offline training and batch-conversion pieces from the deprecated live-RVC stack: `runtime/`, `configs/`, `lib/`, `train/`, `torchcrepe/`, `logs/mute/`, `hubert_base.pt`, `rmvpe.pt`, `ffmpeg`, and the required helper scripts
- resolved, provisioned, and packaged runtimes now preserve the required `i18n` payload, normalize the vendor `my_utils.py` helper plus the packaged train startup script, patch `extract_feature_print.py` to stay on float32 during CUDA feature extraction, and ensure an empty `weights` directory exists so bundled Stage 1 preprocess, feature extraction, and checkpoint saves do not fail on the upstream SQLite/cache-path assumptions
- single-file uploads are now decode-validated up front and sliced into training clips before the RVC preprocess step runs
- late Stage 1 and Stage 2 progress callbacks are now ignored once the overlay has already advanced to a later terminal state
- saved upload, Stage 1 in-progress, Stage 1 reveal, and Stage 2 in-progress sessions now resume directly from their real saved point instead of replaying intro
- Stage 2 full-conversion work now reports real determinate batch progress, including saved-manifest resume counts, from a single manifest-aware batch inference process instead of sitting on a static long-running card or reloading HuBERT and the model once per WAV
- successful Stage 2 completion now hands back the live project with the user's installed singer on `Track1` and `LULU` on `Track2`
- the representative subset conversion is still reused internally for checkpointing and resume before the full package build; it is no longer presented as a public stage
- reused singer-package roots now refresh singer metadata and re-apply the uploaded portrait so the installed singer keeps the user's image instead of LULU's fallback art
- dropped and imported WAV files now present as audio-only tracks by hiding singer-specific track chrome while keeping normal singer-track defaults intact
- the legacy wizard no longer surfaces through the welcome page or the Tools menu; `File > Hello LULU!` remains the only public replay path for singer creation
- loaded and opened projects now preserve their own singer and phonemizer choices instead of being rewritten to `LULU`; only legacy `LULULTEV2` and old default-phonemizer references are normalized for compatibility
- the `LULUvx.Core.DefaultPhonemizer` compatibility alias now reuses the stock English X-SAMPA phonemizer behavior so `LULU` tracks stay renderable without changing shared editor playback semantics
- shared editor playback is back on the stock OpenUtau render-start path; onboarding-specific progress and failure UX stays scoped to the `Hello LULU!` overlay
- the onboarding loop now reconstructs full `Starstruck` live from `Starstruck acapella.wav` plus `Starstruck INST.wav`, and the Stage 1 reveal demo still converts only `Starstruck acapella.wav` before mixing it back with `Starstruck INST.wav`; staged and release builds still do not ship a third `Starstruck.wav` onboarding asset
- staged/dev and release packaging now source the built-in `LULU` singer and `default.luluvx` from repo-controlled `product-assets` instead of private desktop paths
- the Windows release pipeline now produces both `LULUvx-Setup-win-x64.exe` and `LULUvx-win-x64.zip`; the installer is now a single-file Inno Setup package built directly from the publish root, while the zip remains only the optional portable/manual alternative
- the repo now also has a real unsigned macOS app-bundle path via `Run-StageLULUvxMacBundle.ps1` and `Run-BuildLULUvxMacRelease.ps1`, which publish `osx-arm64` or `osx-x64`, assemble `LULUvx.app`, keep the app payload under `Contents/MacOS`, write the branded `Info.plist` / `PkgInfo` / `LULUvx.icns`, and preserve the same bundled `LULU`, `default.luluvx`, `Starstruck` stems, `Tools\Rvc`, and bundled-runtime expectations inside the bundle

## Explicitly Deprecated

The following should not remain the public product direction:

- live per-render RVC conversion during preview or export
- public per-track RVC model selection as the main feature
- onboarding that behaves like a developer dashboard
- onboarding that edits or redesigns the core OpenUtau editor experience

Legacy pieces may still be reused when helpful for:

- offline training
- offline batch conversion
- checkpointing and resume
- packaged runtime management
- platform abstraction

## Cross-Platform And Packaging Constraints

Windows can remain the first shipping target, but new work must keep Mac support viable in the same codebase.

Platform-sensitive logic should continue to flow through:

- [ProductEnvironment.cs](OpenUtau-source/OpenUtau.Core/Platform/ProductEnvironment.cs)
- [ProcessExecution.cs](OpenUtau-source/OpenUtau.Core/Platform/ProcessExecution.cs)
- [FfmpegLocator.cs](OpenUtau-source/OpenUtau.Core/Platform/FfmpegLocator.cs)
- [GpuBackendDetector.cs](OpenUtau-source/OpenUtau.Core/Platform/GpuBackendDetector.cs)
- [ExternalResourceOpener.cs](OpenUtau-source/OpenUtau.Core/Platform/ExternalResourceOpener.cs)
- [SingerSetupPaths.cs](OpenUtau-source/OpenUtau.Core/SingerSetup/SingerSetupPaths.cs)
- [RvcDependencyPaths.cs](OpenUtau-source/OpenUtau.Core/Rvc/RvcDependencyPaths.cs)

Do not hardcode:

- drive-letter assumptions in core workflow code
- Windows-only shell behavior in app orchestration
- direct `python.exe` assumptions in core workflow code
- installer-tool-specific logic outside packaging adapters

## Remaining Product Cleanup

The engineering milestone list is now complete again. Remaining publish follow-up is:

- creating the GitHub remote and pushing the top-level source repo
- attaching the final Windows installer and any future macOS archive to GitHub Releases
- running real-host macOS launch and runtime QA against the unsigned `LULUvx.app`
- deciding later whether codesign, notarization, quarantine handling, and DMG packaging should become a separate milestone
