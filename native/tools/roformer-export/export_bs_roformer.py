"""Export a BS-Roformer checkpoint to the "core" ONNX format consumed by BSRoformerSeparator.cs.

Input : float32 [B, T, 4100]  STFT features, layout [frame, freq*channels + channel, complex(2)]
        (T = number of STFT frames per chunk, 401 for the 4 s / hop 441 chunk used by the app)
Output: float32 [B, 1, 2050, T, 2]  complex mask, layout [freq*channels + channel, frame, complex(2)]

The ONNX graph only contains band split + Roformer transformer + mask estimator.
STFT/iSTFT, complex mask multiplication and overlap-add stay in C# (BSRoformerSeparator.cs).

Usage:
  python export_bs_roformer.py --checkpoint model.ckpt --config model.yaml --output model_core.onnx
"""
import argparse
import sys
from pathlib import Path

import torch
from torch import nn


def load_yaml(path: Path) -> dict:
    import yaml

    return yaml.unsafe_load(path.read_text(encoding="utf-8"))


def load_state_dict(path: Path) -> dict:
    ckpt = torch.load(str(path), map_location="cpu", weights_only=False)
    for key in ("state_dict", "model", "model_state_dict"):
        if isinstance(ckpt, dict) and key in ckpt and isinstance(ckpt[key], dict):
            ckpt = ckpt[key]
            break
    if not isinstance(ckpt, dict):
        raise SystemExit(f"Unexpected checkpoint layout in {path}")
    out = {}
    for k, v in ckpt.items():
        k = k[7:] if k.startswith("module.") else k
        out[k] = v
    return out


class CoreWrapper(nn.Module):
    """Runs band split -> transformer stack -> mask estimator and returns the complex mask."""

    def __init__(self, model: nn.Module):
        super().__init__()
        self.model = model
        self.num_channels = model.audio_channels
        self.freqs = 1025  # 2048 / 2 + 1

    def forward(self, x: torch.Tensor) -> torch.Tensor:
        m = self.model
        b, t, _ = x.shape
        fc = self.freqs * self.num_channels  # 2050
        h = m.band_split(x)  # [b, t, bands, dim]
        for block in m.layers:
            if len(block) == 3:
                linear_transformer, time_transformer, freq_transformer = block
                bands = h.shape[2]
                h = linear_transformer(h.reshape(b, t * bands, -1)).reshape(b, t, bands, -1)
            else:
                time_transformer, freq_transformer = block

            # time axis attention, per band
            h = h.permute(0, 2, 1, 3).reshape(-1, t, h.shape[-1])
            h = time_transformer(h)
            h = h.reshape(b, -1, t, h.shape[-1]).permute(0, 2, 1, 3)

            # band/frequency axis attention, per frame
            h = h.reshape(-1, h.shape[2], h.shape[-1])
            h = freq_transformer(h)
            h = h.reshape(b, t, -1, h.shape[-1])
        h = m.final_norm(h)
        mask = torch.stack([fn(h) for fn in m.mask_estimators], dim=1)  # [b, n, t, fc*2]
        mask = mask.reshape(b, mask.shape[1], t, fc, 2).permute(0, 1, 3, 2, 4)
        return mask


def _load_bsroformer_class(repo_root: Path):
    """Load models/bs_roformer/bs_roformer.py without executing the package __init__ (which pulls librosa)."""
    import importlib.util
    import types

    pkg_dir = repo_root / "models" / "bs_roformer"
    models_pkg = types.ModuleType("models")
    models_pkg.__path__ = [str(repo_root / "models")]
    sys.modules["models"] = models_pkg
    roformer_pkg = types.ModuleType("models.bs_roformer")
    roformer_pkg.__path__ = [str(pkg_dir)]
    sys.modules["models.bs_roformer"] = roformer_pkg

    def load(name: str, file: Path):
        spec = importlib.util.spec_from_file_location(name, file)
        module = importlib.util.module_from_spec(spec)
        sys.modules[name] = module
        spec.loader.exec_module(module)
        return module

    load("models.bs_roformer.attend", pkg_dir / "attend.py")
    module = load("models.bs_roformer.bs_roformer", pkg_dir / "bs_roformer.py")
    return module.BSRoformer


def build_model(config: dict, repo_root: Path) -> nn.Module:
    BSRoformer = _load_bsroformer_class(repo_root)

    kwargs = dict(config["model"])
    kwargs["flash_attn"] = False
    allowed = {
        "dim", "depth", "stereo", "num_stems", "time_transformer_depth", "freq_transformer_depth",
        "linear_transformer_depth", "freqs_per_bands", "dim_head", "heads", "attn_dropout",
        "ff_dropout", "flash_attn", "dim_freqs_in", "stft_n_fft", "stft_hop_length",
        "stft_win_length", "stft_normalized", "mask_estimator_depth", "mlp_expansion_factor",
        "use_torch_checkpoint", "skip_connection", "zero_dc",
    }
    kwargs = {k: v for k, v in kwargs.items() if k in allowed}
    if "freqs_per_bands" in kwargs:
        kwargs["freqs_per_bands"] = tuple(kwargs["freqs_per_bands"])
    return BSRoformer(**kwargs)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--checkpoint", required=True)
    ap.add_argument("--config", required=True)
    ap.add_argument("--output", required=True)
    ap.add_argument("--frames", type=int, default=401)
    ap.add_argument("--repo", default=str(Path(__file__).resolve().parents[3] / "ref" / "zfturbo-mss"))
    ap.add_argument("--no-check", action="store_true")
    ap.add_argument("--random-init", action="store_true")
    args = ap.parse_args()

    config = load_yaml(Path(args.config))
    model = build_model(config, Path(args.repo))
    if not args.random_init:
        state = load_state_dict(Path(args.checkpoint))
        missing, unexpected = model.load_state_dict(state, strict=False)
        if missing or unexpected:
            print(f"state dict mismatch: missing={len(missing)} unexpected={len(unexpected)}", flush=True)
            for k in list(missing)[:5]:
                print("  missing", k)
            for k in list(unexpected)[:5]:
                print("  unexpected", k)
            if missing or unexpected:
                raise SystemExit(1)
    model.eval()

    wrapper = CoreWrapper(model).eval()
    frames = args.frames
    dummy = torch.randn(1, frames, 4100, dtype=torch.float32)

    with torch.no_grad():
        ref = wrapper(dummy)
        print("wrapper output shape:", tuple(ref.shape), flush=True)
        if not args.no_check:
            out_path = Path(args.output)
            out_path.parent.mkdir(parents=True, exist_ok=True)
            torch.onnx.export(
                wrapper,
                (dummy,),
                str(out_path),
                input_names=["stft"],
                output_names=["mask"],
                opset_version=17,
                do_constant_folding=True,
                dynamo=False,
            )
            print("exported", out_path, out_path.stat().st_size / 1e6, "MB", flush=True)

    if args.no_check:
        return

    import onnx

    onnx_model = onnx.load(str(args.output))
    existing = {p.key: p.value for p in onnx_model.metadata_props}
    hop = int(config["model"].get("stft_hop_length", 441))
    meta = {
        "architecture": "BS-Roformer",
        "frames": str(frames),
        "hop_length": str(hop),
        "n_fft": str(int(config["model"].get("stft_n_fft", 2048))),
        "sample_rate": "44100",
        "source_checkpoint": Path(args.checkpoint).name,
    }
    for key, value in meta.items():
        if key in existing:
            for prop in onnx_model.metadata_props:
                if prop.key == key:
                    prop.value = value
        else:
            onnx_model.metadata_props.add(key=key, value=value)
    onnx.save(onnx_model, str(args.output))
    print("metadata:", meta, flush=True)

    import onnxruntime as ort

    sess = ort.InferenceSession(str(args.output), providers=["CPUExecutionProvider"])
    got = sess.run(None, {sess.get_inputs()[0].name: dummy.numpy()})[0]
    err = abs(got - ref.numpy()).max()
    print("onnxruntime parity max abs diff:", float(err), flush=True)
    if not err < 1e-3:
        raise SystemExit(f"ONNX parity check failed: max diff {err}")


if __name__ == "__main__":
    main()
