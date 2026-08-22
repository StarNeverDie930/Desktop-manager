param([string]$ResultsDirectory = "artifacts/test-runs/manual/test-results")
$ErrorActionPreference = "Stop"
New-Item -ItemType Directory -Force -Path $ResultsDirectory | Out-Null
dotnet test tests/WinDesktopManager.IntegrationTests/WinDesktopManager.IntegrationTests.csproj -c Debug `
  --logger "trx;LogFileName=integration.trx" --results-directory $ResultsDirectory
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
dotnet test tests/WinDesktopManager.PluginContractTests/WinDesktopManager.PluginContractTests.csproj -c Debug `
  --logger "trx;LogFileName=plugin-contract.trx" --results-directory $ResultsDirectory
exit $LASTEXITCODE

