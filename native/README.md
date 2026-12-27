# UVR Studio — Native (C# / WPF / ONNX)

This is a fully native Windows version: **C# .NET 10 + WPF + ONNX Runtime**. By default it uses no Python and no UVR backend process; optional official UVR6 Python backend support (`UVR_CLI.exe`) is available for architectures not yet implemented natively. The UI is **Simplified Chinese** (Microsoft YaHei UI).

It uses the public **MIT-licensed** [`OwnVocalRemover`](https://github.com/ModernMube/OwnVocalRemover) library, which implements the UVR MDX-Net and HTDemucs ONNX pipelines (STFT, chunking, overlap-add) in C#. Audio I/O and waveform analysis use NAudio.

## Run

```powershell
E:\UVR5\run_native.bat
```

or:

```powershell
dotnet run --project native\UvrNative.App -c Release
```

The app follows the Windows app theme (dark/light) and system accent. Override for testing:

```powershell
$env:UVR_UI_THEME = "dark"
E:\UVR5\run_native.bat
```

## Models

The app scans these folders for `*.onnx`:

- the configured model directory (default `%LOCALAPPDATA%\UVR Studio\models`)
- the default model directory if it is different
- `native\models` (local models, e.g. `Kim_Vocal_2.onnx`)
- the repo's `models\MDX_Net_Models`
- `%UVR_MODEL_DIR%` if set

Click the **download icon** next to the Model dropdown to open the **Model manager**:

- lists **31 MDX-Net ONNX models** + **HTDemucs 4-stem**
- downloads with progress and cancel; MDX models come from the public UVR repo and the `Politrees/UVR_resources` HF mirror, HTDemucs from the HF mirror
- model names stay in their original English form; descriptions are Chinese
- installs into `%LOCALAPPDATA%\UVR Studio\models`
- marks installed models, lets you delete downloaded copies
- refreshes the main model dropdown after download

Screenshots:

- `design/uvr-studio/qt-shots/wpf-models-politrees.png`
- `design/uvr-studio/qt-shots/wpf-2stem-cn.png`
- `design/uvr-studio/qt-shots/wpf-4stem-settings.png`
- `design/uvr-studio/qt-shots/wpf-kim1.png`

A compatible test model is already downloaded here:

```
native\models\Kim_Vocal_2.onnx
```

Model URLs:

```
MDX:     https://github.com/TRvlvr/model_repo/releases/download/all_public_uvr_models/<model>.onnx
HTDemucs: https://hf-mirror.com/ModernMube/HTDemucs_onnx/resolve/main/htdemucs.onnx
```

## Settings

Click the gear icon (or the sliders icon in the page header) to open **设置**:

- change the **模型目录** and **输出目录**
- each path has **修改** and **打开** buttons
- **保存应用设置** persists to `%LOCALAPPDATA%\UVR Studio\settings.json`
- the model list reloads after saving; the output path is used for the next separation

Screenshot: `design/uvr-studio/qt-shots/settings-cn.png`

### Processing settings

The main panel now exposes the settings that matter for the native engine:

- **处理方式** — MDX-Net or HTDemucs; filters the model list
- **分段大小** — auto-detected from the ONNX model (shown read-only)
- **分块长度** — 5 / 10 / 15 / 20 / 30 seconds
- **重叠** — 0–16, mapped to the engine margin / Demucs overlap
- **GPU 加速** — uses the CUDA provider when available, otherwise CPU
- **仅人声 / 仅伴奏** — keep only the selected stems
- **试听 30 秒** — process only the first 30 seconds
- **降噪** — enable the engine noise reduction

Model names in the download manager are back to their original English names; descriptions remain Chinese.

Output is currently **WAV** only, because `OwnVocalRemover` writes WAV. FLAC/MP3 conversion can be added with FFmpeg or a Media Foundation encoder later.

The expanded list covers MDX-Net models that fit the 2-stem UI, including the additional MDXNet ONNX files from `Politrees/UVR_resources` (Inst HQ 4/5, Inst full 292, Inst betas, Main 340/390/406/427/438).

Individual stem models (`kuielab_*_bass`, `_drums`, `_other`) and non-separation models such as `Reverb HQ` are intentionally left out; they need a single-stem / 4-stem layout. The Politrees repo also contains MDX23C (`.ckpt`), VR Architecture (`.pth`), Demucs (`.th`), Roformer (`.ckpt`), SCnet, Apollo and Bandit models; those need separate inference pipelines and are not selectable yet.

Screenshots: `settings-advanced-light.png`, `wpf-4stem-settings.png`, `sample-vocals-only.png`, `wpf-models-en.png`.

## What it does

- Native file picker and drag-and-drop
- Real waveform and duration from NAudio
- Model list from local + downloaded model folders
- Workflow selector: single-model **Separation** or **Ensemble** (weighted average of 2+ MDX-Net models, weights 1–10)
- Download Center: official UVR6-style filter row (Model Family, Use Case, Sort By, Search with placeholder), full official v6.0.3 catalog (171 models across VR/MDX-Net/MDX23C/Roformer/SCNet/Demucs/Apollo/... families) merged with native ONNX models (181 rows, 67 native-supported); unsupported architectures show a clear native-engine limitation prompt when clicked; Show installed models, View Details dialog, local ONNX import, install from URL
- Settings Guide window (gear icon): all 14 UVR6 v6.0.3 settings pages and all 256 official setting keys/defaults (General, VR, MDX, Roformer, Demucs, Ensemble, Secondary Models, Pre-process, Align, Time Stretch & Pitch, other tools, logs), per-page reset and reset-all, persisted to settings.json
- Output levels wired to actual output files: Normalize Output (Linked / Per Stem) and sample-peak Limiter; current process method and audio tool choice are also persisted
- Settings are wired into the run where supported: GPU Conversion, Sample Mode and duration, Save to Input Path, light/dark theme choice, audio-tool default rate/pitch
- Official UVR6 Python backend: auto-detects official `UVR_CLI.exe` (or `uvr6_cli_path` / `UVR6_CLI` / `UVR6_HOME`), main window backend selector runs installed VR / MDX-Net family / Demucs models through `UVR_CLI separate`; stop button cancels the official backend process; unsupported Download Center models offer to open official UVR6 GUI for installation, then can be used through the backend selector. Audio-tool models (Apollo, MedleyVox, UniverSR, AudioSR, etc.) are not part of UVR_CLI separation and show a clear prompt to use the official GUI.
- Automated self-test project: `native/UvrNative.Tests` (`dotnet run --project native/UvrNative.Tests -c Release`)
- Native BS-Roformer ONNX pipeline: `BSRoformerSeparator` implements STFT/iSTFT, complex mask multiplication and chunk overlap-add in C#; `native/tools/roformer-export/export_bs_roformer.py` exports the band-split + transformer + mask-estimator core (stock BS-Roformer, BS-Roformer v2 with value residuals, HyperACE v1/v2, FNO with matmul DFT, Large, PoPE Polarformer) and writes ONNX metadata: `hop_length`, `frames`, `channels`, `num_stems`, `instruments`, `target`. All 20 BS-Roformer family models in the Download Center are natively supported and mapped to their `bs_*_core.onnx` files; output stems follow each model (vocals/instrumental, no reverb/reverb, lead/back, drums/other, strings/other, 3-stem karaoke). The same core pipeline also runs **all 15 Mel-Band Roformer** models (`mel_band_roformer_*_core.onnx`): the exporter records the mel-band frequency gather and the overlap-averaged mask scatter-add, so the C# side only needs the same STFT + complex mask multiplication (noise/noise-free, left/right and vocals/instrumental stems follow the model metadata). SubRoformer's waveform sub-band frontend is not ported yet.
- Audio Tools window (sidebar music icon): Manual Ensemble weighted mix, WSOLA Time Stretch, Change Pitch (with optional duration preservation; UVR6 default rate 0.75 and pitch +2 semitones)
- Runs `SimpleAudioSeparationService` (MDX 2-stem), `MultiModelAudioSeparator` (Ensemble), or `HTDemucsAudioSeparator` (4-stem) in-process on a background task
- Progress percentage and status
- 2-stem output: `*_vocals.wav`, `*_music.wav`
- 4-stem output: `*_vocals.wav`, `*_drums.wav`, `*_bass.wav`, `*_other.wav`
- Plays the input/results with `MediaPlayer`
- Native Windows title bar + DWM dark mode/Mica attributes
- Fluent controls (ComboBox, slider, checkbox, cards) with dark/light theme
- Simplified Chinese interface

## Native CLI

```powershell
# List installed models (add --catalog for the full download catalog)
dotnet run --project native\UvrNative.Cli -c Release -- list-models

# Single MDX model
dotnet run --project native\UvrNative.Cli -c Release -- separate `
  --input "E:\UVR5\gui_data\complete_chime.wav" `
  --model "Kim Vocal 2" --output "E:\UVR5\native\out"

# Ensemble: repeat --model and --weight (weights 1–10)
dotnet run --project native\UvrNative.Cli -c Release -- separate `
  --input "E:\UVR5\gui_data\complete_chime.wav" `
  --model "Kim Vocal 2" --weight 2 `
  --model "UVR-MDX-NET Voc FT" --weight 1 `
  --output "E:\UVR5\native\out-ensemble"

# 4-stem HTDemucs
dotnet run --project native\UvrNative.Cli -c Release -- separate `
  --input "E:\UVR5\gui_data\complete_chime.wav" `
  --model htdemucs.onnx --output "E:\UVR5\native\out-4stem"

# Audio Tools: weighted mix, time stretch, pitch shift
dotnet run --project native\UvrNative.Cli -c Release -- mix `
  --input first.wav --weight 2 --input second.wav --weight 1 --output out.wav

dotnet run --project native\UvrNative.Cli -c Release -- stretch `
  --input song.wav --ratio 1.25 --output stretched.wav

dotnet run --project native\UvrNative.Cli -c Release -- pitch `
  --input song.wav --semitones 3 --output pitch.wav
```

The legacy positional form (`input [model] [output]`) and `--demucs` are still accepted.

## Project layout

```
native/
  UvrNative.App/        # WPF UI + in-process separation + dialogs
  UvrNative.Core/       # Shared model catalog, locator, settings, app info
  UvrNative.Cli/        # Native CLI (list-models / separate / ensemble)
  OwnVocalRemover/      # MIT C# library (cloned source, weighted ensemble support added)
  models/               # ONNX weights (not committed)
  out/                  # CLI output (not committed)
```

## Scope / limitations

- Supported now: **2-stem MDX-Net** (vocals / instrumental) and **4-stem HTDemucs** (vocals / drums / bass / other).
- The UI switches between 2-stem and 4-stem layouts based on the selected model (`htdemucs.onnx` = 4-stem).
- CPU inference by default. GPU requires the CUDA ONNX Runtime provider and a compatible setup.
- No cancel button for separation yet (the library has no cancellation token). Model downloads can be cancelled.
- Ensemble currently supports MDX-Net 2-stem models only; HTDemucs cannot be mixed into an ensemble yet.
- Audio Tools currently cover Manual Ensemble, Time Stretch and Change Pitch. Key & Tempo Match, Align Inputs, Apollo Restore, Audio to MIDI, Upscale and other UVR6 tools are not ported yet.
- UVR6 v6.0.3 feature parity is incremental: Ensemble, Download Center, CLI, core Audio Tools and the full Settings Guide are in v0.7.3. Inference for new architectures (Roformer/MDX23C/VR/SCNet) and the remaining Audio Tools is not ported yet; their official settings keys and defaults are still stored and editable.
- Theme setting maps to the native light/dark palette by name family; the full 22-theme color palettes are not ported yet.
- Portable single-file Windows builds (UVR Studio.exe, self-contained) are produced by GitHub Releases; see the root README.
- **ONNX Runtime is pinned to 1.20.1.** The HTDemucs ONNX model crashes natively with 1.26.0 on this machine; 1.20.1 loads and runs it. MDX models work with the same pin.
- HTDemucs uses the Chinese-accessible HF mirror (`hf-mirror.com`) because direct HuggingFace access is unavailable here.

## Licensing

- UVR source: **MIT**.
- `OwnVocalRemover`: **MIT** (ModernMube).
- `OwnAudioSharp`, `Microsoft.ML.OnnxRuntime`, `NAudio`: their respective licenses (MIT-style).
- **Model weights are separate.** UVR's MIT license does not automatically cover model weights; check each model's author/license before redistributing. The app does not bundle weights.
