#requires -Version 5.1
param(
    [Parameter(ParameterSetName = 'msix')][string]$MsixPath,
    [Parameter(ParameterSetName = 'manifest')][string]$ManifestPath,
    [string]$EvidencePath
)
$ErrorActionPreference = 'Stop'
if (-not $MsixPath -and -not $ManifestPath) { throw 'Specificare MsixPath o ManifestPath.' }
$unpack = Join-Path ([IO.Path]::GetTempPath()) ('flix-sparse-validate-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $unpack -Force | Out-Null
try {
    if ($ManifestPath) {
        Copy-Item -LiteralPath $ManifestPath -Destination (Join-Path $unpack 'AppxManifest.xml') -Force
    }
    else {
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        [IO.Compression.ZipFile]::ExtractToDirectory($MsixPath, $unpack)
    }
    $manifest = Join-Path $unpack 'AppxManifest.xml'
    if (-not (Test-Path -LiteralPath $manifest)) { throw 'AppxManifest.xml assente nel pacchetto.' }
    $text = Get-Content -LiteralPath $manifest -Raw
    $errors = @()
    if ($text -notmatch 'ProcessorArchitecture="neutral"') { $errors += 'ProcessorArchitecture non neutral' }
    if ($text -notmatch '<uap10:AllowExternalContent>\s*true\s*</uap10:AllowExternalContent>') { $errors += 'AllowExternalContent mancante o non true' }
    if ($text -notmatch 'uap10:TrustLevel="mediumIL"') { $errors += 'TrustLevel mediumIL assente' }
    if ($text -notmatch 'uap10:RuntimeBehavior="win32App"') { $errors += 'RuntimeBehavior win32App assente' }
    if ($text -notmatch 'MinVersion="10\.0\.19041\.0"') { $errors += 'MinVersion Win10 22H2 non trovato' }
    $ver = if ($text -match 'Identity[^>]*Version="([^"]+)"') { $matches[1] } else { '?' }
    $pub = if ($text -match 'Publisher="([^"]+)"') { $matches[1] } else { '?' }
    $name = if ($text -match 'Identity Name="([^"]+)"') { $matches[1] } else { '?' }
    $appId = if ($text -match '<Application Id="([^"]+)"') { $matches[1] } else { '?' }
    $result = [pscustomobject]@{
        msix = $MsixPath
        version = $ver
        publisher = $pub
        packageName = $name
        applicationId = $appId
        errors = $errors
        pass = ($errors.Count -eq 0)
    }
    if ($EvidencePath) {
        New-Item -ItemType Directory -Path (Split-Path $EvidencePath -Parent) -Force | Out-Null
        $result | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $EvidencePath -Encoding UTF8
        Copy-Item -LiteralPath $manifest -Destination ($EvidencePath + '.AppxManifest.xml') -Force
    }
    if (-not $result.pass) { throw ($errors -join '; ') }
    Write-Output ("VALIDATE_PASS version=$ver arch=neutral")
}
finally {
    Remove-Item -LiteralPath $unpack -Recurse -Force -ErrorAction SilentlyContinue
}