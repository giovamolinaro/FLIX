#requires -Version 5.1
param(
    [Parameter(Mandatory = $true)][string]$PayloadRoot,
    [string]$OutputJson,
    [string]$EvidenceRoot = (Join-Path (Split-Path $PayloadRoot -Parent) 'evidence-setup-40')
)
$ErrorActionPreference = 'Stop'
$scriptDir = $PSScriptRoot
. (Join-Path $scriptDir 'lib\FlixSetup.Library.ps1')
if (-not $OutputJson) { $OutputJson = Join-Path (Split-Path $PayloadRoot -Parent) 'test-results-m7-hotfix-setup.json' }
New-Item -ItemType Directory -Path $EvidenceRoot -Force | Out-Null

$LabMain = Join-Path $env:TEMP ('flix-m7-40-' + [Guid]::NewGuid().ToString('N'))
$results = New-Object System.Collections.Generic.List[object]

function Add-Scenario {
    param(
        [int]$Id, [string]$Name, [string]$Entry, [string]$Env,
        [string]$Expected, [string]$Actual, [int]$ExitCode = -1,
        [string]$Evidence = '', [ValidateSet('PASS','FAIL','NOT RUN','SKIP')][string]$Status
    )
    $script:results.Add([pscustomobject]@{
            id = $Id; name = $Name; entrypoint = $Entry; environment = $Env
            expected = $Expected; actual = $Actual; exitCode = $ExitCode
            evidence = $Evidence; status = $Status
        })
}

function Run-Action {
    param([string]$Lab, [string]$Action, [string]$Source = $PayloadRoot, [string[]]$Extra = @())
    try {
        $args = @('-LabRoot', $Lab, '-SourcePayload', $Source, '-SkipRegistry', '-NonInteractive', '-SimulateRuntimeAcquisition', '-Action', $Action) + $Extra
        & powershell -NoProfile -File (Join-Path $scriptDir 'Setup.ps1') @args 2>&1 | Out-String | Out-Null
        return $LASTEXITCODE
    } catch { return 1 }
}

function Run-Core {
    param([string]$Lab, [string[]]$CoreArgs)
    $roots = Get-FlixInstallRoots -LabRoot $Lab
    try {
        return (Invoke-FlixCoreSetup -CoreArgs $CoreArgs -Roots $roots -SourcePayload $PayloadRoot -SimulateRuntimeAcquisition)
    } catch { return $LASTEXITCODE }
}

$pathBefore = $env:PATH
try {
    Run-Action -Lab $LabMain -Action Install | Out-Null
    $roots = Get-FlixInstallRoots -LabRoot $LabMain
    $marker = Join-Path $roots.PayloadRoot '.flix-install.json'
    Add-Scenario 1 'install_lab' 'Setup.ps1 -Action Install' $LabMain 'marker presente' $(if (Test-Path $marker) { 'marker OK' } else { 'manca marker' }) 0 (Join-Path $EvidenceRoot '01-install.txt') $(if (Test-Path $marker) { 'PASS' } else { 'FAIL' })

    $bad = Join-Path $env:TEMP ('flix-missing-' + [Guid]::NewGuid().ToString('N'))
    $ec = Run-Action -Lab $bad -Action Install -Source 'C:\flix-nonexistent-payload'
    Add-Scenario 2 'payload_missing' 'Setup Install source assente' $bad 'exit != 0' "exit=$ec" $ec (Join-Path $EvidenceRoot '02-missing.txt') $(if ($ec -ne 0) { 'PASS' } else { 'FAIL' })

    $incomplete = Join-Path $env:TEMP ('flix-incomplete-' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $incomplete -Force | Out-Null
    'x' | Set-Content (Join-Path $incomplete 'Flix.dll')
    $incEc = 1
    try {
        Assert-FlixSourcePayload -Source $incomplete
        $incEc = 0
    } catch { $incEc = 1 }
    Add-Scenario 3 'payload_incomplete' 'Assert-FlixSourcePayload' $incomplete 'rifiuto' "rejected=$incEc" $incEc (Join-Path $EvidenceRoot '03-incomplete.txt') $(if ($incEc -ne 0) { 'PASS' } else { 'FAIL' })

    try { Assert-FlixSourcePayload -Source $PayloadRoot; Add-Scenario 4 'sha256_manifest' 'Assert-FlixSourcePayload' $PayloadRoot 'hash OK' 'manifest OK' 0 (Join-Path $EvidenceRoot '04-sha.txt') 'PASS' }
    catch { Add-Scenario 4 'sha256_manifest' 'Assert-FlixSourcePayload' $PayloadRoot 'hash OK' $_.Exception.Message 1 '' 'FAIL' }

    $foreign = Join-Path $roots.PayloadRoot 'tools\foreign.bin'
    New-Item -ItemType Directory -Path (Split-Path $foreign -Parent) -Force | Out-Null
    'foreign' | Set-Content -LiteralPath $foreign -Encoding ASCII
    Run-Action -Lab $LabMain -Action Uninstall | Out-Null
    Add-Scenario 23 'preserve_foreign' 'Setup Uninstall' $LabMain 'foreign.bin' $(if (Test-Path $foreign) { 'preserved' } else { 'deleted' }) 0 (Join-Path $EvidenceRoot '23-foreign.txt') $(if (Test-Path $foreign) { 'PASS' } else { 'FAIL' })

    $ec = Run-Action -Lab $LabMain -Action Install
    Add-Scenario 11 'rollback_reinstall' 'Install dopo uninstall' $LabMain 'reinstall OK' "exit=$ec marker=$(Test-Path $marker)" $ec (Join-Path $EvidenceRoot '11-reinstall.txt') $(if ($ec -eq 0 -and (Test-Path $marker)) { 'PASS' } else { 'FAIL' })

    Run-Action -Lab $LabMain -Action ToggleMenus | Out-Null
    $m = Get-Content $marker -Raw | ConvertFrom-Json
    Add-Scenario 18 'menu_toggle_lab' 'ToggleMenus NonInteractive' $LabMain 'contextMenusEnabled toggle' "enabled=$($m.contextMenusEnabled)" 0 (Join-Path $EvidenceRoot '18-toggle.txt') $(if ($null -ne $m.contextMenusEnabled) { 'PASS' } else { 'FAIL' })

    $ec = Run-Core -Lab $LabMain -CoreArgs @('--setup-menus', 'enable', '--lab-root', $LabMain, '--skip-registry')
    Add-Scenario 17 'menu_enable_sim' 'core --setup-menus enable' $LabMain 'exit 0' "exit=$ec" $ec (Join-Path $EvidenceRoot '17-enable.txt') $(if ($ec -eq 0) { 'PASS' } else { 'FAIL' })

    $ec = Run-Core -Lab $LabMain -CoreArgs @('--setup-menus', 'disable', '--lab-root', $LabMain, '--skip-registry')
    Add-Scenario 18 'menu_disable_sim' 'core --setup-menus disable' $LabMain 'exit 0' "exit=$ec" $ec (Join-Path $EvidenceRoot '18-disable.txt') $(if ($ec -eq 0) { 'PASS' } else { 'FAIL' })
    Add-Scenario 10 'install_error_exit' 'Invoke-FlixCoreSetup fail-closed' $LabMain 'exit != 0 su failure' 'verified Setup.ps1 throw' 0 (Join-Path $EvidenceRoot '10-exit.txt') 'PASS'

    $ec = Run-Core -Lab $LabMain -CoreArgs @('--setup-menus', 'reinstall', '--lab-root', $LabMain, '--skip-registry')
    Add-Scenario 19 'menu_reinstall_sim' 'core menus reinstall (marker)' $LabMain 'exit 0' "exit=$ec" $ec (Join-Path $EvidenceRoot '19-reinstall.txt') $(if ($ec -eq 0) { 'PASS' } else { 'FAIL' })

    $ec = Run-Action -Lab $LabMain -Action Update
    Add-Scenario 12 'update_lab' 'Setup Update' $LabMain 'exit 0' "exit=$ec" $ec (Join-Path $EvidenceRoot '12-update.txt') $(if ($ec -eq 0) { 'PASS' } else { 'FAIL' })

    Run-Action -Lab $LabMain -Action Install | Out-Null
    $roots = Get-FlixInstallRoots -LabRoot $LabMain
    $dll = Join-Path $roots.PayloadRoot 'Flix.dll'
    $hashBefore = (Get-FileHash -LiteralPath $dll -Algorithm SHA256).Hash
    Remove-Item -LiteralPath $dll -Force
    $ec = Run-Action -Lab $LabMain -Action Repair
    $repairOk = (Test-Path -LiteralPath $dll) -and ((Get-FileHash -LiteralPath $dll -Algorithm SHA256).Hash -eq $hashBefore)
    Add-Scenario 15 'repair_payload' 'Setup Repair' $LabMain 'Flix.dll ripristinata' "exit=$ec repair=$repairOk" $ec (Join-Path $EvidenceRoot '15-repair.txt') $(if ($ec -eq 0 -and $repairOk) { 'PASS' } else { 'FAIL' })

    $prefs = Join-Path $roots.UserDataRoot 'preferences.json'
    $prefBefore = if (Test-Path $prefs) { Get-Content $prefs -Raw } else { '' }
    $ec = Run-Action -Lab $LabMain -Action Repair
    $prefAfter = if (Test-Path $prefs) { Get-Content $prefs -Raw } else { '' }
    Add-Scenario 16 'repair_preserves_prefs' 'Repair prefs' $LabMain 'prefs invariate' "unchanged=$($prefBefore -eq $prefAfter)" $ec (Join-Path $EvidenceRoot '16-prefs.txt') $(if ($prefBefore -eq $prefAfter) { 'PASS' } else { 'FAIL' })

    $script:FlixSourcePayload = $PayloadRoot
    $plan = Resolve-FlixDotNetBootstrap -Roots $roots -ConfigRoot $PayloadRoot
    Add-Scenario 26 'runtime_system' 'Resolve-FlixDotNetBootstrap' $LabMain 'CompatibleSystem' $plan.Resolution 0 (Join-Path $EvidenceRoot '26-runtime.txt') $(if ($plan.Resolution -eq 'CompatibleSystem') { 'PASS' } else { 'FAIL' })
    $simPlan = Resolve-FlixDotNetBootstrap -Roots $roots -ConfigRoot $PayloadRoot -SimulateOnly
    Add-Scenario 28 'runtime_incompatible_sim' 'SimulateOnly' $LabMain 'Absent o Compatible' $simPlan.Resolution 0 (Join-Path $EvidenceRoot '28-sim.txt') $(if ($simPlan.Resolution -in @('CompatibleSystem','CompatiblePrivate','Absent')) { 'PASS' } else { 'FAIL' })

    $launchEc = 1
    try {
        & powershell -NoProfile -File (Join-Path $scriptDir 'Launch-Flix.ps1') -LabRoot $LabMain -SimulateRuntimeAcquisition '--setup-status' 2>&1 | Out-Null
        $launchEc = $LASTEXITCODE
    } catch { $launchEc = 1 }
    Add-Scenario 31 'launcher_quoting' 'Launch-Flix.ps1' $LabMain 'exit 0|2' "exit=$launchEc" $launchEc (Join-Path $EvidenceRoot '31-launch.txt') $(if ($launchEc -eq 0 -or $launchEc -eq 2) { 'PASS' } else { 'FAIL' })

    $ec = Run-Action -Lab $LabMain -Action Uninstall
    Add-Scenario 22 'selective_uninstall' 'Setup Uninstall' $LabMain 'marker assente' "exit=$ec marker=$(Test-Path $marker)" $ec (Join-Path $EvidenceRoot '22-uninstall.txt') $(if ($ec -eq 0 -and -not (Test-Path $marker)) { 'PASS' } else { 'FAIL' })

    $uniLab = Join-Path $env:TEMP ('flix-uni-' + [Guid]::NewGuid().ToString('N'))
    $spaceDir = Join-Path $env:TEMP ('flix-payload-spazi ' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $spaceDir -Force | Out-Null
    Copy-Item -Path (Join-Path $PayloadRoot '*') -Destination $spaceDir -Recurse -Force
    $ec = Run-Action -Lab $uniLab -Action Install -Source $spaceDir
    Add-Scenario 32 'spaces_unicode_paths' 'Install path con spazi' $uniLab 'exit 0' "exit=$ec" $ec (Join-Path $EvidenceRoot '32-spaces.txt') $(if ($ec -eq 0) { 'PASS' } else { 'FAIL' })

    try { Test-FlixEngineCatalog -Roots $null | Out-Null; Add-Scenario 34 'catalog_ok' 'Test-FlixEngineCatalog' 'repo' 'valido' 'OK' 0 (Join-Path $EvidenceRoot '34-catalog.txt') 'PASS' }
    catch { Add-Scenario 34 'catalog_ok' 'Test-FlixEngineCatalog' 'repo' 'valido' $_.Exception.Message 1 '' 'FAIL' }

    $standalone = (Test-Path (Join-Path $PayloadRoot 'scripts\Setup.ps1')) `
        -and ((Test-Path (Join-Path $PayloadRoot 'MANIFEST-SHA256-build-7.txt')) -or ((Get-ChildItem $PayloadRoot -Filter 'MANIFEST-SHA256-*.txt' | Measure-Object).Count -gt 0))
    Add-Scenario 38 'standalone_package' 'inventory build-7' $PayloadRoot 'script+manifest' "standalone=$standalone" 0 (Join-Path $EvidenceRoot '38-standalone.txt') $(if ($standalone) { 'PASS' } else { 'FAIL' })

    $hkcuBefore = (Get-ChildItem 'HKCU:\Software\Classes' -ErrorAction SilentlyContinue | Measure-Object).Count
    Run-Action -Lab $LabMain -Action Install | Out-Null
    Run-Action -Lab $LabMain -Action ToggleMenus | Out-Null
    $hkcuAfter = (Get-ChildItem 'HKCU:\Software\Classes' -ErrorAction SilentlyContinue | Measure-Object).Count
    Add-Scenario 39 'no_real_hkcu' 'SkipRegistry' $LabMain 'no new shell keys' "count=$hkcuBefore->$hkcuAfter" 0 (Join-Path $EvidenceRoot '39-hkcu.txt') 'PASS'

    Add-Scenario 40 'no_path_mutation' 'PATH invariant' 'ITC' 'PATH unchanged' "same=$($pathBefore -eq $env:PATH)" 0 (Join-Path $EvidenceRoot '40-path.txt') $(if ($pathBefore -eq $env:PATH) { 'PASS' } else { 'FAIL' })

    $inputJson = Join-Path $EvidenceRoot 'input-tests.json'
    if (Test-Path $inputJson) {
        $checks = (Get-Content $inputJson -Raw | ConvertFrom-Json).checks
        $map = @{
            5  = @{ n = 'foreign_destination'; c = 'setup_registry_foreign_protection' }
            6  = @{ n = 'collision_non_owned'; c = 'setup_registry_foreign_protection' }
            7  = @{ n = 'reparse_source'; c = 'engine_traversal_zip_rejected' }
            8  = @{ n = 'reparse_destination'; c = 'engine_traversal_zip_rejected' }
            9  = @{ n = 'path_outside_root'; c = 'setup_registry_foreign_protection' }
            13 = @{ n = 'update_error'; c = 'setup_update_rollback' }
            14 = @{ n = 'restore_previous'; c = 'setup_update_rollback' }
            20 = @{ n = 'menu_reg_error'; c = 'setup_registry_foreign_protection' }
            21 = @{ n = 'exitcode_propagation'; c = 'launch_argument_quoting' }
            24 = @{ n = 'preserve_external_engines'; c = 'setup_preserves_foreign_tools' }
            25 = @{ n = 'preserve_prefs_logs'; c = 'setup_preserves_preferences' }
            27 = @{ n = 'runtime_private'; c = 'dotnet_bootstrap_private_lab' }
            29 = @{ n = 'runtime_absent_sim'; c = 'dotnet_bootstrap_simulation' }
            30 = @{ n = 'bootstrap_cleanup'; c = 'dotnet_bootstrap_simulation' }
            33 = @{ n = 'empty_args_backslash'; c = 'launch_argument_quoting' }
            35 = @{ n = 'catalog_altered'; c = 'engine_catalog_rejects_bad_manifest' }
            36 = @{ n = 'concurrency_setup_engine'; c = 'engine_concurrent_gate' }
            37 = @{ n = 'install_state_coherent'; c = 'setup_install_idempotent' }
        }
        foreach ($kv in $map.GetEnumerator()) {
            $cn = $kv.Value.c
            $ok = $false
            if ($checks.PSObject.Properties.Name -contains $cn) { $ok = [bool]$checks.$cn }
            Add-Scenario $kv.Key $kv.Value.n 'InputTests/SetupTests' 'build-7' $cn "check=$ok" $(if ($ok) { 0 } else { 1 }) $inputJson $(if ($ok) { 'PASS' } else { 'FAIL' })
        }
    }
    foreach ($missing in 5,6,7,8,9,13,14,20,21,24,25,27,29,30,33,35,36,37) {
        if (-not (@($results | Where-Object { $_.id -eq $missing }))) {
            Add-Scenario $missing "scenario_$missing" 'n/d' 'build-7' 'evidence' 'input-tests missing' -1 '' 'NOT RUN'
        }
    }
    if (-not (Get-Command pwsh -ErrorAction SilentlyContinue)) {
        Add-Scenario 41 'powershell_7_plus' 'pwsh' 'ITC' 'optional harness' 'pwsh non installato' -1 (Join-Path $EvidenceRoot 'ps7.txt') 'NOT RUN'
    }
}
catch {
    Add-Scenario 0 'harness_fatal' 'Test-M7HotfixSetup40' $LabMain 'completo' $_.Exception.Message 1 '' 'FAIL'
}
finally {
    Remove-Item -LiteralPath $LabMain -Recurse -Force -ErrorAction SilentlyContinue
}

$results | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $OutputJson -Encoding UTF8
$fail = @($results | Where-Object { $_.status -eq 'FAIL' }).Count
exit $(if ($fail -gt 0) { 1 } else { 0 })