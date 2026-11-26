# Builds and runs the headless harness for Multi-Team Missions.
#
#   pwsh -File tests\run-harness.ps1
#   pwsh -File tests\run-harness.ps1 -GameDir "D:\SteamLibrary\steamapps\common\Phoenix Point"
#
# The harness needs TFTV.dll; pass -TftvDll when it is not in the default
# Workshop folder.

param(
    [string]$GameDir = "C:\Program Files (x86)\Steam\steamapps\common\Phoenix Point",
    [string]$TftvDll = "C:\Program Files (x86)\Steam\steamapps\workshop\content\839770\2872311902\TFTV.dll"
)

$ErrorActionPreference = "Stop"
$testsDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$modDir = Split-Path -Parent $testsDir
$managed = Join-Path $GameDir "PhoenixPointWin64_Data\Managed"
$binDir = Join-Path $testsDir "bin"
New-Item -ItemType Directory -Force -Path $binDir | Out-Null
$output = Join-Path $binDir "Harness.exe"
if (Test-Path $output) { Remove-Item $output -Force }

foreach ($required in @((Join-Path $modDir "MultiTeamMissions.dll"), $TftvDll))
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

$arguments = @($csc, "/nologo", "/noconfig", "/nostdlib+", "/target:exe", "/langversion:10.0", "/optimize+", "/debug:portable", ("/out:" + $output))
$arguments += $coreRefs | ForEach-Object { "/reference:" + $_ }
$arguments += "/reference:" + (Join-Path $managed "Assembly-CSharp.dll")
$arguments += (Join-Path $testsDir "Program.cs")
& dotnet @arguments
if ($LASTEXITCODE -ne 0) { throw "Harness compilation failed with exit code $LASTEXITCODE." }

& $output (Join-Path $modDir "MultiTeamMissions.dll") $GameDir $TftvDll
exit $LASTEXITCODE
