function Join-LULUvxPath {
  param(
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]]$Segments
  )

  if ($null -eq $Segments -or $Segments.Count -eq 0) {
    return ""
  }

  return [System.IO.Path]::Combine($Segments)
}

$script:BundledSingerRuntimeDirectories = @(
  "configs",
  "i18n",
  "lib",
  (Join-LULUvxPath "logs" "mute"),
  "runtime",
  "torchcrepe",
  "train"
)

$script:BundledSingerRuntimeCommonFiles = @(
  "config.py",
  "extract_f0_print.py",
  "extract_feature_print.py",
  "hubert_base.pt",
  "i18n.py",
  "infer_batch_rvc.py",
  "my_utils.py",
  "rmvpe.pt",
  "rmvpe.py",
  "slicer2.py",
  "train_nsf_sim_cache_sid_load_pretrain.py",
  "trainset_preprocess_pipeline_print.py",
  "vc_infer_pipeline.py"
)

$script:BundledSingerRuntimeOptionalFiles = @(
  "ffmpeg",
  "ffmpeg.exe",
  "ffprobe",
  "ffprobe.exe",
  "guidml.py",
  "stftpitchshift",
  "stftpitchshift.exe",
  "stftpitchshift.lib"
)

$script:StarstruckStemFileNames = @(
  "Starstruck acapella.wav",
  "Starstruck INST.wav"
)

function Get-LULUvxPlatformKindFromRuntimeIdentifier {
  param([string]$RuntimeIdentifier)

  if ([string]::IsNullOrWhiteSpace($RuntimeIdentifier)) {
    throw "A runtime identifier is required."
  }

  if ($RuntimeIdentifier -like "win-*") {
    return "Windows"
  }
  if ($RuntimeIdentifier -like "osx-*") {
    return "MacOS"
  }
  if ($RuntimeIdentifier -like "linux-*") {
    return "Linux"
  }

  throw "Unsupported runtime identifier '$RuntimeIdentifier'. Expected a win-*, osx-*, or linux-* RID."
}

function Get-LULUvxTargetFrameworkForRuntimeIdentifier {
  param([string]$RuntimeIdentifier)

  switch (Get-LULUvxPlatformKindFromRuntimeIdentifier -RuntimeIdentifier $RuntimeIdentifier) {
    "Windows" { return "net8.0-windows" }
    default { return "net8.0" }
  }
}

function Resolve-LULUvxDotnetCommand {
  param([string]$WorkspaceRoot)

  foreach ($candidate in @(
    (Join-LULUvxPath $WorkspaceRoot ".dotnet" "dotnet.exe"),
    (Join-LULUvxPath $WorkspaceRoot ".dotnet" "dotnet")
  )) {
    if (Test-Path $candidate -PathType Leaf) {
      return (Resolve-Path $candidate).Path
    }
  }

  $command = Get-Command dotnet -ErrorAction SilentlyContinue
  if ($null -ne $command) {
    return $command.Source
  }

  throw ".NET SDK was not found under $WorkspaceRoot\\.dotnet and 'dotnet' was not on PATH."
}

function Resolve-LULUvxTarCommand {
  $command = Get-Command tar -ErrorAction SilentlyContinue
  if ($null -ne $command) {
    return $command.Source
  }

  throw "'tar' was not found on PATH."
}

function Get-LULUvxRuntimeIdentifierTags {
  param([string]$RuntimeIdentifier)

  switch (Get-LULUvxPlatformKindFromRuntimeIdentifier -RuntimeIdentifier $RuntimeIdentifier) {
    "Windows" { return @($RuntimeIdentifier, "win", "windows") }
    "MacOS" { return @($RuntimeIdentifier, "osx", "macos", "mac") }
    "Linux" { return @($RuntimeIdentifier, "linux") }
    default { throw "Unsupported runtime identifier '$RuntimeIdentifier'." }
  }
}

function Get-LULUvxRuntimeSourceCandidates {
  param(
    [string]$BasePath,
    [string]$RuntimeIdentifier
  )

  if ([string]::IsNullOrWhiteSpace($BasePath)) {
    return @()
  }

  $candidates = New-Object System.Collections.Generic.List[string]
  $candidates.Add($BasePath)
  foreach ($tag in Get-LULUvxRuntimeIdentifierTags -RuntimeIdentifier $RuntimeIdentifier) {
    $candidates.Add((Join-Path $BasePath $tag))
  }
  return $candidates
}

function Test-LULUvxAnyPath {
  param(
    [string[]]$Candidates,
    [ValidateSet("Leaf", "Container")]
    [string]$PathType = "Leaf"
  )

  foreach ($candidate in $Candidates) {
    if (-not [string]::IsNullOrWhiteSpace($candidate) -and (Test-Path $candidate -PathType $PathType)) {
      return $true
    }
  }
  return $false
}

function Get-LULUvxRuntimePythonCandidates {
  param(
    [string]$RuntimeRoot,
    [string]$RuntimeIdentifier
  )

  if ([string]::IsNullOrWhiteSpace($RuntimeRoot)) {
    return @()
  }

  if ((Get-LULUvxPlatformKindFromRuntimeIdentifier -RuntimeIdentifier $RuntimeIdentifier) -eq "Windows") {
    return @(
      (Join-LULUvxPath $RuntimeRoot "runtime" "python.exe"),
      (Join-LULUvxPath $RuntimeRoot "runtime" "bin" "python.exe"),
      (Join-LULUvxPath $RuntimeRoot "python" "python.exe"),
      (Join-LULUvxPath $RuntimeRoot "venv" "Scripts" "python.exe")
    )
  }

  return @(
    (Join-LULUvxPath $RuntimeRoot "runtime" "python"),
    (Join-LULUvxPath $RuntimeRoot "runtime" "bin" "python"),
    (Join-LULUvxPath $RuntimeRoot "runtime" "bin" "python3"),
    (Join-LULUvxPath $RuntimeRoot "python" "bin" "python"),
    (Join-LULUvxPath $RuntimeRoot "python" "bin" "python3"),
    (Join-LULUvxPath $RuntimeRoot "venv" "bin" "python"),
    (Join-LULUvxPath $RuntimeRoot "venv" "bin" "python3")
  )
}

function Get-LULUvxRuntimeToolCandidates {
  param(
    [string]$RuntimeRoot,
    [string]$FileName
  )

  if ([string]::IsNullOrWhiteSpace($RuntimeRoot) -or [string]::IsNullOrWhiteSpace($FileName)) {
    return @()
  }

  return @(
    (Join-Path $RuntimeRoot $FileName),
    (Join-LULUvxPath $RuntimeRoot "runtime" $FileName),
    (Join-LULUvxPath $RuntimeRoot "runtime" "bin" $FileName),
    (Join-LULUvxPath $RuntimeRoot "ffmpeg" $FileName),
    (Join-LULUvxPath $RuntimeRoot "ffmpeg" "bin" $FileName),
    (Join-LULUvxPath $RuntimeRoot "bin" $FileName)
  )
}

function Get-LULUvxProjectPropertyValue {
  param(
    [xml]$ProjectXml,
    [string]$PropertyName,
    [string]$DefaultValue = ""
  )

  foreach ($propertyGroup in @($ProjectXml.Project.PropertyGroup)) {
    if ($null -eq $propertyGroup) {
      continue
    }
    foreach ($node in @($propertyGroup.$PropertyName)) {
      $value = [string]$node
      if (-not [string]::IsNullOrWhiteSpace($value)) {
        return $value.Trim()
      }
    }
  }

  return $DefaultValue
}

function Get-LULUvxMacBundleMetadata {
  param(
    [string]$ProjectFilePath,
    [string]$Version
  )

  if (-not (Test-Path $ProjectFilePath -PathType Leaf)) {
    throw "Project file was not found at $ProjectFilePath"
  }

  $projectXml = [xml](Get-Content -Path $ProjectFilePath -Raw)
  $resolvedVersion = if ([string]::IsNullOrWhiteSpace($Version)) {
    Get-LULUvxProjectPropertyValue -ProjectXml $projectXml -PropertyName "Version" -DefaultValue "0.0.0"
  } else {
    $Version
  }
  $contentTypeExtension = Get-LULUvxProjectPropertyValue -ProjectXml $projectXml -PropertyName "PackageId" -DefaultValue "LULUvx"

  return [PSCustomObject]@{
    BundleName = Get-LULUvxProjectPropertyValue -ProjectXml $projectXml -PropertyName "CFBundleName" -DefaultValue "LULUvx"
    BundleDisplayName = Get-LULUvxProjectPropertyValue -ProjectXml $projectXml -PropertyName "CFBundleDisplayName" -DefaultValue "LULUvx"
    BundleIdentifier = Get-LULUvxProjectPropertyValue -ProjectXml $projectXml -PropertyName "CFBundleIdentifier" -DefaultValue "com.luluvx.desktop"
    BundleVersion = $resolvedVersion
    ShortVersionString = $resolvedVersion
    PackageType = Get-LULUvxProjectPropertyValue -ProjectXml $projectXml -PropertyName "CFBundlePackageType" -DefaultValue "APPL"
    BundleSignature = Get-LULUvxProjectPropertyValue -ProjectXml $projectXml -PropertyName "CFBundleSignature" -DefaultValue "????"
    ExecutableName = Get-LULUvxProjectPropertyValue -ProjectXml $projectXml -PropertyName "CFBundleExecutable" -DefaultValue "LULUvx"
    IconFileName = Get-LULUvxProjectPropertyValue -ProjectXml $projectXml -PropertyName "CFBundleIconFile" -DefaultValue "LULUvx.icns"
    PrincipalClass = Get-LULUvxProjectPropertyValue -ProjectXml $projectXml -PropertyName "NSPrincipalClass" -DefaultValue "NSApplication"
    DocumentTypeName = "LULUvx Project File"
    DocumentExtension = "luluvx"
    DocumentTypeIdentifier = ("com.{0}.project.luluvx" -f $contentTypeExtension.ToLowerInvariant())
  }
}

function Resolve-LULUvxMacIconSource {
  param([string]$RepoRoot)

  $candidates = @(
    (Join-LULUvxPath $RepoRoot "OpenUtau-source" "OpenUtau" "Assets" "LULUvx.icns"),
    (Join-LULUvxPath $RepoRoot "OpenUtau-source" "OpenUtau" "Assets" "luluvx.icns")
  )

  foreach ($candidate in $candidates) {
    if (Test-Path $candidate -PathType Leaf) {
      return (Resolve-Path $candidate).Path
    }
  }

  throw "LULUvx macOS icon source was not found under OpenUtau-source\\OpenUtau\\Assets."
}

function Get-LULUvxMacInfoPlistValue {
  param(
    [string]$InfoPlistPath,
    [string]$Key
  )

  if (-not (Test-Path $InfoPlistPath -PathType Leaf)) {
    return $null
  }

  $infoPlist = Get-Content -Path $InfoPlistPath -Raw
  $match = [System.Text.RegularExpressions.Regex]::Match(
    $infoPlist,
    "<key>$([System.Text.RegularExpressions.Regex]::Escape($Key))</key>\s*<string>([^<]+)</string>")
  if ($match.Success) {
    return $match.Groups[1].Value
  }
  return $null
}

function New-LULUvxMacInfoPlist {
  param(
    [string]$DestinationPath,
    [object]$Metadata
  )

  $utf8NoBom = [System.Text.UTF8Encoding]::new($false)
  $plist = @"
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleDevelopmentRegion</key>
  <string>en</string>
  <key>CFBundleDisplayName</key>
  <string>$($Metadata.BundleDisplayName)</string>
  <key>CFBundleExecutable</key>
  <string>$($Metadata.ExecutableName)</string>
  <key>CFBundleIconFile</key>
  <string>$($Metadata.IconFileName)</string>
  <key>CFBundleIdentifier</key>
  <string>$($Metadata.BundleIdentifier)</string>
  <key>CFBundleInfoDictionaryVersion</key>
  <string>6.0</string>
  <key>CFBundleName</key>
  <string>$($Metadata.BundleName)</string>
  <key>CFBundlePackageType</key>
  <string>$($Metadata.PackageType)</string>
  <key>CFBundleShortVersionString</key>
  <string>$($Metadata.ShortVersionString)</string>
  <key>CFBundleSignature</key>
  <string>$($Metadata.BundleSignature)</string>
  <key>CFBundleVersion</key>
  <string>$($Metadata.BundleVersion)</string>
  <key>NSHighResolutionCapable</key>
  <true/>
  <key>NSPrincipalClass</key>
  <string>$($Metadata.PrincipalClass)</string>
  <key>CFBundleDocumentTypes</key>
  <array>
    <dict>
      <key>CFBundleTypeName</key>
      <string>$($Metadata.DocumentTypeName)</string>
      <key>CFBundleTypeExtensions</key>
      <array>
        <string>$($Metadata.DocumentExtension)</string>
      </array>
      <key>CFBundleTypeIconFile</key>
      <string>$($Metadata.IconFileName)</string>
      <key>CFBundleTypeRole</key>
      <string>Editor</string>
      <key>LSItemContentTypes</key>
      <array>
        <string>$($Metadata.DocumentTypeIdentifier)</string>
      </array>
    </dict>
  </array>
</dict>
</plist>
"@

  [System.IO.File]::WriteAllText($DestinationPath, $plist, $utf8NoBom)
}

function Resolve-LULUvxBuiltInSingerSource {
  param([string]$RepoRoot)

  $candidates = @()
  if (-not [string]::IsNullOrWhiteSpace($env:LULUVX_BUILTIN_SINGER_ROOT)) {
    $candidates += $env:LULUVX_BUILTIN_SINGER_ROOT
  }
  $candidates += Join-LULUvxPath $RepoRoot "product-assets" "Singers" "LULU"

  foreach ($candidate in $candidates) {
    if (Test-LULUvxBuiltInSingerRoot $candidate) {
      return (Resolve-Path $candidate).Path
    }
  }

  throw "Built-in LULU singer source was not found. Set LULUVX_BUILTIN_SINGER_ROOT or place the curated singer under product-assets\\Singers\\LULU."
}

function Test-LULUvxBuiltInSingerRoot {
  param([string]$Path)

  if ([string]::IsNullOrWhiteSpace($Path) -or -not (Test-Path $Path -PathType Container)) {
    return $false
  }

  foreach ($relativePath in @(
    "character.txt",
    "character.yaml",
    "oto.ini",
    "portrait.jpg",
    "presamp.ini",
    "en-xsampa.yaml"
  )) {
    if (-not (Test-Path (Join-Path $Path $relativePath) -PathType Leaf)) {
      return $false
    }
  }

  $hasWaveFile = Get-ChildItem -Path $Path -Filter "*.wav" -File -ErrorAction SilentlyContinue | Select-Object -First 1
  $hasFrqFile = Get-ChildItem -Path $Path -Filter "*.frq" -File -ErrorAction SilentlyContinue | Select-Object -First 1
  return $null -ne $hasWaveFile -and $null -ne $hasFrqFile
}

function Resolve-LULUvxDefaultTemplateSource {
  param([string]$RepoRoot)

  $candidates = @()
  if (-not [string]::IsNullOrWhiteSpace($env:LULUVX_DEFAULT_TEMPLATE_PATH)) {
    $candidates += $env:LULUVX_DEFAULT_TEMPLATE_PATH
  }
  $candidates += Join-LULUvxPath $RepoRoot "product-assets" "Templates" "default.luluvx"

  foreach ($candidate in $candidates) {
    if (-not [string]::IsNullOrWhiteSpace($candidate) -and (Test-Path $candidate -PathType Leaf)) {
      return (Resolve-Path $candidate).Path
    }
  }

  throw "Default template source was not found. Set LULUVX_DEFAULT_TEMPLATE_PATH or place the curated template at product-assets\\Templates\\default.luluvx."
}

function Copy-LULUvxProductAssets {
  param(
    [string]$RepoRoot,
    [string]$DestinationRoot
  )

  $singerSource = Resolve-LULUvxBuiltInSingerSource -RepoRoot $RepoRoot
  $templateSource = Resolve-LULUvxDefaultTemplateSource -RepoRoot $RepoRoot
  $templateTarget = Join-LULUvxPath $DestinationRoot "Templates" "default.luluvx"
  $singerTarget = Join-LULUvxPath $DestinationRoot "Singers" "LULU"

  New-Item -ItemType Directory -Force (Join-LULUvxPath $DestinationRoot "Singers") | Out-Null
  New-Item -ItemType Directory -Force (Join-LULUvxPath $DestinationRoot "Templates") | Out-Null

  if (Test-Path $singerTarget) {
    Remove-Item $singerTarget -Recurse -Force
  }

  Get-ChildItem -Path (Join-LULUvxPath $DestinationRoot "Templates") -Filter "*.ustx" -File -ErrorAction SilentlyContinue | Remove-Item -Force
  Copy-Item $singerSource $singerTarget -Recurse -Force
  Copy-Item $templateSource $templateTarget -Force
  Update-LULUvxDefaultTemplatePhonemizer -TemplatePath $templateTarget

  return [PSCustomObject]@{
    SingerSource = $singerSource
    TemplateSource = $templateSource
    TemplateTarget = $templateTarget
  }
}

function Remove-LULUvxUserStateArtifacts {
  param([string]$Root)

  foreach ($relativePath in @(
    "prefs.json",
    "SingerSetup",
    "Backups",
    "Cache",
    "Logs"
  )) {
    $targetPath = Join-Path $Root $relativePath
    if (Test-Path $targetPath) {
      Remove-Item $targetPath -Recurse -Force
    }
  }
}

function Update-LULUvxDefaultTemplatePhonemizer {
  param([string]$TemplatePath)

  $templateText = Get-Content -Path $TemplatePath -Raw
  $templateText = $templateText.Replace(
    "OpenUtau.Core.DefaultPhonemizer",
    "LULUvx.Core.DefaultPhonemizer")
  [System.IO.File]::WriteAllText($TemplatePath, $templateText)
}

function Sync-LULUvxOnboardingAudioAssets {
  param(
    [string]$RepoRoot,
    [string]$DestinationRoot
  )

  $sourceRoot = Join-LULUvxPath $RepoRoot "OpenUtau-source" "OpenUtau" "OnboardingAssets" "Audio"
  if (-not (Test-Path $sourceRoot)) {
    throw "Onboarding audio source was not found at $sourceRoot"
  }

  foreach ($fileName in $script:StarstruckStemFileNames) {
    $sourcePath = Join-Path $sourceRoot $fileName
    if (-not (Test-Path $sourcePath)) {
      throw "Required Starstruck onboarding stem was not found at $sourcePath"
    }
  }

  if (Test-Path $DestinationRoot) {
    Get-ChildItem -Path $DestinationRoot -File -ErrorAction SilentlyContinue | Remove-Item -Force
  } else {
    New-Item -ItemType Directory -Force $DestinationRoot | Out-Null
  }

  foreach ($fileName in $script:StarstruckStemFileNames) {
    Copy-Item (Join-Path $sourceRoot $fileName) (Join-Path $DestinationRoot $fileName) -Force
  }
}

function Sync-LULUvxBundledSingerRuntime {
  param(
    [string]$RepoRoot,
    [string]$DestinationRoot,
    [string]$RuntimeIdentifier = "win-x64"
  )

  $sourceRoot = Resolve-LULUvxBundledSingerRuntimeSource -RepoRoot $RepoRoot -RuntimeIdentifier $RuntimeIdentifier
  if (Test-Path $DestinationRoot) {
    Remove-Item $DestinationRoot -Recurse -Force
  }
  New-Item -ItemType Directory -Force $DestinationRoot | Out-Null

  foreach ($relativePath in $script:BundledSingerRuntimeDirectories) {
    Copy-LULUvxRuntimeEntry -SourceRoot $sourceRoot -DestinationRoot $DestinationRoot -RelativePath $relativePath
  }

  foreach ($relativePath in $script:BundledSingerRuntimeCommonFiles) {
    Copy-LULUvxRuntimeEntry -SourceRoot $sourceRoot -DestinationRoot $DestinationRoot -RelativePath $relativePath
  }

  foreach ($relativePath in $script:BundledSingerRuntimeOptionalFiles) {
    Copy-LULUvxRuntimeEntry -SourceRoot $sourceRoot -DestinationRoot $DestinationRoot -RelativePath $relativePath -Optional | Out-Null
  }

  Normalize-LULUvxBundledSingerRuntime -RuntimeRoot $DestinationRoot
  return $sourceRoot
}

function Resolve-LULUvxBundledSingerRuntimeSource {
  param(
    [string]$RepoRoot,
    [string]$RuntimeIdentifier = "win-x64"
  )

  $candidates = @()
  if (-not [string]::IsNullOrWhiteSpace($env:LULUVX_PACKAGED_RVC_RUNTIME_ROOT)) {
    $candidates += Get-LULUvxRuntimeSourceCandidates -BasePath $env:LULUVX_PACKAGED_RVC_RUNTIME_ROOT -RuntimeIdentifier $RuntimeIdentifier
  }
  foreach ($basePath in @(
    (Join-LULUvxPath $RepoRoot "bundled-runtime" "Rvc"),
    (Join-LULUvxPath $RepoRoot "OpenUtau-source" "bundled-runtime" "Rvc")
  )) {
    $candidates += Get-LULUvxRuntimeSourceCandidates -BasePath $basePath -RuntimeIdentifier $RuntimeIdentifier
  }

  foreach ($candidate in ($candidates | Select-Object -Unique)) {
    if (Test-LULUvxBundledSingerRuntimeRoot -Path $candidate -RuntimeIdentifier $RuntimeIdentifier) {
      return (Resolve-Path $candidate).Path
    }
  }

  throw "Bundled singer runtime source for $RuntimeIdentifier was not found. Set LULUVX_PACKAGED_RVC_RUNTIME_ROOT to the RID root (or a parent containing RID-specific subfolders), or place the curated runtime under bundled-runtime\\Rvc\\$RuntimeIdentifier."
}

function Test-LULUvxBundledSingerRuntimeRoot {
  param(
    [string]$Path,
    [string]$RuntimeIdentifier = "win-x64"
  )

  if ([string]::IsNullOrWhiteSpace($Path) -or -not (Test-Path $Path -PathType Container)) {
    return $false
  }

  foreach ($relativePath in @(
    "configs",
    (Join-LULUvxPath "i18n" "en_US.json"),
    "hubert_base.pt",
    "rmvpe.pt",
    (Join-LULUvxPath "logs" "mute"),
    "trainset_preprocess_pipeline_print.py",
    "extract_f0_print.py",
    "extract_feature_print.py",
    "train_nsf_sim_cache_sid_load_pretrain.py",
    "vc_infer_pipeline.py"
  )) {
    if (-not (Test-Path (Join-Path $Path $relativePath))) {
      return $false
    }
  }

  if (-not (Test-LULUvxAnyPath -Candidates (Get-LULUvxRuntimePythonCandidates -RuntimeRoot $Path -RuntimeIdentifier $RuntimeIdentifier) -PathType Leaf)) {
    return $false
  }

  $toolExtension = if ((Get-LULUvxPlatformKindFromRuntimeIdentifier -RuntimeIdentifier $RuntimeIdentifier) -eq "Windows") {
    ".exe"
  } else {
    ""
  }

  if (-not (Test-LULUvxAnyPath -Candidates (Get-LULUvxRuntimeToolCandidates -RuntimeRoot $Path -FileName ("ffmpeg{0}" -f $toolExtension)) -PathType Leaf)) {
    return $false
  }

  if (-not (Test-LULUvxAnyPath -Candidates (Get-LULUvxRuntimeToolCandidates -RuntimeRoot $Path -FileName ("ffprobe{0}" -f $toolExtension)) -PathType Leaf)) {
    return $false
  }

  return $true
}

function Copy-LULUvxRuntimeEntry {
  param(
    [string]$SourceRoot,
    [string]$DestinationRoot,
    [string]$RelativePath,
    [switch]$Optional
  )

  $sourcePath = Join-Path $SourceRoot $RelativePath
  if (-not (Test-Path $sourcePath)) {
    if ($Optional) {
      return $false
    }
    throw "Bundled singer runtime entry was not found at $sourcePath"
  }

  $destinationPath = Join-Path $DestinationRoot $RelativePath
  $destinationParent = Split-Path -Parent $destinationPath
  if (-not [string]::IsNullOrWhiteSpace($destinationParent)) {
    New-Item -ItemType Directory -Force $destinationParent | Out-Null
  }

  Copy-Item $sourcePath $destinationPath -Recurse -Force
  return $true
}

function Normalize-LULUvxBundledSingerRuntime {
  param([string]$RuntimeRoot)

  $extractF0Path = Join-Path $RuntimeRoot "extract_f0_print.py"
  $extractFeaturePath = Join-Path $RuntimeRoot "extract_feature_print.py"
  $utf8NoBom = [System.Text.UTF8Encoding]::new($false)

  New-Item -ItemType Directory -Force -Path (Join-Path $RuntimeRoot "weights") | Out-Null

  if (Test-Path $extractF0Path) {
    $originalText = Get-Content -Path $extractF0Path -Raw
    $updatedText = [System.Text.RegularExpressions.Regex]::Replace(
      $originalText,
      "(?m)^sys\.path\.append\(r'D:\\RVC-beta0717'\)\r?\n?",
      "")
    if ($updatedText -ne $originalText) {
      [System.IO.File]::WriteAllText($extractF0Path, $updatedText, $utf8NoBom)
    }
  }

  if (Test-Path $extractFeaturePath) {
    $originalText = Get-Content -Path $extractFeaturePath -Raw
    $newLine = if ($originalText.Contains("`r`n")) { "`r`n" } else { "`n" }
    $updatedText = $originalText.Replace(
      "if device not in [""mps"", ""cpu""]:$newLine    model = model.half()$newLine",
      "model = model.float()$newLine")
    $updatedText = $updatedText.Replace(
      """source"": feats.half().to(device)$newLine                    if device not in [""mps"", ""cpu""]$newLine                    else feats.to(device),",
      """source"": feats.float().to(device),")
    $updatedText = [System.Text.RegularExpressions.Regex]::Replace(
      $updatedText,
      '(?m)^if device not in \[""mps"", ""cpu""\]:\r?\n\s+model = model\.half\(\)\r?\n',
      "model = model.float()$newLine")
    $updatedText = [System.Text.RegularExpressions.Regex]::Replace(
      $updatedText,
      '"source": feats\.half\(\)\.to\(device\)\s*if device not in \[""mps"", ""cpu""\]\s*else feats\.to\(device\),',
      '"source": feats.float().to(device),')
    if ($updatedText -ne $originalText) {
      [System.IO.File]::WriteAllText($extractFeaturePath, $updatedText, $utf8NoBom)
    }
  }

  $myUtilsPath = Join-Path $RuntimeRoot "my_utils.py"
  if (Test-Path $myUtilsPath) {
    $originalText = Get-Content -Path $myUtilsPath -Raw
    $updatedText = $originalText
    $updatedText = [System.Text.RegularExpressions.Regex]::Replace(
      $updatedText,
      "(?m)^        conn = sqlite3\.connect\('TEMP/db:cachedb\?mode=memory&cache=shared', check_same_thread=False\)\r?\n",
      "        conn = None`r`n")
    $updatedText = [System.Text.RegularExpressions.Regex]::Replace(
      $updatedText,
      "(?m)^        cursor = conn\.cursor\(\)\r?\n",
      "")
    $updatedText = [System.Text.RegularExpressions.Regex]::Replace(
      $updatedText,
      '(?m)^        cursor\.execute\("SELECT Quefrency, Timbre, DoFormant FROM formant_data"\)\r?\n',
      "")
    $updatedText = [System.Text.RegularExpressions.Regex]::Replace(
      $updatedText,
      "(?m)^        Quefrency, Timbre, DoFormant = cursor\.fetchone\(\)\r?\n",
      "")
    $updatedText = [System.Text.RegularExpressions.Regex]::Replace(
      $updatedText,
      "(?m)^    conn\.close\(\)\r?\n",
      "    if conn is not None:`r`n        conn.close()`r`n")
    if ($updatedText -ne $originalText) {
      [System.IO.File]::WriteAllText($myUtilsPath, $updatedText, $utf8NoBom)
    }
  }

  $trainScriptPath = Join-Path $RuntimeRoot "train_nsf_sim_cache_sid_load_pretrain.py"
  if (Test-Path $trainScriptPath) {
    $originalText = Get-Content -Path $trainScriptPath -Raw
    $newLine = if ($originalText.Contains("`r`n")) { "`r`n" } else { "`n" }
    $updatedText = $originalText.Replace(
      "conn = sqlite3.connect('TEMP/db:cachedb?mode=memory&cache=shared', check_same_thread=False)",
      "conn = sqlite3.connect("":memory:"", check_same_thread=False)")
    if (-not $updatedText.Contains("CREATE TABLE IF NOT EXISTS stop_train")) {
      $updatedText = $updatedText.Replace(
        "cursor = conn.cursor()",
        "cursor = conn.cursor()$newLine    cursor.execute(""CREATE TABLE IF NOT EXISTS stop_train (stop INTEGER)"")")
    }
    if ($updatedText -ne $originalText) {
      [System.IO.File]::WriteAllText($trainScriptPath, $updatedText, $utf8NoBom)
    }
  }
}

function New-LULUvxMacAppBundle {
  param(
    [string]$WorkspaceRoot,
    [string]$PublishRoot,
    [string]$BundleRoot,
    [string]$ProjectFilePath,
    [string]$RuntimeIdentifier = "osx-arm64",
    [string]$Version
  )

  if (-not (Test-Path $PublishRoot -PathType Container)) {
    throw "Publish root was not found at $PublishRoot"
  }

  $bundleMetadata = Get-LULUvxMacBundleMetadata -ProjectFilePath $ProjectFilePath -Version $Version
  $contentsRoot = Join-Path $BundleRoot "Contents"
  $macOSRoot = Join-Path $contentsRoot "MacOS"
  $resourcesRoot = Join-Path $contentsRoot "Resources"

  if (Test-Path $BundleRoot) {
    Remove-Item $BundleRoot -Recurse -Force
  }

  New-Item -ItemType Directory -Force $macOSRoot | Out-Null
  New-Item -ItemType Directory -Force $resourcesRoot | Out-Null

  Copy-Item (Join-Path $PublishRoot "*") $macOSRoot -Recurse -Force
  Remove-LULUvxUserStateArtifacts -Root $macOSRoot
  $productAssets = Copy-LULUvxProductAssets -RepoRoot $WorkspaceRoot -DestinationRoot $macOSRoot
  Sync-LULUvxOnboardingAudioAssets -RepoRoot $WorkspaceRoot -DestinationRoot (Join-LULUvxPath $macOSRoot "OnboardingAssets" "Audio")
  $runtimeSource = Sync-LULUvxBundledSingerRuntime -RepoRoot $WorkspaceRoot -DestinationRoot (Join-LULUvxPath $macOSRoot "Dependencies" "Rvc") -RuntimeIdentifier $RuntimeIdentifier

  $iconSource = Resolve-LULUvxMacIconSource -RepoRoot $WorkspaceRoot
  Copy-Item $iconSource (Join-Path $resourcesRoot $bundleMetadata.IconFileName) -Force
  New-LULUvxMacInfoPlist -DestinationPath (Join-Path $contentsRoot "Info.plist") -Metadata $bundleMetadata
  [System.IO.File]::WriteAllText(
    (Join-Path $contentsRoot "PkgInfo"),
    ($bundleMetadata.PackageType + $bundleMetadata.BundleSignature),
    [System.Text.UTF8Encoding]::new($false))

  $executablePath = Join-Path $macOSRoot $bundleMetadata.ExecutableName
  if (-not (Test-Path $executablePath -PathType Leaf)) {
    throw "Bundle executable was not found at $executablePath"
  }

  $isWindowsHost = [System.Runtime.InteropServices.RuntimeInformation]::IsOSPlatform(
    [System.Runtime.InteropServices.OSPlatform]::Windows)
  if (-not $isWindowsHost) {
    & chmod +x $executablePath
  }

  return [PSCustomObject]@{
    BundleRoot = $BundleRoot
    ContentsRoot = $contentsRoot
    MacOSRoot = $macOSRoot
    ResourcesRoot = $resourcesRoot
    InfoPlistPath = Join-Path $contentsRoot "Info.plist"
    ExecutablePath = $executablePath
    IconSource = $iconSource
    RuntimeSource = $runtimeSource
    ProductAssets = $productAssets
    Metadata = $bundleMetadata
  }
}

function Test-LULUvxMacAppBundle {
  param(
    [string]$BundleRoot,
    [string]$RuntimeIdentifier = "osx-arm64"
  )

  if ([string]::IsNullOrWhiteSpace($BundleRoot) -or -not (Test-Path $BundleRoot -PathType Container)) {
    throw "macOS app bundle was not found at $BundleRoot"
  }

  $contentsRoot = Join-Path $BundleRoot "Contents"
  $infoPlistPath = Join-Path $contentsRoot "Info.plist"
  $pkgInfoPath = Join-Path $contentsRoot "PkgInfo"
  $macOSRoot = Join-Path $contentsRoot "MacOS"
  $resourcesRoot = Join-Path $contentsRoot "Resources"

  foreach ($requiredPath in @($contentsRoot, $infoPlistPath, $pkgInfoPath, $macOSRoot, $resourcesRoot)) {
    if (-not (Test-Path $requiredPath)) {
      throw "Required macOS bundle path was not found at $requiredPath"
    }
  }

  $bundleExecutable = Get-LULUvxMacInfoPlistValue -InfoPlistPath $infoPlistPath -Key "CFBundleExecutable"
  $bundleIdentifier = Get-LULUvxMacInfoPlistValue -InfoPlistPath $infoPlistPath -Key "CFBundleIdentifier"
  $iconFileName = Get-LULUvxMacInfoPlistValue -InfoPlistPath $infoPlistPath -Key "CFBundleIconFile"
  if ([string]::IsNullOrWhiteSpace($bundleExecutable)) {
    throw "CFBundleExecutable was not found in $infoPlistPath"
  }
  if ([string]::IsNullOrWhiteSpace($bundleIdentifier)) {
    throw "CFBundleIdentifier was not found in $infoPlistPath"
  }
  if ([string]::IsNullOrWhiteSpace($iconFileName)) {
    throw "CFBundleIconFile was not found in $infoPlistPath"
  }

  $executablePath = Join-Path $macOSRoot $bundleExecutable
  if (-not (Test-Path $executablePath -PathType Leaf)) {
    throw "Bundle executable was not found at $executablePath"
  }

  $iconPath = Join-Path $resourcesRoot $iconFileName
  if (-not (Test-Path $iconPath -PathType Leaf)) {
    throw "Bundle icon was not found at $iconPath"
  }

  foreach ($requiredPath in @(
    (Join-LULUvxPath $macOSRoot "Templates" "default.luluvx"),
    (Join-LULUvxPath $macOSRoot "Singers" "LULU" "character.txt"),
    (Join-LULUvxPath $macOSRoot "Singers" "LULU" "character.yaml"),
    (Join-LULUvxPath $macOSRoot "OnboardingAssets" "Audio" "Starstruck acapella.wav"),
    (Join-LULUvxPath $macOSRoot "OnboardingAssets" "Audio" "Starstruck INST.wav"),
    (Join-LULUvxPath $macOSRoot "Tools" "Rvc" "run-rvc-infer.py"),
    (Join-LULUvxPath $macOSRoot "Tools" "Rvc" "run-rvc-batch-infer.py")
  )) {
    if (-not (Test-Path $requiredPath)) {
      throw "Required bundled payload was not found at $requiredPath"
    }
  }

  $legacyStarstruckPath = Join-LULUvxPath $macOSRoot "OnboardingAssets" "Audio" "Starstruck.wav"
  if (Test-Path $legacyStarstruckPath -PathType Leaf) {
    throw "Unexpected legacy onboarding mix was found at $legacyStarstruckPath"
  }

  $runtimeRoot = Join-LULUvxPath $macOSRoot "Dependencies" "Rvc"
  if (-not (Test-LULUvxBundledSingerRuntimeRoot -Path $runtimeRoot -RuntimeIdentifier $RuntimeIdentifier)) {
    throw "Bundled singer runtime payload was not valid at $runtimeRoot"
  }

  return [PSCustomObject]@{
    BundleRoot = $BundleRoot
    BundleIdentifier = $bundleIdentifier
    ExecutablePath = $executablePath
    IconPath = $iconPath
    RuntimeRoot = $runtimeRoot
    InfoPlistPath = $infoPlistPath
  }
}
