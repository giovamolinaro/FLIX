#requires -Version 5.1
# Gate: ogni risorsa Assets del manifest sparse deve esistere nel payload esterno.
param(
    [Parameter(Mandatory = $true)][string]$PayloadRoot,
    [Parameter(Mandatory = $true)][string]$SparseMsix,
    [string]$EvidencePath
)
$ErrorActionPreference = 'Stop'
$payloadRoot = [IO.Path]::GetFullPath($PayloadRoot)
$assetsDir = Join-Path $payloadRoot 'Assets'
if (-not (Test-Path -LiteralPath $assetsDir)) { throw "Cartella Assets assente nel payload: $assetsDir" }
Add-Type -AssemblyName System.IO.Compression.FileSystem
$unpack = Join-Path ([IO.Path]::GetTempPath()) ('flix-asset-gate-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $unpack -Force | Out-Null
try {
    [IO.Compression.ZipFile]::ExtractToDirectory($SparseMsix, $unpack)
    $manifest = Get-Content -LiteralPath (Join-Path $unpack 'AppxManifest.xml') -Raw
    $refs = [regex]::Matches($manifest, 'Assets\\([^"\\]+\.(?:png|jpg))') | ForEach-Object { $_.Groups[1].Value } | Select-Object -Unique
    $missing = @()
    $small = @()
    foreach ($name in $refs) {
        $path = Join-Path $assetsDir $name
        if (-not (Test-Path -LiteralPath $path)) {
            $alt = $null
            if ($name -match '^Square44x44Logo\.altform-unplated_targetsize-(\d+)\.png$') {
                $alt = Join-Path $assetsDir ("Square44x44Logo.targetsize-{0}_altform-unplated.png" -f $matches[1])
            }
            elseif ($name -match '^Square44x44Logo\.targetsize-(\d+)_altform-unplated\.png$') {
                $alt = Join-Path $assetsDir ("Square44x44Logo.altform-unplated_targetsize-{0}.png" -f $matches[1])
            }
            if (-not $alt -or -not (Test-Path -LiteralPath $alt)) { $missing += $name; continue }
            $path = $alt
        }
        if ((Get-Item -LiteralPath $path).Length -le 64) { $small += $name }
    }
    $extCount = (Get-ChildItem -LiteralPath $assetsDir -File).Count
    $result = [pscustomobject]@{
        payloadRoot = $payloadRoot
        sparseMsix = $SparseMsix
        manifestAssetRefs = $refs.Count
        externalAssetFiles = $extCount
        missing = $missing
        placeholder = $small
        pass = ($missing.Count -eq 0 -and $small.Count -eq 0 -and $extCount -ge 3)
    }
    if ($EvidencePath) {
        New-Item -ItemType Directory -Path (Split-Path $EvidencePath -Parent) -Force | Out-Null
        $result | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $EvidencePath -Encoding UTF8
    }
    if (-not $result.pass) {
        throw "Gate Assets FAIL missing=$($missing.Count) placeholder=$($small.Count) files=$extCount"
    }
    Write-Output "SPARSE_EXTERNAL_ASSETS_PASS refs=$($refs.Count) files=$extCount"
}
finally {
    Remove-Item -LiteralPath $unpack -Recurse -Force -ErrorAction SilentlyContinue
}