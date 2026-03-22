param(
  [string]$Version,
  [ValidateSet("osx-arm64", "osx-x64")]
  [string]$RuntimeIdentifier = "osx-arm64",
  [switch]$SkipPublish,
  [switch]$SkipArchive
)

$ErrorActionPreference = "Stop"

$workspaceRoot = $PSScriptRoot
. ([System.IO.Path]::Combine($workspaceRoot, "scripts", "LULUvx-BuildPackaging.ps1"))

$repoRoot = Join-LULUvxPath $workspaceRoot "OpenUtau-source"
$projectPath = Join-LULUvxPath $repoRoot "OpenUtau" "OpenUtau.csproj"
$dotnet = Resolve-LULUvxDotnetCommand -WorkspaceRoot $workspaceRoot
$tar = Resolve-LULUvxTarCommand
$targetFramework = Get-LULUvxTargetFrameworkForRuntimeIdentifier -RuntimeIdentifier $RuntimeIdentifier
$tempPublish = Join-LULUvxPath $repoRoot "OpenUtau" "bin" "Release" "publish" $RuntimeIdentifier
$bundleStageRoot = Join-LULUvxPath $workspaceRoot "dist" ("LULUvx-{0}" -f $RuntimeIdentifier)
$bundleRoot = Join-LULUvxPath $bundleStageRoot "LULUvx.app"
$releaseRoot = Join-LULUvxPath $workspaceRoot "dist" "releases"
$archivePath = Join-LULUvxPath $releaseRoot ("LULUvx-{0}.tar.gz" -f $RuntimeIdentifier)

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

if (Test-Path $bundleStageRoot) {
  Remove-Item $bundleStageRoot -Recurse -Force
}
New-Item -ItemType Directory -Force $bundleStageRoot | Out-Null
New-Item -ItemType Directory -Force $releaseRoot | Out-Null

$bundle = New-LULUvxMacAppBundle `
  -WorkspaceRoot $workspaceRoot `
  -PublishRoot $tempPublish `
  -BundleRoot $bundleRoot `
  -ProjectFilePath $projectPath `
  -RuntimeIdentifier $RuntimeIdentifier `
  -Version $Version
$verification = Test-LULUvxMacAppBundle -BundleRoot $bundleRoot -RuntimeIdentifier $RuntimeIdentifier

if (-not $SkipArchive) {
  if (Test-Path $archivePath -PathType Leaf) {
    Remove-Item $archivePath -Force
  }
  Push-Location $bundleStageRoot
  try {
    & $tar -czf $archivePath "LULUvx.app"
    if ($LASTEXITCODE -ne 0) {
      throw "tar failed with exit code $LASTEXITCODE"
    }
  } finally {
    Pop-Location
  }
} elseif (-not (Test-Path $archivePath -PathType Leaf)) {
  throw "SkipArchive was specified, but the existing archive was not found at $archivePath"
}

Write-Output "Packaged macOS app bundle at $($verification.BundleRoot)"
Write-Output "Verified bundle executable at $($verification.ExecutablePath)"
if ($SkipArchive) {
  Write-Output "Reused existing macOS archive at $archivePath"
} else {
  Write-Output "Packaged macOS release archive at $archivePath"
}
Write-Output "Packaged bundled singer runtime at $($verification.RuntimeRoot)"
