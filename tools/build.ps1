<#
.SYNOPSIS
  Builds, tests and publishes AudioDeck for Windows x64.

.DESCRIPTION
  1. Builds the whole solution.
  2. Runs the Core test suite (fails the build on any failed test).
  3. Runs the static XAML checks (if Python is available).
  4. Publishes a self-contained win-x64 build to artifacts\win-x64. This folder is the
     content root you upload to a Steam depot (no .NET install needed on the player's PC).

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File tools\build.ps1
  powershell -ExecutionPolicy Bypass -File tools\build.ps1 -SkipPublish
  (Works with Windows PowerShell 5.1 and PowerShell 7.)
#>
param(
    [string] $Configuration = "Release",
    [switch] $SkipPublish
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
        throw "The .NET SDK is not installed. Install the .NET 10 SDK (x64) from https://dotnet.microsoft.com/download/dotnet/10.0 and open a new terminal."
    }

    Write-Host "==> Build" -ForegroundColor Cyan
    dotnet build AudioDeck.slnx -c $Configuration
    if ($LASTEXITCODE -ne 0) { throw "Build failed." }

    Write-Host "==> Tests" -ForegroundColor Cyan
    dotnet run --project tests/AudioDeck.Core.Tests -c $Configuration --no-build
    if ($LASTEXITCODE -ne 0) { throw "$LASTEXITCODE test(s) failed." }

    # Optional. Skipped when Python is not really installed (the Microsoft Store "python" alias
    # exists on most PCs but only opens the Store).
    $python = $null
    foreach ($candidate in @("py", "python")) {
        if (Get-Command $candidate -ErrorAction SilentlyContinue) {
            # Windows PowerShell 5.1 turns native stderr into an error under ErrorActionPreference=Stop.
            $previous = $ErrorActionPreference
            $ErrorActionPreference = "Continue"
            try { & $candidate --version *> $null; $ok = ($LASTEXITCODE -eq 0) } catch { $ok = $false }
            finally { $ErrorActionPreference = $previous }
            if ($ok) { $python = $candidate; break }
        }
    }
    if ($python) {
        Write-Host "==> XAML checks" -ForegroundColor Cyan
        & $python tools/check_xaml.py src/AudioDeck.App
        if ($LASTEXITCODE -ne 0) { throw "XAML checks failed." }
    }
    else {
        Write-Host "==> XAML checks skipped (Python not installed)" -ForegroundColor DarkYellow
    }

    if (-not $SkipPublish) {
        Write-Host "==> Publish win-x64 (self-contained)" -ForegroundColor Cyan
        $out = Join-Path $root "artifacts/win-x64"
        if (Test-Path $out) { Remove-Item $out -Recurse -Force }
        dotnet publish src/AudioDeck.App/AudioDeck.App.csproj -c $Configuration -r win-x64 --self-contained true `
            -p:PublishReadyToRun=true -p:DebugType=none -o $out
        if ($LASTEXITCODE -ne 0) { throw "Publish failed." }
        Copy-Item (Join-Path $root "THIRD-PARTY-NOTICES.md") $out
        Write-Host "Published to $out" -ForegroundColor Green
    }
}
finally {
    Pop-Location
}
