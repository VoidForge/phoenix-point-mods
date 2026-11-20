# Builds and runs the headless check of the immigration formula.
#
#   pwsh -File tests\run-harness.ps1
#
# The formula lives in src\ImmigrationMath.cs, which uses no game types, so the
# harness compiles that one file with the tests and needs no game assemblies.

param(
    [string]$GameDir = "C:\Program Files (x86)\Steam\steamapps\common\Phoenix Point"
)

$ErrorActionPreference = "Stop"
$testsDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$modDir = Split-Path -Parent $testsDir
$binDir = Join-Path $testsDir "bin"
New-Item -ItemType Directory -Force -Path $binDir | Out-Null
$output = Join-Path $binDir "Harness.exe"
if (Test-Path $output) { Remove-Item $output -Force }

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
$arguments += (Join-Path $modDir "src\ImmigrationMath.cs")
$arguments += (Join-Path $testsDir "Program.cs")
& dotnet @arguments
if ($LASTEXITCODE -ne 0) { throw "Harness compilation failed with exit code $LASTEXITCODE." }

& $output
exit $LASTEXITCODE
