<#
.SYNOPSIS
  Produces the numbers in the README: runs the whole test suite twice (per layer, timed), collects coverage,
  and runs Stryker.NET on the calculation library with the unit tests.
  Needs Docker Desktop running (the integration tests start SQL Server with Testcontainers).

  Tested in Windows PowerShell 5.1; written to run in PowerShell 7 too (untested).

.EXAMPLE
  .\collect-evidence.ps1                 # tests twice + coverage + Stryker (about 2 minutes, Stryker is about 1)
  .\collect-evidence.ps1 -SkipStryker
  .\collect-evidence.ps1 -StrykerLabel rerun   # writes evidence\mutation-report-rerun.html instead of ...-latest.html
#>
param(
    [switch]$SkipStryker,
    [string]$StrykerLabel = "latest"
)
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
New-Item -ItemType Directory -Force evidence | Out-Null

# Runs a native command and returns its output lines; stderr lines must not abort under Windows PowerShell 5.1.
function Invoke-Native([string]$exe, [string[]]$arguments) {
    $ErrorActionPreference = "Continue"
    $output = & $exe @arguments 2>&1 | ForEach-Object { "$_" }
    return [pscustomobject]@{ Lines = $output; ExitCode = $LASTEXITCODE }
}

$null = Invoke-Native "dotnet" @("tool", "restore")   # Stryker is a local tool (dotnet-tools.json)
$null = Invoke-Native "dotnet" @("build", "TestingStrategy.slnx", "-c", "Release", "-v", "q", "-nologo")
$log = New-Object System.Collections.Generic.List[string]
$log.Add("Test runs, $(Get-Date -Format 'yyyy-MM-dd HH:mm') local time. Wall time includes the test host start and, for")
$log.Add("integration tests, starting SQL Server in a container. 'Duration' is xUnit's own time for running the tests.")
$failed = $false
foreach ($run in 1..2) {
    foreach ($project in "UnitTests", "IntegrationTests") {
        $watch = [System.Diagnostics.Stopwatch]::StartNew()
        $result = Invoke-Native "dotnet" @("test", "tests/$project", "-c", "Release", "--no-build", "-nologo")
        $watch.Stop()
        $summary = $result.Lines | Where-Object { $_ -match "^(Passed|Failed)!" }
        $line = "run {0}  {1,-17} wall {2,5:N1} s  {3}" -f $run, $project, $watch.Elapsed.TotalSeconds, ($summary -join " ").Trim()
        Write-Host $line
        $log.Add($line)
        if ($result.ExitCode -ne 0) { $failed = $true; $result.Lines | Select-Object -Last 40 | ForEach-Object { $log.Add("    $_") } }
    }
}
$log | Set-Content -Encoding UTF8 evidence\test-output.txt

# Coverage (Coverlet collector, Cobertura format), measured separately for each test project.
$coverage = New-Object System.Collections.Generic.List[string]
$coverage.Add("Coverage (Coverlet), measured separately for each test project:")
$invariant = [Globalization.CultureInfo]::InvariantCulture
foreach ($project in "UnitTests", "IntegrationTests") {
    $dir = "TestResults\$project"
    Remove-Item -Recurse -Force $dir -ErrorAction SilentlyContinue
    $null = Invoke-Native "dotnet" @("test", "tests/$project", "-c", "Release", "--no-build", "-nologo",
        "--collect:XPlat Code Coverage", "--results-directory", $dir)
    $file = Get-ChildItem $dir -Recurse -Filter coverage.cobertura.xml | Select-Object -First 1
    Copy-Item $file.FullName "evidence\coverage-$project.cobertura.xml"
    [xml]$xml = Get-Content $file.FullName
    foreach ($package in $xml.coverage.packages.package) {
        $lineRate = [double]::Parse($package.'line-rate', $invariant)
        $branchRate = [double]::Parse($package.'branch-rate', $invariant)
        $name = $package.name
        $coverage.Add(("  {0,-17} on {1,-13} line {2,6:P1}   branch {3,6:P1}" -f $project, $name, $lineRate, $branchRate))
    }
}
$coverage | ForEach-Object { Write-Host $_ }
$coverage | Set-Content -Encoding UTF8 evidence\coverage-summary.txt

if (-not $SkipStryker) {
    # Run from the unit-test project, so only the unit tests are used. Started in a folder with the .slnx, Stryker
    # switches to solution mode and runs the integration tests (SQL Server) against every mutant too.
    Push-Location tests\UnitTests
    try { $stryker = Invoke-Native "dotnet" @("stryker", "--config-file", "..\..\stryker-config.json") }
    finally { Pop-Location }
    $summary = $stryker.Lines | Where-Object { $_ -match "tests found|mutants created|Killed:|Survived:|Timeout:|CompileError|Ignored|final mutation score|Time Elapsed" }
    $summary | ForEach-Object { Write-Host $_ }
    $summary | Set-Content -Encoding UTF8 "evidence\mutation-$StrykerLabel.txt"
    $report = Get-ChildItem tests\UnitTests\StrykerOutput -Recurse -Filter mutation-report.html |
        Sort-Object LastWriteTime | Select-Object -Last 1
    Copy-Item $report.FullName "evidence\mutation-report-$StrykerLabel.html"
}
if ($failed) { Write-Host "Some tests failed; see evidence\test-output.txt"; exit 1 }
