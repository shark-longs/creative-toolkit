$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$vendor = Join-Path $root 'vendor/webview2'
$source = Join-Path $root 'src'
$output = Join-Path $root 'dist/网页文件夹直达'
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path -LiteralPath $compiler)) { throw "找不到 C# 编译器：$compiler" }
New-Item -ItemType Directory -Force -Path $output | Out-Null
$target = Join-Path $output '网页文件夹直达.exe'
& $compiler /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 `
    /main:FileEfficiencySuite.NasBrowserJumpStandalone `
    "/out:$target" `
    /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll `
    /reference:System.Windows.Forms.dll `
    "/reference:$(Join-Path $vendor 'Microsoft.Web.WebView2.Core.dll')" `
    "/reference:$(Join-Path $vendor 'Microsoft.Web.WebView2.WinForms.dll')" `
    (Join-Path $source 'NasBrowserJumpStandalone.cs') `
    (Join-Path $source 'NasBrowserJump.cs')
if ($LASTEXITCODE -ne 0) { throw "编译失败，退出代码：$LASTEXITCODE" }
Copy-Item -LiteralPath (Join-Path $vendor 'Microsoft.Web.WebView2.Core.dll') -Destination $output -Force
Copy-Item -LiteralPath (Join-Path $vendor 'Microsoft.Web.WebView2.WinForms.dll') -Destination $output -Force
Copy-Item -LiteralPath (Join-Path $vendor 'WebView2Loader.dll') -Destination $output -Force
Copy-Item -LiteralPath (Join-Path $vendor 'LICENSE.txt') -Destination (Join-Path $output 'WebView2-LICENSE.txt') -Force
Copy-Item -LiteralPath (Join-Path $root 'README.md') -Destination (Join-Path $output '使用说明.md') -Force
$zip = Join-Path $root 'dist/网页文件夹直达-Windows-x64.zip'
if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }
Compress-Archive -LiteralPath $output -DestinationPath $zip
Write-Host "构建完成：$target"
Write-Host "打包完成：$zip"
