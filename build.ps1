param(
  [Parameter(Mandatory=$true)][string]$Game,
  [Parameter(Mandatory=$true)][string]$Loader,
  [string]$Compiler = 'csc.exe',
  [string]$Destination = (Join-Path $PSScriptRoot 'dist')
)
$ErrorActionPreference = 'Stop'
$managed = Join-Path $Game 'Fire Up the Stadium_Data\Managed'
$core = Join-Path $Loader 'BepInEx\core'
$refs = @('mscorlib','System','System.Core','System.IO.Compression','netstandard','FireUpTheStadium','com.rlabrecque.steamworks.net','Newtonsoft.Json','Unity.InputSystem','UnityEngine','UnityEngine.CoreModule','UnityEngine.IMGUIModule','UnityEngine.InputLegacyModule','UnityEngine.PhysicsModule','UnityEngine.TextRenderingModule','UnityEngine.ImageConversionModule','UnityEngine.ScreenCaptureModule','Unity.TextMeshPro','UnityEngine.TextCoreFontEngineModule','UnityEngine.TextCoreTextEngineModule','UnityEngine.UI','UnityEngine.UIModule','UnityEngine.JSONSerializeModule') | ForEach-Object { "/r:$managed\$_.dll" }
$refs += "/r:$core\Mono.Cecil.dll","/r:$core\0Harmony.dll","/r:$core\BepInEx.dll"
$src = @(Get-ChildItem (Join-Path $PSScriptRoot 'src\*.cs') | Select-Object -ExpandProperty FullName)
New-Item -ItemType Directory -Force $Destination | Out-Null
& $Compiler /noconfig /nostdlib+ /nologo /target:library /langversion:latest /optimize+ /deterministic+ /utf8output /codepage:65001 "/out:$Destination\StadiumDuo.dll" @refs @src
if ($LASTEXITCODE) { throw 'Compilation failed' }
