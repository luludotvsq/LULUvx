param(
  [string]$InstallerPath = (Join-Path $PSScriptRoot "..\dist\releases\LULUvx-Setup-win-x64.exe"),
  [string]$SmokeRoot = (Join-Path $PSScriptRoot "..\tmp\installer-smoke")
)

$ErrorActionPreference = "Stop"

function Assert-LULUvxPathExists {
  param(
    [string]$Path,
    [string]$Label
  )

  if (-not (Test-Path $Path)) {
    throw "$Label was not found at $Path"
  }
}

function Remove-LULUvxSafeRegistryKey {
  param(
    [string]$Path,
    [string]$OwnedDefaultValue = "",
    [string]$RequiredMissingPath = ""
  )

  if (-not (Test-Path $Path)) {
    return
  }

  $item = Get-Item $Path
  if ($item.Property.Count -eq 0 -and $item.SubKeyCount -eq 0) {
    Remove-Item $Path -Recurse -Force
    return
  }

  $defaultValue = $null
  if ($item.Property -contains "(default)") {
    $defaultValue = (Get-ItemProperty $Path)."(default)"
  }
  if (
    -not [string]::IsNullOrWhiteSpace($OwnedDefaultValue) -and
    $defaultValue -eq $OwnedDefaultValue -and
    $item.SubKeyCount -eq 0 -and
    (
      [string]::IsNullOrWhiteSpace($RequiredMissingPath) -or
      -not (Test-Path $RequiredMissingPath)
    )
  ) {
    Remove-Item $Path -Recurse -Force
    return
  }

  throw "Registry path $Path already exists with real values. Smoke verification would overwrite local state."
}

$resolvedInstallerPath = (Resolve-Path $InstallerPath).Path
$resolvedSmokeRoot = [System.IO.Path]::GetFullPath($SmokeRoot)
$incomingRoot = Join-Path $resolvedSmokeRoot "incoming"
$installRoot = Join-Path $resolvedSmokeRoot "install"
$installLogPath = Join-Path $resolvedSmokeRoot "install.log"
$uninstallLogPath = Join-Path $resolvedSmokeRoot "uninstall.log"
$copiedInstallerPath = Join-Path $incomingRoot "LULUvx-Setup-win-x64.exe"
$fileAssociationPath = "HKCU:\Software\Classes\.luluvx"
$fileAssociationClassPath = "HKCU:\Software\Classes\LULUvxFile"
$startMenuShortcutPath = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\LULUvx.lnk"

Remove-LULUvxSafeRegistryKey -Path $fileAssociationPath -OwnedDefaultValue "LULUvxFile" -RequiredMissingPath $fileAssociationClassPath
Remove-LULUvxSafeRegistryKey -Path $fileAssociationClassPath

if (Test-Path $resolvedSmokeRoot) {
  Remove-Item $resolvedSmokeRoot -Recurse -Force
}

New-Item -ItemType Directory -Force $incomingRoot | Out-Null
New-Item -ItemType Directory -Force $installRoot | Out-Null
Copy-Item $resolvedInstallerPath $copiedInstallerPath -Force

$installArguments = @(
  "/CURRENTUSER",
  "/VERYSILENT",
  "/SUPPRESSMSGBOXES",
  "/SP-",
  "/NORESTART",
  "/DIR=$installRoot",
  "/LOG=$installLogPath"
)
$installProcess = Start-Process -FilePath $copiedInstallerPath -ArgumentList $installArguments -PassThru -Wait
if ($installProcess.ExitCode -ne 0) {
  throw "Installer exited with code $($installProcess.ExitCode). See $installLogPath"
}

if (Test-Path (Join-Path $incomingRoot "LULUvx-win-x64.zip")) {
  throw "Smoke test directory unexpectedly contains a sidecar zip."
}

Assert-LULUvxPathExists -Path (Join-Path $installRoot "LULUvx.exe") -Label "Installed app executable"
Assert-LULUvxPathExists -Path (Join-Path $installRoot "Templates\default.luluvx") -Label "Installed default template"
Assert-LULUvxPathExists -Path (Join-Path $installRoot "Singers\LULU\character.txt") -Label "Installed built-in singer"
Assert-LULUvxPathExists -Path (Join-Path $installRoot "OnboardingAssets\Audio\Starstruck acapella.wav") -Label "Installed Starstruck acapella stem"
Assert-LULUvxPathExists -Path (Join-Path $installRoot "OnboardingAssets\Audio\Starstruck INST.wav") -Label "Installed Starstruck instrumental stem"
Assert-LULUvxPathExists -Path (Join-Path $installRoot "Dependencies\Rvc\runtime\python.exe") -Label "Installed bundled singer runtime"
Assert-LULUvxPathExists -Path $fileAssociationPath -Label "Per-user .luluvx file association"
Assert-LULUvxPathExists -Path $fileAssociationClassPath -Label "Per-user LULUvx file-class registration"
Assert-LULUvxPathExists -Path $startMenuShortcutPath -Label "Per-user Start Menu shortcut"

$uninstallerPath = Join-Path $installRoot "unins000.exe"
Assert-LULUvxPathExists -Path $uninstallerPath -Label "Installed uninstaller"

$uninstallArguments = @(
  "/VERYSILENT",
  "/SUPPRESSMSGBOXES",
  "/NORESTART",
  "/LOG=$uninstallLogPath"
)
$uninstallProcess = Start-Process -FilePath $uninstallerPath -ArgumentList $uninstallArguments -PassThru -Wait
if ($uninstallProcess.ExitCode -ne 0) {
  throw "Uninstaller exited with code $($uninstallProcess.ExitCode). See $uninstallLogPath"
}

if (Test-Path (Join-Path $installRoot "LULUvx.exe")) {
  throw "The installer smoke root still contains LULUvx.exe after uninstall."
}
if (Test-Path $fileAssociationPath) {
  throw "The per-user .luluvx file association still exists after uninstall."
}
if (Test-Path $fileAssociationClassPath) {
  throw "The per-user LULUvx file-class registration still exists after uninstall."
}
if (Test-Path $startMenuShortcutPath) {
  throw "The per-user Start Menu shortcut still exists after uninstall."
}

[PSCustomObject]@{
  InstallerPath = $copiedInstallerPath
  InstallRoot = $installRoot
  InstallLogPath = $installLogPath
  UninstallLogPath = $uninstallLogPath
}
