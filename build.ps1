$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
dotnet run --project tests -c Release
if ($LASTEXITCODE) { throw "Tests failed" }
$stage = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString())
dotnet publish src -r win-x64 --self-contained true -c Release -o $stage -p:DebugType=None
if ($LASTEXITCODE -or !(Test-Path "$stage/Start.exe")) { throw "Publish failed" }
if (Test-Path out) { throw "Move the existing out directory first." }
New-Item -ItemType Directory out, out/engine, out/models | Out-Null
Copy-Item "$stage/*" out -Recurse
Copy-Item README.md out
"llama-server.exe + DLLs" | Set-Content out/engine/README.txt
"GGUF" | Set-Content out/models/README.txt
Remove-Item $stage -Recurse -Force
