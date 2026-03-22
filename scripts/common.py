from __future__ import annotations

import json
from dataclasses import dataclass
from datetime import datetime, timezone
from pathlib import Path
import time
from typing import Any

import soundfile as sf


@dataclass(frozen=True)
class WorkspaceConfig:
    workspace_root: Path
    source_bank_root: Path
    output_bank_root: Path
    pilot_output_root: Path
    manifest_path: Path
    inventory_report_path: Path
    pilot_report_path: Path
    final_report_path: Path
    converted_wavs_root: Path
    scratch_root: Path
    rvc_runtime_python: Path
    rvc_vendor_source: Path
    rvc_launch_script: Path
    rvc_model_path: Path
    rvc_hubert_path: Path
    rvc_rmvpe_root: Path
    rvc_weight_root: Path
    rvc_index_root: Path
    singer_name: str


WORKSPACE_ROOT = Path(__file__).resolve().parents[1]
CONFIG = WorkspaceConfig(
    workspace_root=WORKSPACE_ROOT,
    source_bank_root=Path(r"C:\Users\sadne\Desktop\Milk - English -\Milk - English -"),
    output_bank_root=Path(r"C:\Users\sadne\Desktop\OpenUTAU\Singers\LULU English RVC"),
    pilot_output_root=WORKSPACE_ROOT / "tmp" / "pilot-output" / "LULU English RVC",
    manifest_path=WORKSPACE_ROOT / "data" / "manifests" / "milk_to_lulu_manifest.json",
    inventory_report_path=WORKSPACE_ROOT / "data" / "reports" / "inventory-summary.json",
    pilot_report_path=WORKSPACE_ROOT / "data" / "reports" / "pilot-validation.json",
    final_report_path=WORKSPACE_ROOT / "data" / "reports" / "final-validation.json",
    converted_wavs_root=WORKSPACE_ROOT / "tmp" / "converted-wavs",
    scratch_root=WORKSPACE_ROOT / "tmp" / "scratch",
    rvc_runtime_python=Path(r"D:\LuluX\tmp\venvs\rvc310\Scripts\python.exe"),
    rvc_vendor_source=Path(r"D:\LuluX\vendor\upstream\rvc\source"),
    rvc_launch_script=Path(r"D:\LuluX\tools\rvc\launch\run-rvc-infer.py"),
    rvc_model_path=Path(r"D:\RVC\Mangio-RVC-v23.7.0\weights\lufinal.pth"),
    rvc_hubert_path=Path(r"D:\LuluX\data\cache\rvc\assets\hubert_base.pt"),
    rvc_rmvpe_root=Path(r"D:\LuluX\data\cache\rvc\assets\rmvpe"),
    rvc_weight_root=Path(r"D:\RVC\Mangio-RVC-v23.7.0\weights"),
    rvc_index_root=Path(r"D:\RVC\Mangio-RVC-v23.7.0\logs"),
    singer_name="LULU English RVC",
)

PILOT_GROUPS = ("A3", "F#4", "C5", "Power", "Whisper", "Falsetto", "Breaths")
CHARACTER_YAML_CONTENT = "\n".join(
    [
        "text_file_encoding: utf-8",
        "portrait_opacity: 0.67",
        "portrait_height: 0",
        "",
    ]
)


def now_iso() -> str:
    return datetime.now(timezone.utc).isoformat()


def ensure_parent(path: Path) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)


def write_json_atomic(path: Path, payload: Any) -> None:
    ensure_parent(path)
    last_error: Exception | None = None
    for attempt in range(10):
        tmp_path = path.with_suffix(path.suffix + f".{attempt}.tmp")
        tmp_path.write_text(json.dumps(payload, indent=2), encoding="utf-8")
        try:
            tmp_path.replace(path)
            return
        except PermissionError as error:
            last_error = error
            if tmp_path.exists():
                tmp_path.unlink(missing_ok=True)
            time.sleep(0.25)
    raise last_error if last_error is not None else RuntimeError(f"Could not write {path}")


def read_json(path: Path) -> Any:
    return json.loads(path.read_text(encoding="utf-8"))


def list_source_wavs(source_root: Path) -> list[Path]:
    return sorted(source_root.rglob("*.wav"), key=lambda item: item.relative_to(source_root).as_posix().lower())


def list_source_support_files(source_root: Path) -> list[Path]:
    files: list[Path] = []
    for file_path in sorted(source_root.rglob("*"), key=lambda item: item.relative_to(source_root).as_posix().lower()):
        if not file_path.is_file():
            continue
        if file_path.suffix.lower() == ".wav":
            continue
        files.append(file_path)
    return files


def file_info(path: Path) -> dict[str, Any]:
    info = sf.info(str(path))
    duration_ms = round((info.frames / info.samplerate) * 1000, 3) if info.samplerate else 0.0
    return {
        "samplerate": int(info.samplerate),
        "frames": int(info.frames),
        "channels": int(info.channels),
        "format": info.format,
        "subtype": info.subtype,
        "duration_ms": duration_ms,
    }


def load_manifest(path: Path | None = None) -> dict[str, Any]:
    manifest_path = path or CONFIG.manifest_path
    return read_json(manifest_path)


def save_manifest(payload: dict[str, Any], path: Path | None = None) -> None:
    manifest_path = path or CONFIG.manifest_path
    write_json_atomic(manifest_path, payload)


def manifest_entry_map(entries: list[dict[str, Any]]) -> dict[str, dict[str, Any]]:
    return {str(entry["relative_path"]): entry for entry in entries}


def stage_path_for(relative_path: str) -> Path:
    return CONFIG.converted_wavs_root / Path(relative_path)


def top_level_group(relative_path: str) -> str:
    relative = Path(relative_path)
    return relative.parts[0] if len(relative.parts) > 1 else "_root"


def same_file_bytes(left: Path, right: Path) -> bool:
    return left.read_bytes() == right.read_bytes()
