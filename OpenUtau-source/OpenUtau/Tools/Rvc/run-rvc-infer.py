from __future__ import annotations

# Deprecated product path note:
# This helper was introduced for the live-RVC prototype. Keep it only as a
# reusable offline inference utility while the product shifts to guided
# personal-singer creation and batch conversion.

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
    parser = argparse.ArgumentParser(description="Run one local RVC inference pass for LULUvx.")
    parser.add_argument("--vendor-source", required=True)
    parser.add_argument("--input-wav", required=True)
    parser.add_argument("--output-wav", required=True)
    parser.add_argument("--model-path", required=True)
    parser.add_argument("--hubert-path", required=True)
    parser.add_argument("--rmvpe-root", required=True)
    parser.add_argument("--weight-root", required=True)
    parser.add_argument("--index-root", required=True)
    parser.add_argument("--scratch-dir", required=True)
    parser.add_argument("--result-json", required=True)
    parser.add_argument("--index-file")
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


def write_result(path: Path, payload: dict) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(payload, indent=2), encoding="utf-8")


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
    return checkpoint, net_g, vc, target_sr, has_f0, version


def run_inference(
    args: argparse.Namespace,
    model_path: Path,
    hubert_path: Path,
    input_wav: Path,
    index_file: Path | None,
):
    config = Config("cuda:0", True)
    hubert_model = load_hubert(hubert_path, config.device, config.is_half)
    checkpoint, net_g, vc, target_sr, has_f0, version = load_voice_model(model_path, config)
    _ = checkpoint
    audio = make_compat_load_audio()(str(input_wav), 16000)
    times = [0, 0, 0]
    index_rate = 0.66 if index_file else 0.0
    audio_opt = vc.pipeline(
        hubert_model,
        net_g,
        args.sid,
        audio,
        str(input_wav),
        times,
        args.f0_up_key,
        args.f0_method,
        str(index_file) if index_file else "",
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
    return target_sr, audio_opt, times


def main() -> int:
    args = parse_args()
    vendor_source = Path(args.vendor_source)
    input_wav = Path(args.input_wav)
    output_wav = Path(args.output_wav)
    model_path = Path(args.model_path)
    hubert_path = Path(args.hubert_path)
    scratch_dir = Path(args.scratch_dir)
    result_json = Path(args.result_json)
    index_file = Path(args.index_file) if args.index_file else None

    original_cwd = Path.cwd()
    try:
        import torch

        sys.path.insert(0, str(vendor_source))
        os.chdir(vendor_source)
        os.environ["weight_root"] = str(Path(args.weight_root))
        os.environ["index_root"] = str(Path(args.index_root))
        os.environ["rmvpe_root"] = str(Path(args.rmvpe_root))
        os.environ["hubert_path"] = str(hubert_path)
        os.environ["TEMP"] = os.environ.get("TEMP") or str(scratch_dir)

        compatible_model_path = prepare_compatible_model(model_path, scratch_dir)
        target_sr, audio_opt, times = run_inference(
            args,
            compatible_model_path,
            hubert_path,
            input_wav,
            index_file,
        )
        output_wav.parent.mkdir(parents=True, exist_ok=True)
        wavfile.write(str(output_wav), target_sr, audio_opt)
        write_result(
            result_json,
            {
                "status": "completed",
                "output_path": str(output_wav),
                "sample_rate": target_sr,
                "times": times,
                "used_model_path": str(compatible_model_path),
                "used_index_file": str(index_file) if index_file else None,
                "torch_version": torch.__version__,
            },
        )
        return 0
    except Exception as error:  # pragma: no cover - integration error path
        write_result(
            result_json,
            {
                "status": "failed",
                "error": str(error),
                "traceback": traceback.format_exc(),
            },
        )
        raise
    finally:
        os.chdir(original_cwd)


if __name__ == "__main__":
    raise SystemExit(main())
