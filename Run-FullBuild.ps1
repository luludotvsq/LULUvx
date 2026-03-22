$ErrorActionPreference = "Stop"

$workspaceRoot = Split-Path -Parent $PSCommandPath
$pythonExe = "D:\LuluX\tmp\venvs\rvc310\Scripts\python.exe"

if (-not (Test-Path $pythonExe)) {
  throw "RVC Python runtime was not found at $pythonExe"
}

& $pythonExe (Join-Path $workspaceRoot "scripts\build_inventory.py")
& $pythonExe (Join-Path $workspaceRoot "scripts\batch_rvc_convert.py") --retry-failed
& $pythonExe (Join-Path $workspaceRoot "scripts\assemble_voicebank.py")
& $pythonExe (Join-Path $workspaceRoot "scripts\validate_voicebank.py")

Write-Host "Full build finished."
