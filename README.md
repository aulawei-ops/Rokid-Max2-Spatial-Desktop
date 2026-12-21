# Rokid Max 2 空间桌面

**把笔记本和两块独立的 Windows 虚拟屏，摆进一间能转头环顾的江景房。** 在中屏写代码，左边放文档，右边开浏览器。每块屏都能单独最大化窗口。抬头能看到窗外的夜景，低头可以调出键位图。

[下载 Windows x64 版](https://github.com/aulawei-ops/Rokid-Max2-Spatial-Desktop/releases/latest) · [完整操作指南](docs/guide.md) · [反馈与建议](https://github.com/aulawei-ops/Rokid-Max2-Spatial-Desktop/issues)

![江畔书桌。三屏横排，靠近右下角展开缩放和移动按钮，右侧有可互动的冰可乐。](docs/desk.png)

*预览使用纯色测试画面保护隐私。运行时显示你电脑上的三个实时桌面。*

## 第一次使用

1. **确认设备。** 推荐 Windows 11 x64、.NET Framework 4.8 和支持硬件 OpenGL 的显卡。连接 Rokid Max 2，确认眼镜有画面且 USB 数据通道可用。将电脑实体屏设为主屏，先断开其他实体外屏。
2. **准备两块虚拟屏。** 从 [Virtual Display Driver 上游发布页](https://github.com/VirtualDrivers/Virtual-Display-Driver/releases/tag/26.12.3)安装 x64 版，使用其管理工具把虚拟显示器数量设为 **2**，启用默认 EDID 和 1920 × 1080、60 Hz。驱动单独安装，已有符合条件的驱动可以跳过。
3. **使用扩展模式。** 在 Windows 显示设置中确认主屏、两块虚拟屏和眼镜共四个显示区域。眼镜用于显示合成画面。程序启动时会调整两块虚拟屏和眼镜的排列，建议先保存工作。
4. **解压并启动。** 下载发布页中的 `Max2Viewer-5.1.0-win-x64.zip`，完整解压到可写目录，保留 `Backgrounds` 文件夹。双击 `Max2Viewer.exe`，正视前方按 **Ctrl + Alt + S** 回正，按 **Esc** 收起控制台。
5. **把应用分到三屏。** 选中窗口，按 **Win + Shift + ← / →** 移到相邻屏，再按 **Win + ↑** 最大化。拔线前，在控制台点「停用虚拟屏并退出」。

> **找不到鼠标？** 松开鼠标按键，按 **Ctrl + Alt + Q** 回到主屏中央。程序已经退出时，可在解压目录打开 PowerShell，运行 `.\Max2Viewer.exe --home`。

## 戴着眼镜怎么操作

| 目的 | 操作 |
| --- | --- |
| 回正或打开控制台 | **Ctrl + Alt + S** 回正，**Ctrl + Alt + K** 开关控制台 |
| 摆放屏幕 | **Ctrl + Alt + M** 进入场景互动，靠近屏幕右下角的圆点，按住「移动」或「缩放」拖动。右键退出 |
| 调整远近 | **Ctrl + Alt + Page Up / Page Down** 每次拉近或推远 0.10 米。取消「联动三屏大小」后可单独调整 |
| 阅读小字 | 在控制台选「0.8 米阅读」，或用 **Ctrl + Alt + 1 / 2 / 3** 单看一屏。**Ctrl + Alt + F** 恢复鼠标放大总览 |
| 切换场景 | **Ctrl + Alt + V** 往返书桌和客厅，**Ctrl + Alt + I** 导入 JPG 或 PNG。支持 2∶1 全景图 |
| 找鼠标或键位 | **Ctrl + Alt + L** 开关激光指引，**Ctrl + Alt + T** 显示键位图，**Ctrl + Alt + Y** 开关低头显键 |

进入场景互动后，鼠标操作作用于场景。试试点书桌右下角的冰可乐，四口喝完再点一次就会加满。右键退出后继续操作 Windows。

<details>
<summary>查看第二个机位 · 江畔客厅</summary>

![客厅机位，窗外是夜景，三块悬浮屏幕位于茶几上方。](docs/lounge.png)

</details>

## 兼容性与边界

- 本项目是非官方的 C# / WinForms / OpenGL 实现。实测组合为 Rokid Max 2、Windows x64、Intel Arc 140V 和 Virtual Display Driver 26.12.3.103。其他固件、显卡和显示器拓扑尚需验证。
- 头部追踪支持左右、俯仰和侧倾。房间使用两个固定视点的 4096 × 2048 单目全景，不能在房间里自由走动。距离改变屏幕的投影大小，眼镜的光学焦距保持不变。
- 采集单位是整个显示器。受保护的内容可能显示黑屏。整个桌面会出现在镜片里，演示前请先收起私密窗口。
- 画面在本机处理。默认关闭诊断日志。导入的图片和保存的布局留在程序目录内。查看器不会安装驱动，也无需运行 Blender。

## 从源码构建

在 Windows x64 的项目根目录打开 PowerShell 7，确认允许执行已审阅的本地脚本。编译使用系统的 .NET Framework 64 位 C# 编译器，无需还原 NuGet 包。

```powershell
.\Source\Build.ps1
.\Source\Test.ps1
.\Source\Test.ps1 -Graphics
```

程序生成在根目录的 `Max2Viewer.exe`。基础测试使用模拟屏幕和输入。加上 `-Graphics` 会再验证缩放后的纹理刷新以及全景接缝、方向，需硬件 OpenGL。测试不会连接眼镜或更改显示设置。

欢迎提交 Issue 或 Pull Request。请附 Windows 版本、显卡、眼镜型号、驱动版本、复现步骤和预期效果。发日志前请去掉个人路径，发截图前请遮挡私密内容。

## English quick start

An unofficial three-monitor workspace for Rokid Max 2 on Windows x64. Install the [virtual display driver](https://github.com/VirtualDrivers/Virtual-Display-Driver/releases/tag/26.12.3) separately and configure two virtual displays. Extend all four outputs and leave the physical monitor as primary. Extract the Windows release, run `Max2Viewer.exe` and face forward. **Ctrl + Alt + S** recenters the view. **Ctrl + Alt + M** toggles scene interaction. **Ctrl + Alt + Q** returns the pointer to your primary display. The UI is in Chinese.

## 来源与贡献

本项目基于 [Vardian](https://github.com/github-nico-code/Vardian) 的 Rokid 设备读取与视口追踪实现进行 C# 移植，保留原项目图标与 [Boost Software License 1.0](LICENSE)。驱动、图标和场景素材的来源见 [NOTICE.md](NOTICE.md)。

- **项目发起、场景设计与真机体验** — [@aulawei-ops](https://github.com/aulawei-ops)
- **代码工程参与** — OpenAI Codex 参与了 C# 移植、眼镜传感器接入、空间渲染、三屏交互、问题排查、测试和发布文档编写。
