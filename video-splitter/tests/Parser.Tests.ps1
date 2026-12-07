$ErrorActionPreference='Stop'
Import-Module (Join-Path $PSScriptRoot '..\VideoSplitter.Core.psm1') -Force

function Assert-Equal($Expected,$Actual,[string]$Message) {
    if ($Expected -ne $Actual) { throw "$Message；期望=$Expected，实际=$Actual" }
}

Assert-Equal 62.5 (ConvertTo-TimeSeconds '01:02.500') '解析 MM:SS.mmm'
Assert-Equal 3723 (ConvertTo-TimeSeconds '1:02:03') '解析 HH:MM:SS'
Assert-Equal 125 (ConvertTo-TimeSeconds '2分05秒') '解析中文时间'
Assert-Equal 1.5 (ConvertTo-TimeSeconds '1500ms') '解析毫秒'

$sample=@'
1
00:00:01,500 --> 00:00:04,250 第一段
00:10 - 00:20 第二段
1分20秒 至 2分05秒 中文段
'@
$parsed=ConvertFrom-TimeRangeText $sample
Assert-Equal 3 $parsed.Ranges.Count '解析三种范围格式'
Assert-Equal 1.5 $parsed.Ranges[0].Start 'SRT 开始时间'
Assert-Equal 125 $parsed.Ranges[2].End '中文结束时间'
Assert-Equal 0 $parsed.Errors.Count '不应产生解析错误'

$invalid=ConvertFrom-TimeRangeText '00:20 - 00:10 倒序'
Assert-Equal 0 $invalid.Ranges.Count '拒绝倒序范围'
Assert-Equal 1 $invalid.Errors.Count '报告倒序范围'

$chapters=ConvertFrom-TimeRangeText "00:00 开场`n01:00 第一章`n02:30 第二章" 240
Assert-Equal 3 $chapters.Ranges.Count '解析 YouTube 章节列表'
Assert-Equal 240 $chapters.Ranges[2].End '最后一章延伸到视频结尾'

$pastedCsv=ConvertFrom-TimeRangeText "00:05,00:12,片头`n00:20,00:35,正文"
Assert-Equal 2 $pastedCsv.Ranges.Count '解析粘贴的无表头 CSV'
Assert-Equal '正文' $pastedCsv.Ranges[1].Title '读取 CSV 标题'

Write-Host 'Parser tests passed.' -ForegroundColor Green
