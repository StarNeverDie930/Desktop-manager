param([switch]$NoBuild)
$ErrorActionPreference = "Stop"
$project = Join-Path $PSScriptRoot "../src/WinDesktopManager.App/WinDesktopManager.App.csproj"
$arguments = @("run", $project, "-c", "Debug", "-r", "win-x64", "--detach")
if ($NoBuild) { $arguments += "--no-build" }
& winapp @arguments
exit $LASTEXITCODE
