param(
    [Parameter(Mandatory=$true)][string]$Game,
    [Parameter(Mandatory=$true)][string]$BepInExZip,
    [Parameter(Mandatory=$true)][string]$DoorstopSource,
    [string]$Compiler='csc.exe',
    [string]$Destination=(Join-Path $PSScriptRoot 'dist')
)
$ErrorActionPreference='Stop'
if((Get-FileHash -LiteralPath $BepInExZip).Hash -ne '6C57A714A892EFB4E9E1FEF63D608A3391F30EC984031C465404E4EE381A0755'){throw 'BepInEx archive checksum mismatch'}
$stage=Join-Path $Destination 'obj'
New-Item -ItemType Directory -Force -Path $stage | Out-Null
Expand-Archive -LiteralPath $BepInExZip -DestinationPath $stage -Force
& "$PSScriptRoot\build.ps1" -Game $Game -Loader $stage -Compiler $Compiler -Destination $Destination
$credits=Get-ChildItem "$PSScriptRoot\third-party\*.txt" | Sort-Object Name | ForEach-Object {
    "`n==== $($_.Name) ====`n"
    Get-Content -Raw -LiteralPath $_.FullName -Encoding UTF8
}
$credits | Set-Content -Encoding UTF8 "$stage\LICENSES.txt"
$exe=Join-Path $Destination 'StadiumDuo-0.2.1-Setup.exe'
& $Compiler /target:winexe /nologo /langversion:latest /optimize+ /deterministic+ /codepage:65001 /utf8output /platform:anycpu /reference:System.dll /reference:System.Drawing.dll /reference:System.Core.dll /reference:System.IO.Compression.dll /reference:System.Windows.Forms.dll "/resource:$BepInExZip,BepInEx.zip" "/resource:$Destination\StadiumDuo.dll,StadiumDuo.dll" "/resource:$DoorstopSource,DoorstopSource" "/resource:$stage\LICENSES.txt,Notices" "/out:$exe" "$PSScriptRoot\installer\Setup.cs"
if ($LASTEXITCODE) {throw 'Installer compilation failed'}
Get-FileHash -LiteralPath $exe
