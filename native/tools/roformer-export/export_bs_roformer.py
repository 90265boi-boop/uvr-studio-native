"""Export a BS-Roformer family checkpoint to the "core" ONNX format consumed by BSRoformerSeparator.cs.

Input : float32 [B, T, F*C*2]  STFT features, layout [frame, freq*channels + channel, complex(2)]
        (T = number of STFT frames per chunk, 401 for the chunk used by the app)
Output: float32 [B, N, F*C, T, 2]  complex masks for the N stems the model predicts,
        layout [freq*channels + channel, frame, complex(2)]

The ONNX graph only contains band split + Roformer transformer(s) + mask estimator(s).
STFT/iSTFT, complex mask multiplication and overlap-add stay in C# (BSRoformerSeparator.cs).

Supported networks (resolved from the checkpoint tensor names, like UVR6 does):
  stock BS-Roformer, HyperACE v1/v2, FNO, Large, PoPE (Polarformer) and any other variant
  built from the UVR6 reference sources in ref/uvr.

Model metadata is written into the ONNX metadata_props: architecture, frames, hop_length,
n_fft, sample_rate, num_stems, instruments, target, source_checkpoint, variant.

Usage:
  python export_bs_roformer.py --checkpoint model.ckpt --config model.yaml --output model_core.onnx
"""
import argparse
import re
import sys
from pathlib import Path

import torch
from torch import nn


def load_yaml_raw(path: Path) -> dict:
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
        if not isinstance(v, torch.Tensor):
            continue
        k = k[7:] if k.startswith("module.") else k
        out[k] = v
    return out


class CoreWrapper(nn.Module):
    """Runs band split -> transformer stack -> mask estimators and returns the complex masks."""

    def __init__(self, model: nn.Module, variant: str = "bs_roformer"):
        super().__init__()
        self.model = model
        self.variant = variant
        self.num_channels = model.audio_channels
        self.freqs = 1025  # 2048 / 2 + 1

    def forward(self, x: torch.Tensor) -> torch.Tensor:
        m = self.model
        b, t, _ = x.shape
        fc = self.freqs * self.num_channels
        if self.variant == "mel_band_roformer":
            stft = x.reshape(b, t, fc, 2).permute(0, 2, 1, 3)  # b, fc, t, 2
            freq_indices = m.freq_indices.to(torch.long)
            selected = torch.index_select(stft, 1, freq_indices)  # b, nsel, t, 2
            feat = selected.permute(0, 2, 1, 3).reshape(b, t, -1)
            h = m.band_split(feat)
            store = []
            for i, block in enumerate(m.layers):
                if len(block) == 3:
                    linear_transformer, time_transformer, freq_transformer = block
                    bands = h.shape[2]
                    h = linear_transformer(h.reshape(b, t * bands, -1)).reshape(b, t, bands, -1)
                else:
                    time_transformer, freq_transformer = block
                if getattr(m, "skip_connection", False):
                    for j in range(i):
                        h = h + store[j]
                h = h.permute(0, 2, 1, 3).reshape(-1, t, h.shape[-1])
                h = time_transformer(h)
                h = h.reshape(b, -1, t, h.shape[-1]).permute(0, 2, 1, 3)
                h = h.reshape(-1, h.shape[2], h.shape[-1])
                h = freq_transformer(h)
                h = h.reshape(b, t, -1, h.shape[-1])
                if getattr(m, "skip_connection", False):
                    store.append(h)
            masks = torch.stack([fn(h) for fn in m.mask_estimators], dim=1)  # b, n, t, nsel*2
            nsel = freq_indices.numel()
            masks = masks.reshape(masks.shape[0], masks.shape[1], t, nsel, 2).permute(0, 1, 3, 2, 4)
            scatter_indices = freq_indices.reshape(1, 1, -1, 1, 1).expand(b, masks.shape[1], nsel, t, 2)
            summed = torch.zeros(b, masks.shape[1], fc, t, 2, dtype=masks.dtype)
            summed = summed.scatter_add(2, scatter_indices, masks)
            denom = m.num_bands_per_freq.repeat_interleave(self.num_channels)
            denom = denom.reshape(1, 1, fc, 1, 1).clamp(min=1e-8)
            return summed / denom
        h = m.band_split(x)  # [b, t, bands, dim]
        if self.variant == "bs_roformer_new":
            time_res = None
            freq_res = None
            for time_transformer, freq_transformer in m.layers:
                h = h.permute(0, 2, 1, 3).reshape(-1, t, h.shape[-1])
                h, next_time = time_transformer(h, value_residual=time_res)
                if time_res is None:
                    time_res = next_time
                h = h.reshape(b, -1, t, h.shape[-1]).permute(0, 2, 1, 3)
                h = h.reshape(-1, h.shape[2], h.shape[-1])
                h, next_freq = freq_transformer(h, value_residual=freq_res)
                if freq_res is None:
                    freq_res = next_freq
                h = h.reshape(b, t, -1, h.shape[-1])
            h = m.final_norm(h)
            mask = torch.stack([fn(h) for fn in m.mask_estimators], dim=1)
            mask = mask.reshape(b, mask.shape[1], t, fc, 2).permute(0, 1, 3, 2, 4)
            return mask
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


def build_model(ckpt_keys: set[str], raw_config: dict, state: dict, uvr_root: Path):
    """Resolve the network class from the checkpoint tensors and build it from the YAML config."""
    sys.path.insert(0, str(uvr_root))
    from ml_collections import ConfigDict
    from uvr6.inference import variants as V

    config = ConfigDict(raw_config)
    section = V.config_section(config, "model")

    from uvr6.archs.variants import bs_roformer_hyperace as hyperace
    from uvr6.archs.variants import bs_roformer_fno as fno
    from uvr6.archs.variants import bs_roformer_large as large
    from uvr6.archs.variants import bs_roformer_pope as pope

    keys = {k for k in ckpt_keys if isinstance(k, str)}
    def _kwargs(cls):
        kw = V.network_kwargs(cls, section)
        if "flash_attn" in kw:
            kw["flash_attn"] = False
        return kw

    if "num_bands" in raw_config.get("model", {}):
        from uvr6.archs.roformer.mel_band_roformer import MelBandRoformer

        model = MelBandRoformer(**_kwargs(MelBandRoformer))
        return model, "mel_band_roformer"
    if any(k.endswith("to_value_residual_mix.weight") for k in keys):
        from uvr6.archs.roformer.bs_roformer_new import BSRoformer as BSRoformerNew

        model = BSRoformerNew(**_kwargs(BSRoformerNew))
        return model, "bs_roformer_new"
    if hyperace.hyperace_version_of(keys):
        version = hyperace.hyperace_version_of(keys)
        kwargs = _kwargs(hyperace.BSRoformerHyperACE)
        kwargs.pop("hyperace_version", None)
        options = kwargs.pop("segm_options", None)
        model = hyperace.BSRoformerHyperACE(hyperace_version=version, segm_options=options, **kwargs)
        name = f"bs_roformer_hyperace_v{version}"
    elif fno.claims_state_dict(keys):
        # Replace the rfft/irfft based spectral convolution with an equivalent real-DFT matrix
        # multiplication so the exporter can record it as ONNX MatMul ops.
        import math
        from uvr6.archs.variants import _fno as fno_impl

        def _spectral_conv_forward(self, x):
            batch, channels, length = x.shape
            K = length // 2 + 1
            modes = min(K, self.kept_modes)
            device = x.device
            dtype = x.dtype
            n = torch.arange(length, device=device, dtype=torch.float32)
            k = torch.arange(K, device=device, dtype=torch.float32)
            ang = 2.0 * math.pi * n[:, None] * k[None, :] / length
            cos_m = torch.cos(ang).to(dtype)
            sin_m = torch.sin(ang).to(dtype)
            re = torch.matmul(x, cos_m) / length
            im = -torch.matmul(x, sin_m) / length
            wr = self._wr[:, :modes].to(dtype)
            wi = self._wi[:, :modes].to(dtype)
            out_re = re[:, :, :modes] * wr[None, :, :] - im[:, :, :modes] * wi[None, :, :]
            out_im = re[:, :, :modes] * wi[None, :, :] + im[:, :, :modes] * wr[None, :, :]
            kinv = torch.arange(modes, device=device, dtype=torch.float32)
            ang_inv = 2.0 * math.pi * n[:, None] * kinv[None, :] / length
            scale = torch.full((modes,), 2.0, device=device, dtype=torch.float32)
            scale[0] = 1.0
            if length % 2 == 0 and modes > length // 2:
                scale[length // 2] = 1.0
            bre = (torch.cos(ang_inv) * scale[None, :]).to(dtype)
            bim = (-torch.sin(ang_inv) * scale[None, :]).to(dtype)
            y = torch.matmul(out_re, bre.t()) + torch.matmul(out_im, bim.t())
            if self.bias is not None:
                y = y + self.bias.unsqueeze(0)
            return y

        fno_impl.SpectralConv1d.forward = _spectral_conv_forward
        model = fno.BSRoformerFNO(**_kwargs(fno.BSRoformerFNO))
        name = "bs_roformer_fno"
    elif large.claims_state_dict(keys):
        model = large.BSRoformerLarge(**_kwargs(large.BSRoformerLarge))
        name = "bs_roformer_large"
    elif pope.claims_state_dict(keys):
        # Use a plain matmul/softmax attention instead of F.scaled_dot_product_attention so the
        # ONNX tracer records lightweight ops (the SDPA decomposition with PoPE's wider queries
        # balloons memory during export).
        from uvr6.archs.variants import _pope

        def _manual_pope_attention(q, k, v, pos_emb, scale):
            freqs, bias = pos_emb
            q_pope, k_pope = _pope.apply_pope_to_qk(freqs, bias, q, k)
            scores = torch.matmul(q_pope, k_pope.transpose(-1, -2)) * scale
            probs = torch.softmax(scores, dim=-1)
            return torch.matmul(probs, v)

        pope.pope_attention = _manual_pope_attention
        model = pope.build(config, "cpu")
        name = "bs_roformer_pope"
    else:
        from uvr6.archs.roformer.bs_roformer import BSRoformer

        model = BSRoformer(**_kwargs(BSRoformer))
        name = "bs_roformer"
    return model, name


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--checkpoint", required=True)
    ap.add_argument("--config", required=True)
    ap.add_argument("--output", required=True)
    ap.add_argument("--frames", type=int, default=401)
    ap.add_argument("--uvr", default=str(Path(__file__).resolve().parents[3] / "ref" / "uvr"))
    ap.add_argument("--meta-out", help="optional JSON file to write model metadata to")
    args = ap.parse_args()

    raw = load_yaml_raw(Path(args.config))
    state = load_state_dict(Path(args.checkpoint))
    keys = set(state.keys())
    model, variant = build_model(keys, raw, state, Path(args.uvr))
    missing, unexpected = model.load_state_dict(state, strict=False)
    bad_missing = [k for k in missing if "rotary" not in k and "inv_freq" not in k and "freqs" not in k]
    if unexpected or bad_missing:
        print(f"state dict mismatch: missing={len(bad_missing)} unexpected={len(unexpected)}", flush=True)
        for k in bad_missing[:5]:
            print("  missing", k)
        for k in list(unexpected)[:5]:
            print("  unexpected", k)
        raise SystemExit(1)
    if variant == "bs_roformer_fno":
        for module in model.modules():
            if module.__class__.__name__ == "SpectralConv1d" and hasattr(module, "weight"):
                with torch.no_grad():
                    complex_weight = module.weight.tensor
                    module._wr = nn.Parameter(complex_weight.real.detach().to(torch.float32))
                    module._wi = nn.Parameter(complex_weight.imag.detach().to(torch.float32))
    model.eval()
    print(f"variant={variant} stems={model.num_stems}", flush=True)

    wrapper = CoreWrapper(model, variant).eval()
    frames = args.frames
    channels = int(model.audio_channels)
    input_dim = 1025 * channels * 2
    dummy = torch.randn(1, frames, input_dim, dtype=torch.float32)

    with torch.no_grad():
        ref = wrapper(dummy)
    print("wrapper output shape:", tuple(ref.shape), flush=True)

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
    print("exported", out_path, round(out_path.stat().st_size / 1e6, 1), "MB", flush=True)

    model_section = raw.get("model", {}) or {}
    audio_section = raw.get("audio", {}) or {}
    training = raw.get("training", {}) or {}
    hop = int(model_section.get("stft_hop_length") or model_section.get("stft_hop") or audio_section.get("hop_length") or 441)
    n_fft = int(model_section.get("stft_n_fft") or audio_section.get("n_fft") or 2048)
    instruments = training.get("instruments") or []
    target = training.get("target_instrument") or ""
    meta = {
        "architecture": "BS-Roformer",
        "variant": variant,
        "frames": str(frames),
        "hop_length": str(hop),
        "n_fft": str(n_fft),
        "sample_rate": str(int(audio_section.get("sample_rate") or 44100)),
        "num_stems": str(int(model.num_stems)),
        "channels": str(channels),
        "instruments": ",".join(str(x) for x in instruments),
        "target": str(target),
        "source_checkpoint": Path(args.checkpoint).name,
    }

    import onnx

    onnx_model = onnx.load(str(out_path))
    existing = {p.key for p in onnx_model.metadata_props}
    for key, value in meta.items():
        if key in existing:
            for prop in onnx_model.metadata_props:
                if prop.key == key:
                    prop.value = value
        else:
            onnx_model.metadata_props.add(key=key, value=value)
    onnx.save(onnx_model, str(out_path))
    print("metadata:", meta, flush=True)
    if args.meta_out:
        import json

        Path(args.meta_out).write_text(json.dumps(meta, ensure_ascii=False, indent=1), encoding="utf-8")

    import onnxruntime as ort

    so = ort.SessionOptions()
    so.enable_cpu_mem_arena = False
    so.enable_mem_pattern = False
    sess = ort.InferenceSession(str(out_path), sess_options=so, providers=["CPUExecutionProvider"])
    got = sess.run(None, {sess.get_inputs()[0].name: dummy.numpy()})[0]
    err = abs(got - ref.numpy()).max()
    print("onnxruntime parity max abs diff:", float(err), flush=True)
    if not err < 1e-3:
        raise SystemExit(f"ONNX parity check failed: max diff {err}")


if __name__ == "__main__":
    main()
