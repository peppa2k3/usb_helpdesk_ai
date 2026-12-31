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
$version = ([xml](Get-Content src/Start.csproj -Raw)).Project.PropertyGroup.Version
$revision = if ($env:GITHUB_SHA) { $env:GITHUB_SHA } else { "local" }
@("Version=$version","Commit=$revision","Ref=$env:GITHUB_REF_NAME","Target=win-x64") |
    Set-Content out/BUILD.txt -Encoding utf8
Copy-Item CHANGELOG.md,VERSIONING.md out
Copy-Item Prepare-Offline.ps1 out
# Inventory only the fresh publish, before runtime use can write any customer data.
$root = (Resolve-Path out).Path
$inventory = [ordered]@{}
Get-ChildItem out -Recurse -File | ForEach-Object {
    $relative = $_.FullName.Substring($root.Length + 1).Replace('\','/')
    if ($relative -notmatch '^(models|engine)/' -and ($relative -match '\.dll$' -or $relative -in @('Start.exe','createdump.exe','Start.deps.json','Start.runtimeconfig.json','Prepare-Offline.ps1','README.md','VERSIONING.md','CHANGELOG.md','BUILD.txt'))) {
        $inventory[$relative] = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash
    }
}
[IO.File]::WriteAllText((Join-Path $root 'package.json'), ($inventory | ConvertTo-Json),[Text.UTF8Encoding]::new($false))
