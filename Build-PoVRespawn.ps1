<#
.SYNOPSIS
Baut das Plugin "PoV Respawn" nach Tools\PoVRespawn\dist\Senfdeckel-PoVRespawn\ und prueft es auf Wunsch offline.

.DESCRIPTION
- Kompiliert mit dem in Windows enthaltenen csc.exe (.NET Framework 4, C# 5), wie die anderen eigenen Plugins.
- Referenzen: BepInEx.dll und 0Harmony.dll aus dem BepInExPack in downloads\ (Version laut Tools\mods.json),
  Valheim- und Unity-Dateien aus server\valheim_server_Data\Managed, Jotunn.dll aus server\BepInEx\plugins.
  MoreDungeonResets und OreMines werden nicht referenziert; das Plugin spricht beide zur Laufzeit per Reflection an.
- -Test: baut test\RespawnTest.cs nach test\bin\PoVRespawnTest.exe und prueft die Regeln sowie die Patch-Ziele
  (Mono.Cecil) in MoreDungeonResets, OreMines und Valheim. Volle Ausgabe in test\bin\test-last.txt.
- Ergebnis: dist\Senfdeckel-PoVRespawn\PoVRespawn.dll und dist\Senfdeckel-PoVRespawn.sha256.txt.
  Gehoert auf den Server (Config-Vorgabe) und zu allen Spielern (setzen zurueck) nach BepInEx\plugins\Senfdeckel-PoVRespawn\.

.EXAMPLE
.\Tools\PoVRespawn\Build-PoVRespawn.ps1 -Test
#>
[CmdletBinding()]
# -NoBuild: Plugin nicht neu kompilieren, nur den Test gegen die vorhandene dist-DLL bauen und laufen lassen
# (csc baut nicht bitgleich; so bleibt der gepruefte SHA256 erhalten).
param([switch]$Test, [switch]$NoBuild)
if ($NoBuild) { $Test = $true }
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$root = Split-Path -Parent (Split-Path -Parent $here)
$src = Join-Path $here 'src'
$out = Join-Path $here 'dist\Senfdeckel-PoVRespawn'

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if (-not (Test-Path $csc)) { throw 'csc.exe (.NET Framework 4) nicht gefunden.' }

$mods = Get-Content (Join-Path $root 'Tools\mods.json') -Raw | ConvertFrom-Json
$bep = $mods.packages | Where-Object { $_.kind -eq 'bepinex' } | Select-Object -First 1
$core = Join-Path $root ("downloads\{0}-{1}-{2}\extracted\BepInExPack_Valheim\BepInEx\core" -f $bep.namespace, $bep.name, $bep.version)
foreach ($n in 'BepInEx.dll', '0Harmony.dll', 'Mono.Cecil.dll') { if (-not (Test-Path (Join-Path $core $n))) { throw "$n fehlt in $core. Erst Tools\Install-Mods.ps1 -DownloadOnly." } }
$managed = Join-Path $root 'server\valheim_server_Data\Managed'
$gameNames = 'assembly_valheim.dll', 'assembly_utils.dll', 'SoftReferenceableAssets.dll', 'UnityEngine.dll', 'UnityEngine.CoreModule.dll',
             'UnityEngine.PhysicsModule.dll', 'netstandard.dll'
$gameRefs = $gameNames | ForEach-Object { Join-Path $managed $_ } | Where-Object { Test-Path $_ }
foreach ($n in 'assembly_valheim.dll', 'UnityEngine.CoreModule.dll') {
    if (-not ($gameRefs | Where-Object { $_ -like "*\$n" })) { throw "$n fehlt in $managed." } }
$plugins = Join-Path $root 'server\BepInEx\plugins'
$jotunn = Join-Path $plugins 'ValheimModding-Jotunn\Jotunn.dll'
if (-not (Test-Path $jotunn)) { throw "$jotunn fehlt." }

$dll = Join-Path $out 'PoVRespawn.dll'
$refArgs = @(("/r:" + (Join-Path $core 'BepInEx.dll')), ("/r:" + (Join-Path $core '0Harmony.dll')), '/r:System.dll', '/r:System.Core.dll',
             ("/r:" + $jotunn)) + ($gameRefs | ForEach-Object { "/r:$_" })
if ($NoBuild) {
    if (-not (Test-Path $dll)) { throw "$dll fehlt (ohne -NoBuild bauen)." }
    Write-Host ('Ohne Neubau, vorhandene DLL: {0}' -f (Get-FileHash $dll -Algorithm SHA256).Hash)
} else {
    if (Test-Path $out) { Remove-Item $out -Recurse -Force }
    New-Item -ItemType Directory -Force $out | Out-Null
    $srcFiles = @(Get-ChildItem $src -Filter '*.cs' | Sort-Object Name | ForEach-Object FullName)
    $cscOut = & $csc /nologo /target:library /platform:anycpu /optimize+ /codepage:65001 /warnaserror+ ("/out:" + $dll) @refArgs @srcFiles
    if ($LASTEXITCODE -ne 0) { $cscOut | ForEach-Object { Write-Host $_ }; throw 'Kompilieren fehlgeschlagen.' }
    $lines = foreach ($f in Get-ChildItem $out -File) { '{0}  {1}  {2} Byte' -f (Get-FileHash $f.FullName -Algorithm SHA256).Hash, $f.Name, $f.Length }
    $lines | Set-Content (Join-Path $here 'dist\Senfdeckel-PoVRespawn.sha256.txt') -Encoding ASCII
    $lines | ForEach-Object { Write-Host $_ }
    Write-Host "Gebaut: $out (gegen BepInEx $($bep.version), Jotunn und Valheim aus server\)"
}

if ($Test) {
    $bin = Join-Path $here 'test\bin'
    New-Item -ItemType Directory -Force $bin | Out-Null
    $exe = Join-Path $bin 'PoVRespawnTest.exe'
    $testFiles = @(Get-ChildItem (Join-Path $here 'test') -Filter '*.cs' | Sort-Object Name | ForEach-Object FullName)
    $cscOut = & $csc /nologo /target:exe /platform:x64 /codepage:65001 ("/out:" + $exe) @refArgs ("/r:" + (Join-Path $core 'Mono.Cecil.dll')) ("/r:" + $dll) @testFiles
    if ($LASTEXITCODE -ne 0) { $cscOut | ForEach-Object { Write-Host $_ }; throw 'Test kompilieren fehlgeschlagen.' }
    '<?xml version="1.0"?><configuration><runtime><loadFromRemoteSources enabled="true"/></runtime></configuration>' |
        Set-Content ($exe + '.config') -Encoding ASCII
    $mdr = Join-Path $plugins 'Loathe-MoreDungeonResets\MoreDungeonResets.dll'
    $ore = Join-Path $plugins 'blacks7ar-OreMines\OreMines.dll'
    $vh = Join-Path $managed 'assembly_valheim.dll'
    foreach ($f in $mdr, $ore, $vh) { if (-not (Test-Path $f)) { throw "$f fehlt." } }
    $log = Join-Path $bin 'test-last.txt'
    & $exe $dll $mdr $ore $vh $core $managed (Split-Path $jotunn) *> $log
    $code = $LASTEXITCODE
    Get-Content $log | Where-Object { $_ -match 'FALSCH|Faelle|Ausnahme' } | ForEach-Object { Write-Host $_ }
    if ($code -ne 0) { throw "Offline-Test: Fehler (Exit $code), Ausgabe in $log" }
    Write-Host "Offline-Test bestanden ($log)"
}
