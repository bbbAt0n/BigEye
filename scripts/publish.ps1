# Builds the release zips for GitHub Releases.
#
#   powershell -ExecutionPolicy Bypass -File scripts\publish.ps1
#
# Makes two zips in artifacts\:
#   BigEye-<version>-win-x64.zip               needs the .NET 8 Desktop Runtime (small)
#   BigEye-<version>-win-x64-self-contained.zip  includes .NET, runs anywhere (bigger)
# Each zip holds the app plus LICENSE, MASCOT-LICENSE.md, THIRD-PARTY-NOTICES.md and licenses\.
# It publishes into artifacts\, not bin\, so it works while the overlay is running.

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'src\HardwareOverlay\HardwareOverlay.csproj'
$out = Join-Path $root 'artifacts'

[xml]$csproj = Get-Content $project
$version = ($csproj.Project.PropertyGroup | Where-Object { $_.Version } | Select-Object -First 1).Version
if (-not $version) { throw 'No <Version> in the project file.' }

if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory -Path $out | Out-Null

$variants = @(
    @{ Name = "BigEye-$version-win-x64"; SelfContained = 'false' },
    @{ Name = "BigEye-$version-win-x64-self-contained"; SelfContained = 'true' }
)

foreach ($v in $variants) {
    $dir = Join-Path $out $v.Name
    Write-Host "Publishing $($v.Name) ..."
    dotnet publish $project -c Release -r win-x64 --self-contained $($v.SelfContained) `
        -p:DebugType=None -p:DebugSymbols=false -o $dir -nologo -v q
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed for $($v.Name)." }

    foreach ($f in 'LICENSE', 'MASCOT-LICENSE.md', 'THIRD-PARTY-NOTICES.md', 'README.md') {
        Copy-Item (Join-Path $root $f) $dir
    }
    Copy-Item (Join-Path $root 'licenses') (Join-Path $dir 'licenses') -Recurse

    $zip = "$dir.zip"
    Compress-Archive -Path (Join-Path $dir '*') -DestinationPath $zip -CompressionLevel Optimal
    $hash = (Get-FileHash $zip -Algorithm SHA256).Hash
    "{0}  {1}" -f $hash, (Split-Path $zip -Leaf) | Add-Content (Join-Path $out 'SHA256SUMS.txt')
    Write-Host ("  {0}  {1:N1} MB" -f (Split-Path $zip -Leaf), ((Get-Item $zip).Length / 1MB))
}

Write-Host "Done. Upload the zips and SHA256SUMS.txt from $out to the GitHub release."
