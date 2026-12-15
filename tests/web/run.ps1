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
$code = $p.ExitCode
# The GIF wallpaper player, also without a window.
& "$fx\csc.exe" /nologo /platform:x64 /out:"$out\gif.exe" /r:"$fx\WPF\PresentationCore.dll" /r:"$fx\WPF\WindowsBase.dll" /r:System.Xaml.dll "$PSScriptRoot\Gif.cs" "$root\windows\Animated.cs"
$g = Start-Process "$out\gif.exe" -NoNewWindow -PassThru -RedirectStandardOutput "$out\gif.txt"
$g.PriorityClass = 'BelowNormal'
$g.WaitForExit()
Get-Content "$out\gif.txt"
exit ($code + $g.ExitCode)
