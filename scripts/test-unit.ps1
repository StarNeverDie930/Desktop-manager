param([string]$ResultsDirectory = "artifacts/test-runs/manual/test-results")
$ErrorActionPreference = "Stop"
New-Item -ItemType Directory -Force -Path $ResultsDirectory | Out-Null
dotnet test tests/WinDesktopManager.UnitTests/WinDesktopManager.UnitTests.csproj -c Debug `
  --logger "trx;LogFileName=unit.trx" --results-directory $ResultsDirectory --collect "XPlat Code Coverage"
exit $LASTEXITCODE

