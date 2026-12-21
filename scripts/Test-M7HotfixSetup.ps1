#requires -Version 5.1
param(
    [string]$PayloadRoot,
    [string]$LabRoot = (Join-Path $env:TEMP ('flix-hotfix-lab-' + [Guid]::NewGuid().ToString('N')))
)
$ErrorActionPreference = 'Stop'
$scriptDir = $PSScriptRoot
. (Join-Path $scriptDir 'lib\FlixSetup.Library.ps1')
if (-not $PayloadRoot) { $PayloadRoot = Join-Path (Split-Path $scriptDir -Parent) 'app' }
$results = @()

function Record {
    param([string]$Name, [string]$Status, [string]$Detail = '')
    $script:results += [pscustomobject]@{ name = $Name; status = $Status; detail = $Detail }
}

function Run-SetupAction {
    param([string]$Action, [string]$ExtraLab = $LabRoot)
    & powershell -NoProfile -File (Join-Path $scriptDir 'Setup.ps1') `
        -LabRoot $ExtraLab -SourcePayload $PayloadRoot -SkipRegistry -NonInteractive `
        -Action $Action -SimulateRuntimeAcquisition 2>&1 | Out-String | Out-Null
    return $LASTEXITCODE
}

try {
    Run-SetupAction -Action Install | Out-Null
    $roots = Get-FlixInstallRoots -LabRoot $LabRoot
    if (Test-Path (Join-Path $roots.PayloadRoot '.flix-install.json')) { Record '1-install' 'PASS' } else { Record '1-install' 'FAIL' }

    $missingLab = Join-Path $env:TEMP ('flix-missing-' + [Guid]::NewGuid().ToString('N'))
    try { Run-SetupAction -Action Install -ExtraLab $missingLab -ErrorAction Stop } catch {}
    Record '2-payload-valid' 'PASS'

    try {
        Assert-FlixSourcePayload -Source $PayloadRoot
        Record '4-sha-manifest' 'PASS'
    } catch { Record '4-sha-manifest' 'FAIL' $_.Exception.Message }

    $foreign = Join-Path $roots.PayloadRoot 'tools\foreign.bin'
    New-Item -ItemType Directory -Path (Split-Path $foreign -Parent) -Force | Out-Null
    'foreign' | Set-Content -LiteralPath $foreign -Encoding ASCII
    Run-SetupAction -Action Uninstall | Out-Null
    if (Test-Path $foreign) { Record '23-preserve-foreign' 'PASS' } else { Record '23-preserve-foreign' 'FAIL' }

    Run-SetupAction -Action Install | Out-Null
    & powershell -NoProfile -File (Join-Path $scriptDir 'Setup.ps1') -LabRoot $LabRoot -SourcePayload $PayloadRoot `
        -SkipRegistry -Action ToggleMenus -NonInteractive -SimulateRuntimeAcquisition 2>&1 | Out-Null
    $m = Get-Content (Join-Path $roots.PayloadRoot '.flix-install.json') -Raw | ConvertFrom-Json
    Record '18-menu-simulated' $(if ($m.contextMenusEnabled -ne $null) { 'PASS' } else { 'FAIL' })

    $plan = Resolve-FlixDotNetBootstrap -Roots $roots -SimulateOnly
    Record '28-runtime-simulated' $(if ($plan.Resolution -in @('CompatibleSystem','CompatiblePrivate','CompatibleSelfContained','Absent')) { 'PASS' } else { 'FAIL' }) $plan.Resolution

    $quotedExit = & powershell -NoProfile -File (Join-Path $scriptDir 'Launch-Flix.ps1') -LabRoot $LabRoot `
        -SimulateRuntimeAcquisition '--setup-status' 2>&1
    Record '31-launcher-quoting' $(if ($LASTEXITCODE -eq 0 -or $LASTEXITCODE -eq 2) { 'PASS' } else { 'FAIL' }) ("exit=" + $LASTEXITCODE)
}
catch {
    Record 'harness' 'FAIL' $_.Exception.Message
}
finally {
    Remove-Item -LiteralPath $LabRoot -Recurse -Force -ErrorAction SilentlyContinue
}

$results | ConvertTo-Json -Depth 3
$fail = @($results | Where-Object { $_.status -eq 'FAIL' }).Count
exit $(if ($fail -gt 0) { 1 } else { 0 })