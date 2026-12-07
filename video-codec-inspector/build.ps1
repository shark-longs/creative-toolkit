$ErrorActionPreference = 'Stop'
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path -LiteralPath $compiler)) { throw '找不到 Windows .NET Framework C# 编译器' }
$output = Join-Path $PSScriptRoot 'dist'
New-Item -ItemType Directory -Force -Path $output | Out-Null
$arguments = @(
    '/nologo', '/target:winexe', '/platform:anycpu', '/optimize+', '/codepage:65001',
    '/reference:System.dll', '/reference:System.Core.dll', '/reference:System.Drawing.dll',
    '/reference:System.Windows.Forms.dll',
    "/win32manifest:$(Join-Path $PSScriptRoot 'app.manifest')",
    "/out:$(Join-Path $output '帧鉴视频格式检测.exe')",
    (Join-Path $PSScriptRoot 'Program.cs')
)
& $compiler @arguments
if ($LASTEXITCODE -ne 0) { throw "编译失败：$LASTEXITCODE" }
