param(
  [ValidateSet("osx-arm64", "osx-x64")]
  [string]$RuntimeIdentifier = "osx-arm64",
  [switch]$SkipPublish
)

$ErrorActionPreference = "Stop"

$workspaceRoot = $PSScriptRoot
. ([System.IO.Path]::Combine($workspaceRoot, "scripts", "LULUvx-BuildPackaging.ps1"))

$repoRoot = Join-LULUvxPath $workspaceRoot "OpenUtau-source"
$projectPath = Join-LULUvxPath $repoRoot "OpenUtau" "OpenUtau.csproj"
$dotnet = Resolve-LULUvxDotnetCommand -WorkspaceRoot $workspaceRoot
$targetFramework = Get-LULUvxTargetFrameworkForRuntimeIdentifier -RuntimeIdentifier $RuntimeIdentifier
$tempPublish = Join-LULUvxPath $repoRoot "OpenUtau" "bin" "Release" "publish" $RuntimeIdentifier
$stageRoot = Join-LULUvxPath $workspaceRoot "dist" ("LULUvx-dev-{0}" -f $RuntimeIdentifier)
$bundleRoot = Join-LULUvxPath $stageRoot "LULUvx.app"

if (-not (Test-Path $projectPath -PathType Leaf)) {
  throw "Project file was not found at $projectPath"
}

if (-not $SkipPublish) {
  if (Test-Path $tempPublish) {
    Remove-Item $tempPublish -Recurse -Force
  }

  & $dotnet restore $projectPath `
    -r $RuntimeIdentifier `
    -p:TargetFramework=$targetFramework

  if ($LASTEXITCODE -ne 0) {
    throw "dotnet restore failed with exit code $LASTEXITCODE"
  }

  & $dotnet publish $projectPath `
    -c Release `
    -r $RuntimeIdentifier `
    --self-contained true `
    --no-restore `
    -p:TargetFramework=$targetFramework `
    -p:PublishSingleFile=false `
    -p:PublishReadyToRun=false `
    -p:UseAppHost=true `
    -o $tempPublish

  if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE"
  }
} elseif (-not (Test-Path $tempPublish -PathType Container)) {
  throw "SkipPublish was specified, but the existing publish root was not found at $tempPublish"
}

if (Test-Path $stageRoot) {
  Remove-Item $stageRoot -Recurse -Force
}
New-Item -ItemType Directory -Force $stageRoot | Out-Null

$bundle = New-LULUvxMacAppBundle `
  -WorkspaceRoot $workspaceRoot `
  -PublishRoot $tempPublish `
  -BundleRoot $bundleRoot `
  -ProjectFilePath $projectPath `
  -RuntimeIdentifier $RuntimeIdentifier
$verification = Test-LULUvxMacAppBundle -BundleRoot $bundleRoot -RuntimeIdentifier $RuntimeIdentifier

Write-Output "Staged macOS app bundle at $($verification.BundleRoot)"
Write-Output "Verified bundle executable at $($verification.ExecutablePath)"
Write-Output "Verified bundled singer runtime at $($verification.RuntimeRoot)"
