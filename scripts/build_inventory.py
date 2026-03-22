from __future__ import annotations

import argparse
from collections import Counter
from pathlib import Path

from common import (
    CONFIG,
    file_info,
    list_source_support_files,
    list_source_wavs,
    load_manifest,
    manifest_entry_map,
    now_iso,
    save_manifest,
    stage_path_for,
    top_level_group,
    write_json_atomic,
)


def parse_args() -> argparse.Namespace:
    parser = argparse.ArgumentParser(description="Build or refresh the Milk-to-LULU conversion manifest.")
    parser.add_argument("--manifest", default=str(CONFIG.manifest_path))
    parser.add_argument("--output-root", default=str(CONFIG.output_bank_root))
    return parser.parse_args()


def main() -> int:
    args = parse_args()
    manifest_path = Path(args.manifest)
    output_root = Path(args.output_root)

    previous_entries: dict[str, dict] = {}
    if manifest_path.exists():
        previous_entries = manifest_entry_map(load_manifest(manifest_path)["entries"])

    source_wavs = list_source_wavs(CONFIG.source_bank_root)
    support_files = list_source_support_files(CONFIG.source_bank_root)

    entries: list[dict] = []
    groups = Counter()
    for source_wav in source_wavs:
        relative_path = source_wav.relative_to(CONFIG.source_bank_root).as_posix()
        groups[top_level_group(relative_path)] += 1
        source_info = file_info(source_wav)
        previous = previous_entries.get(relative_path, {})
        stage_wav = stage_path_for(relative_path)
        target_wav = output_root / Path(relative_path)

        status = str(previous.get("status") or "queued")
        if status == "completed" and not stage_wav.exists():
            status = "queued"

        entries.append(
            {
                "relative_path": relative_path,
                "group": top_level_group(relative_path),
                "source_wav": str(source_wav),
                "target_wav": str(target_wav),
                "stage_wav": str(stage_wav),
                "status": status,
                "error": str(previous.get("error") or ""),
                "sample_rate_in": int(source_info["samplerate"]),
                "sample_rate_out": previous.get("sample_rate_out"),
                "duration_in_ms": float(source_info["duration_ms"]),
                "duration_out_ms": previous.get("duration_out_ms"),
                "source_frames": int(source_info["frames"]),
                "source_channels": int(source_info["channels"]),
                "source_format": str(source_info["format"]),
                "source_subtype": str(source_info["subtype"]),
            }
        )

    manifest = {
        "generated_at": now_iso(),
        "source_bank_root": str(CONFIG.source_bank_root),
        "output_bank_root": str(output_root),
        "converted_wavs_root": str(CONFIG.converted_wavs_root),
        "entries": entries,
        "support_files": [
            support_file.relative_to(CONFIG.source_bank_root).as_posix() for support_file in support_files
        ],
        "totals": {
            "wav_count": len(entries),
            "support_file_count": len(support_files),
            "group_counts": dict(sorted(groups.items())),
        },
    }
    save_manifest(manifest, manifest_path)
    write_json_atomic(
        CONFIG.inventory_report_path,
        {
            "generated_at": now_iso(),
            "manifest_path": str(manifest_path),
            "wav_count": len(entries),
            "support_file_count": len(support_files),
            "group_counts": dict(sorted(groups.items())),
            "output_root": str(output_root),
        },
    )
    print(f"Wrote manifest with {len(entries)} WAV entries to {manifest_path}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
