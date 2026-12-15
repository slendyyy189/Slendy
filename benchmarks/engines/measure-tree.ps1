param([string]$Exe,[string]$Arguments='',[string]$Label,[int]$Wait=10,[int]$Runs=3,[string]$Csv="$PSScriptRoot\bench\raw.csv",[string]$Profile='')
$ErrorActionPreference='Continue'
if(!('Pop' -as [type])){Add-Type 'using System;using System.Collections.Generic;using System.Runtime.InteropServices;public static class Pop{[DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr a,int x,int y,int c,int d,int f);public static void Put(IntPtr h,int x,int y,int c,int d){SetWindowPos(h,(IntPtr)1,x,y,c,d,0x10);}delegate bool F(IntPtr h,IntPtr l);[DllImport("user32.dll")] static extern bool EnumWindows(F f,IntPtr l);[DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint p);[DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);public static IntPtr[] Of(int pid){var r=new List<IntPtr>();EnumWindows((h,l)=>{uint p;GetWindowThreadProcessId(h,out p);if(p==pid&&IsWindowVisible(h))r.Add(h);return true;},IntPtr.Zero);return r.ToArray();}}'}
function Get-Tree($root){ $all=Get-CimInstance Win32_Process -Property ProcessId,ParentProcessId,Name; $ids=@($root); $i=0; while($i -lt $ids.Count){ $p=$ids[$i]; $all|?{$_.ParentProcessId -eq $p -and $ids -notcontains $_.ProcessId}|%{$ids+=$_.ProcessId}; $i++ }; $ids }
function Get-Mem($ids){ $perf=@{}; Get-CimInstance Win32_PerfRawData_PerfProc_Process -Property IDProcess,WorkingSetPrivate | %{$perf[[int]$_.IDProcess]=$_.WorkingSetPrivate}
  $r=[ordered]@{pws=0;priv=0;ws=0;cpu=0.0;n=0}; foreach($id in $ids){$p=Get-Process -Id $id -EA SilentlyContinue; if(!$p){continue}; $r.n++; $r.priv+=$p.PrivateMemorySize64; $r.ws+=$p.WorkingSet64; $r.pws+=[double]$perf[[int]$id]; try{$r.cpu+=$p.TotalProcessorTime.TotalMilliseconds}catch{}}; $r }
if(!(Test-Path $Csv)){'label,run,start_ms,procs,pws_mb,priv_mb,ws_mb,idle_cpu_pct,cpu_ms_total,when'|Set-Content $Csv}
Add-Type -AssemblyName System.Windows.Forms; $vleft=[System.Windows.Forms.SystemInformation]::VirtualScreen.Left
for($k=1;$k -le $Runs;$k++){
  $a=$Arguments.Replace('{run}',"$k")
  $sw=[Diagnostics.Stopwatch]::StartNew(); $p=if($a){Start-Process $Exe -ArgumentList $a -PassThru}else{Start-Process $Exe -PassThru}
  $h=$null; while($sw.ElapsedMilliseconds -lt 20000 -and !$h){ $p.Refresh(); $h=if($p.MainWindowHandle -ne 0){$p.MainWindowHandle}else{$null}; if(!$h){Start-Sleep -Milliseconds 10} }
  $start=$sw.ElapsedMilliseconds; if($h){[Pop]::Put($h,$vleft+20,-215,1280,860)}
  Start-Sleep $Wait; $ids=Get-Tree $p.Id; $m1=Get-Mem $ids; Start-Sleep 10; $ids=Get-Tree $p.Id; $m2=Get-Mem $ids
  $idle=[math]::Round(($m2.cpu-$m1.cpu)/10000/[Environment]::ProcessorCount*100,3)
  $row="$Label,$k,$start,$($m2.n),$([math]::Round($m2.pws/1MB,1)),$([math]::Round($m2.priv/1MB,1)),$([math]::Round($m2.ws/1MB,1)),$idle,$([math]::Round($m2.cpu)),$(Get-Date -f s)"; $row; Add-Content $Csv $row
  foreach($id in ($ids|sort -Descending)){ Stop-Process -Id $id -Force -EA SilentlyContinue }; Start-Sleep 2
  if($Profile -like 'QAbench*'){ $f="$env:LOCALAPPDATA\Slendy\Profiles\$Profile$k"; if(Test-Path $f){Remove-Item $f -Recurse -Force} }
}