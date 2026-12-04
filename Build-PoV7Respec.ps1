<#
.SYNOPSIS
Baut das Plugin "PoV7 Respec" nach Tools\PoV7Respec\dist\Senfdeckel-PoV7Respec\ und prueft es auf Wunsch offline.

.DESCRIPTION
- Kompiliert mit dem in Windows enthaltenen csc.exe (.NET Framework 4, C# 5), wie PoV Gem Rows.
- Referenzen: BepInEx.dll und 0Harmony.dll aus dem BepInExPack in downloads\ (Version laut Tools\mods.json),
  assembly_valheim.dll, assembly_utils.dll und UnityEngine-Dateien aus server-pov7\valheim_server_Data\Managed.
  Path of Valheiman wird nicht referenziert, das Plugin spricht es zur Laufzeit per Reflection an.
- -Test: baut test\RespecTest.cs nach test\bin\PoV7RespecTest.exe und prueft gegen die PoV-7-DLL aus server-pov7
  (reine Logik und Bindungstabelle per Mono.Cecil). Volle Ausgabe in test\bin\test-last.txt.
- Ergebnis: dist\Senfdeckel-PoV7Respec\PoV7Respec.dll und dist\Senfdeckel-PoV7Respec.sha256.txt.
  Gehoert beim Spieler nach BepInEx\plugins\Senfdeckel-PoV7Respec\ (Client-Plugin, wirkt erst ab PoV 7).

.EXAMPLE
.\Tools\PoV7Respec\Build-PoV7Respec.ps1 -Test
#>
[CmdletBinding()]
param([switch]$Test)
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$root = Split-Path -Parent (Split-Path -Parent $here)
$src = Join-Path $here 'src'
$out = Join-Path $here 'dist\Senfdeckel-PoV7Respec'

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if (-not (Test-Path $csc)) { throw 'csc.exe (.NET Framework 4) nicht gefunden.' }

$mods = Get-Content (Join-Path $root 'Tools\mods.json') -Raw | ConvertFrom-Json
$bep = $mods.packages | Where-Object { $_.kind -eq 'bepinex' } | Select-Object -First 1
$core = Join-Path $root ("downloads\{0}-{1}-{2}\extracted\BepInExPack_Valheim\BepInEx\core" -f $bep.namespace, $bep.name, $bep.version)
foreach ($n in 'BepInEx.dll', '0Harmony.dll', 'Mono.Cecil.dll') { if (-not (Test-Path (Join-Path $core $n))) { throw "$n fehlt in $core. Erst Tools\Install-Mods.ps1 -DownloadOnly." } }
$managed = Join-Path $root 'server-pov7\valheim_server_Data\Managed'
$gameNames = 'assembly_valheim.dll', 'assembly_utils.dll', 'UnityEngine.dll', 'UnityEngine.CoreModule.dll', 'netstandard.dll'
$gameRefs = $gameNames | ForEach-Object { Join-Path $managed $_ } | Where-Object { Test-Path $_ }
foreach ($n in 'assembly_valheim.dll', 'assembly_utils.dll', 'UnityEngine.CoreModule.dll') {
    if (-not ($gameRefs | Where-Object { $_ -like "*\$n" })) { throw "$n fehlt in $managed." } }

if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory -Force $out | Out-Null

$dll = Join-Path $out 'PoV7Respec.dll'
$refArgs = @(("/r:" + (Join-Path $core 'BepInEx.dll')), ("/r:" + (Join-Path $core '0Harmony.dll')), '/r:System.dll', '/r:System.Core.dll') +
           ($gameRefs | ForEach-Object { "/r:$_" })
$srcFiles = @(Get-ChildItem $src -Filter '*.cs' | Sort-Object Name | ForEach-Object FullName)
& $csc /nologo /target:library /platform:anycpu /optimize+ /codepage:65001 /warnaserror+ ("/out:" + $dll) @refArgs @srcFiles
if ($LASTEXITCODE -ne 0) { throw 'Kompilieren fehlgeschlagen.' }

$lines = foreach ($f in Get-ChildItem $out -File) { '{0}  {1}  {2} Byte' -f (Get-FileHash $f.FullName -Algorithm SHA256).Hash, $f.Name, $f.Length }
$lines | Set-Content (Join-Path $here 'dist\Senfdeckel-PoV7Respec.sha256.txt') -Encoding ASCII
$lines | ForEach-Object { Write-Host $_ }
Write-Host "Gebaut: $out (gegen BepInEx $($bep.version), Valheim aus server-pov7\)"

if ($Test) {
    $bin = Join-Path $here 'test\bin'
    New-Item -ItemType Directory -Force $bin | Out-Null
    $exe = Join-Path $bin 'PoV7RespecTest.exe'
    $testFiles = @(Get-ChildItem (Join-Path $here 'test') -Filter '*.cs' | Sort-Object Name | ForEach-Object FullName)
    & $csc /nologo /target:exe /platform:x64 /codepage:65001 ("/out:" + $exe) @refArgs ("/r:" + (Join-Path $core 'Mono.Cecil.dll')) ("/r:" + $dll) @testFiles
    if ($LASTEXITCODE -ne 0) { throw 'Test kompilieren fehlgeschlagen.' }
    '<?xml version="1.0"?><configuration><runtime><loadFromRemoteSources enabled="true"/></runtime></configuration>' |
        Set-Content ($exe + '.config') -Encoding ASCII
    $povDll = Join-Path $root 'server-pov7\BepInEx\plugins\treextr-PathOfValheiman\PathOfValheiman\PathOfValheiman.dll'
    $log = Join-Path $bin 'test-last.txt'
    & $exe $dll $povDll $core $managed (Split-Path $povDll) *> $log
    $code = $LASTEXITCODE
    Get-Content $log | Where-Object { $_ -match 'FALSCH|Faelle|Ausnahme' } | ForEach-Object { Write-Host $_ }
    if ($code -ne 0) { throw "Offline-Test: Fehler (Exit $code), Ausgabe in $log" }
    Write-Host "Offline-Test bestanden ($log)"
}
