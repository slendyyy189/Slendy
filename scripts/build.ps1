# Windows PowerShell 5.1 or 7. Set CARGO_TARGET_DIR to a short folder when the project path is long.
$ErrorActionPreference='Stop'
Set-Location "$PSScriptRoot/.."
$work="$PWD/../../work"
$sdk="$work/sdk"
if(!(Test-Path "$sdk/lib/net462")){
 New-Item -ItemType Directory -Force $work|Out-Null
 Invoke-WebRequest "https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/1.0.4370.26/microsoft.web.webview2.1.0.4370.26.nupkg" -OutFile "$work/sdk.zip" -UseBasicParsing
 if((Get-FileHash "$work/sdk.zip").Hash -ne '1C0DACAC84B70109B3FD42F90C53A0BA942ABC3A87590D7A4E0CCD86E4A06CF4'){throw 'SDK digest'}
 Expand-Archive "$work/sdk.zip" $sdk
}
if(!$env:CARGO_TARGET_DIR){$env:CARGO_TARGET_DIR=[IO.Path]::GetFullPath("$work/target")}
# Cargo reports progress on stderr, which Windows PowerShell would take for an error.
$ErrorActionPreference='Continue'
# Local folders must not end up in the published library: panic messages keep the source paths.
$cargoHome=if($env:CARGO_HOME){$env:CARGO_HOME}else{"$env:USERPROFILE\.cargo"}
$env:RUSTFLAGS="--remap-path-prefix=$env:USERPROFILE=~ --remap-path-prefix=$cargoHome=cargo --remap-path-prefix=$((Get-Location).Path)=slendy"
cargo build --locked --release
if($LASTEXITCODE){throw 'Rust build failed'}
$ErrorActionPreference='Stop'
New-Item -ItemType Directory -Force bin |Out-Null
Copy-Item "$env:CARGO_TARGET_DIR/release/slendy.dll" bin/SlendyCore.dll
Copy-Item "$sdk/lib/net462/Microsoft.Web.WebView2.Core.dll","$sdk/lib/net462/Microsoft.Web.WebView2.Wpf.dll","$sdk/runtimes/win-x64/native/WebView2Loader.dll","$sdk/LICENSE.txt","$sdk/NOTICE.txt" bin
Copy-Item assets bin -Recurse -Force
$fx="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$sources=Get-ChildItem windows -Filter *.cs|Sort-Object Name|ForEach-Object {"windows\$($_.Name)"}
& "$fx/csc.exe" /utf8output /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /win32icon:assets/Slendy.ico /win32manifest:windows/app.manifest /out:bin/Slendy.exe /r:"$fx/WPF/PresentationCore.dll" /r:"$fx/WPF/PresentationFramework.dll" /r:"$fx/WPF/WindowsBase.dll" /r:"$fx/WPF/UIAutomationTypes.dll" /r:System.Xaml.dll /r:System.Web.Extensions.dll /r:System.Core.dll /r:System.Windows.Forms.dll /r:bin/Microsoft.Web.WebView2.Core.dll /r:bin/Microsoft.Web.WebView2.Wpf.dll /resource:windows/style.xaml,style.xaml $sources
if($LASTEXITCODE){throw 'WPF build failed'}