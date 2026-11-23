# Builds and runs the patch harness: it applies the mod's Harmony patch to the
# installed Assembly-CSharp, checks every game member the mod calls, and, when
# TFTV.dll is present, applies TFTV's TacticalActor.StartTurn patches too so the
# report shows both mods on the same method.
#
#   pwsh -File tests\patch-harness\run-harness.ps1
#   pwsh -File tests\patch-harness\run-harness.ps1 -GameDir "D:\SteamLibrary\steamapps\common\Phoenix Point"
#
# Run build.ps1 first; the harness loads the mod DLL from the mod folder.

param(
    [string]$GameDir = "C:\Program Files (x86)\Steam\steamapps\common\Phoenix Point",
    [string]$TftvDll = "C:\Program Files (x86)\Steam\steamapps\workshop\content\839770\2872311902\TFTV.dll"
)

$ErrorActionPreference = "Stop"
$testsDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$modDir = Split-Path -Parent (Split-Path -Parent $testsDir)
$managed = Join-Path $GameDir "PhoenixPointWin64_Data\Managed"
$harmony = Join-Path $GameDir "ModSDK\0Harmony.dll"
$modDll = Join-Path $modDir "MistRepellerFix.dll"
$binDir = Join-Path $testsDir "bin"
New-Item -ItemType Directory -Force -Path $binDir | Out-Null
$output = Join-Path $binDir "PatchHarness.exe"
if (Test-Path $output) { Remove-Item $output -Force }

foreach ($required in @(
    (Join-Path $managed "Assembly-CSharp.dll"),
    (Join-Path $managed "UnityEngine.dll"),
    (Join-Path $managed "UnityEngine.CoreModule.dll"),
    $harmony,
    $modDll))
{
    if (-not (Test-Path $required)) { throw "Missing required file: $required" }
}

$frameworkRefs = "C:\Program Files (x86)\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8"
if (-not (Test-Path (Join-Path $frameworkRefs "mscorlib.dll")))
{
    throw "The .NET Framework 4.8 reference assemblies are required for the harness."
}
$coreRefs = @("mscorlib.dll", "System.dll", "System.Core.dll") | ForEach-Object { Join-Path $frameworkRefs $_ }

$csc = $null
$sdks = dotnet --list-sdks | ForEach-Object {
    if ($_ -match '^\s*(?<name>[0-9][^ \[]*)\s*\[(?<base>[^\]]+)\]')
    {
        $name = $Matches['name']
        [pscustomobject]@{ Name = $name; Version = [version]($name -split '-')[0]; Base = $Matches['base'] }
    }
} | Sort-Object -Property Version -Descending
foreach ($sdk in $sdks)
{
    $candidate = Join-Path $sdk.Base (Join-Path $sdk.Name 'Roslyn\bincore\csc.dll')
    if (Test-Path $candidate) { $csc = $candidate; break }
}
if (-not $csc) { throw "Could not find Roslyn (csc.dll) in the installed .NET SDK." }

$arguments = @($csc, "/nologo", "/noconfig", "/nostdlib+", "/target:exe", "/langversion:7.3", "/optimize+", ("/out:" + $output))
$arguments += $coreRefs | ForEach-Object { "/reference:" + $_ }
$arguments += @(
    ("/reference:" + $harmony),
    ("/reference:" + (Join-Path $managed "UnityEngine.dll")),
    ("/reference:" + (Join-Path $managed "UnityEngine.CoreModule.dll"))
)
$arguments += (Join-Path $testsDir "Program.cs")
& dotnet @arguments
if ($LASTEXITCODE -ne 0) { throw "Harness compilation failed with exit code $LASTEXITCODE." }

if (Test-Path $TftvDll) { & $output $modDll $managed $harmony $TftvDll } else { & $output $modDll $managed $harmony }
exit $LASTEXITCODE
