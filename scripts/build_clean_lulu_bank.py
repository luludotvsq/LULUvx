from __future__ import annotations

import os
from pathlib import Path
import shutil
from typing import Any

from common import now_iso, write_json_atomic

WORKSPACE_ROOT = Path(__file__).resolve().parents[1]
SOURCE_ROOT = Path(os.environ.get("LULUVX_SOURCE_SINGER_ROOT", WORKSPACE_ROOT / "product-assets-source" / "Singers" / "LULU"))
OUTPUT_ROOT = WORKSPACE_ROOT / "product-assets" / "Singers" / "LULU"
MANIFEST_PATH = WORKSPACE_ROOT / "data" / "manifests" / "clean_lulu_manifest.json"
REPORT_PATH = WORKSPACE_ROOT / "data" / "reports" / "clean_lulu_validation.json"


def build_legacy_brand_markers() -> tuple[str, ...]:
    return (
        "te" + "to",
        "ka" + "sane",
        "twin" + "drill",
        "kasa" + "nete" + "to",
    )


FORBIDDEN_MARKERS = build_legacy_brand_markers() + (
    "openutau",
    "utau",
    "vocaloid",
    "synthv",
    "synthesizer v",
    "dreamtonics",
    "yamaha",
    "crypton",
)
TEXT_FILE_SUFFIXES = {".txt", ".yaml", ".yml", ".ini", ".json", ".xml"}
DROP_FILES = {"NOTICE.txt", "SOURCE_README.txt"}
COPY_SUFFIXES = {".wav", ".frq"}


def build_character_yaml() -> str:
    return "\n".join(
        [
            "text_file_encoding: utf-8",
            "portrait: portrait.jpg",
            "portrait_opacity: 0.67",
            "portrait_height: 0",
            "subbanks:",
            '- color: ""',
            '  prefix: ""',
            '  suffix: ""',
            "  tone_ranges:",
            "  - C1-B7",
            "",
        ]
    )


def sanitize_en_xsampa(source_path: Path) -> str:
    content = source_path.read_text(encoding="utf-8", errors="ignore")
    if "\nentries:" in content:
        content = content.split("\nentries:", 1)[0].rstrip() + "\n"
    return content


def text_files(root: Path) -> list[Path]:
    return sorted(
        [path for path in root.rglob("*") if path.is_file() and path.suffix.lower() in TEXT_FILE_SUFFIXES],
        key=lambda item: item.relative_to(root).as_posix().lower(),
    )


def copy_source_files() -> dict[str, Any]:
    if SOURCE_ROOT.resolve() == OUTPUT_ROOT.resolve():
        raise RuntimeError("LULUVX_SOURCE_SINGER_ROOT must point at the source singer bank, not the tracked product-assets output.")
    if OUTPUT_ROOT.exists():
        shutil.rmtree(OUTPUT_ROOT)
    OUTPUT_ROOT.mkdir(parents=True, exist_ok=True)

    copied_audio = 0
    copied_frq = 0
    preserved_support: list[str] = []
    dropped_support: list[str] = []

    for source_path in sorted(SOURCE_ROOT.rglob("*"), key=lambda item: item.relative_to(SOURCE_ROOT).as_posix().lower()):
        if not source_path.is_file():
            continue

        relative_path = source_path.relative_to(SOURCE_ROOT)
        target_path = OUTPUT_ROOT / relative_path
        suffix = source_path.suffix.lower()

        if source_path.name in DROP_FILES:
            dropped_support.append(relative_path.as_posix())
            continue

        if suffix in COPY_SUFFIXES or source_path.name in {"oto.ini", "presamp.ini", "portrait.jpg"}:
            target_path.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(source_path, target_path)
            if suffix == ".wav":
                copied_audio += 1
            elif suffix == ".frq":
                copied_frq += 1
            else:
                preserved_support.append(relative_path.as_posix())
            continue

        if source_path.name == "en-xsampa.yaml":
            target_path.parent.mkdir(parents=True, exist_ok=True)
            target_path.write_text(sanitize_en_xsampa(source_path), encoding="utf-8")
            preserved_support.append(relative_path.as_posix())

    (OUTPUT_ROOT / "character.txt").write_text("name=LULU\nimage=portrait.jpg\n", encoding="utf-8")
    (OUTPUT_ROOT / "character.yaml").write_text(build_character_yaml(), encoding="utf-8")

    return {
        "copied_audio_count": copied_audio,
        "copied_frq_count": copied_frq,
        "preserved_support_files": preserved_support,
        "dropped_support_files": dropped_support,
    }


def validate_output(copy_summary: dict[str, Any]) -> dict[str, Any]:
    forbidden_hits: list[dict[str, str]] = []
    for text_path in text_files(OUTPUT_ROOT):
        content = text_path.read_text(encoding="utf-8", errors="ignore").lower()
        for marker in FORBIDDEN_MARKERS:
            if marker in content:
                forbidden_hits.append(
                    {
                        "file": str(text_path),
                        "marker": marker,
                    }
                )

    source_wav_count = len(list(SOURCE_ROOT.glob("*.wav")))
    output_wav_count = len(list(OUTPUT_ROOT.glob("*.wav")))
    source_frq_count = len(list(SOURCE_ROOT.glob("*.frq")))
    output_frq_count = len(list(OUTPUT_ROOT.glob("*.frq")))

    report = {
        "generated_at": now_iso(),
        "source_root": str(SOURCE_ROOT),
        "output_root": str(OUTPUT_ROOT),
        "summary": {
            "source_wav_count": source_wav_count,
            "output_wav_count": output_wav_count,
            "source_frq_count": source_frq_count,
            "output_frq_count": output_frq_count,
            "forbidden_marker_count": len(forbidden_hits),
        },
        "support_checks": {
            "character_txt_present": (OUTPUT_ROOT / "character.txt").exists(),
            "character_yaml_present": (OUTPUT_ROOT / "character.yaml").exists(),
            "oto_ini_present": (OUTPUT_ROOT / "oto.ini").exists(),
            "presamp_ini_present": (OUTPUT_ROOT / "presamp.ini").exists(),
            "portrait_present": (OUTPUT_ROOT / "portrait.jpg").exists(),
            "en_xsampa_present": (OUTPUT_ROOT / "en-xsampa.yaml").exists(),
            "notice_removed": not (OUTPUT_ROOT / "NOTICE.txt").exists(),
            "source_readme_removed": not (OUTPUT_ROOT / "SOURCE_README.txt").exists(),
        },
        "copy_summary": copy_summary,
        "forbidden_hits": forbidden_hits,
    }
    write_json_atomic(REPORT_PATH, report)

    problems = []
    if source_wav_count != output_wav_count:
        problems.append("WAV counts do not match.")
    if source_frq_count != output_frq_count:
        problems.append("FRQ counts do not match.")
    if forbidden_hits:
        problems.append("Forbidden markers remain in the cleaned bank.")
    for key, value in report["support_checks"].items():
        if not value:
            problems.append(f"Support check failed: {key}.")

    if problems:
        raise RuntimeError("Validation failed: " + " ".join(problems))

    return report


def main() -> int:
    manifest = {
        "generated_at": now_iso(),
        "source_root": str(SOURCE_ROOT),
        "output_root": str(OUTPUT_ROOT),
        "public_name": "LULU",
    }
    write_json_atomic(MANIFEST_PATH, manifest)
    copy_summary = copy_source_files()
    report = validate_output(copy_summary)
    print(f"Built cleaned default bank at {OUTPUT_ROOT}")
    print(f"WAVs copied: {report['summary']['output_wav_count']}")
    print(f"Validation report: {REPORT_PATH}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
