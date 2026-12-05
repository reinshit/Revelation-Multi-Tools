# publish-release.ps1
# Build a Release, self-contained, single-file x64 distributable of Revelation Multi Sync.
#
# Run it whenever you want a fresh release build:
#   powershell -ExecutionPolicy Bypass -File publish-release.ps1
#
# Output: dist\win-x64\RevelationMultiTools.exe  - one .exe (~314 MB compressed) that bundles
# the .NET + Windows App SDK runtimes, the native mod DLLs (syncinput/litebox/oauth_hook) and
# the Playwright driver (IncludeAllContentForSelfExtract self-extracts them to a temp dir at run;
# EnableCompressionInSingleFile shrinks ~914 MB -> ~314 MB, first-run startup slightly slower).
# The app still requires Administrator (it elevates via UAC on launch).
# NOTE: login also needs Chromium once -> run:  playwright.ps1 install chromium  (browser is NOT bundled).

$ErrorActionPreference = "Stop"
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $here

# dotnet is installed per-user (see ROADMAP Phase 0).
$dotnetDir = Join-Path $env:LOCALAPPDATA "Microsoft\dotnet"
if (Test-Path $dotnetDir) { $env:PATH = "$dotnetDir;$env:PATH" }
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw "dotnet SDK not found on PATH." }

$proj = Join-Path $here "RevelationMultiSync\RevelationMultiSync.csproj"
$out  = Join-Path $here "dist\win-x64"

if (Test-Path $out) { Remove-Item $out -Recurse -Force }

Write-Host "Publishing Release (self-contained single-file, x64) -> $out" -ForegroundColor Cyan
dotnet publish $proj -c Release -r win-x64 `
    -p:Platform=x64 `
    -p:PublishSingleFile=true `
    -p:SelfContained=true `
    -p:WindowsAppSDKSelfContained=true `
    -p:IncludeAllContentForSelfExtract=true `
    -p:EnableMsixTooling=true `
    -p:PublishReadyToRun=false `
    -p:EnableCompressionInSingleFile=true `
    -o $out
if ($LASTEXITCODE -ne 0) { throw "publish failed (exit $LASTEXITCODE)." }

Write-Host ""
Write-Host "=== DONE ===" -ForegroundColor Green
Write-Host "Output folder: $out"
Get-ChildItem $out -File | Sort-Object Length -Descending |
    Select-Object -First 8 Name, @{ N = "MB"; E = { [math]::Round($_.Length / 1MB, 2) } } | Format-Table -AutoSize

$exe = Join-Path $out "RevelationMultiTools.exe"
if (Test-Path $exe) {
    Write-Host "Run it (prompts UAC - the app needs Administrator):"
    Write-Host "  `"$exe`"" -ForegroundColor Yellow
}
Write-Host "If any loose files sit beside the exe, share the whole 'dist\win-x64' folder."
