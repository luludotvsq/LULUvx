$ErrorActionPreference = "Stop"

. (Join-Path $PSScriptRoot "scripts\LULUvx-BuildPackaging.ps1")

$workspaceRoot = $PSScriptRoot
$buildRoot = Join-Path $workspaceRoot "OpenUtau-source\OpenUtau\bin\Debug\net8.0-windows"
$stageRoot = Join-Path $workspaceRoot "dist\LULUvx-dev"

if (-not (Test-Path $buildRoot)) {
  throw "Build output was not found at $buildRoot"
}

if (Test-Path $stageRoot) {
  Remove-Item $stageRoot -Recurse -Force
}

Copy-Item $buildRoot $stageRoot -Recurse
Remove-LULUvxUserStateArtifacts -Root $stageRoot
$productAssets = Copy-LULUvxProductAssets -RepoRoot $workspaceRoot -DestinationRoot $stageRoot
Sync-LULUvxOnboardingAudioAssets -RepoRoot $workspaceRoot -DestinationRoot (Join-Path $stageRoot "OnboardingAssets\Audio")
$runtimeSource = Sync-LULUvxBundledSingerRuntime -RepoRoot $workspaceRoot -DestinationRoot (Join-Path $stageRoot "Dependencies\Rvc") -RuntimeIdentifier "win-x64"

Write-Output "Staged local LULUvx build at $stageRoot"
Write-Output "Packaged built-in singer from $($productAssets.SingerSource)"
Write-Output "Packaged default template from $($productAssets.TemplateSource)"
Write-Output "Packaged bundled singer runtime from $runtimeSource"
