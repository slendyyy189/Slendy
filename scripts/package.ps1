param([string]$Compiler="ISCC.exe")
$ErrorActionPreference="Stop"
Set-Location "$PSScriptRoot/.."
$root=(Get-Location).Path
$deps=(cargo metadata --format-version 1 --locked --filter-platform x86_64-pc-windows-gnu|ConvertFrom-Json).packages
if($LASTEXITCODE){throw 'Cargo metadata'}
$text=New-Object Text.StringBuilder
[void]$text.Append([IO.File]::ReadAllText("$root/THIRD_PARTY_LICENSES.md"))
foreach($dep in $deps|Where-Object source){
 [void]$text.Append("`r`n`r`n## $($dep.name) $($dep.version) · $($dep.license)`r`n$($dep.repository)`r`n")
 foreach($file in Get-ChildItem (Split-Path $dep.manifest_path) -File|Where-Object Name -Match '^(license|copying|notice)'){
  [void]$text.Append("`r`n"+[IO.File]::ReadAllText($file.FullName))
 }
}
[IO.File]::WriteAllText("$root/bin/THIRD_PARTY.txt",$text.ToString())
& $Compiler /Q "installer/Slendy.iss"
if($LASTEXITCODE){throw 'Inno Setup'}
Compress-Archive -Path bin/* -DestinationPath ../Slendy-Portable.zip -Force
$base=(Resolve-Path "$root/..").Path
$items="bin/Slendy.exe","bin/SlendyCore.dll","../Slendy-Setup.exe","../Slendy-Portable.zip"
$items|ForEach-Object {$hash=Get-FileHash $_;$hash.Hash+"  "+$hash.Path.Substring($base.Length+1).Replace('\','/')}|Set-Content ../SHA256SUMS.txt -Encoding ascii