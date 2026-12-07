Set-StrictMode -Version Latest

function Get-VideoDuration {
    param([Parameter(Mandatory)][string]$Path)
    $ffprobe = (Get-Command ffprobe.exe -ErrorAction SilentlyContinue).Source
    if (-not $ffprobe) { return 0.0 }
    $raw = & $ffprobe -v error -show_entries format=duration -of default=noprint_wrappers=1:nokey=1 -- $Path 2>$null
    $value = 0.0
    if ([double]::TryParse(([string]$raw).Trim(), [Globalization.NumberStyles]::Float, [Globalization.CultureInfo]::InvariantCulture, [ref]$value)) { return $value }
    return 0.0
}

function Find-SceneBoundary {
    param(
        [Parameter(Mandatory)][string]$Path,
        [Parameter(Mandatory)][double]$Target,
        [Parameter(Mandatory)][ValidateRange(0,30)][double]$MaxExtension,
        [Parameter(Mandatory)][ValidateSet('Before','After')][string]$Direction,
        [ValidateRange(0.05,0.9)][double]$Threshold = 0.32,
        [double]$VideoDuration = 0
    )
    if ($MaxExtension -le 0) { return $Target }
    if ($Direction -eq 'Before') {
        $scanStart = [math]::Max(0, $Target - $MaxExtension)
        $scanDuration = $Target - $scanStart + 0.08
    } else {
        $scanStart = [math]::Max(0, $Target - 0.08)
        $limit = if ($VideoDuration -gt 0) { [math]::Min($VideoDuration, $Target + $MaxExtension) } else { $Target + $MaxExtension }
        $scanDuration = $limit - $scanStart
    }
    if ($scanDuration -le 0.02) { return $Target }

    $culture = [Globalization.CultureInfo]::InvariantCulture
    $startText = [string]::Format($culture, '{0:0.###}', $scanStart)
    $durationText = [string]::Format($culture, '{0:0.###}', $scanDuration)
    $thresholdText = [string]::Format($culture, '{0:0.###}', $Threshold)
    $filter = "select='gt(scene,$thresholdText)',showinfo"
    $capture = Invoke-MediaCapture (Get-Command ffmpeg.exe).Source @('-hide_banner','-loglevel','info','-ss',$startText,'-i',$Path,'-t',$durationText,'-vf',$filter,'-an','-sn','-dn','-f','null','NUL')
    $output = $capture.StdOut + "`n" + $capture.StdErr
    $candidates = [Collections.Generic.List[double]]::new()
    foreach ($match in [regex]::Matches($output, 'pts_time:(?<time>-?\d+(?:\.\d+)?)')) {
        $relative = [double]::Parse($match.Groups['time'].Value, $culture)
        $absolute = [math]::Max(0, $scanStart + $relative)
        if ($VideoDuration -gt 0) { $absolute = [math]::Min($VideoDuration, $absolute) }
        $candidates.Add($absolute)
    }
    if ($Direction -eq 'Before') {
        $valid = @($candidates | Where-Object { $_ -le $Target + 0.08 -and $_ -ge $Target - $MaxExtension - 0.08 } | Sort-Object -Descending)
    } else {
        $valid = @($candidates | Where-Object { $_ -ge $Target - 0.08 -and $_ -le $Target + $MaxExtension + 0.08 } | Sort-Object)
    }
    if ($valid.Count) { return [math]::Round([double]$valid[0], 3) }
    return $Target
}

function New-ClipThumbnail {
    param(
        [Parameter(Mandatory)][string]$VideoPath,
        [Parameter(Mandatory)][double]$Time,
        [Parameter(Mandatory)][string]$OutputPath,
        [int]$Width = 240,
        [int]$Height = 135
    )
    $timeText = [string]::Format([Globalization.CultureInfo]::InvariantCulture, '{0:0.###}', [math]::Max(0,$Time))
    # ImageList will fit the final bitmap; -2 keeps aspect ratio and an encoder-safe even height.
    $filter = "scale=${Width}:-2:force_original_aspect_ratio=decrease"
    $capture = Invoke-MediaCapture (Get-Command ffmpeg.exe).Source @('-hide_banner','-loglevel','error','-y','-ss',$timeText,'-i',$VideoPath,'-frames:v','1','-vf',$filter,'-q:v','3',$OutputPath)
    return ($capture.ExitCode -eq 0 -and (Test-Path -LiteralPath $OutputPath -PathType Leaf))
}

function ConvertTo-ProcessArguments {
    param([Parameter(Mandatory)][string[]]$Arguments)
    return (@($Arguments | ForEach-Object { '"' + ([string]$_).Replace('"','\"') + '"' }) -join ' ')
}

function Invoke-MediaCapture {
    param(
        [Parameter(Mandatory)][string]$FileName,
        [Parameter(Mandatory)][AllowEmptyCollection()][string[]]$Arguments
    )
    $info=[Diagnostics.ProcessStartInfo]::new();$info.FileName=$FileName;$info.Arguments=ConvertTo-ProcessArguments $Arguments
    $info.UseShellExecute=$false;$info.CreateNoWindow=$true;$info.RedirectStandardOutput=$true;$info.RedirectStandardError=$true
    $process=[Diagnostics.Process]::new();$process.StartInfo=$info;$null=$process.Start()
    $stdout=$process.StandardOutput.ReadToEnd();$stderr=$process.StandardError.ReadToEnd();$process.WaitForExit();$exitCode=$process.ExitCode;$process.Dispose()
    return [pscustomobject]@{ExitCode=$exitCode;StdOut=$stdout;StdErr=$stderr}
}

function Start-ClipPlayback {
    param(
        [Parameter(Mandatory)][string]$VideoPath,
        [Parameter(Mandatory)][double]$Start,
        [Parameter(Mandatory)][double]$Duration,
        [string]$Title = '片段预览'
    )
    $ffplay = (Get-Command ffplay.exe -ErrorAction SilentlyContinue).Source
    if (-not $ffplay) { throw '未找到 ffplay.exe。请确认 FFmpeg 完整版已加入 PATH。' }
    $culture = [Globalization.CultureInfo]::InvariantCulture
    $arguments = @('-hide_banner','-loglevel','error','-autoexit','-ss',([string]::Format($culture,'{0:0.###}',$Start)),'-t',([string]::Format($culture,'{0:0.###}',$Duration)),'-window_title',$Title,$VideoPath)
    $info = [Diagnostics.ProcessStartInfo]::new()
    $info.FileName = $ffplay
    $info.Arguments = ConvertTo-ProcessArguments $arguments
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $false
    [Diagnostics.Process]::Start($info) | Out-Null
}

Export-ModuleMember -Function Get-VideoDuration, Find-SceneBoundary, New-ClipThumbnail, ConvertTo-ProcessArguments, Start-ClipPlayback
