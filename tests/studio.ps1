# Run from the repository after building. Needs WebView2, network and the left QA display.
param([string]$OutputFolder=$env:TEMP)
$ErrorActionPreference='Stop'
$OutputFolder=(Resolve-Path $OutputFolder).Path
Set-Location (Join-Path $PSScriptRoot '..')
if(Test-Path bin/Probe.exe){throw 'Test runner already present'}
$fx="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$sources=(Get-ChildItem windows/*.cs).FullName
& "$fx/csc.exe" /utf8output /nologo /target:exe /main:Probe /platform:x64 /optimize+ /codepage:65001 /win32manifest:windows/app.manifest /out:bin/Probe.exe /r:"$fx/WPF/PresentationCore.dll" /r:"$fx/WPF/PresentationFramework.dll" /r:"$fx/WPF/WindowsBase.dll" /r:"$fx/WPF/UIAutomationTypes.dll" /r:System.Xaml.dll /r:System.Web.Extensions.dll /r:System.Core.dll /r:System.Windows.Forms.dll /r:bin/Microsoft.Web.WebView2.Core.dll /r:bin/Microsoft.Web.WebView2.Wpf.dll /resource:windows/style.xaml,style.xaml $sources tests\StudioProbe.cs
if($LASTEXITCODE){throw 'probe compile'}
try {
    $env:QA_FOLDER = $OutputFolder
    $env:SLENDY_TEST_ORIGIN = '-1880,-195'
    $env:STUDIO_STAGE = '9'
    $env:QA_REOPEN = ''
    & ./bin/Probe.exe | Tee-Object -Variable report
    if($LASTEXITCODE){throw 'Studio window test failed'}
    if($report[-1] -notmatch '^OK (QAStudio[a-f0-9]{8})$'){throw 'Missing profile id'}
    $env:QA_REOPEN = $Matches[1]
    $env:STUDIO_STAGE = '99'
    & ./bin/Probe.exe
    if($LASTEXITCODE){throw 'Studio restart test failed'}
} finally {
    Remove-Item -LiteralPath bin/Probe.exe
}
