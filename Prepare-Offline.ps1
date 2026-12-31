# Run only on a trusted staging PC after checking the publisher and checksums.
param([Parameter(Mandatory)][ValidatePattern('^[A-Za-z0-9_.-]{1,60}$')][string]$RuntimeVersion,
      [string]$Root=$PSScriptRoot)
$ErrorActionPreference='Stop'
if (!(Test-Path -LiteralPath "$Root/engine/llama-server.exe" -PathType Leaf)) { throw "Missing llama-server.exe" }
if (!(Get-ChildItem -LiteralPath "$Root/models" -Filter '*.gguf' -File)) { throw "Missing GGUF" }
$files=[ordered]@{}
foreach ($folder in 'engine','models') {
    foreach ($f in Get-ChildItem -LiteralPath "$Root/$folder" -Force | Sort-Object Name) {
        if ($f.PSIsContainer -or ($f.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Expected regular files only" }
        $files["$folder/$($f.Name)"]=(Get-FileHash -LiteralPath $f.FullName -Algorithm SHA256).Hash
    }
}
$doc=[ordered]@{ Schema=1; RuntimeVersion=$RuntimeVersion; Target='win-x64'; Hashes=$files }
$path=Join-Path $Root 'offline.json'
[IO.File]::WriteAllText($path,($doc | ConvertTo-Json -Depth 4),[Text.UTF8Encoding]::new($false))
Write-Host "Keep this SHA-256 separately from the USB. Supply it to Start.exe at each session."
(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
