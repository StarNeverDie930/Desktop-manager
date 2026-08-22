param([switch]$IncludeUi, [string]$AppId = "", [string]$TopLevelWindow = "")
$ErrorActionPreference = "Continue"
$runId = (Get-Date).ToUniversalTime().ToString("yyyyMMddTHHmmssZ") + "-local"
$root = Join-Path "artifacts/test-runs" $runId
$results = Join-Path $root "test-results"
$logs = Join-Path $root "logs"
$screenshots = Join-Path $root "screenshots"
New-Item -ItemType Directory -Force -Path $results,$logs,$screenshots | Out-Null

$environment = [ordered]@{
  runId = $runId
  timestampUtc = (Get-Date).ToUniversalTime().ToString("O")
  os = [Environment]::OSVersion.VersionString
  dotnet = (& dotnet --version)
  configuration = "Debug"
  includeUi = [bool]$IncludeUi
}
$environment | ConvertTo-Json | Set-Content (Join-Path $root "environment.json") -Encoding UTF8

$suites = @()
& "$PSScriptRoot/test-unit.ps1" -ResultsDirectory $results *> (Join-Path $logs "unit.log")
$suites += [ordered]@{ name="unit"; exitCode=$LASTEXITCODE }
& "$PSScriptRoot/test-integration.ps1" -ResultsDirectory $results *> (Join-Path $logs "integration.log")
$suites += [ordered]@{ name="integration-and-contract"; exitCode=$LASTEXITCODE }
if ($IncludeUi) {
  if ([string]::IsNullOrWhiteSpace($AppId) -and [string]::IsNullOrWhiteSpace($TopLevelWindow)) {
    throw "-AppId or -TopLevelWindow is required with -IncludeUi"
  }
  & "$PSScriptRoot/test-ui.ps1" -AppId $AppId -TopLevelWindow $TopLevelWindow `
    -ResultsDirectory $results -ScreenshotPath (Join-Path $screenshots "ui-latest.png") *> (Join-Path $logs "ui.log")
  $suites += [ordered]@{ name="ui"; exitCode=$LASTEXITCODE }
}
$failed = @($suites | Where-Object { $_.exitCode -ne 0 }).Count
$manifest = [ordered]@{ runId=$runId; suites=$suites; failedSuites=$failed }
$manifest | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $root "manifest.json") -Encoding UTF8
$summary = @("# Test Run $runId", "", "- UTC: $($environment.timestampUtc)", "- OS: $($environment.os)", "- .NET: $($environment.dotnet)", "- Failed suites: $failed", "", "## Suites", "")
foreach ($suite in $suites) { $summary += "- $($suite.name): exit $($suite.exitCode)" }
$summary | Set-Content (Join-Path $root "summary.md") -Encoding UTF8
Write-Host "Test evidence: $root"
if ($failed -gt 0) { exit 1 }
