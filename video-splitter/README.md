# 视频分割器

Windows PowerShell 图形应用。可粘贴时间段或导入 TXT、SRT、CSV、TSV、XLSX；支持镜头边界检测、缩略图预览、选段导出和按顺序合并。

## 运行

安装 [FFmpeg](https://ffmpeg.org/download.html)，确保 `ffmpeg` 和 `ffprobe` 在 PATH 中。双击 `启动视频分割器.bat`，或执行：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -STA -File .\VideoSplitter.ps1
```

极速模式使用码流复制，起点可能受关键帧限制。精准模式重编码以准确落在时间点。运行 `tests/Parser.Tests.ps1` 与 `tests/Media.Tests.ps1` 可检查解析和媒体操作。
