from __future__ import annotations

import argparse
import shutil
from pathlib import Path

from common import CHARACTER_YAML_CONTENT, CONFIG, load_manifest


def parse_args() -> argparse.Namespace:
    parser = argparse.ArgumentParser(description="Assemble the output voicebank from support files and converted WAVs.")
    parser.add_argument("--manifest", default=str(CONFIG.manifest_path))
    parser.add_argument("--output-root", default=str(CONFIG.output_bank_root))
    parser.add_argument("--copy-source-wavs", action="store_true")
    return parser.parse_args()


def copy_source_tree(source_root: Path, output_root: Path, copy_source_wavs: bool) -> None:
    for source_path in sorted(source_root.rglob("*"), key=lambda item: item.relative_to(source_root).as_posix().lower()):
        relative = source_path.relative_to(source_root)
        target_path = output_root / relative
        if source_path.is_dir():
            target_path.mkdir(parents=True, exist_ok=True)
            continue
        if source_path.suffix.lower() == ".wav" and not copy_source_wavs:
            continue
        target_path.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(source_path, target_path)


def write_minimal_metadata(output_root: Path) -> None:
    character_yaml = output_root / "character.yaml"
    character_txt = output_root / "character.txt"
    character_yaml.write_text(CHARACTER_YAML_CONTENT, encoding="utf-8")
    if not character_txt.exists():
        character_txt.write_text("", encoding="utf-8")


def overlay_completed_conversions(entries: list[dict], output_root: Path) -> None:
    for entry in entries:
        if str(entry.get("status")) != "completed":
            continue
        stage_wav = Path(str(entry["stage_wav"]))
        if not stage_wav.exists():
            continue
        relative = Path(str(entry["relative_path"]))
        target_path = output_root / relative
        target_path.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(stage_wav, target_path)


def main() -> int:
    args = parse_args()
    manifest = load_manifest(Path(args.manifest))
    output_root = Path(args.output_root)
    output_root.mkdir(parents=True, exist_ok=True)

    copy_source_tree(CONFIG.source_bank_root, output_root, copy_source_wavs=bool(args.copy_source_wavs))
    write_minimal_metadata(output_root)
    overlay_completed_conversions(manifest["entries"], output_root)
    print(f"Assembled voicebank at {output_root}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
