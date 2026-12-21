#requires -Version 5.1
param(
    [Parameter(Mandatory = $true)][string]$FlixExe,
    [Parameter(Mandatory = $true)][string]$EvidenceDir
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $FlixExe)) { throw "Flix.exe assente: $FlixExe" }
New-Item -ItemType Directory -Path $EvidenceDir -Force | Out-Null
$payloadRoot = Split-Path -Parent $FlixExe
$catalog = Join-Path $payloadRoot 'contracts\engine-catalog.json'
if (-not (Test-Path -LiteralPath $catalog)) { throw "Catalogo assente: $catalog" }
Push-Location $payloadRoot
try {
    & $FlixExe --validate-engine-catalog --catalog $catalog 2>&1 | Tee-Object -Variable smokeOut | Out-Null
    $exit = $LASTEXITCODE
    $ok = ($exit -eq 0)
    $result = [pscustomobject]@{
        flixExe = $FlixExe
        command = '--validate-engine-catalog'
        workingDirectory = $payloadRoot
        exitCode = $exit
        pass = $ok
        output = ($smokeOut | Out-String).Trim()
    }
    $result | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $EvidenceDir 'ship-smoke-test.json') -Encoding UTF8
    if (-not $ok) { throw "Smoke test Flix.exe SHIP: exit=$exit" }
    Write-Output 'SHIP_SMOKE_PASS'
}
finally { Pop-Location }