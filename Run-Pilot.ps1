$ErrorActionPreference = "Stop"

$workspaceRoot = Split-Path -Parent $PSCommandPath
$pythonExe = "D:\LuluX\tmp\venvs\rvc310\Scripts\python.exe"
$pilotOutput = Join-Path $workspaceRoot "tmp\pilot-output\LULU English RVC"

if (-not (Test-Path $pythonExe)) {
  throw "RVC Python runtime was not found at $pythonExe"
}

& $pythonExe (Join-Path $workspaceRoot "scripts\build_inventory.py")
& $pythonExe (Join-Path $workspaceRoot "scripts\batch_rvc_convert.py") --pilot-count-per-group 2
& $pythonExe (Join-Path $workspaceRoot "scripts\assemble_voicebank.py") --output-root $pilotOutput --copy-source-wavs
& $pythonExe (Join-Path $workspaceRoot "scripts\validate_voicebank.py") --output-root $pilotOutput --report (Join-Path $workspaceRoot "data\reports\pilot-validation.json") --allow-partial

Write-Host "Pilot run finished. Temporary pilot bank: $pilotOutput"
