$ErrorActionPreference='Stop'
Import-Module (Join-Path $PSScriptRoot '..\VideoSplitter.Media.psm1') -Force

if (-not (Get-Command ffmpeg.exe -ErrorAction SilentlyContinue)) { throw 'ffmpeg.exe is required' }
$testRoot=Join-Path $PSScriptRoot ('.media-test-'+[guid]::NewGuid().ToString('N'))
$null=New-Item -ItemType Directory -Path $testRoot
try {
    $source=Join-Path $testRoot 'scenes.mp4'
    & ffmpeg -hide_banner -loglevel error -y `
        -f lavfi -i 'color=c=red:s=320x180:d=2:r=25' `
        -f lavfi -i 'color=c=blue:s=320x180:d=2:r=25' `
        -f lavfi -i 'color=c=green:s=320x180:d=2:r=25' `
        -filter_complex '[0:v][1:v][2:v]concat=n=3:v=1:a=0[v]' -map '[v]' -c:v libx264 -g 50 $source
    if ($LASTEXITCODE -ne 0) { throw 'Failed to create scene fixture' }

    $before=Find-SceneBoundary $source 2.6 1.5 Before 0.2 6
    $after=Find-SceneBoundary $source 3.4 1.5 After 0.2 6
    if ([math]::Abs($before-2)-gt 0.08) { throw "Expected previous boundary at 2.0, got $before" }
    if ([math]::Abs($after-4)-gt 0.08) { throw "Expected next boundary at 4.0, got $after" }

    $thumb=Join-Path $testRoot 'thumb.jpg'
    if (-not (New-ClipThumbnail $source 2.2 $thumb)) { throw 'Thumbnail generation failed' }
    Write-Host 'Media tests passed.' -ForegroundColor Green
} finally {
    $resolved=[IO.Path]::GetFullPath($testRoot)
    $allowed=[IO.Path]::GetFullPath($PSScriptRoot).TrimEnd('\')+'\'
    if ($resolved.StartsWith($allowed,[StringComparison]::OrdinalIgnoreCase) -and (Test-Path -LiteralPath $resolved)) {
        [IO.Directory]::Delete($resolved,$true)
    }
}
