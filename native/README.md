# UVR Studio — Native (C# / WPF / ONNX)

This is a fully native Windows version: **C# .NET 10 + WPF + ONNX Runtime**, no Python and no UVR backend process. The UI is **Simplified Chinese** (Microsoft YaHei UI).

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
- In-app model manager: download, cancel, delete, open folder
- Runs `SimpleAudioSeparationService` (MDX 2-stem) or `HTDemucsAudioSeparator` (4-stem) in-process on a background task
- Progress percentage and status
- 2-stem output: `*_vocals.wav`, `*_music.wav`
- 4-stem output: `*_vocals.wav`, `*_drums.wav`, `*_bass.wav`, `*_other.wav`
- Plays the input/results with `MediaPlayer`
- Native Windows title bar + DWM dark mode/Mica attributes
- Fluent controls (ComboBox, slider, checkbox, cards) with dark/light theme
- Simplified Chinese interface

## Native CLI (proof / batch use)

```powershell
# 2-stem MDX
dotnet run --project native\UvrNative.Cli -c Release -- `
  "E:\UVR5\gui_data\complete_chime.wav" `
  "E:\UVR5\native\models\Kim_Vocal_2.onnx" `
  "E:\UVR5\native\out"

# 4-stem HTDemucs
dotnet run --project native\UvrNative.Cli -c Release -- --demucs `
  "E:\UVR5\gui_data\complete_chime.wav" `
  "%LOCALAPPDATA%\UVR Studio\models\htdemucs.onnx" `
  "E:\UVR5\native\out-4stem"
```

## Project layout

```
native/
  UvrNative.App/        # WPF UI + in-process separation + SettingsStore
  UvrNative.Cli/        # Native console proof
  OwnVocalRemover/      # MIT C# library (cloned source)
  models/               # ONNX weights (not committed)
  out/                  # CLI output (not committed)
```

## Scope / limitations

- Supported now: **2-stem MDX-Net** (vocals / instrumental) and **4-stem HTDemucs** (vocals / drums / bass / other).
- The UI switches between 2-stem and 4-stem layouts based on the selected model (`htdemucs.onnx` = 4-stem).
- CPU inference by default. GPU requires the CUDA ONNX Runtime provider and a compatible setup.
- No cancel button for separation yet (the library has no cancellation token). Model downloads can be cancelled.
- Not packaged as an installer/single-file exe yet; run from the build output for now.
- **ONNX Runtime is pinned to 1.20.1.** The HTDemucs ONNX model crashes natively with 1.26.0 on this machine; 1.20.1 loads and runs it. MDX models work with the same pin.
- HTDemucs uses the Chinese-accessible HF mirror (`hf-mirror.com`) because direct HuggingFace access is unavailable here.

## Licensing

- UVR source: **MIT**.
- `OwnVocalRemover`: **MIT** (ModernMube).
- `OwnAudioSharp`, `Microsoft.ML.OnnxRuntime`, `NAudio`: their respective licenses (MIT-style).
- **Model weights are separate.** UVR's MIT license does not automatically cover model weights; check each model's author/license before redistributing. The app does not bundle weights.
