#requires -Version 5.1
param(
    [Parameter(Mandatory = $true)][string]$Output,
    [string]$SourceBuild,
    [ValidateSet('build-6', 'build-7', 'build-8', 'build-9', 'build-installer-mf03')][string]$BuildLabel = 'build-9'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
if (-not $SourceBuild) {
    $SourceBuild = Join-Path $root 'app'
}
if (-not (Test-Path -LiteralPath (Join-Path $SourceBuild 'Flix.dll'))) {
    & (Join-Path $PSScriptRoot 'Build.ps1') -Output $SourceBuild
}
$dest = [IO.Path]::GetFullPath($Output)
if (Test-Path -LiteralPath $dest) { throw 'Cartella destinazione già presente: ' + $dest }
New-Item -ItemType Directory -Path $dest -Force | Out-Null
Copy-Item -Path (Join-Path $SourceBuild '*') -Destination $dest -Recurse -Force
$contractsDest = Join-Path $dest 'contracts'
New-Item -ItemType Directory -Path $contractsDest -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $root 'contracts\engine-catalog.json') -Destination $contractsDest -Force
$scriptDest = Join-Path $dest 'scripts'
New-Item -ItemType Directory -Path (Join-Path $scriptDest 'lib'),(Join-Path $scriptDest 'runtime') -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Setup.ps1'),(Join-Path $PSScriptRoot 'Launch-Flix.ps1') -Destination $scriptDest -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'lib\FlixSetup.Library.ps1') -Destination (Join-Path $scriptDest 'lib') -Force
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'runtime\dotnet-install.ps1') -Destination (Join-Path $scriptDest 'runtime') -Force
$genLab = Join-Path $env:TEMP ('flix-manifest-' + [Guid]::NewGuid().ToString('N'))
$genPayload = Join-Path $genLab 'Programs\Flix'
$genData = Join-Path $genLab 'Flix'
New-Item -ItemType Directory -Path $genPayload -Force | Out-Null
$dotnet = Join-Path ${env:ProgramFiles} 'dotnet\dotnet.exe'
& $dotnet (Join-Path $dest 'Flix.dll') '--setup-install', '--source-payload', $dest, '--payload-root', $genPayload, '--userdata-root', $genData, '--skip-registry', '--no-menus'
if ($LASTEXITCODE -ne 0) { throw 'Generazione manifesto payload fallita.' }
$generatedManifest = Join-Path $genPayload 'flix-payload-manifest.json'
if (Test-Path -LiteralPath $generatedManifest) {
    Copy-Item -LiteralPath $generatedManifest -Destination (Join-Path $dest 'flix-payload-manifest.json') -Force
}
Remove-Item -LiteralPath $genLab -Recurse -Force -ErrorAction SilentlyContinue
$lines = @()
Get-ChildItem -LiteralPath $dest -Recurse -File | ForEach-Object {
    $rel = $_.FullName.Substring($dest.Length).TrimStart('\').Replace('\', '/')
    $hash = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash
    $lines += ('SHA256 ' + $rel + ' ' + $hash)
}
$manifestPath = Join-Path $dest ("MANIFEST-SHA256-" + $BuildLabel + '.txt')
$lines | Set-Content -LiteralPath $manifestPath -Encoding UTF8
Write-Output ('Pacchetto ' + $BuildLabel + ' in ' + $dest)
Write-Output ('Manifesto: ' + $manifestPath)