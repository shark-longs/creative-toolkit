Set-StrictMode -Version Latest

function ConvertTo-SafeFileName {
    param([AllowEmptyString()][string]$Name)

    $value = if ([string]::IsNullOrWhiteSpace($Name)) { 'clip' } else { $Name.Trim() }
    foreach ($char in [IO.Path]::GetInvalidFileNameChars()) {
        $value = $value.Replace([string]$char, '_')
    }
    $value = ($value -replace '\s+', ' ').Trim(' ', '.')
    if ($value.Length -gt 80) { $value = $value.Substring(0, 80).Trim() }
    if ([string]::IsNullOrWhiteSpace($value)) { return 'clip' }
    return $value
}

function ConvertTo-TimeSeconds {
    param([Parameter(Mandatory)]$Value)

    if ($Value -is [TimeSpan]) { return $Value.TotalSeconds }
    $text = ([string]$Value).Trim().Trim('"', "'")
    if ([string]::IsNullOrWhiteSpace($text)) { throw '时间为空' }
    $text = $text -replace '，', ','

    # 1h2m3.5s / 1小时2分3秒 / 90秒
    if ($text -match '^(?:(?<h>\d+(?:\.\d+)?)\s*(?:h|小时))?\s*(?:(?<m>\d+(?:\.\d+)?)\s*(?:m|min|分钟|分))?\s*(?:(?<s>\d+(?:\.\d+)?)\s*(?:s|sec|秒))?\s*$' -and
        ($Matches.ContainsKey('h') -or $Matches.ContainsKey('m') -or $Matches.ContainsKey('s'))) {
        $h = if ($Matches.ContainsKey('h')) { [double]::Parse($Matches['h'], [Globalization.CultureInfo]::InvariantCulture) } else { 0 }
        $m = if ($Matches.ContainsKey('m')) { [double]::Parse($Matches['m'], [Globalization.CultureInfo]::InvariantCulture) } else { 0 }
        $s = if ($Matches.ContainsKey('s')) { [double]::Parse($Matches['s'], [Globalization.CultureInfo]::InvariantCulture) } else { 0 }
        return ($h * 3600 + $m * 60 + $s)
    }

    if ($text -match '^(?<n>\d+(?:\.\d+)?)\s*(?:ms|毫秒)$') {
        return [double]::Parse($Matches.n, [Globalization.CultureInfo]::InvariantCulture) / 1000
    }

    # HH:MM:SS(.mmm), MM:SS(.mmm), and SRT decimal commas.
    if ($text -match '^\d{1,4}:\d{1,2}(?::\d{1,2})?(?:[\.,]\d{1,3})?$') {
        $parts = ($text -replace ',', '.') -split ':'
        $seconds = [double]::Parse($parts[-1], [Globalization.CultureInfo]::InvariantCulture)
        $minutes = [double]::Parse($parts[-2], [Globalization.CultureInfo]::InvariantCulture)
        $hours = if ($parts.Count -eq 3) { [double]::Parse($parts[0], [Globalization.CultureInfo]::InvariantCulture) } else { 0 }
        return ($hours * 3600 + $minutes * 60 + $seconds)
    }

    if ($text -match '^\d+(?:\.\d+)?$') {
        return [double]::Parse($text, [Globalization.CultureInfo]::InvariantCulture)
    }
    throw "无法识别时间：$text"
}

function Format-TimeCode {
    param([Parameter(Mandatory)][double]$Seconds)
    if ($Seconds -lt 0) { $Seconds = 0 }
    $span = [TimeSpan]::FromSeconds($Seconds)
    return '{0:00}:{1:00}:{2:00}.{3:000}' -f [math]::Floor($span.TotalHours), $span.Minutes, $span.Seconds, $span.Milliseconds
}

function New-TimeRange {
    param(
        [Parameter(Mandatory)]$Start,
        [Parameter(Mandatory)]$End,
        [AllowEmptyString()][string]$Title = '',
        [int]$SourceLine = 0
    )
    $startSeconds = ConvertTo-TimeSeconds $Start
    $endSeconds = ConvertTo-TimeSeconds $End
    if ($startSeconds -lt 0) { throw '开始时间不能小于 0' }
    if ($endSeconds -le $startSeconds) { throw "结束时间必须晚于开始时间：$Start → $End" }
    [pscustomobject]@{
        Start      = [double]$startSeconds
        End        = [double]$endSeconds
        Duration   = [double]($endSeconds - $startSeconds)
        Title      = $Title.Trim()
        SourceLine = $SourceLine
    }
}

function Get-ColumnValue {
    param($Row, [string[]]$Candidates)
    foreach ($property in $Row.PSObject.Properties) {
        $normalized = ($property.Name -replace '[\s_\-（）()]', '').ToLowerInvariant()
        foreach ($candidate in $Candidates) {
            if ($normalized -eq (($candidate -replace '[\s_\-（）()]', '').ToLowerInvariant())) {
                return $property.Value
            }
        }
    }
    return $null
}

function ConvertFrom-TabularRows {
    param([Parameter(Mandatory)][AllowEmptyCollection()][object[]]$Rows)
    $result = [Collections.Generic.List[object]]::new()
    $line = 1
    foreach ($row in $Rows) {
        $start = Get-ColumnValue $row @('start','starttime','begin','in','from','开始','开始时间','起始','起始时间','入点')
        $end = Get-ColumnValue $row @('end','endtime','finish','out','to','结束','结束时间','终止','终止时间','出点')
        $title = Get-ColumnValue $row @('title','name','clip','segment','label','备注','标题','名称','片段','片段名')
        if ($null -eq $start -or $null -eq $end) {
            $values = @($row.PSObject.Properties | ForEach-Object Value | Where-Object { $null -ne $_ -and "$_".Trim() })
            $timeValues = [Collections.Generic.List[object]]::new()
            foreach ($value in $values) {
                try { $null = ConvertTo-TimeSeconds $value; $timeValues.Add($value) } catch { }
                if ($timeValues.Count -eq 2) { break }
            }
            if ($timeValues.Count -ge 2) {
                $start, $end = $timeValues[0], $timeValues[1]
                if ($null -eq $title) {
                    $title = @($values | Where-Object {
                        $candidate = [string]$_
                        $candidate -ne [string]$start -and $candidate -ne [string]$end -and $candidate -notmatch '^\d+$'
                    }) -join ' '
                }
            }
        }
        if ($null -ne $start -and $null -ne $end) {
            try { $result.Add((New-TimeRange $start $end ([string]$title) $line)) } catch { }
        }
        $line++
    }
    return @($result)
}

function ConvertFrom-TimeRangeText {
    param(
        [Parameter(Mandatory)][AllowEmptyString()][string]$Text,
        [double]$VideoDuration = 0
    )

    $result = [Collections.Generic.List[object]]::new()
    $errors = [Collections.Generic.List[string]]::new()
    $markers = [Collections.Generic.List[object]]::new()
    $lines = $Text -split "`r?`n"
    $numberToken = '\d+(?:\.\d+)?'
    $unitTimeToken = "(?=\d)(?:(?:$numberToken\s*(?:h|小时)\s*)?(?:$numberToken\s*(?:m|min|分钟|分)\s*)?(?:$numberToken\s*(?:s|sec|秒)\s*)?)"
    $timeToken = "(?:\d{1,4}:\d{1,2}(?::\d{1,2})?(?:[\.,]\d{1,3})?|$numberToken\s*(?:ms|毫秒)|$unitTimeToken)"
    $rangePattern = "(?<start>$timeToken)\s*(?:-->|->|→|—|–|~|～|至|到|-)\s*(?<end>$timeToken)"

    for ($i = 0; $i -lt $lines.Count; $i++) {
        $line = $lines[$i].Trim()
        if (-not $line -or $line -match '^\d+\s*$' -or $line -match '^(#|//)') { continue }
        $match = [regex]::Match($line, $rangePattern, [Text.RegularExpressions.RegexOptions]::IgnoreCase)
        if ($match.Success) {
            $title = $line.Substring($match.Index + $match.Length) -replace '^[\s,，;；|｜:：\-]+', ''
            try {
                $result.Add((New-TimeRange $match.Groups['start'].Value $match.Groups['end'].Value $title ($i + 1)))
            } catch { $errors.Add("第 $($i + 1) 行：$($_.Exception.Message)") }
            continue
        }

        # Pasted spreadsheet rows: index<TAB>start<TAB>end<TAB>title (also | or ;).
        $cellSeparator = if ($line -match '\t|\||；|;') { '\t|\||；|;' } elseif (($line -split ',').Count -ge 3) { ',' } else { '\t|\||；|;' }
        $cells = @($line -split $cellSeparator | ForEach-Object { $_.Trim().Trim('"') } | Where-Object { $_ })
        $found = [Collections.Generic.List[object]]::new()
        foreach ($cell in $cells) {
            try { $found.Add([pscustomobject]@{ Raw=$cell; Seconds=(ConvertTo-TimeSeconds $cell) }) } catch { }
        }
        if ($found.Count -ge 2) {
            $titleCells = @($cells | Where-Object { $candidate = $_; -not ($found | Where-Object Raw -eq $candidate) -and $candidate -notmatch '^\d+$' })
            try { $result.Add((New-TimeRange $found[0].Raw $found[1].Raw ($titleCells -join ' ') ($i + 1))) } catch { }
        } else {
            # YouTube-style chapter markers: "00:00 Intro". Their end is the next marker.
            $markerMatch = [regex]::Match($line, "^(?:\d+[\.)、]\s*)?(?<start>$timeToken)\s+(?<title>.+)$", [Text.RegularExpressions.RegexOptions]::IgnoreCase)
            if ($markerMatch.Success) {
                try {
                    $markers.Add([pscustomobject]@{
                        Start=(ConvertTo-TimeSeconds $markerMatch.Groups['start'].Value)
                        Title=$markerMatch.Groups['title'].Value.Trim()
                        SourceLine=($i+1)
                    })
                } catch { $errors.Add("第 $($i + 1) 行：$($_.Exception.Message)") }
            } elseif ($line -notmatch '(start|end|开始|结束|标题|名称)') {
                $errors.Add("第 $($i + 1) 行未识别：$line")
            }
        }
    }
    if ($markers.Count -ge 2) {
        $ordered = @($markers | Sort-Object Start)
        for ($i=0; $i -lt $ordered.Count - 1; $i++) {
            try { $result.Add((New-TimeRange $ordered[$i].Start $ordered[$i+1].Start $ordered[$i].Title $ordered[$i].SourceLine)) } catch { $errors.Add($_.Exception.Message) }
        }
        if ($VideoDuration -gt $ordered[-1].Start) {
            $result.Add((New-TimeRange $ordered[-1].Start $VideoDuration $ordered[-1].Title $ordered[-1].SourceLine))
        } else {
            $errors.Add('章节列表最后一段需要先选择视频，才能用视频总时长确定结束点。')
        }
    } elseif ($markers.Count -eq 1) {
        $errors.Add('只找到一个章节起点；至少需要两个起点，或先选择视频以确定末尾。')
        if ($VideoDuration -gt $markers[0].Start) {
            $result.Add((New-TimeRange $markers[0].Start $VideoDuration $markers[0].Title $markers[0].SourceLine))
        }
    }
    [pscustomobject]@{ Ranges=@($result); Errors=@($errors) }
}

function Import-XlsxRows {
    param([Parameter(Mandatory)][string]$Path)
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive = [IO.Compression.ZipFile]::OpenRead($Path)
    try {
        $shared = @()
        $sharedEntry = $archive.GetEntry('xl/sharedStrings.xml')
        if ($sharedEntry) {
            $reader = [IO.StreamReader]::new($sharedEntry.Open())
            try { [xml]$xml = $reader.ReadToEnd() } finally { $reader.Dispose() }
            $shared = @($xml.sst.si | ForEach-Object {
                if ($_.PSObject.Properties['t']) { [string]$_.t }
                elseif ($_.PSObject.Properties['r']) { [string](($_.r | ForEach-Object { $_.t }) -join '') }
                else { '' }
            })
        }
        $sheet = $archive.GetEntry('xl/worksheets/sheet1.xml')
        if (-not $sheet) { throw '工作簿中找不到第一个工作表' }
        $reader = [IO.StreamReader]::new($sheet.Open())
        try { [xml]$sheetXml = $reader.ReadToEnd() } finally { $reader.Dispose() }
        $matrix = [Collections.Generic.List[hashtable]]::new()
        foreach ($row in $sheetXml.worksheet.sheetData.row) {
            $map = @{}
            foreach ($cell in $row.c) {
                $cellRef = $cell.GetAttribute('r')
                $cellType = $cell.GetAttribute('t')
                $column = ([regex]::Match([string]$cellRef, '^[A-Z]+')).Value
                $value = [string]$cell.v
                if ($cellType -eq 's' -and $value -ne '') { $value = $shared[[int]$value] }
                elseif ($cellType -eq 'inlineStr') { $value = [string]$cell.is.t }
                $map[$column] = $value
            }
            $matrix.Add($map)
        }
        if ($matrix.Count -lt 2) { return @() }
        $headers = $matrix[0]
        $rows = [Collections.Generic.List[object]]::new()
        for ($i=1; $i -lt $matrix.Count; $i++) {
            $object = [ordered]@{}
            foreach ($column in $headers.Keys) {
                $name = [string]$headers[$column]
                if (-not $name) { $name = $column }
                $value = $matrix[$i][$column]
                # Native Excel times are stored as fractions of one day.
                if ($name -match 'start|end|开始|结束|起始|终止|入点|出点' -and $value -match '^0\.\d+$') {
                    $value = [double]::Parse($value, [Globalization.CultureInfo]::InvariantCulture) * 86400
                }
                $object[$name] = $value
            }
            $rows.Add([pscustomobject]$object)
        }
        return @($rows)
    } finally { $archive.Dispose() }
}

function Read-TextFileFlexible {
    param([Parameter(Mandatory)][string]$Path)
    $bytes = [IO.File]::ReadAllBytes($Path)
    if ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF) {
        return [Text.Encoding]::UTF8.GetString($bytes, 3, $bytes.Length - 3)
    }
    if ($bytes.Length -ge 2 -and $bytes[0] -eq 0xFF -and $bytes[1] -eq 0xFE) {
        return [Text.Encoding]::Unicode.GetString($bytes, 2, $bytes.Length - 2)
    }
    if ($bytes.Length -ge 2 -and $bytes[0] -eq 0xFE -and $bytes[1] -eq 0xFF) {
        return [Text.Encoding]::BigEndianUnicode.GetString($bytes, 2, $bytes.Length - 2)
    }
    try { return [Text.UTF8Encoding]::new($false, $true).GetString($bytes) }
    catch { return [Text.Encoding]::Default.GetString($bytes) }
}

function Import-TimeRangeFile {
    param([Parameter(Mandatory)][string]$Path)
    $extension = [IO.Path]::GetExtension($Path).ToLowerInvariant()
    switch ($extension) {
        '.xlsx' { return ConvertFrom-TabularRows @(Import-XlsxRows $Path) }
        '.csv' {
            $allLines = @((Read-TextFileFlexible $Path) -split "`r?`n" | Where-Object { $_ -ne '' })
            $first = $allLines | Select-Object -First 1
            $delimiter = if (($first -split ';').Count -gt ($first -split ',').Count) { ';' } else { ',' }
            $normalizedHeader = ($first -replace '[\s_\-（）()]', '').ToLowerInvariant()
            $hasHeader = $normalizedHeader -match 'start|begin|end|finish|开始|起始|结束|终止|入点|出点'
            if ($hasHeader) { return ConvertFrom-TabularRows @($allLines | ConvertFrom-Csv -Delimiter $delimiter) }
            $headers = @(1..20 | ForEach-Object { "column$_" })
            return ConvertFrom-TabularRows @($allLines | ConvertFrom-Csv -Delimiter $delimiter -Header $headers)
        }
        '.tsv' {
            $allLines = @((Read-TextFileFlexible $Path) -split "`r?`n" | Where-Object { $_ -ne '' })
            $first = $allLines | Select-Object -First 1
            $normalizedHeader = ($first -replace '[\s_\-（）()]', '').ToLowerInvariant()
            if ($normalizedHeader -match 'start|begin|end|finish|开始|起始|结束|终止|入点|出点') {
                return ConvertFrom-TabularRows @($allLines | ConvertFrom-Csv -Delimiter "`t")
            }
            $headers = @(1..20 | ForEach-Object { "column$_" })
            return ConvertFrom-TabularRows @($allLines | ConvertFrom-Csv -Delimiter "`t" -Header $headers)
        }
        default {
            $content = Read-TextFileFlexible $Path
            return (ConvertFrom-TimeRangeText $content).Ranges
        }
    }
}

Export-ModuleMember -Function ConvertTo-SafeFileName, ConvertTo-TimeSeconds, Format-TimeCode, New-TimeRange, ConvertFrom-TimeRangeText, Import-TimeRangeFile
