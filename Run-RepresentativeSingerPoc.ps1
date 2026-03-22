$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$project = Join-Path $repoRoot "OpenUtau-source\OpenUtau.PocRunner\OpenUtau.PocRunner.csproj"
$outputRoot = Join-Path $repoRoot "poc-output"

& (Join-Path $repoRoot ".dotnet\dotnet.exe") run --project $project -- `
  --rvc-root "D:\RVC\Mangio-RVC-v23.7.0" `
  --model "D:\RVC\Mangio-RVC-v23.7.0\weights\lufinal.pth" `
  --source-singer "C:\Users\sadne\Desktop\OpenUTAU\Singers\LULU" `
  --name "LULUvx POC Voice" `
  --portrait "C:\Users\sadne\Desktop\OpenUTAU\Singers\LULU\portrait.jpg" `
  --output-root $outputRoot
