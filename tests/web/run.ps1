# Builds and runs the hidden-window web compatibility check. Below-normal priority, no focus taken.
$ErrorActionPreference = 'Stop'
$root = Split-Path (Split-Path $PSScriptRoot)
$fx = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$out = Join-Path $env:TEMP 'slendy-compat'
New-Item -ItemType Directory -Force $out | Out-Null
Copy-Item "$root\bin\Microsoft.Web.WebView2.Core.dll", "$root\bin\WebView2Loader.dll" $out -Force
& "$fx\csc.exe" /nologo /platform:x64 /out:"$out\compat.exe" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:"$out\Microsoft.Web.WebView2.Core.dll" "$PSScriptRoot\Compat.cs" "$root\windows\Connections.cs"
if ($LASTEXITCODE) { exit $LASTEXITCODE }
$p = Start-Process "$out\compat.exe" -ArgumentList "`"$PSScriptRoot\extension`"" -NoNewWindow -PassThru -RedirectStandardOutput "$out\result.txt"
$p.PriorityClass = 'BelowNormal'
$p.WaitForExit()
Get-Content "$out\result.txt"
exit $p.ExitCode
