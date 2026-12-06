$ErrorActionPreference='Stop'
$compiler="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$metadata=Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\UnionMetadata\10.0.26100.0\Windows.winmd'
if (!(Test-Path -LiteralPath $metadata)){throw 'Install the Windows 10/11 SDK 10.0.26100.0 first.'}
$assets=Get-ChildItem -LiteralPath "$PSScriptRoot\image" -Filter 'food_*.png' | Sort-Object Name | ForEach-Object {"/resource:$($_.FullName),$($_.Name)"}
$files=(Get-ChildItem -LiteralPath "$PSScriptRoot\src" -Filter '*.cs' | Sort-Object Name).FullName
$bin=New-Item -Force -ItemType Directory -Path "$PSScriptRoot\bin"
$exe=Join-Path $bin.FullName '燕云十六声采集助手-食物选择版.exe'
& $compiler /nologo /optimize+ /codepage:65001 /platform:x64 /target:winexe "/out:$exe" "/reference:$metadata" /reference:System.Runtime.dll /reference:System.Runtime.WindowsRuntime.dll /reference:System.Runtime.InteropServices.WindowsRuntime.dll /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Web.Extensions.dll $assets $files
exit $LASTEXITCODE
