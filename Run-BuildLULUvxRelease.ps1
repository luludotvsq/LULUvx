param(
  [string]$Version,
  [switch]$SkipPublish,
  [switch]$SkipZip
)

$ErrorActionPreference = "Stop"

$workspaceRoot = $PSScriptRoot
. (Join-Path $workspaceRoot "scripts\LULUvx-BuildPackaging.ps1")

$repoRoot = Join-Path $workspaceRoot "OpenUtau-source"
$projectPath = Join-Path $repoRoot "OpenUtau\OpenUtau.csproj"
$dotnet = Join-Path $workspaceRoot ".dotnet\dotnet.exe"
$publishRoot = Join-Path $workspaceRoot "dist\LULUvx-win-x64"
$releaseRoot = Join-Path $workspaceRoot "dist\releases"
$toolsRoot = Join-Path $workspaceRoot ".tools"
$vcRedistPath = Join-Path $toolsRoot "vc_redist.x64.exe"
$innoSetupVersion = "6.7.1"
$installerPath = Join-Path $releaseRoot "LULUvx-Setup-win-x64.exe"
$tempPublish = Join-Path $repoRoot "OpenUtau\bin\Release\publish\win-x64"

function Get-LULUvxProductVersion {
  param([string]$ProjectFilePath)

  $projectXml = [xml](Get-Content -Path $ProjectFilePath -Raw)
  $versionNode = $projectXml.Project.PropertyGroup.Version | Select-Object -First 1
  if ([string]::IsNullOrWhiteSpace($versionNode)) {
    return "0.0.0"
  }
  return [string]$versionNode
}

function Get-LULUvxWindowsVersionInfo {
  param([string]$Version)

  if ([string]::IsNullOrWhiteSpace($Version)) {
    return "0.0.0.0"
  }

  $coreVersion = ($Version -split '[+-]', 2)[0]
  $parts = @(
    $coreVersion.Split('.', [System.StringSplitOptions]::RemoveEmptyEntries) |
      Select-Object -First 4
  )
  $normalizedParts = @()
  foreach ($part in $parts) {
    $numericPart = 0
    if ([int]::TryParse($part, [ref]$numericPart)) {
      $normalizedParts += [Math]::Max(0, $numericPart)
    } else {
      $normalizedParts += 0
    }
  }
  while ($normalizedParts.Count -lt 4) {
    $normalizedParts += 0
  }
  return ($normalizedParts -join '.')
}

function Resolve-LULUvxInnoSetupCompiler {
  param([string]$WorkspaceRoot)

  if (-not [string]::IsNullOrWhiteSpace($env:LULUVX_ISCC_EXE) -and (Test-Path $env:LULUVX_ISCC_EXE -PathType Leaf)) {
    return (Resolve-Path $env:LULUVX_ISCC_EXE).Path
  }

  $command = Get-Command iscc -ErrorAction SilentlyContinue
  if ($null -ne $command) {
    return $command.Source
  }

  $innoRoot = Join-Path $WorkspaceRoot ".tools\innosetup-$innoSetupVersion"
  $isccPath = Get-ChildItem -Path $innoRoot -Filter "ISCC.exe" -Recurse -File -ErrorAction SilentlyContinue | Select-Object -First 1
  if ($null -ne $isccPath) {
    return $isccPath.FullName
  }

  $packagePath = Join-Path $WorkspaceRoot ".tools\Tools.InnoSetup.$innoSetupVersion.nupkg"
  New-Item -ItemType Directory -Force (Split-Path -Parent $packagePath) | Out-Null
  if (-not (Test-Path $packagePath -PathType Leaf)) {
    Invoke-WebRequest "https://www.nuget.org/api/v2/package/Tools.InnoSetup/$innoSetupVersion" -OutFile $packagePath
  }
  if (Test-Path $innoRoot) {
    Remove-Item $innoRoot -Recurse -Force
  }
  New-Item -ItemType Directory -Force $innoRoot | Out-Null
  Add-Type -AssemblyName System.IO.Compression.FileSystem
  [System.IO.Compression.ZipFile]::ExtractToDirectory($packagePath, $innoRoot)

  $isccPath = Get-ChildItem -Path $innoRoot -Filter "ISCC.exe" -Recurse -File -ErrorAction SilentlyContinue | Select-Object -First 1
  if ($null -eq $isccPath) {
    throw "Inno Setup package extraction completed, but ISCC.exe was not found under $innoRoot"
  }

  return $isccPath.FullName
}

function Ensure-LULUvxVcRedist {
  param([string]$DestinationPath)

  if (Test-Path $DestinationPath -PathType Leaf) {
    return (Resolve-Path $DestinationPath).Path
  }

  New-Item -ItemType Directory -Force (Split-Path -Parent $DestinationPath) | Out-Null
  Invoke-WebRequest "https://aka.ms/vs/17/release/vc_redist.x64.exe" -OutFile $DestinationPath
  return (Resolve-Path $DestinationPath).Path
}

if (-not (Test-Path $dotnet)) {
  throw ".NET SDK was not found at $dotnet"
}
if (-not (Test-Path $projectPath)) {
  throw "Project file was not found at $projectPath"
}
if ([string]::IsNullOrWhiteSpace($Version)) {
  $Version = Get-LULUvxProductVersion -ProjectFilePath $projectPath
}
$versionInfo = Get-LULUvxWindowsVersionInfo -Version $Version

if (-not $SkipPublish) {
  if (Test-Path $tempPublish) {
    Remove-Item $tempPublish -Recurse -Force
  }

  & $dotnet publish $projectPath `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=false `
    -p:PublishReadyToRun=true `
    -o $tempPublish

  if (Test-Path $publishRoot) {
    Remove-Item $publishRoot -Recurse -Force
  }

  Copy-Item $tempPublish $publishRoot -Recurse
  Remove-LULUvxUserStateArtifacts -Root $publishRoot
  $productAssets = Copy-LULUvxProductAssets -RepoRoot $workspaceRoot -DestinationRoot $publishRoot
  Sync-LULUvxOnboardingAudioAssets -RepoRoot $workspaceRoot -DestinationRoot (Join-Path $publishRoot "OnboardingAssets\Audio")
  $runtimeSource = Sync-LULUvxBundledSingerRuntime -RepoRoot $workspaceRoot -DestinationRoot (Join-Path $publishRoot "Dependencies\Rvc") -RuntimeIdentifier "win-x64"
} else {
  if (-not (Test-Path $publishRoot)) {
    throw "SkipPublish was specified, but the existing publish root was not found at $publishRoot"
  }
  $productAssets = [PSCustomObject]@{
    SingerSource = (Resolve-LULUvxBuiltInSingerSource -RepoRoot $workspaceRoot)
    TemplateSource = (Resolve-LULUvxDefaultTemplateSource -RepoRoot $workspaceRoot)
  }
  $runtimeSource = Resolve-LULUvxBundledSingerRuntimeSource -RepoRoot $workspaceRoot -RuntimeIdentifier "win-x64"
}

New-Item -ItemType Directory -Force $releaseRoot | Out-Null
$zipPath = Join-Path $releaseRoot "LULUvx-win-x64.zip"
if (-not $SkipZip) {
  if (Test-Path $zipPath) {
    Remove-Item $zipPath -Force
  }
  Compress-Archive -Path (Join-Path $publishRoot "*") -DestinationPath $zipPath
} elseif (-not (Test-Path $zipPath)) {
  throw "SkipZip was specified, but the existing zip release was not found at $zipPath"
}

if (Test-Path $installerPath) {
  Remove-Item $installerPath -Force
}

$iscc = Resolve-LULUvxInnoSetupCompiler -WorkspaceRoot $workspaceRoot
$vcRedist = Ensure-LULUvxVcRedist -DestinationPath $vcRedistPath
Push-Location $workspaceRoot
try {
  & $iscc `
    "/DPRODUCT_VERSION=$Version" `
    "/DPRODUCT_VERSION_INFO=$versionInfo" `
    "/DPAYLOAD_ROOT=$publishRoot" `
    "/DWORKSPACE_ROOT=$workspaceRoot" `
    "/DPRODUCT_EXECUTABLE=LULUvx.exe" `
    "/DPRODUCT_OUTPUT_DIR=$releaseRoot" `
    "/DPRODUCT_OUTPUT_BASENAME=LULUvx-Setup-win-x64" `
    "/DVC_REDIST_PATH=$vcRedist" `
    "scripts\LULUvxInstaller.iss"
  if ($LASTEXITCODE -ne 0) {
    throw "Inno Setup compiler failed with exit code $LASTEXITCODE"
  }
} finally {
  Pop-Location
}

Write-Output "Published self-contained LULUvx release to $publishRoot"
Write-Output "Packaged built-in singer from $($productAssets.SingerSource)"
Write-Output "Packaged default template from $($productAssets.TemplateSource)"
if ($SkipZip) {
  Write-Output "Reused existing zip release at $zipPath"
} else {
  Write-Output "Packaged zip release at $zipPath"
}
Write-Output "Packaged single-file installer release at $installerPath"
Write-Output "Packaged bundled singer runtime from $runtimeSource"
