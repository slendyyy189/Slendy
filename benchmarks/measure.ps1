param([int]$Runs=5,[int[]]$Sizes=@(1,5,10,20,50),[string]$Out="$PSScriptRoot/results.csv")
$ErrorActionPreference="Stop"
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
$exe=Join-Path $PSScriptRoot "../bin/Slendy.exe"
$profile="Bench"+[guid]::NewGuid().ToString("N").Substring(0,12)
function Get-AddressField {
 $win.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::Edit))
}
function Get-NamedControl($text){
 $name=[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty,$text)
 $button=[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::Button)
 $win.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.AndCondition]::new($name,$button))
}
function Start-Browser {
 $sw=[Diagnostics.Stopwatch]::StartNew()
 $script:proc=Start-Process $exe -ArgumentList "--profile=$profile" -WindowStyle Normal -PassThru
 do{Start-Sleep -Milliseconds 10;$proc.Refresh();if($proc.HasExited -or $sw.Elapsed.TotalSeconds -gt 15){throw 'Launch failed'}}until($proc.MainWindowHandle -ne 0)
 $script:windowMs=$sw.ElapsedMilliseconds
 $script:win=[Windows.Automation.AutomationElement]::FromHandle($proc.MainWindowHandle)
 do{$field=Get-AddressField;if($sw.Elapsed.TotalSeconds -gt 20){throw 'Missing address'}}until($field)
 $script:ready=$sw.ElapsedMilliseconds
}
function Stop-Browser {
 if(!$proc.HasExited){[void]$proc.CloseMainWindow();if(!$proc.WaitForExit(6000)){throw "Close failed"}}
}
function Save-Sample($run,$number){
 $procs=Get-CimInstance Win32_Process -Filter "Name='msedgewebview2.exe'"
 $ids=@($proc.Id)
 do{$more=@($procs|Where-Object {$_.ParentProcessId -in $ids -and $_.ProcessId -notin $ids}|ForEach-Object ProcessId);$ids+=$more}while($more.Count)
 $group=Get-Process -Id $ids -ErrorAction SilentlyContinue
 $initial=($group|Measure-Object -Property CPU -Sum).Sum
 $watch=[Diagnostics.Stopwatch]::StartNew();Start-Sleep -Seconds 3
 foreach($p in $group){$p.Refresh()}
 $cpu=(($group|Measure-Object -Property CPU -Sum).Sum-$initial)/$watch.Elapsed.TotalSeconds/[Environment]::ProcessorCount*100
 $record=[pscustomobject]@{Run=$run;Sites=$number;WindowMs=$windowMs;AddressMs=$ready;Processes=$group.Count;PrivateMiB=[math]::Round(($group|Measure-Object -Property PrivateMemorySize64 -Sum).Sum/1MB,1);WorkingMiB=[math]::Round(($group|Measure-Object -Property WorkingSet64 -Sum).Sum/1MB,1);IdleCPU=[math]::Round($cpu,3)}
 $record|Export-Csv $Out -NoTypeInformation -Append
 $record|ConvertTo-Json -Compress
}
if(Test-Path $Out){throw 'Choose a new -Out path'}
for($i=1;$i -le $Runs;$i++){Start-Browser;Start-Sleep -Milliseconds 1200;Save-Sample $i 0;Stop-Browser}
if($Sizes.Count -eq 0){return}
if((Invoke-WebRequest -UseBasicParsing http://127.0.0.1:39871/1).Content -notmatch 'Slendy test'){throw 'Start fixture first'}
Start-Browser
try{
$count=0
foreach($n in $Sizes){
 for($j=$count+1;$j -le $n;$j++){
 if($j -gt 1){
 $add=Get-NamedControl 'Новая вкладка · Ctrl+T'
 if(!$add){throw 'Expected Russian UI'}
 $add.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke();Start-Sleep -Milliseconds 200
 }
 $url="http://127.0.0.1:39871/$j"
 (Get-AddressField).GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($url)
 (Get-NamedControl 'Перейти').GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
 $w=[Diagnostics.Stopwatch]::StartNew()
 do{Start-Sleep -Milliseconds 200;if($w.Elapsed.TotalSeconds -gt 12){throw "Timeout tab $j"}}until(Get-NamedControl ("Slendy test $j"+[char]10+$url))
 }
 Start-Sleep -Seconds 2;Save-Sample 1 $n;$count=$n
}
}finally{Stop-Browser}
