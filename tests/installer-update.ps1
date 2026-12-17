param([Parameter(Mandatory=$true)][string]$Compiler)
$ErrorActionPreference='Stop'
# Exercise the real backup and restart code without installing Slendy or touching real profiles.
$script=Get-Content (Join-Path $PSScriptRoot '..\installer\Slendy.iss') -Raw -Encoding UTF8
$fixture=Join-Path ([IO.Path]::GetTempPath()) ("Slendy-QA-"+[guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($fixture)|Out-Null
Push-Location $fixture
try {
 $start=($script -split '\r?\n' |Where-Object {$_ -like 'Filename:*--profile=*'})
 $code=$script.Substring($script.IndexOf('[Code]')).Replace('{localappdata}','{src}')
 @"
[Setup]
AppName=Slendy QA
AppVersion=0.6.3
DefaultDirName={src}\sandbox
UsePreviousAppDir=no
PrivilegesRequired=lowest
Uninstallable=no
CreateUninstallRegKey=no
DisableProgramGroupPage=yes
CloseApplications=no
OutputDir=.
OutputBaseFilename=VerifyUpdate
[CustomMessages]
CloseMain=Profile open
BackupFailed=Backup failed
[Files]
Source: "Slendy.exe"; DestDir: "{app}"; Flags: ignoreversion
[Run]
$start
$code
"@ | Set-Content qa.iss -Encoding ascii
 'using System; using System.IO; class Stub {static void Main(string[] args){File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"restart.txt"),String.Join(" ",args));}}' | Set-Content stub.cs -Encoding ascii
 foreach($name in 'Main','QAUpdate'){
  $dir=Join-Path $fixture "Slendy\Profiles\$name"
  [IO.Directory]::CreateDirectory($dir)|Out-Null
  [IO.File]::WriteAllText("$dir\test.txt",$name)
 }
 & "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /out:Slendy.exe stub.cs
 if($LASTEXITCODE){throw 'stub compile'}
 & $Compiler /Q qa.iss
 if($LASTEXITCODE){throw 'fixture compile'}
 $p=Start-Process -FilePath "$fixture\VerifyUpdate.exe" -ArgumentList '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /NOCLOSEAPPLICATIONS /NORESTARTAPPLICATIONS /SLENDYUPDATE=QAUpdate /LOG="qa.log"' -PassThru -WindowStyle Hidden -Wait
 if($p.ExitCode){Get-Content qa.log -Tail 10;throw 'setup failed'}
 if((Get-Content sandbox/restart.txt) -ne '--profile=QAUpdate'){throw 'restart failed'}
 foreach($name in 'Main','QAUpdate'){
  if((Get-Content "Slendy\Backups\$name-before-*\test.txt") -ne $name){throw 'backup failed'}
 }
 'Update backup and restart OK'
} finally {Pop-Location}
