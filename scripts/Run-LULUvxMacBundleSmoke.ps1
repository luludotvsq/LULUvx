param(
  [string]$BundlePath,
  [ValidateSet("osx-arm64", "osx-x64")]
  [string]$RuntimeIdentifier = "osx-arm64"
)

$ErrorActionPreference = "Stop"

$workspaceRoot = Split-Path -Parent $PSScriptRoot
. ([System.IO.Path]::Combine($workspaceRoot, "scripts", "LULUvx-BuildPackaging.ps1"))

if ([string]::IsNullOrWhiteSpace($BundlePath)) {
  $BundlePath = Join-LULUvxPath $workspaceRoot "dist" ("LULUvx-{0}" -f $RuntimeIdentifier) "LULUvx.app"
}

$verification = Test-LULUvxMacAppBundle -BundleRoot $BundlePath -RuntimeIdentifier $RuntimeIdentifier

Write-Output "Verified macOS app bundle at $($verification.BundleRoot)"
Write-Output "Verified bundle identifier $($verification.BundleIdentifier)"
Write-Output "Verified bundle executable at $($verification.ExecutablePath)"
Write-Output "Verified bundled singer runtime at $($verification.RuntimeRoot)"
