# UVR Studio Native

原生 Windows 版人声/伴奏分离工具，基于 **C# .NET 10 + WPF + ONNX Runtime**。默认使用内置原生引擎，不依赖 Python；也可选调用已安装的官方 UVR6 Python 后端（`UVR_CLI.exe`）处理原生尚未接入的架构。

> 本项目不是 Ultimate Vocal Remover GUI 官方项目。模型格式和部分架构参考 MIT 许可的 UVR；原生推理使用 MIT 许可的 `OwnVocalRemover`。

![UVR Studio](docs/screenshots/wpf-2stem-cn.png)

## 下载 / 安装

- **便携版**：在 [Releases](https://github.com/90265boi-boop/uvr-studio-native/releases) 下载 `UVR-Studio-portable-win64.zip`
- 解压后双击 `UVR Studio.exe` 即可
- 不需要安装 .NET；exe 为 self-contained 单文件
- 模型默认下载到解压目录下的 `models` 文件夹

## 功能

- 原生 WPF 界面，Windows 11 Fluent 风格，深/浅色跟随系统
- 原生标题栏、DWM 深色模式/Mica、系统强调色
- 2-stem MDX-Net ONNX：人声 / 伴奏
- 4-stem HTDemucs ONNX：人声 / 鼓 / 贝斯 / 其他
- 工作流切换：单模型分离 / Ensemble 多模型加权合并（权重 1–10）
- 下载中心：按官方四列布局提供模型系列、用途、排序方式、搜索；收录官方 v6.0.3 全部 171 个模型并合并原生 ONNX 模型（共 181 项）；原生不支持的架构点击时弹出原因提示；支持“显示已安装的模型”“查看详情”、导入本地 ONNX、从 URL 安装
- 音频工具：手动合奏（加权混合）、变速不变调（WSOLA）、变调（可选保持时长）
- 完整设置指南：按 UVR6 v6.0.3 的 Settings Guide 采纳全部页面和官方 256 个设置键、选项与默认值（General、VR、MDX、Roformer、Demucs、Ensemble、Secondary、Pre-process、Align、Time & Pitch、其他工具等）；支持搜索、分页重置、未接入引擎提示
- 主界面体验优化：Ensemble 模式隐藏单模型选择、去除假下拉与占位波形、新增停止按钮（官方后端可取消）、可访问性名称、官方后端路径可在设置指南配置
- 自动化自测：`native/UvrNative.Tests` 覆盖设置默认值、模型目录、音频 DSP 与 UVR6 后端解析

> BS-Roformer 原生推理当前使用 ONNX Runtime CPU，模型较大、速度较慢；SubRoformer 的波形子带前端尚未移植，继续使用官方 UVR6 Python 后端运行。
- 输出电平设置已接入实际输出：归一化（Linked / Per Stem）、采样峰值限幅器；并同步当前工作流/音频工具选择
- 处理方式、分块长度、重叠、GPU 加速、仅人声/仅伴奏、试听模式（时长可配置）、降噪
- 原生 ONNX BS-Roformer 全家桶：下载中心 **BS-Roformer 系列全部 20 个模型**均已支持原生 C# STFT/iSTFT + ONNX 推理（Viperx 1297/1296/1053、Inst-EXP-Value-Residual、Dereverb ×2、Karaoke、Room Dereverb Mono、Drums-Other Duality、Bowed Strings Duality、Resurrection、Karaoke 3 Stem、HyperACE ×3、Large Inst、Polarformer ×3、Inst FNO）。模型文件为 `native/models` 下对应的 `bs_*_core.onnx`（同时复制到便携版 `models` 文件夹），在主界面“处理方式”选择“BS-Roformer（原生 ONNX）”使用
- 原生 ONNX Mel-Band Roformer 全家桶：下载中心 **Mel-Band Roformer 系列全部 15 个模型**同样原生支持（Viperx-1143、Kim 原版、Kim Inst V1/V2/V1(E)、Kim InstVoc Duality V1/V2、Karaoke MelBand、Stereoize alpha1、Deux、Vocals FV7、Inst Flowers V10、Small Karaoke、xlance MSR Vocal Denoise/Dereverb）。ONNX 核心包含 Mel 频带筛选与掩码按频带重叠平均，C# 侧与 BS-Roformer 共用 STFT/iSTFT + ONNX 推理管线，原生支持模型总数达到 67 个
- Roformer 运行参数由 ONNX 元数据驱动：`hop_length`（441 / 512）、`frames`（201 / 401）、`channels`（单声道 Room Dereverb）、`num_stems` 与音轨名（人声/伴奏、无混响/混响、无噪声/噪声、主唱/背景、鼓/其他、弦乐/其他、三输出卡拉 OK、立体声左/右声道），界面与 CLI 会按模型输出对应音轨文件
- BS-Roformer ONNX 导出脚本：`native/tools/roformer-export/export_bs_roformer.py`（读取 UVR 的 ckpt + yaml，识别 Mel-Band Roformer、标准/BS-Roformer v2/HyperACE/FNO/Large/PoPE 网络，导出 band split + transformer + mask estimator 核心图并写入元数据）
- 原生命令行 CLI：`list-models`、`separate`（单模型/Ensemble）、`mix`、`stretch`、`pitch`
- 官方 UVR6 Python 后端：主界面“推理后端”可切换到官方 `UVR_CLI.exe`；支持已安装的 VR / MDX-Net（含 Roformer、MDX23C 等）/ Demucs 模型；下载中心不支持的原生模型会提示并可直接打开官方 UVR6 下载
- 真实波形、播放、输出目录、模型目录设置
- 启动时检查 GitHub Releases，有新版本在软件内提示；主界面更新条和设置窗口的“检查更新”按钮可直接下载 Setup 安装包、静默覆盖安装并自动重启（保留 models 与 settings.json）
- 提供两种发布包：便携版 `UVR-Studio-portable-win64.zip` 与安装版 `UVR-Studio-Setup-<版本>.exe`（安装到当前用户目录、创建开始菜单/桌面快捷方式、写入卸载信息，支持覆盖升级与干净卸载）

## 截图

| 界面 | 截图 |
|---|---|
| 2-stem | `docs/screenshots/wpf-2stem-cn.png` |
| 4-stem + 处理设置 | `docs/screenshots/wpf-4stem-settings.png` |
| 处理设置 | `docs/screenshots/settings-advanced-light.png` |
| 设置 / 路径 | `docs/screenshots/settings-cn.png` |
| 模型管理 | `docs/screenshots/wpf-models-politrees.png` |
| 仅人声 + 试听 | `docs/screenshots/sample-vocals-only.png` |

## 从源码构建

需要 .NET 10 SDK：

```powershell
# 先运行核心自测
dotnet run --project native\UvrNative.Tests -c Release

# 再发布自包含 exe
dotnet publish native\UvrNative.App\UvrNative.App.csproj -c Release -r win-x64 `
  --self-contained true -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true `
  -o dist\app
```

然后复制 `dist\app\UvrNative.App.exe` 为 `UVR Studio.exe`，与 `models` 文件夹一起使用。

## 更新提示

应用启动时会请求：

```
https://api.github.com/repos/90265boi-boop/uvr-studio-native/releases/latest
```

如果最新 Release 的 tag 高于当前版本，主界面顶部会出现“发现新版本”提示和下载按钮。

## 目录

```
native/
  UvrNative.App/        # WPF UI + 进程内分离 + 设置 + 更新检查
  UvrNative.Core/       # 共享的模型目录、设置与版本信息
  UvrNative.Cli/        # 命令行界面（单模型 / Ensemble）
  OwnVocalRemover/      # MIT C# 分离库
  models/               # 默认模型目录（权重不提交）
  tools/                # 图标生成脚本
design/                 # 早期 UI 概念稿
docs/screenshots/       # README 截图
```

## UVR6 v6.0.3 对齐进展

当前版本 v0.7.3 参考 UVR6 v6.0.3 完成了核心工作流与设置体系：

- ✅ Ensemble 模式与模型权重（加权平均）
- ✅ 下载中心搜索、分类筛选、本地导入、链接安装
- ✅ 音频工具核心子集：手动合奏、Time Stretch、Change Pitch（默认值改为官方 0.75 / +2 半音）
- ✅ 命令行 `list-models` / `separate` / `mix` / `stretch` / `pitch`
- ✅ 共享 Core 库，桌面端与 CLI 共用模型目录、设置与音频处理
- ✅ 官方 Settings Guide 全部页面和设置键：输出格式/电平、处理、GPU、界面、无障碍、Sample Mode、VR、MDX、Roformer、Demucs、Ensemble、次级模型、预处理、Align/Matchering、Time Stretch & Pitch、AutoMashup 等
- ✅ 设置持久化、分页重置、全部重置；GPU/试听模式/保存到输入目录/主题等已接入实际行为

以下 UVR6 能力尚未移植推理引擎（设置键已保留并可在设置指南中调整）：

- ⏳ Roformer / MDX23C / VR / SCNet / BS-RNN 等新架构模型
- ⏳ 其余 Audio Tools 的推理实现（Key & Tempo Match、Align、Apollo 修复、Audio to MIDI、Upscale 等）
- ⏳ 22 套主题的完整配色（当前按深浅主题映射）、多语言包、系统托盘与安装器

## 许可

- 本项目：MIT，见 `LICENSE`
- 第三方库/模型：见 `THIRD-PARTY-NOTICES.md`
- 模型权重不随仓库或便携包分发，版权/许可归各模型作者所有
