param([string]$VideoPath = '')

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'VideoSplitter.Core.psm1') -Force
Import-Module (Join-Path $PSScriptRoot 'VideoSplitter.Media.psm1') -Force
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
[Windows.Forms.Application]::EnableVisualStyles()

$script:Ranges = @()
$script:ExportOrder = [Collections.Generic.List[int]]::new()
$script:Jobs = @()
$script:JobIndex = 0
$script:Completed = 0
$script:Failed = 0
$script:Cancelled = $false
$script:CurrentProcess = $null
$script:CurrentJob = $null
$script:ManifestPath = ''
$script:MergeTempDir = ''
$script:ThumbDir = ''
$script:VideoDuration = 0.0
$script:Busy = $false

$form = [Windows.Forms.Form]@{
    Text='快切 · 镜头级视频分割器'; StartPosition='CenterScreen'; Size=[Drawing.Size]::new(1280,900)
    MinimumSize=[Drawing.Size]::new(1120,800); BackColor=[Drawing.Color]::FromArgb(245,247,250)
    Font=[Drawing.Font]::new('Microsoft YaHei UI',10)
}
$form.AutoScaleMode = 'Dpi'

function Add-Label($Parent,[string]$Text,[int]$X,[int]$Y,[int]$W,[int]$H,[float]$Size=10,[bool]$Bold=$false) {
    $style=if($Bold){[Drawing.FontStyle]::Bold}else{[Drawing.FontStyle]::Regular}
    $label=[Windows.Forms.Label]@{Text=$Text;Location=[Drawing.Point]::new($X,$Y);Size=[Drawing.Size]::new($W,$H);ForeColor=[Drawing.Color]::FromArgb(31,41,55);Font=[Drawing.Font]::new('Microsoft YaHei UI',$Size,$style)}
    $Parent.Controls.Add($label);return $label
}
function Add-Button($Parent,[string]$Text,[int]$X,[int]$Y,[int]$W,[int]$H) {
    $button=[Windows.Forms.Button]@{Text=$Text;Location=[Drawing.Point]::new($X,$Y);Size=[Drawing.Size]::new($W,$H);FlatStyle='Flat';BackColor=[Drawing.Color]::White;Cursor='Hand'}
    $button.FlatAppearance.BorderColor=[Drawing.Color]::FromArgb(209,213,219);$Parent.Controls.Add($button);return $button
}
function Show-Warning([string]$Message){[Windows.Forms.MessageBox]::Show($Message,'快切',[Windows.Forms.MessageBoxButtons]::OK,[Windows.Forms.MessageBoxIcon]::Warning)|Out-Null}
function Show-Info([string]$Message){[Windows.Forms.MessageBox]::Show($Message,'快切',[Windows.Forms.MessageBoxButtons]::OK,[Windows.Forms.MessageBoxIcon]::Information)|Out-Null}

Add-Label $form '快切' 24 16 90 42 22 $true|Out-Null
Add-Label $form '镜头边界优化 · 分镜预览 · 自定义顺序导出' 118 25 600 28 10 $false|Out-Null
Add-Label $form '视频' 24 69 55 28 10 $true|Out-Null
$videoBox=[Windows.Forms.TextBox]@{Location=[Drawing.Point]::new(82,66);Size=[Drawing.Size]::new(1010,31);ReadOnly=$true;BackColor=[Drawing.Color]::White};$form.Controls.Add($videoBox)
$videoButton=Add-Button $form '选择视频…' 1106 64 130 35

$tabs=[Windows.Forms.TabControl]@{Location=[Drawing.Point]::new(24,112);Size=[Drawing.Size]::new(1212,600)};$form.Controls.Add($tabs)
$inputTab=[Windows.Forms.TabPage]@{Text='① 时间段与镜头边界';BackColor=[Drawing.Color]::FromArgb(245,247,250)}
$storyTab=[Windows.Forms.TabPage]@{Text='② 分镜预览与导出';BackColor=[Drawing.Color]::FromArgb(245,247,250)}
$null=$tabs.TabPages.Add($inputTab);$null=$tabs.TabPages.Add($storyTab)

# Time-range tab
Add-Label $inputTab '粘贴或导入时间段' 18 16 220 28 11 $true|Out-Null
Add-Label $inputTab '支持 TXT / SRT / CSV / TSV / XLSX / YouTube 章节' 220 19 360 24 9 $false|Out-Null
$timeBox=[Windows.Forms.TextBox]@{Location=[Drawing.Point]::new(18,48);Size=[Drawing.Size]::new(474,360);Multiline=$true;ScrollBars='Both';AcceptsTab=$true;Font=[Drawing.Font]::new('Consolas',10);Text="00:00:05 --> 00:00:12 片头`r`n00:20 - 00:35 正文一"};$inputTab.Controls.Add($timeBox)
$importButton=Add-Button $inputTab '导入时间表…' 18 418 128 35
$chapterButton=Add-Button $inputTab '读取视频章节' 156 418 128 35
$parseButton=Add-Button $inputTab '解析时间段' 294 418 108 35
$clearButton=Add-Button $inputTab '清空' 412 418 80 35

Add-Label $inputTab '时间段预览' 515 16 180 28 11 $true|Out-Null
$detailView=[Windows.Forms.ListView]@{Location=[Drawing.Point]::new(515,48);Size=[Drawing.Size]::new(665,405);View='Details';FullRowSelect=$true;GridLines=$true;BackColor=[Drawing.Color]::White}
$null=$detailView.Columns.Add('序号',50);$null=$detailView.Columns.Add('开始',105);$null=$detailView.Columns.Add('结束',105);$null=$detailView.Columns.Add('时长',75);$null=$detailView.Columns.Add('向外扩展',95);$null=$detailView.Columns.Add('名称',210);$inputTab.Controls.Add($detailView)

$boundaryGroup=[Windows.Forms.GroupBox]@{Text='镜头边界优化';Location=[Drawing.Point]::new(18,470);Size=[Drawing.Size]::new(1162,82)};$inputTab.Controls.Add($boundaryGroup)
Add-Label $boundaryGroup '最多向外延长' 16 31 120 25 10 $false|Out-Null
$extendBox=[Windows.Forms.NumericUpDown]@{Location=[Drawing.Point]::new(138,28);Size=[Drawing.Size]::new(78,30);DecimalPlaces=1;Minimum=0;Maximum=30;Increment=0.5;Value=2};$boundaryGroup.Controls.Add($extendBox)
Add-Label $boundaryGroup '秒' 221 31 28 25 10 $false|Out-Null
Add-Label $boundaryGroup '灵敏度' 270 31 60 25 10 $false|Out-Null
$sensitivityBox=[Windows.Forms.ComboBox]@{Location=[Drawing.Point]::new(333,27);Size=[Drawing.Size]::new(126,30);DropDownStyle='DropDownList'}
$null=$sensitivityBox.Items.Add('高（更多切点）');$null=$sensitivityBox.Items.Add('标准');$null=$sensitivityBox.Items.Add('低（强切换）');$sensitivityBox.SelectedIndex=1;$boundaryGroup.Controls.Add($sensitivityBox)
$boundaryButton=Add-Button $boundaryGroup '检测边界并生成分镜' 490 23 220 40
$thumbOnlyButton=Add-Button $boundaryGroup '仅生成缩略图' 722 23 150 40
Add-Label $boundaryGroup '开始点只向前找，结束点只向后找；找不到镜头切换时保持原时间。' 885 22 265 45 8.5 $false|Out-Null

# Storyboard tab
Add-Label $storyTab '分镜缩略图（双击播放；Ctrl / Shift 可多选）' 15 13 520 28 11 $true|Out-Null
$imageList=[Windows.Forms.ImageList]::new();$imageList.ImageSize=[Drawing.Size]::new(240,135);$imageList.ColorDepth='Depth32Bit'
$storyView=[Windows.Forms.ListView]@{Location=[Drawing.Point]::new(15,44);Size=[Drawing.Size]::new(800,470);View='LargeIcon';MultiSelect=$true;HideSelection=$false;BackColor=[Drawing.Color]::White;LargeImageList=$imageList}
$storyTab.Controls.Add($storyView)
$playButton=Add-Button $storyTab '▶ 播放选中片段' 15 523 165 38
$addButton=Add-Button $storyTab '加入导出队列 →' 190 523 165 38
$addAllButton=Add-Button $storyTab '全部加入' 365 523 110 38

Add-Label $storyTab '导出队列（此处顺序就是合并顺序）' 835 13 340 28 11 $true|Out-Null
$queueList=[Windows.Forms.ListBox]@{Location=[Drawing.Point]::new(835,44);Size=[Drawing.Size]::new(340,350);SelectionMode='One';BackColor=[Drawing.Color]::White};$storyTab.Controls.Add($queueList)
$removeButton=Add-Button $storyTab '移除' 835 404 75 34
$upButton=Add-Button $storyTab '上移' 920 404 75 34
$downButton=Add-Button $storyTab '下移' 1005 404 75 34
$clearQueueButton=Add-Button $storyTab '清空' 1090 404 85 34
$exportSeparateButton=Add-Button $storyTab '分别导出 MP4' 835 457 340 45
$exportMergeButton=Add-Button $storyTab '按队列顺序合并为一个 MP4' 835 516 340 45
$exportSeparateButton.BackColor=[Drawing.Color]::FromArgb(37,99,235);$exportSeparateButton.ForeColor=[Drawing.Color]::White;$exportSeparateButton.FlatAppearance.BorderSize=0
$exportMergeButton.BackColor=[Drawing.Color]::FromArgb(15,118,110);$exportMergeButton.ForeColor=[Drawing.Color]::White;$exportMergeButton.FlatAppearance.BorderSize=0

# Shared output controls
Add-Label $form '输出文件夹' 24 731 90 25 10 $true|Out-Null
$outputBox=[Windows.Forms.TextBox]@{Location=[Drawing.Point]::new(116,727);Size=[Drawing.Size]::new(760,31);ReadOnly=$true;BackColor=[Drawing.Color]::White};$form.Controls.Add($outputBox)
$outputButton=Add-Button $form '选择…' 888 725 90 35
$openButton=Add-Button $form '打开文件夹' 988 725 110 35
Add-Label $form '模式' 24 778 45 25 10 $true|Out-Null
$modeBox=[Windows.Forms.ComboBox]@{Location=[Drawing.Point]::new(72,774);Size=[Drawing.Size]::new(330,30);DropDownStyle='DropDownList'}
$null=$modeBox.Items.Add('精准兼容 MP4（推荐，H.264/AAC）');$null=$modeBox.Items.Add('极速 MP4（码流复制，受关键帧限制）');$modeBox.SelectedIndex=0;$form.Controls.Add($modeBox)
Add-Label $form '文件前缀' 425 778 75 25 10 $false|Out-Null
$prefixBox=[Windows.Forms.TextBox]@{Location=[Drawing.Point]::new(503,774);Size=[Drawing.Size]::new(190,30);Text='片段'};$form.Controls.Add($prefixBox)
$overwriteBox=[Windows.Forms.CheckBox]@{Location=[Drawing.Point]::new(715,775);Size=[Drawing.Size]::new(145,28);Text='覆盖同名文件';Checked=$false};$form.Controls.Add($overwriteBox)
$cancelButton=Add-Button $form '取消当前任务' 1087 770 149 38;$cancelButton.Enabled=$false
$progress=[Windows.Forms.ProgressBar]@{Location=[Drawing.Point]::new(24,821);Size=[Drawing.Size]::new(840,22);Style='Continuous'};$form.Controls.Add($progress)
$status=Add-Label $form '准备就绪' 880 817 356 40 9 $false

function Set-Busy([bool]$Busy) {
    $script:Busy=$Busy;$cancelButton.Enabled=$Busy
    foreach($control in @($videoButton,$importButton,$chapterButton,$parseButton,$clearButton,$boundaryButton,$thumbOnlyButton,$outputButton,$modeBox,$exportSeparateButton,$exportMergeButton)){$control.Enabled=-not $Busy}
}

function Get-OriginalValue($Range,[string]$Name,[double]$Fallback) {
    if($Range.PSObject.Properties[$Name]){return [double]$Range.$Name};return $Fallback
}

function Refresh-Details([object[]]$Ranges) {
    $detailView.Items.Clear();$script:Ranges=@($Ranges)
    for($i=0;$i -lt $script:Ranges.Count;$i++){
        $r=$script:Ranges[$i];$originalStart=Get-OriginalValue $r 'OriginalStart' $r.Start;$originalEnd=Get-OriginalValue $r 'OriginalEnd' $r.End
        $extension='-{0:0.###}/+{1:0.###}s' -f ($originalStart-$r.Start),($r.End-$originalEnd)
        $item=[Windows.Forms.ListViewItem]::new(('{0:D3}'-f($i+1)))
        $null=$item.SubItems.Add((Format-TimeCode $r.Start));$null=$item.SubItems.Add((Format-TimeCode $r.End));$null=$item.SubItems.Add(('{0:0.###}s'-f$r.Duration));$null=$item.SubItems.Add($extension);$null=$item.SubItems.Add($r.Title);$null=$detailView.Items.Add($item)
    }
    $status.Text=if($script:Ranges.Count){"已识别 $($script:Ranges.Count) 个片段"}else{'没有识别到有效时间段'}
}

function Parse-Editor {
    $duration=if(Test-Path -LiteralPath $videoBox.Text -PathType Leaf){Get-VideoDuration $videoBox.Text}else{0}
    $parsed=ConvertFrom-TimeRangeText $timeBox.Text $duration;Refresh-Details $parsed.Ranges
    if($parsed.Errors.Count){$status.Text+="；$($parsed.Errors.Count) 行未识别"}
}

function Remove-ThumbnailDirectory {
    $imageList.Images.Clear()
    if($script:ThumbDir -and (Test-Path -LiteralPath $script:ThumbDir)){
        try{$tempRoot=[IO.Path]::GetFullPath([IO.Path]::GetTempPath());$resolved=[IO.Path]::GetFullPath($script:ThumbDir);if($resolved.StartsWith($tempRoot,[StringComparison]::OrdinalIgnoreCase)){[IO.Directory]::Delete($resolved,$true)}}catch{}
    }
    $script:ThumbDir=''
}

function New-PlaceholderImage([string]$Text) {
    $bitmap=[Drawing.Bitmap]::new(240,135);$graphics=[Drawing.Graphics]::FromImage($bitmap)
    $graphics.Clear([Drawing.Color]::FromArgb(31,41,55));$brush=[Drawing.SolidBrush]::new([Drawing.Color]::White);$font=[Drawing.Font]::new('Consolas',13,[Drawing.FontStyle]::Bold)
    $graphics.DrawString($Text,$font,$brush,12,55);$font.Dispose();$brush.Dispose();$graphics.Dispose();return $bitmap
}

function Build-Storyboard {
    if(-not(Test-Path -LiteralPath $videoBox.Text -PathType Leaf)){throw '请先选择视频。'}
    if(-not $script:Ranges.Count){Parse-Editor};if(-not $script:Ranges.Count){throw '没有可生成分镜的时间段。'}
    Set-Busy $true
    try{
        Remove-ThumbnailDirectory;$storyView.Items.Clear();$script:ExportOrder.Clear();Refresh-Queue
        $script:ThumbDir=Join-Path ([IO.Path]::GetTempPath()) ('QuickCutThumbs_'+[guid]::NewGuid().ToString('N'));$null=[IO.Directory]::CreateDirectory($script:ThumbDir)
        $progress.Value=0
        for($i=0;$i -lt $script:Ranges.Count;$i++){
            $r=$script:Ranges[$i];$status.Text="正在生成缩略图 $($i+1)/$($script:Ranges.Count)";[Windows.Forms.Application]::DoEvents()
            $thumbPath=Join-Path $script:ThumbDir (('{0:D5}.jpg'-f($i+1)));$sampleTime=$r.Start+[math]::Min(0.35,$r.Duration/3)
            $ok=New-ClipThumbnail $videoBox.Text $sampleTime $thumbPath
            if($ok){$bytes=[IO.File]::ReadAllBytes($thumbPath);$stream=[IO.MemoryStream]::new($bytes);$source=[Drawing.Image]::FromStream($stream);$bitmap=[Drawing.Bitmap]::new($source);$source.Dispose();$stream.Dispose()}else{$bitmap=New-PlaceholderImage (Format-TimeCode $r.Start)}
            $imageList.Images.Add($bitmap);$item=[Windows.Forms.ListViewItem]::new(("{0:D3}  {1}`n{2}"-f($i+1),(Format-TimeCode $r.Start),$r.Title),$i);$item.Tag=$i;$null=$storyView.Items.Add($item)
            $progress.Value=[math]::Min(100,[int](100*($i+1)/$script:Ranges.Count))
        }
        $tabs.SelectedTab=$storyTab;$status.Text="分镜已生成：$($script:Ranges.Count) 个片段。双击缩略图可播放。"
    }finally{Set-Busy $false}
}

function Optimize-SceneBoundaries {
    if(-not(Test-Path -LiteralPath $videoBox.Text -PathType Leaf)){throw '请先选择视频。'}
    if(-not $script:Ranges.Count){Parse-Editor};if(-not $script:Ranges.Count){throw '没有可优化的时间段。'}
    $script:VideoDuration=Get-VideoDuration $videoBox.Text;$max=[double]$extendBox.Value;$threshold=@(0.20,0.32,0.45)[$sensitivityBox.SelectedIndex]
    Set-Busy $true
    try{
        $optimized=[Collections.Generic.List[object]]::new();$progress.Value=0
        for($i=0;$i -lt $script:Ranges.Count;$i++){
            $r=$script:Ranges[$i];$originalStart=Get-OriginalValue $r 'OriginalStart' $r.Start;$originalEnd=Get-OriginalValue $r 'OriginalEnd' $r.End
            $status.Text="检测镜头边界 $($i+1)/$($script:Ranges.Count)：开始点";[Windows.Forms.Application]::DoEvents()
            $newStart=Find-SceneBoundary $videoBox.Text $originalStart $max Before $threshold $script:VideoDuration
            $progress.Value=[int](100*(2*$i+1)/(2*$script:Ranges.Count));$status.Text="检测镜头边界 $($i+1)/$($script:Ranges.Count)：结束点";[Windows.Forms.Application]::DoEvents()
            $newEnd=Find-SceneBoundary $videoBox.Text $originalEnd $max After $threshold $script:VideoDuration
            if($newEnd-le$newStart){$newStart=$originalStart;$newEnd=$originalEnd}
            $optimized.Add([pscustomobject]@{Start=[double]$newStart;End=[double]$newEnd;Duration=[double]($newEnd-$newStart);Title=$r.Title;SourceLine=$r.SourceLine;OriginalStart=[double]$originalStart;OriginalEnd=[double]$originalEnd})
            $progress.Value=[int](100*(2*$i+2)/(2*$script:Ranges.Count))
        }
        Refresh-Details @($optimized);$status.Text='镜头边界优化完成，正在生成分镜…';Build-Storyboard
    }finally{if($script:Busy){Set-Busy $false}}
}

function Refresh-Queue([int]$Selected=-1) {
    $queueList.Items.Clear()
    for($i=0;$i -lt $script:ExportOrder.Count;$i++){
        $index=$script:ExportOrder[$i];if($index-ge$script:Ranges.Count){continue};$r=$script:Ranges[$index]
        $null=$queueList.Items.Add(("{0:D2}. [{1:D3}] {2}  {3}"-f($i+1),($index+1),(Format-TimeCode $r.Start),$r.Title))
    }
    if($Selected-ge 0-and$Selected-lt$queueList.Items.Count){$queueList.SelectedIndex=$Selected}
}

function Add-SelectedToQueue {
    $indices=@($storyView.SelectedItems|ForEach-Object{[int]$_.Tag}|Sort-Object)
    foreach($index in $indices){if(-not$script:ExportOrder.Contains($index)){$script:ExportOrder.Add($index)}};Refresh-Queue
}

function Play-SelectedClip {
    if($storyView.SelectedItems.Count-ne 1){throw '请选择一个要播放的分镜。'};$index=[int]$storyView.SelectedItems[0].Tag;$r=$script:Ranges[$index]
    Start-ClipPlayback $videoBox.Text $r.Start $r.Duration ("片段 {0:D3} · {1}"-f($index+1),$r.Title)
}

function New-ClipFfmpegArguments($Range,[string]$Output,[bool]$Overwrite,[bool]$Fast) {
    $culture=[Globalization.CultureInfo]::InvariantCulture;$args=[Collections.Generic.List[string]]::new();$args.AddRange([string[]]@('-hide_banner','-loglevel','error',$(if($Overwrite){'-y'}else{'-n'}),'-ss',([string]::Format($culture,'{0:0.###}',$Range.Start)),'-i',$videoBox.Text,'-t',([string]::Format($culture,'{0:0.###}',$Range.Duration))))
    if($Fast){$args.AddRange([string[]]@('-map','0:v:0?','-map','0:a?','-map_metadata','0','-c','copy','-avoid_negative_ts','make_zero'))}
    else{$args.AddRange([string[]]@('-map','0:v:0?','-map','0:a?','-map_metadata','0','-c:v','libx264','-preset','veryfast','-crf','18','-c:a','aac','-b:a','192k','-movflags','+faststart'))}
    $args.Add($Output);return @($args)
}

function Remove-MergeTemp {
    if($script:MergeTempDir-and(Test-Path -LiteralPath $script:MergeTempDir)){
        try{$tempRoot=[IO.Path]::GetFullPath([IO.Path]::GetTempPath());$resolved=[IO.Path]::GetFullPath($script:MergeTempDir);if($resolved.StartsWith($tempRoot,[StringComparison]::OrdinalIgnoreCase)){[IO.Directory]::Delete($resolved,$true)}}catch{}
    };$script:MergeTempDir=''
}

function Complete-Export {
    $timer.Stop();if($script:CurrentProcess){$script:CurrentProcess.Dispose();$script:CurrentProcess=$null};Remove-MergeTemp;Set-Busy $false
    if($script:Cancelled){$status.Text="任务已取消；已完成 $($script:Completed) 项。"}
    elseif($script:Failed){$status.Text="导出结束：成功 $($script:Completed)，失败 $($script:Failed)。请查看 cut-errors.log。"}
    else{$status.Text="导出完成：$($script:Completed) 项。";[Media.SystemSounds]::Asterisk.Play();Show-Info "导出完成。`r`n输出目录：$($outputBox.Text)"}
}

function Start-NextJob {
    if($script:Cancelled-or$script:JobIndex-ge$script:Jobs.Count){Complete-Export;return}
    $job=$script:Jobs[$script:JobIndex]
    if($job.Kind-eq'concat'-and$script:Failed-gt 0){$script:Failed++;Complete-Export;return}
    $script:CurrentJob=$job;$status.Text="正在处理 $($script:JobIndex+1)/$($script:Jobs.Count)：$($job.Name)"
    $info=[Diagnostics.ProcessStartInfo]::new();$info.FileName=(Get-Command ffmpeg.exe).Source;$info.Arguments=ConvertTo-ProcessArguments $job.Arguments;$info.UseShellExecute=$false;$info.CreateNoWindow=$true;$info.RedirectStandardError=$true
    $script:CurrentProcess=[Diagnostics.Process]::new();$script:CurrentProcess.StartInfo=$info;$null=$script:CurrentProcess.Start()
}

$timer=[Windows.Forms.Timer]@{Interval=250}
$timer.Add_Tick({
    if($null-eq$script:CurrentProcess-or-not$script:CurrentProcess.HasExited){return}
    $exit=$script:CurrentProcess.ExitCode;$errorText=$script:CurrentProcess.StandardError.ReadToEnd();$job=$script:CurrentJob;$script:CurrentProcess.Dispose();$script:CurrentProcess=$null
    if($exit-eq 0){$script:Completed++;if($job.Kind-eq'clip'-and$job.FinalOutput){$script:Ranges[$job.RangeIndex]|Add-Member -NotePropertyName ExportPath -NotePropertyValue $job.Output -Force}}
    else{$script:Failed++;Add-Content -LiteralPath (Join-Path $outputBox.Text 'cut-errors.log') -Value "`r`n[$(Get-Date -Format s)] $($job.Name):`r`n$errorText" -Encoding UTF8}
    [pscustomobject]@{order=($script:JobIndex+1);file=$job.Name;start=$(if($job.Kind-eq'clip'){Format-TimeCode $job.Range.Start}else{''});end=$(if($job.Kind-eq'clip'){Format-TimeCode $job.Range.End}else{''});status=$(if($exit-eq0){'success'}else{'failed'})}|Export-Csv -LiteralPath $script:ManifestPath -Append -NoTypeInformation -Encoding UTF8
    $script:JobIndex++;$progress.Value=[math]::Min(100,[int](100*$script:JobIndex/$script:Jobs.Count));Start-NextJob
})

function Prepare-Export([bool]$Merge) {
    if(-not(Test-Path -LiteralPath $videoBox.Text -PathType Leaf)){throw '请先选择视频。'}
    if(-not$script:ExportOrder.Count){Add-SelectedToQueue};if(-not$script:ExportOrder.Count){throw '请先选择分镜并加入导出队列。'}
    if([string]::IsNullOrWhiteSpace($outputBox.Text)){throw '请选择输出文件夹。'};$null=New-Item -ItemType Directory -Path $outputBox.Text -Force
    $prefix=ConvertTo-SafeFileName $prefixBox.Text;$fast=($modeBox.SelectedIndex-eq 1);$stamp=Get-Date -Format 'yyyyMMdd_HHmmss';$jobs=[Collections.Generic.List[object]]::new()
    $script:ManifestPath=Join-Path $outputBox.Text ("cut-manifest_$stamp.csv");'order,file,start,end,status'|Set-Content -LiteralPath $script:ManifestPath -Encoding UTF8
    Remove-MergeTemp
    if($Merge){$script:MergeTempDir=Join-Path ([IO.Path]::GetTempPath()) ('QuickCutMerge_'+[guid]::NewGuid().ToString('N'));$null=[IO.Directory]::CreateDirectory($script:MergeTempDir)}
    $concatPaths=[Collections.Generic.List[string]]::new()
    for($i=0;$i -lt $script:ExportOrder.Count;$i++){
        $rangeIndex=$script:ExportOrder[$i];$r=$script:Ranges[$rangeIndex];$title=if($r.Title){'_'+(ConvertTo-SafeFileName $r.Title)}else{''}
        if($Merge){$output=Join-Path $script:MergeTempDir ("segment_{0:D5}.mp4"-f($i+1));$overwrite=$true;$final=$false}
        else{$output=Join-Path $outputBox.Text ("{0}_{1:D3}{2}.mp4"-f$prefix,($i+1),$title);$overwrite=$overwriteBox.Checked;$final=$true;if((Test-Path -LiteralPath $output)-and-not$overwrite){throw "文件已存在：$([IO.Path]::GetFileName($output))"}}
        $args=New-ClipFfmpegArguments $r $output $overwrite $fast;$jobs.Add([pscustomobject]@{Kind='clip';Name=[IO.Path]::GetFileName($output);Output=$output;FinalOutput=$final;Range=$r;RangeIndex=$rangeIndex;Arguments=$args});$concatPaths.Add($output)
    }
    if($Merge){
        $listPath=Join-Path $script:MergeTempDir 'concat.txt';$lines=@($concatPaths|ForEach-Object{"file '$(([IO.Path]::GetFullPath($_)-replace '\\','/').Replace("'","'\''"))'"});[IO.File]::WriteAllLines($listPath,$lines,[Text.UTF8Encoding]::new($false))
        $merged=Join-Path $outputBox.Text ("${prefix}_合并_$stamp.mp4");if((Test-Path -LiteralPath $merged)-and-not$overwriteBox.Checked){throw "文件已存在：$([IO.Path]::GetFileName($merged))"}
        $concatArgs=@('-hide_banner','-loglevel','error',$(if($overwriteBox.Checked){'-y'}else{'-n'}),'-f','concat','-safe','0','-i',$listPath,'-c','copy','-movflags','+faststart',$merged)
        $jobs.Add([pscustomobject]@{Kind='concat';Name=[IO.Path]::GetFileName($merged);Output=$merged;FinalOutput=$true;Range=$null;RangeIndex=-1;Arguments=$concatArgs})
    }
    $script:Jobs=@($jobs);$script:JobIndex=0;$script:Completed=0;$script:Failed=0;$script:Cancelled=$false;$progress.Value=0;Set-Busy $true;$timer.Start();Start-NextJob
}

# Events
$videoButton.Add_Click({$dialog=[Windows.Forms.OpenFileDialog]@{Title='选择视频';Filter='视频文件|*.mp4;*.mkv;*.mov;*.avi;*.webm;*.m4v;*.ts;*.mts;*.flv;*.wmv|所有文件|*.*'};if($dialog.ShowDialog()-eq'OK'){$videoBox.Text=$dialog.FileName;$outputBox.Text=Join-Path ([IO.Path]::GetDirectoryName($dialog.FileName)) (([IO.Path]::GetFileNameWithoutExtension($dialog.FileName))+'_clips');$script:VideoDuration=Get-VideoDuration $dialog.FileName;Remove-ThumbnailDirectory;$storyView.Items.Clear()}})
$importButton.Add_Click({$dialog=[Windows.Forms.OpenFileDialog]@{Title='导入时间表';Filter='支持的时间表|*.txt;*.srt;*.csv;*.tsv;*.xlsx|所有文件|*.*'};if($dialog.ShowDialog()-eq'OK'){try{$ranges=@(Import-TimeRangeFile $dialog.FileName);$timeBox.Text=($ranges|ForEach-Object{"$(Format-TimeCode $_.Start) --> $(Format-TimeCode $_.End) $($_.Title)"})-join"`r`n";Refresh-Details $ranges}catch{Show-Warning "导入失败：$($_.Exception.Message)"}}})
$chapterButton.Add_Click({try{if(-not(Test-Path -LiteralPath $videoBox.Text)){throw '请先选择带章节的视频。'};$json=&(Get-Command ffprobe.exe).Source -v error -print_format json -show_chapters -- $videoBox.Text 2>$null;$data=$json|ConvertFrom-Json;$ranges=@($data.chapters|ForEach-Object{$title=if($_.PSObject.Properties['tags']-and$_.tags.PSObject.Properties['title']){[string]$_.tags.title}else{'视频章节'};New-TimeRange ([double]$_.start_time) ([double]$_.end_time) $title});if(-not$ranges.Count){throw '视频没有内嵌章节。'};$timeBox.Text=($ranges|ForEach-Object{"$(Format-TimeCode $_.Start) --> $(Format-TimeCode $_.End) $($_.Title)"})-join"`r`n";Refresh-Details $ranges}catch{Show-Warning $_.Exception.Message}})
$parseButton.Add_Click({try{Parse-Editor}catch{Show-Warning $_.Exception.Message}});$clearButton.Add_Click({$timeBox.Clear();Refresh-Details @();$storyView.Items.Clear();$script:ExportOrder.Clear();Refresh-Queue})
$boundaryButton.Add_Click({try{Optimize-SceneBoundaries}catch{Show-Warning $_.Exception.Message;Set-Busy $false}});$thumbOnlyButton.Add_Click({try{Build-Storyboard}catch{Show-Warning $_.Exception.Message;Set-Busy $false}})
$storyView.Add_DoubleClick({try{Play-SelectedClip}catch{Show-Warning $_.Exception.Message}});$playButton.Add_Click({try{Play-SelectedClip}catch{Show-Warning $_.Exception.Message}});$addButton.Add_Click({Add-SelectedToQueue});$addAllButton.Add_Click({for($i=0;$i-lt$script:Ranges.Count;$i++){if(-not$script:ExportOrder.Contains($i)){$script:ExportOrder.Add($i)}};Refresh-Queue})
$removeButton.Add_Click({$i=$queueList.SelectedIndex;if($i-ge0){$script:ExportOrder.RemoveAt($i);Refresh-Queue ([math]::Min($i,$script:ExportOrder.Count-1))}})
$upButton.Add_Click({$i=$queueList.SelectedIndex;if($i-gt0){$value=$script:ExportOrder[$i];$script:ExportOrder.RemoveAt($i);$script:ExportOrder.Insert($i-1,$value);Refresh-Queue ($i-1)}})
$downButton.Add_Click({$i=$queueList.SelectedIndex;if($i-ge0-and$i-lt$script:ExportOrder.Count-1){$value=$script:ExportOrder[$i];$script:ExportOrder.RemoveAt($i);$script:ExportOrder.Insert($i+1,$value);Refresh-Queue ($i+1)}});$clearQueueButton.Add_Click({$script:ExportOrder.Clear();Refresh-Queue})
$exportSeparateButton.Add_Click({try{Prepare-Export $false}catch{Remove-MergeTemp;Show-Warning $_.Exception.Message}});$exportMergeButton.Add_Click({try{Prepare-Export $true}catch{Remove-MergeTemp;Show-Warning $_.Exception.Message}})
$outputButton.Add_Click({$dialog=[Windows.Forms.FolderBrowserDialog]@{Description='选择输出文件夹'};if($dialog.ShowDialog()-eq'OK'){$outputBox.Text=$dialog.SelectedPath}});$openButton.Add_Click({if(Test-Path -LiteralPath $outputBox.Text){Start-Process explorer.exe -ArgumentList $outputBox.Text}})
$cancelButton.Add_Click({$script:Cancelled=$true;if($script:CurrentProcess-and-not$script:CurrentProcess.HasExited){try{$script:CurrentProcess.Kill()}catch{}}})
$form.Add_FormClosing({if($script:CurrentProcess-and-not$script:CurrentProcess.HasExited){try{$script:CurrentProcess.Kill()}catch{}};Remove-ThumbnailDirectory;Remove-MergeTemp})

if($VideoPath-and(Test-Path -LiteralPath $VideoPath)){$videoBox.Text=(Resolve-Path $VideoPath).Path;$outputBox.Text=Join-Path ([IO.Path]::GetDirectoryName($videoBox.Text)) (([IO.Path]::GetFileNameWithoutExtension($videoBox.Text))+'_clips')}
if($env:VIDEO_SPLITTER_SMOKE_TEST-eq'1'){$form.Add_Shown({$form.Close()})}
[void]$form.ShowDialog()
