#requires -Version 5.1
param(
    [Parameter(Mandatory = $true)][string]$PayloadRoot,
    [string]$EvidencePath
)
$ErrorActionPreference = 'Stop'
$payloadRoot = [IO.Path]::GetFullPath($PayloadRoot)
$manifests = Get-ChildItem -LiteralPath $payloadRoot -Filter 'MANIFEST-SHA256-*.txt' -File | Sort-Object Name -Descending
if ($manifests.Count -eq 0) { throw 'Manifest SHA256 assente nel payload.' }
$manifestPath = $manifests[0].FullName
$lines = Get-Content -LiteralPath $manifestPath | Where-Object { $_ -match '^SHA256 ' }
$expected = @{}
foreach ($line in $lines) {
    if ($line -match '^SHA256 (.+) ([0-9A-F]{64})$') {
        $expected[$matches[1].Replace('/', '\')] = $matches[2]
    }
}
$missing = @()
$mismatch = @()
$extra = @()
$onDisk = Get-ChildItem -LiteralPath $payloadRoot -Recurse -File | ForEach-Object {
    $rel = $_.FullName.Substring($payloadRoot.Length).TrimStart('\')
    $rel
}
foreach ($rel in $expected.Keys) {
    $path = Join-Path $payloadRoot $rel
    if (-not (Test-Path -LiteralPath $path)) { $missing += $rel; continue }
    $act = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
    if ($act -ne $expected[$rel]) { $mismatch += "$rel expected=$($expected[$rel]) actual=$act" }
}
foreach ($rel in $onDisk) {
    if ($rel -like 'MANIFEST-SHA256-*') { continue }
    if (-not $expected.ContainsKey($rel)) { $extra += $rel }
}
$checks = @{}
$checks['coreclr_present'] = Test-Path -LiteralPath (Join-Path $payloadRoot 'coreclr.dll')
$checks['com_dll_present'] = Test-Path -LiteralPath (Join-Path $payloadRoot 'FlixShellModern06A.dll')
$checks['license_present'] = Test-Path -LiteralPath (Join-Path $payloadRoot 'LICENSE')
$checks['third_party_present'] = Test-Path -LiteralPath (Join-Path $payloadRoot 'THIRD_PARTY_NOTICES.md')
$checks['lab_hooks_absent'] = -not (Test-Path -LiteralPath (Join-Path $payloadRoot 'Flix.InputTests.dll'))
$cat = Join-Path $payloadRoot 'contracts\engine-catalog.json'
$checks['engine_catalog_present'] = Test-Path -LiteralPath $cat
$result = [pscustomobject]@{
    payloadRoot = $payloadRoot
    manifest = $manifestPath
    manifestEntries = $expected.Count
    diskFiles = $onDisk.Count
    missing = $missing.Count
    mismatch = $mismatch.Count
    extraOnDisk = $extra.Count
    extraSample = $extra | Select-Object -First 10
    checks = $checks
    pass = $missing.Count -eq 0 -and $mismatch.Count -eq 0 -and ($checks.Values -notcontains $false)
}
if ($EvidencePath) {
    New-Item -ItemType Directory -Path (Split-Path $EvidencePath -Parent) -Force | Out-Null
    $result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $EvidencePath -Encoding UTF8
}
if (-not $result.pass) {
    throw "Integrità payload FAIL missing=$($missing.Count) mismatch=$($mismatch.Count) extra=$($extra.Count)"
}
Write-Output "PAYLOAD_INTEGRITY_PASS entries=$($expected.Count) disk=$($onDisk.Count) extra=$($extra.Count)"