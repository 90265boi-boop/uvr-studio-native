# Third-party notices

This project is a native Windows front-end for UVR-compatible audio source
separation. It is not the official Ultimate Vocal Remover GUI.

## Ultimate Vocal Remover GUI

- Project: https://github.com/Anjok07/ultimatevocalremovergui
- License: MIT
- Used as: model format/architecture reference; the original project’s model
  repository and metadata are used for compatible models.

## OwnVocalRemover

- Project: https://github.com/ModernMube/OwnVocalRemover
- License: MIT
- Used as: C# inference library for MDX-Net and HTDemucs ONNX models.

## OwnAudioSharp

- Project: https://www.nuget.org/packages/OwnAudioSharp
- License: see package metadata (MIT-style)
- Used as: audio I/O dependency of OwnVocalRemover.

## Microsoft.ML.OnnxRuntime

- Project: https://github.com/microsoft/onnxruntime
- License: MIT
- Used as: ONNX inference runtime.

## NAudio

- Project: https://github.com/naudio/NAudio
- License: MIT
- Used as: audio decoding, waveform analysis and WAV writing in the app.

## Model weights

Model weights are **not bundled** with this repository or the portable
package. They are downloaded on demand by the app from public sources
(UVR model repo, `Politrees/UVR_resources`, and the OwnVocalRemover model
mirror). Each model’s author/license applies separately; check before
redistributing.
