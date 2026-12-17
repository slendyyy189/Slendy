param($Exe,$Label,$Output='studio-runs.csv')
$ErrorActionPreference='Stop'
function Sample($root){
  $processes=Get-CimInstance Win32_Process -Property ProcessId,ParentProcessId
  $ids=@($root)
  for($j=0;$j -lt $ids.Count;$j++){ $parent=$ids[$j];$ids+=@($processes.Where({$_.ParentProcessId -eq $parent -and $_.ProcessId -notin $ids}).ProcessId | Where-Object {$_}) }
  $tree=@(Get-Process -Id $ids -ErrorAction SilentlyContinue)
  [pscustomobject]@{Memory=($tree|Measure-Object -Property PrivateMemorySize64 -Sum).Sum/1MB; CPU=($tree|Measure-Object -Property CPU -Sum).Sum; Count=$tree.Count}
}
$url=[uri]::new((Resolve-Path benchmarks/studio-page.html).Path).AbsoluteUri
for($i=0;$i -lt 3;$i++) {
  $name='QALayout'+[Guid]::NewGuid().ToString('N').Substring(0,12)
  $dir=Join-Path $env:LOCALAPPDATA "Slendy/Profiles/$name"
  [IO.Directory]::CreateDirectory($dir) | Out-Null
  [IO.File]::WriteAllText("$dir/session.json",'{"bounds":"-1880,-195,1280,860,0","wallpaper":"mountain","side":1}')
  $env:SLENDY_TEST_ORIGIN='-1880,-195'
  $p=Start-Process -FilePath $Exe -ArgumentList @("--profile=$name",$url) -WindowStyle Hidden -PassThru
  try {
    Start-Sleep 5
    $first=Sample $p.Id
    $watch=[Diagnostics.Stopwatch]::StartNew()
    Start-Sleep 8
    $last=Sample $p.Id
    $p.Refresh()
    if (!$p.MainWindowHandle){throw 'QA window unavailable'}
    [pscustomobject]@{Label=$Label;Run=$i+1;Processes=$last.Count;PrivateMiB=[Math]::Round($last.Memory,1);CPUPercent=[Math]::Round(100*($last.CPU-$first.CPU)/$watch.Elapsed.TotalSeconds/[Environment]::ProcessorCount,3)} | Export-Csv -Append $Output
  } finally { if(!$p.HasExited){[void]$p.CloseMainWindow();if(!$p.WaitForExit(5000)){throw 'QA closing'}} }
}
