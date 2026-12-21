# 项目来源与第三方组件

## 查看器

本项目由 [aulawei-ops](https://github.com/aulawei-ops) 发起和维护，是 Rokid Max 2 的非官方 Windows 适配。项目与 Rokid、Vardian 及 Virtual Display Driver 的维护者各自独立。

- 查看器源代码沿用 [Boost Software License 1.0](LICENSE)。上游为 [github-nico-code/Vardian](https://github.com/github-nico-code/Vardian/tree/8d5bc91e4d028aac0c791dce2b5305310a1c84bb)，其资源文件保留署名 **Copyright (c) 2023**。
- USB 读取、头转追踪与视口设计参考上游的 `Rokid.cpp` 和 `ViewportTracking.cpp`。`Source/Vardian.ico` 取自同一版本。原始许可证也保存在 `Source/LICENSE.txt`。
- 上游致谢包括 [Monado](https://monado.freedesktop.org/)、Microsoft Windows samples 与 [Void Computing 的 Rokid 协议笔记](https://voidcomputing.hu/blog/good-bad-ugly/#the-rokid-air-mcu-protocol)。

## 独立依赖

[Virtual Display Driver](https://github.com/VirtualDrivers/Virtual-Display-Driver) 由其上游维护。请从[官方发布页](https://github.com/VirtualDrivers/Virtual-Display-Driver/releases/tag/26.12.3)获取驱动、安装程序与适用条款。本仓库和 Windows 发布包不分发驱动、驱动管理器或签名文件。

## 场景与图片

- `Backgrounds/Riverside/` 的两张全景来自项目发起人提供的「江畔夜读」场景，由 Blender 离线渲染。发布副本移除了包含本地工程路径的 JPEG 注释。场景原工程和建模工具未随查看器发布。
- `Source/NightRoom.png` 是为本项目生成的内置夜景图。`docs/` 的预览来自查看器使用纯色模拟桌面的渲染测试，不含真实应用窗口。
- 以上场景图片和预览随项目提供，代码许可证仅针对软件。若计划单独使用或再发行这些图片，请先联系维护者确认素材授权。

## 代码工程参与

OpenAI Codex 参与实现、调试与回归测试，并协助编写文档和整理发布包。
