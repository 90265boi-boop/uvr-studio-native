# UVR Studio Native

原生 Windows 版人声/伴奏分离工具，基于 **C# .NET 10 + WPF + ONNX Runtime**，不依赖 Python，也不启动 UVR 的 Python 后端。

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
- 31 个 MDX-Net ONNX + HTDemucs 模型下载列表
- 处理方式、分块长度、重叠、GPU 加速、仅人声/仅伴奏、试听 30 秒、降噪
- 真实波形、播放、输出目录、模型目录设置
- 启动时检查 GitHub Releases，有新版本在软件内提示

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
  UvrNative.Cli/        # 命令行验证
  OwnVocalRemover/      # MIT C# 分离库
  models/               # 默认模型目录（权重不提交）
  tools/                # 图标生成脚本
design/                 # 早期 UI 概念稿
docs/screenshots/       # README 截图
```

## 许可

- 本项目：MIT，见 `LICENSE`
- 第三方库/模型：见 `THIRD-PARTY-NOTICES.md`
- 模型权重不随仓库或便携包分发，版权/许可归各模型作者所有
