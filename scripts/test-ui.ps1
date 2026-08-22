param(
  [string]$AppId = "",
  [string]$TopLevelWindow = "",
  [string]$ResultsDirectory = "artifacts/test-runs/manual/test-results",
  [string]$ScreenshotPath = "artifacts/test-runs/manual/screenshots/ui-latest.png"
)
$ErrorActionPreference = "Stop"
New-Item -ItemType Directory -Force -Path $ResultsDirectory | Out-Null
if ([string]::IsNullOrWhiteSpace($AppId) -and [string]::IsNullOrWhiteSpace($TopLevelWindow)) {
  throw "AppId or TopLevelWindow is required."
}
$env:WDM_APP_ID = $AppId
$env:WDM_TOP_LEVEL_WINDOW = $TopLevelWindow
$env:WDM_SCREENSHOT_PATH = $ScreenshotPath
dotnet test tests/WinDesktopManager.UiTests/WinDesktopManager.UiTests.csproj -c Debug `
  --logger "trx;LogFileName=ui.trx" --results-directory $ResultsDirectory
exit $LASTEXITCODE
