$ErrorActionPreference = "Stop"

$workspaceRoot = Split-Path -Parent $PSCommandPath
$pythonExe = "D:\LuluX\tmp\venvs\rvc310\Scripts\python.exe"

if (-not (Test-Path $pythonExe)) {
  throw "Python runtime was not found at $pythonExe"
}

& $pythonExe (Join-Path $workspaceRoot "scripts\build_clean_lulu_bank.py")
