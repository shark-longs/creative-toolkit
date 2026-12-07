# 视频格式检测

Windows 本地应用。拖入或选择视频后显示封装格式、视频编码和音频编码，并标出是否为 H.264 + MP4。视频只在本机读取。

运行 `build.ps1` 生成 `dist/帧鉴视频格式检测.exe`。应用使用 Windows Media Foundation 读取媒体信息，已包含高 DPI 清单文件。
