from __future__ import annotations

import argparse
import os
import shutil
import traceback
from pathlib import Path
from typing import Any

import librosa
import numpy as np
import soundfile as sf
import torch

from common import CONFIG, PILOT_GROUPS, load_manifest, now_iso, save_manifest


def parse_args() -> argparse.Namespace:
    parser = argparse.ArgumentParser(description="Batch-convert a UTAU bank from Milk to LULU with RVC.")
    parser.add_argument("--manifest", default=str(CONFIG.manifest_path))
    parser.add_argument("--pilot-count-per-group", type=int, default=0)
    parser.add_argument("--retry-failed", action="store_true")
    parser.add_argument("--force", action="store_true")
    parser.add_argument("--sid", type=int, default=0)
    parser.add_argument("--f0-method", default="rmvpe")
    parser.add_argument("--f0-up-key", type=int, default=0)
    return parser.parse_args()


def is_ascii_path(path: Path) -> bool:
    try:
        str(path).encode("ascii")
        return True
    except UnicodeEncodeError:
        return False


def prepare_compatible_model(source_model_path: Path, scratch_dir: Path) -> Path:
    scratch_dir.mkdir(parents=True, exist_ok=True)
    compatible_model_path = scratch_dir / "rvc-model-compatible.pth"
    checkpoint = torch.load(source_model_path, map_location="cpu", weights_only=False)
    needs_normalized_save = False

    if isinstance(checkpoint, dict) and isinstance(checkpoint.get("config"), tuple):
        checkpoint["config"] = list(checkpoint["config"])
        needs_normalized_save = True

    if needs_normalized_save:
        torch.save(checkpoint, compatible_model_path)
        return compatible_model_path

    if not is_ascii_path(source_model_path):
        shutil.copy2(source_model_path, compatible_model_path)
        return compatible_model_path

    return source_model_path


def make_compat_load_audio():
    def compat_load_audio(file: str, sr: int):
        audio, source_sr = sf.read(file)
        if getattr(audio, "ndim", 1) == 2:
            audio = audio.mean(axis=1)
        if source_sr != sr:
            audio = librosa.resample(audio, orig_sr=source_sr, target_sr=sr)
        return audio.astype("float32")

    return compat_load_audio


def select_entries(entries: list[dict[str, Any]], pilot_count_per_group: int, retry_failed: bool, force: bool) -> list[dict[str, Any]]:
    candidates: list[dict[str, Any]] = []
    for entry in entries:
        status = str(entry.get("status") or "queued")
        stage_wav = Path(str(entry["stage_wav"]))
        if status == "completed" and stage_wav.exists() and not force:
            continue
        if status == "failed" and not (retry_failed or force):
            continue
        candidates.append(entry)

    if pilot_count_per_group <= 0:
        return candidates

    selected: list[dict[str, Any]] = []
    seen_counts = {group: 0 for group in PILOT_GROUPS}
    for entry in candidates:
        group = str(entry["group"])
        if group not in seen_counts:
            continue
        if seen_counts[group] >= pilot_count_per_group:
            continue
        selected.append(entry)
        seen_counts[group] += 1
    return selected


def align_to_source_duration(audio: np.ndarray, source_frames: int) -> np.ndarray:
    if audio.shape[0] > source_frames:
        return audio[:source_frames]
    if audio.shape[0] < source_frames:
        padding = np.zeros(source_frames - audio.shape[0], dtype=np.float32)
        return np.concatenate([audio, padding])
    return audio


def main() -> int:
    args = parse_args()
    manifest_path = Path(args.manifest)
    manifest = load_manifest(manifest_path)
    entries = manifest["entries"]
    selected = select_entries(entries, args.pilot_count_per_group, args.retry_failed, args.force)

    if not selected:
        print("No files need conversion.")
        return 0

    import sys

    sys.path.insert(0, str(CONFIG.rvc_vendor_source))
    os.environ["weight_root"] = str(CONFIG.rvc_weight_root)
    os.environ["index_root"] = str(CONFIG.rvc_index_root)
    os.environ["rmvpe_root"] = str(CONFIG.rvc_rmvpe_root)
    os.environ["hubert_path"] = str(CONFIG.rvc_hubert_path)
    os.environ["TEMP"] = os.environ.get("TEMP") or str(CONFIG.scratch_root)

    import rvc.modules.vc.modules as vc_modules

    vc_modules.load_audio = make_compat_load_audio()
    compatible_model_path = prepare_compatible_model(CONFIG.rvc_model_path, CONFIG.scratch_root)
    os.environ["weight_root"] = str(compatible_model_path.parent)

    device = "cuda" if torch.cuda.is_available() else "cpu"
    vc = vc_modules.VC()
    vc.get_vc(compatible_model_path)

    processed = 0
    for entry in entries:
        entry["last_attempted_at"] = entry.get("last_attempted_at")
        entry["runtime_device"] = device

    for entry in selected:
        source_path = Path(str(entry["source_wav"]))
        stage_wav = Path(str(entry["stage_wav"]))
        source_info = sf.info(str(source_path))
        entry["last_attempted_at"] = now_iso()

        try:
            stage_wav.parent.mkdir(parents=True, exist_ok=True)
            target_sr, audio_opt, _times, info = vc.vc_inference(
                args.sid,
                str(source_path),
                f0_up_key=args.f0_up_key,
                f0_method=args.f0_method,
                index_file=None,
                hubert_path=str(CONFIG.rvc_hubert_path),
            )
            if info:
                raise RuntimeError(str(info))
            if target_sr is None or audio_opt is None:
                raise RuntimeError("RVC inference returned no audio output.")

            audio = np.asarray(audio_opt, dtype=np.float32)
            if audio.ndim == 2:
                audio = audio.mean(axis=1)
            if int(target_sr) != int(source_info.samplerate):
                audio = librosa.resample(audio, orig_sr=int(target_sr), target_sr=int(source_info.samplerate))
            audio = align_to_source_duration(audio.astype(np.float32), int(source_info.frames))
            subtype = source_info.subtype if str(source_info.subtype).startswith("PCM_") else "PCM_16"
            sf.write(str(stage_wav), audio, int(source_info.samplerate), subtype=subtype)
            result_info = sf.info(str(stage_wav))

            entry["status"] = "completed"
            entry["error"] = ""
            entry["sample_rate_out"] = int(result_info.samplerate)
            entry["duration_out_ms"] = round((result_info.frames / result_info.samplerate) * 1000, 3)
        except Exception as error:  # pragma: no cover - hardware/runtime path
            entry["status"] = "failed"
            entry["error"] = f"{error}\n{traceback.format_exc()}"
        finally:
            processed += 1
            manifest["last_conversion_run_at"] = now_iso()
            manifest["conversion_runtime"] = {
                "device": device,
                "model_path": str(CONFIG.rvc_model_path),
                "compatible_model_path": str(compatible_model_path),
                "pilot_count_per_group": args.pilot_count_per_group,
                "retry_failed": bool(args.retry_failed),
                "force": bool(args.force),
            }
            save_manifest(manifest, manifest_path)
            print(f"[{processed}/{len(selected)}] {entry['status']}: {entry['relative_path']}")

    return 0


if __name__ == "__main__":
    raise SystemExit(main())
