from __future__ import annotations

import argparse
import json
import os
import shutil
import sys
import traceback
from multiprocessing import cpu_count
from pathlib import Path

import librosa
import soundfile as sf
from scipy.io import wavfile


def parse_args() -> argparse.Namespace:
    parser = argparse.ArgumentParser(description="Run manifest-based local RVC inference for LULUvx.")
    parser.add_argument("--vendor-source", required=True)
    parser.add_argument("--request-manifest", required=True)
    return parser.parse_args()


def is_ascii_path(path: Path) -> bool:
    try:
        str(path).encode("ascii")
        return True
    except UnicodeEncodeError:
        return False


def prepare_compatible_model(source_model_path: Path, scratch_dir: Path) -> Path:
    import torch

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


def get_request_value(payload: dict, snake_case_key: str, pascal_case_key: str):
    if snake_case_key in payload:
        return payload[snake_case_key]
    if pascal_case_key in payload:
        return payload[pascal_case_key]
    raise KeyError(snake_case_key)


def make_compat_load_audio():
    def compat_load_audio(file: str, sr: int, *_args):
        audio, source_sr = sf.read(file)
        if getattr(audio, "ndim", 1) == 2:
            audio = audio.mean(axis=1)
        if source_sr != sr:
            audio = librosa.resample(audio, orig_sr=source_sr, target_sr=sr)
        return audio.astype("float32")

    return compat_load_audio


class Config:
    def __init__(self, device: str, is_half: bool):
        self.device = device
        self.is_half = is_half
        self.n_cpu = 0
        self.gpu_name = None
        self.gpu_mem = None
        self.x_pad, self.x_query, self.x_center, self.x_max = self.device_config()

    def device_config(self) -> tuple[int, int, int, int]:
        import torch

        if torch.cuda.is_available():
            i_device = int(self.device.split(":")[-1])
            self.gpu_name = torch.cuda.get_device_name(i_device)
            if (
                ("16" in self.gpu_name and "V100" not in self.gpu_name.upper())
                or "P40" in self.gpu_name.upper()
                or "1060" in self.gpu_name
                or "1070" in self.gpu_name
                or "1080" in self.gpu_name
            ):
                self.is_half = False
            self.gpu_mem = int(
                torch.cuda.get_device_properties(i_device).total_memory / 1024 / 1024 / 1024 + 0.4
            )
        elif getattr(torch.backends, "mps", None) and torch.backends.mps.is_available():
            self.device = "mps"
            self.is_half = False
        else:
            self.device = "cpu"
            self.is_half = False

        if self.n_cpu == 0:
            self.n_cpu = cpu_count()

        if self.is_half:
            x_pad, x_query, x_center, x_max = 3, 10, 60, 65
        else:
            x_pad, x_query, x_center, x_max = 1, 6, 38, 41

        if self.gpu_mem is not None and self.gpu_mem <= 4:
            x_pad, x_query, x_center, x_max = 1, 5, 30, 32

        return x_pad, x_query, x_center, x_max


def load_hubert(hubert_path: Path, device: str, is_half: bool):
    from fairseq import checkpoint_utils

    models, _saved_cfg, _task = checkpoint_utils.load_model_ensemble_and_task(
        [str(hubert_path)],
        suffix="",
    )
    hubert_model = models[0].to(device)
    hubert_model = hubert_model.half() if is_half else hubert_model.float()
    hubert_model.eval()
    return hubert_model


def load_voice_model(model_path: Path, config: Config):
    import torch
    from lib.infer_pack.models import (
        SynthesizerTrnMs256NSFsid,
        SynthesizerTrnMs256NSFsid_nono,
        SynthesizerTrnMs768NSFsid,
        SynthesizerTrnMs768NSFsid_nono,
    )
    from vc_infer_pipeline import VC

    checkpoint = torch.load(model_path, map_location="cpu")
    target_sr = checkpoint["config"][-1]
    checkpoint["config"][-3] = checkpoint["weight"]["emb_g.weight"].shape[0]
    has_f0 = checkpoint.get("f0", 1)
    version = checkpoint.get("version", "v1")

    if version == "v1":
        net_g = SynthesizerTrnMs256NSFsid(*checkpoint["config"], is_half=config.is_half) if has_f0 == 1 else SynthesizerTrnMs256NSFsid_nono(*checkpoint["config"])
    else:
        net_g = SynthesizerTrnMs768NSFsid(*checkpoint["config"], is_half=config.is_half) if has_f0 == 1 else SynthesizerTrnMs768NSFsid_nono(*checkpoint["config"])

    del net_g.enc_q
    net_g.load_state_dict(checkpoint["weight"], strict=False)
    net_g.eval().to(config.device)
    net_g = net_g.half() if config.is_half else net_g.float()
    vc = VC(target_sr, config)
    return net_g, vc, target_sr, has_f0, version


def write_event(progress_path: Path, payload: dict) -> None:
    progress_path.parent.mkdir(parents=True, exist_ok=True)
    with progress_path.open("a", encoding="utf-8", buffering=1) as stream:
        stream.write(json.dumps(payload, ensure_ascii=False))
        stream.write("\n")
        stream.flush()


def infer_item(
    item: dict,
    request: dict,
    hubert_model,
    net_g,
    vc,
    target_sr: int,
    has_f0: int,
    version: str,
) -> None:
    source_wav = get_request_value(item, "source_wav", "SourceWav")
    target_wav = get_request_value(item, "target_wav", "TargetWav")
    audio = make_compat_load_audio()(source_wav, 16000)
    times = [0, 0, 0]
    index_file = request.get("index_file") or request.get("IndexFile") or ""
    index_rate = 0.66 if index_file else 0.0
    audio_opt = vc.pipeline(
        hubert_model,
        net_g,
        int(request.get("sid", request.get("Sid", 0))),
        audio,
        source_wav,
        times,
        int(request.get("f0_up_key", request.get("F0UpKey", 0))),
        request.get("f0_method", request.get("F0Method", "rmvpe")),
        index_file,
        index_rate,
        has_f0,
        3,
        target_sr,
        0,
        1,
        version,
        0.33,
        128,
        f0_file=None,
    )
    output_wav = Path(target_wav)
    output_wav.parent.mkdir(parents=True, exist_ok=True)
    wavfile.write(str(output_wav), target_sr, audio_opt)


def main() -> int:
    args = parse_args()
    vendor_source = Path(args.vendor_source)
    manifest_path = Path(args.request_manifest)
    request = json.loads(manifest_path.read_text(encoding="utf-8"))
    progress_path = Path(get_request_value(request, "progress_jsonl_path", "ProgressJsonlPath"))
    scratch_root = Path(get_request_value(request, "scratch_root", "ScratchRoot"))

    original_cwd = Path.cwd()
    try:
        import torch

        sys.path.insert(0, str(vendor_source))
        os.chdir(vendor_source)
        os.environ["weight_root"] = str(Path(get_request_value(request, "weight_root", "WeightRoot")))
        os.environ["index_root"] = str(Path(get_request_value(request, "index_root", "IndexRoot")))
        os.environ["rmvpe_root"] = str(Path(get_request_value(request, "rmvpe_root", "RmvpeRoot")))
        os.environ["hubert_path"] = str(Path(get_request_value(request, "hubert_path", "HubertPath")))
        os.environ["TEMP"] = os.environ.get("TEMP") or str(scratch_root)

        config = Config("cuda:0", True)
        compatible_model_path = prepare_compatible_model(
            Path(get_request_value(request, "model_path", "ModelPath")),
            scratch_root,
        )
        hubert_model = load_hubert(
            Path(get_request_value(request, "hubert_path", "HubertPath")),
            config.device,
            config.is_half,
        )
        net_g, vc, target_sr, has_f0, version = load_voice_model(compatible_model_path, config)

        for item in get_request_value(request, "items", "Items"):
            relative_path = get_request_value(item, "relative_path", "RelativePath")
            write_event(progress_path, {
                "event_type": "started",
                "relative_path": relative_path,
            })
            try:
                infer_item(item, request, hubert_model, net_g, vc, target_sr, has_f0, version)
                write_event(progress_path, {
                    "event_type": "completed",
                    "relative_path": relative_path,
                })
            except Exception as error:  # pragma: no cover - integration error path
                write_event(progress_path, {
                    "event_type": "failed",
                    "relative_path": relative_path,
                    "error": f"{error}\n{traceback.format_exc()}",
                })
            if torch.cuda.is_available():
                torch.cuda.empty_cache()
        return 0
    except Exception as error:  # pragma: no cover - integration error path
        write_event(progress_path, {
            "event_type": "fatal",
            "relative_path": "",
            "error": f"{error}\n{traceback.format_exc()}",
        })
        raise
    finally:
        os.chdir(original_cwd)


if __name__ == "__main__":
    raise SystemExit(main())
