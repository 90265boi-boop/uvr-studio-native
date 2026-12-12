# UVR Studio — 界面概念稿

这是按 Stageshow 规范做的新版 UVR 主界面概念，不是最终可运行的 UVR 前端。

## 看效果

源码在 Stageshow playground 里（`examples/uvr-studio/`），预览地址：

```
http://127.0.0.1:5173/?example=uvr-studio
```

如果预览服务已停止，在 Stageshow 技能目录执行：

```powershell
cd C:\Users\a5\.config\opencode\skills\stageshow
npm run dev
```

然后打开 `http://127.0.0.1:5173/?example=uvr-studio`。

## 文件

- `index.tsx` — 场景、状态机、动效脚本
- `uvr.css` — 视觉样式（深色 + 薄荷绿 accent）
- `REHEARSAL.md` — 按 Stageshow 的验收记录（gate、findings、未检查项）
- `shots/wide-poster.png` — 宽屏完成态
- `shots/wide-loop.png` — 宽屏完整动效分镜
- `shots/compact-poster.png` — 窄屏完成态
- `shots/compact-loop.png` — 窄屏完整动效分镜

## 设计要点

- 深色工作台，单一薄荷绿强调色；两个 stem 用绿色 / 蓝色小面积区分。
- 左侧 68px 图标栏；主区是「输入 → 设置 → 输出」的工作流。
- 主操作放在窗口标题栏右侧，避免底部裁切把按钮切掉。
- 窗口保持 30px 统一边距，向底部出血；被裁掉的只有填充区域。
- 窄屏是重新设计的单列布局（响应式面板），不是把桌面窗口缩小。
- 动效：点 Separate → 标题栏右侧百分比 + 输出区细进度条 → 两条 stem 变亮、可播放 → 点垃圾桶清除，回到初始状态，循环有因果。

## PySide6 实现

这版概念已经落成一个可运行的 PySide6 桌面壳，并按 **Windows 11 Fluent** 重做了窗口层：

- 原生 Windows 标题栏 + DWM 深色模式 + Mica
- 深色/浅色跟随系统，系统强调色
- Segoe UI Variable、Fluent 圆角和密度
- 去掉了 macOS 红黄绿

```powershell
E:\UVR5\run_ui.bat
```

代码在 `E:\UVR5\app_ui\`，说明见 `E:\UVR5\app_ui\README.md`。
运行截图在 `E:\UVR5\design\uvr-studio\qt-shots\`（`qt-window.png` / `qt-window-light.png` 是真实 Windows 窗口）。

目前是**界面 + 模拟分离线程**；点 Separate 会走完整进度，完成后两条 stem 变亮，点垃圾桶可清空。

## 原生 C# 版（真正分离）

另有一个完全原生的 Windows 版本：**C# .NET 10 + WPF + ONNX Runtime**，不调用 Python，也不使用 UVR 的后端进程。

```powershell
E:\UVR5\run_native.bat
```

它使用 MIT 许可的 `OwnVocalRemover` 库，在进程内直接跑 UVR 兼容的 MDX-Net ONNX 模型（测试模型：`native\models\Kim_Vocal_2.onnx`），已在本机实际输出 `*_vocals.wav` / `*_music.wav`。

- 界面已中文化（微软雅黑 UI）
- 2-stem 截图：`qt-shots/wpf-2stem-cn.png`
- 4-stem 截图：`qt-shots/wpf-4stem-cn.png`
- 模型管理器：`qt-shots/wpf-models-full.png`
- 处理设置：`qt-shots/settings-advanced-light.png`、`qt-shots/wpf-4stem-settings.png`
- 试听 + 仅人声：`qt-shots/sample-vocals-only.png`
- 设置窗口：`qt-shots/settings-cn.png`
- 说明：`native/README.md`
- 命令行验证：`native/UvrNative.Cli`

原生版现在支持 2-stem MDX-Net 和 4-stem HTDemucs（人声 / 鼓 / 贝斯 / 其他）。模型下载器已完成（下载/取消/删除/打开目录）。HTDemucs 因 ONNX Runtime 1.26 加载崩溃，已固定到 1.20.1。

## 后续接真实 UVR

建议把 `separate.py` / `lib_v5` / `demucs` 作为后端，抽一个与 UI 无关的 job 接口：

```
job = { input_path, model, stems, format, aggression }
run_separation(job, on_progress)
```

然后用 PySide6（或 Web UI）按这个稿子实现。概念稿里的文件名、模型名、时长都是示例内容。
