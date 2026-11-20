# Builds BetterMissionaryCenter.dll against the installed Phoenix Point assemblies.
#
#   pwsh -File build.ps1
#   pwsh -File build.ps1 -GameDir "D:\SteamLibrary\steamapps\common\Phoenix Point"
#
# The mod is compiled as a .NET Framework 4.x library, which is what the Unity
# 2019.4 Mono runtime in Phoenix Point loads mods against. Roslyn from the
# installed .NET SDK does the compilation; no NuGet packages are needed.

param(
    [string]$GameDir = "C:\Program Files (x86)\Steam\steamapps\common\Phoenix Point"
)

$ErrorActionPreference = "Stop"

$modDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$managed = Join-Path $GameDir "PhoenixPointWin64_Data\Managed"
$harmony = Join-Path $GameDir "ModSDK\0Harmony.dll"
$output = Join-Path $modDir "BetterMissionaryCenter.dll"

foreach ($required in @(
    (Join-Path $managed "Assembly-CSharp.dll"),
    (Join-Path $managed "UnityEngine.dll"),
    (Join-Path $managed "UnityEngine.CoreModule.dll"),
    (Join-Path $managed "UnityEngine.UI.dll"),
    $harmony))
{
    if (-not (Test-Path $required)) {
        throw "Missing required assembly: $required"
    }
}

# Reference assemblies for .NET Framework 4.8, as shipped with the Windows SDK
# / Visual Studio. Fall back to the game's own Mono assemblies when absent.
$frameworkRefs = "C:\Program Files (x86)\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8"
if (Test-Path (Join-Path $frameworkRefs "mscorlib.dll")) {
    $coreRefs = @("mscorlib.dll", "System.dll", "System.Core.dll") | ForEach-Object { Join-Path $frameworkRefs $_ }
} else {
    $coreRefs = @("mscorlib.dll", "System.dll", "System.Core.dll") | ForEach-Object { Join-Path $managed $_ }
}

# Roslyn from the newest installed .NET SDK. "dotnet --list-sdks" prints lines
# like "10.0.302 [C:\Program Files\dotnet\sdk]"; sort by the parsed version
# number, not by the string, so 10.x is picked over 9.x.
$csc = $null
$sdks = dotnet --list-sdks | ForEach-Object {
    if ($_ -match '^\s*(?<name>[0-9][^ \[]*)\s*\[(?<base>[^\]]+)\]') {
        $name = $Matches['name']
        [pscustomobject]@{
            Name = $name
            Version = [version]($name -split '-')[0]
            Base = $Matches['base']
        }
    }
} | Sort-Object -Property Version -Descending

$sdkName = $null
foreach ($sdk in $sdks) {
    $candidate = Join-Path $sdk.Base (Join-Path $sdk.Name 'Roslyn\bincore\csc.dll')
    if (Test-Path $candidate) {
        $csc = $candidate
        $sdkName = $sdk.Name
        break
    }
}
if (-not $csc) {
    throw "Could not find Roslyn (csc.dll) in the installed .NET SDK."
}

# Never leave a stale, working DLL behind when the build fails.
foreach ($stale in @($output, [System.IO.Path]::ChangeExtension($output, '.pdb'))) {
    if (Test-Path $stale) { Remove-Item $stale -Force }
}

$sources = Get-ChildItem (Join-Path $modDir "src") -Filter *.cs -File | Select-Object -ExpandProperty FullName
if (-not $sources) {
    throw "No C# sources found under src."
}

$references = @($coreRefs) + @(
    (Join-Path $managed "Assembly-CSharp.dll"),
    (Join-Path $managed "UnityEngine.dll"),
    (Join-Path $managed "UnityEngine.CoreModule.dll"),
    (Join-Path $managed "UnityEngine.UI.dll"),
    $harmony
)

$arguments = @(
    $csc,
    "/nologo",
    "/noconfig",
    "/nostdlib+",
    "/target:library",
    "/langversion:7.3",
    "/optimize+",
    "/debug:portable",
    ("/out:" + $output)
)
$arguments += $references | ForEach-Object { "/reference:" + $_ }
$arguments += $sources

Write-Host "Compiling $($sources.Count) source files with Roslyn $sdkName"
& dotnet @arguments
if ($LASTEXITCODE -ne 0) { throw "Compilation failed with exit code $LASTEXITCODE." }

Write-Host "Built $output"
