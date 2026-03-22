from __future__ import annotations

import argparse
from pathlib import Path

import soundfile as sf

from common import CONFIG, load_manifest, now_iso, same_file_bytes, write_json_atomic


def parse_args() -> argparse.Namespace:
    parser = argparse.ArgumentParser(description="Validate the staged or assembled LULU voicebank.")
    parser.add_argument("--manifest", default=str(CONFIG.manifest_path))
    parser.add_argument("--output-root", default=str(CONFIG.output_bank_root))
    parser.add_argument("--report", default=str(CONFIG.final_report_path))
    parser.add_argument("--allow-partial", action="store_true")
    parser.add_argument("--duration-tolerance-ms", type=float, default=5.0)
    return parser.parse_args()


def validate_audio_file(path: Path) -> dict[str, object]:
    info = sf.info(str(path))
    return {
        "samplerate": int(info.samplerate),
        "frames": int(info.frames),
        "channels": int(info.channels),
        "duration_ms": round((info.frames / info.samplerate) * 1000, 3),
    }


def main() -> int:
    args = parse_args()
    manifest = load_manifest(Path(args.manifest))
    output_root = Path(args.output_root)
    tolerance_ms = float(args.duration_tolerance_ms)

    source_root = Path(str(manifest["source_bank_root"]))
    source_support = [Path(relative) for relative in manifest["support_files"]]
    entries = manifest["entries"]

    failed_entries = [entry["relative_path"] for entry in entries if str(entry.get("status")) == "failed"]
    missing_stage = []
    missing_output = []
    unreadable_output = []
    duration_drift = []

    for entry in entries:
        relative_path = Path(str(entry["relative_path"]))
        stage_path = Path(str(entry["stage_wav"]))
        output_path = output_root / relative_path
        if str(entry.get("status")) == "completed" and not stage_path.exists():
            missing_stage.append(relative_path.as_posix())
        if output_path.exists():
            try:
                output_info = validate_audio_file(output_path)
                delta = abs(float(output_info["duration_ms"]) - float(entry["duration_in_ms"]))
                if delta > tolerance_ms:
                    duration_drift.append(
                        {
                            "relative_path": relative_path.as_posix(),
                            "duration_in_ms": entry["duration_in_ms"],
                            "duration_out_ms": output_info["duration_ms"],
                            "delta_ms": round(delta, 3),
                        }
                    )
            except Exception as error:  # pragma: no cover - file corruption path
                unreadable_output.append({"relative_path": relative_path.as_posix(), "error": str(error)})
        elif not args.allow_partial:
            missing_output.append(relative_path.as_posix())

    support_mismatches = []
    for relative_path in source_support:
        source_path = source_root / relative_path
        output_path = output_root / relative_path
        if not output_path.exists():
            support_mismatches.append({"relative_path": relative_path.as_posix(), "error": "missing"})
            continue
        if not same_file_bytes(source_path, output_path):
            support_mismatches.append({"relative_path": relative_path.as_posix(), "error": "content_mismatch"})

    report = {
        "generated_at": now_iso(),
        "manifest_path": str(args.manifest),
        "output_root": str(output_root),
        "allow_partial": bool(args.allow_partial),
        "summary": {
            "source_wav_count": len(entries),
            "completed_count": sum(1 for entry in entries if str(entry.get("status")) == "completed"),
            "failed_count": len(failed_entries),
            "missing_stage_count": len(missing_stage),
            "missing_output_count": len(missing_output),
            "support_mismatch_count": len(support_mismatches),
            "duration_drift_count": len(duration_drift),
            "unreadable_output_count": len(unreadable_output),
        },
        "failed_entries": failed_entries,
        "missing_stage": missing_stage,
        "missing_output": missing_output,
        "support_mismatches": support_mismatches,
        "duration_drift": duration_drift,
        "unreadable_output": unreadable_output,
    }
    write_json_atomic(Path(args.report), report)

    blocking_issues = []
    if failed_entries:
        blocking_issues.append("Some manifest entries failed conversion.")
    if missing_stage:
        blocking_issues.append("Some manifest entries are marked complete but their staged WAV is missing.")
    if missing_output and not args.allow_partial:
        blocking_issues.append("Some output WAV files are missing.")
    if support_mismatches:
        blocking_issues.append("Some copied support files do not match the source bank.")
    if unreadable_output:
        blocking_issues.append("Some output WAV files could not be read.")
    if duration_drift:
        blocking_issues.append("Some output WAV files drifted beyond the configured duration tolerance.")

    if blocking_issues:
        for issue in blocking_issues:
            print(issue)
        print(f"Wrote validation report to {args.report}")
        return 1

    print(f"Validation passed. Report: {args.report}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
