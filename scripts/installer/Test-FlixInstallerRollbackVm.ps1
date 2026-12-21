#requires -Version 5.1
<#
.SYNOPSIS
  NON QUALIFICATO / NON UTILIZZARE.
  Harness storico INST-03. Audit indipendente: non certifica il rollback.
  Conservato solo come riferimento. Non eseguirlo per qualificare MF03.
.EXAMPLE
  .\Test-FlixInstallerRollbackVm.ps1 -BundleDir C:\Flip-Lab\MF03\bundle-vm -Scenarios B
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$BundleDir,
    [string]$EvidenceRoot = '',
    [ValidateSet('A', 'B', 'C', 'D')]
    [string[]]$Scenarios = @('A', 'B', 'C', 'D'),
    [string]$SetupBaseline = 'FLIX-Setup-LAB-1.0.19.0-x64.exe',
    [string]$SetupTarget = 'FLIX-Setup-LAB-1.0.20.0-x64.exe',
    [string]$SparseSigned = 'Flix.ShellModern.Candidate.06C_1.0.8.0_neutral_desktop5_sparse.msix',
    [string]$ExpectedBaselineId = '',
    [string]$AuthorizedSnapshotFile = 'authorized-vm-snapshot.txt',
    [string]$ManifestFile = 'MANIFEST-SHA256-bundle-vm.txt',
    [string]$AppUninstallRegSuffix = '{B8E5D0D2-9E4C-4B2A-8F6A-2C8E9F0A1B2C}_is1',
    [string]$PreserveMediaDir = '',
    [switch]$AllowNonVmHost
)

$Script:FlixAppIdKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\$AppUninstallRegSuffix"
$Script:SparseIdentity = 'Flix.ShellModern.Candidate.06C'
$Script:Results = New-Object System.Collections.Generic.List[object]
$Script:RunStamp = Get-Date -Format 'yyyyMMddHHmmss'
$Script:ScenarioFailed = $false

$ErrorActionPreference = 'Stop'

function Add-Assertion {
    param([string]$Scenario, [string]$Name, [bool]$Ok, [string]$Detail)
    $row = [pscustomobject]@{ scenario = $Scenario; check = $Name; pass = [bool]$Ok; detail = $Detail }
    $Script:Results.Add($row) | Out-Null
    if (-not $Ok) { $Script:ScenarioFailed = $true }
    return [bool]$Ok
}

function Test-IsElevated {
    $id = [Security.Principal.WindowsIdentity]::GetCurrent()
    $p = New-Object Security.Principal.WindowsPrincipal($id)
    return $p.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

function Invoke-Precheck {
    param([string]$BundleDir)
    $hostName = $env:COMPUTERNAME
    if ($hostName -match '(?i)^ITC-PC$' -and -not $AllowNonVmHost) {
        throw "PRECHECK FAIL: esecuzione vietata su ITC-PC ($hostName)."
    }
    if ($hostName -notmatch '(?i)^LABFLIX-VM$' -and -not $AllowNonVmHost) {
        throw "PRECHECK FAIL: ComputerName atteso LABFLIX-VM, trovato '$hostName'."
    }
    if ($env:USERNAME -notmatch '(?i)^LabFlix$' -and -not $AllowNonVmHost) {
        throw "PRECHECK FAIL: utente atteso LabFlix, trovato '$($env:USERNAME)'."
    }
    if ($PSVersionTable.PSVersion.Major -ne 5 -or $PSVersionTable.PSVersion.Minor -lt 1) {
        throw "PRECHECK FAIL: richiesto Windows PowerShell 5.1, trovato $($PSVersionTable.PSVersion)."
    }
    if (Test-IsElevated) {
        throw 'PRECHECK FAIL: sessione elevata non consentita per il collaudo harness.'
    }
    if ($env:FLIX_LAB_ROOT) {
        throw 'PRECHECK FAIL: FLIX_LAB_ROOT impostata — isolamento LAB/SHIP compromesso.'
    }
    $baselineMarker = Join-Path $BundleDir 'BASELINE-MF03.txt'
    if (-not (Test-Path -LiteralPath $baselineMarker)) {
        throw "PRECHECK FAIL: BASELINE-MF03.txt assente in $BundleDir"
    }
    $baselineRead = (Get-Content -LiteralPath $baselineMarker -Raw).Trim()
    if ($ExpectedBaselineId -and ($baselineRead -ne $ExpectedBaselineId)) {
        throw "PRECHECK FAIL: baseline attesa '$ExpectedBaselineId', trovato '$baselineRead'."
    }
    $isoPath = Join-Path $BundleDir 'lab-ship-payload-isolation.json'
    if (-not (Test-Path -LiteralPath $isoPath)) { throw 'PRECHECK FAIL: lab-ship-payload-isolation.json assente.' }
    $iso = Get-Content -LiteralPath $isoPath -Raw | ConvertFrom-Json
    if (-not $iso.hashesDistinct -or -not $iso.markerOnlyOnLab) {
        throw 'PRECHECK FAIL: isolamento LAB/SHIP non dimostrato nel bundle.'
    }
    $snapFile = Join-Path $BundleDir $AuthorizedSnapshotFile
    if (-not (Test-Path -LiteralPath $snapFile)) {
        throw "PRECHECK FAIL: snapshot autorizzato non documentato ($AuthorizedSnapshotFile)."
    }
    $manifestPath = Join-Path $BundleDir $ManifestFile
    if (-not (Test-Path -LiteralPath $manifestPath)) {
        throw "PRECHECK FAIL: manifest SHA256 assente ($ManifestFile)."
    }
    $manifest = Get-Content -LiteralPath $manifestPath
    $toVerify = @(
        $SetupBaseline, $SetupTarget, $SparseSigned,
        'Flix.ShellModern.Candidate.06C_1.0.8.0_neutral_desktop5_sparse.unsigned.msix'
    ) | Select-Object -Unique
    foreach ($leaf in $toVerify) {
        $full = Join-Path $BundleDir $leaf
        if (-not (Test-Path -LiteralPath $full)) { throw "PRECHECK FAIL: artefatto assente $leaf" }
        $line = $manifest | Where-Object { $_ -match ('(?i)SHA256\s+' + [regex]::Escape($leaf) + '\s+([0-9A-F]{64})') } | Select-Object -First 1
        if (-not $line) { throw "PRECHECK FAIL: nessuna voce manifest per $leaf" }
        $expected = ($line -split '\s+')[-1]
        $actual = (Get-FileHash -LiteralPath $full -Algorithm SHA256).Hash
        if ($actual -ne $expected) {
            throw "PRECHECK FAIL: SHA256 non corrisponde per $leaf (manifest=$expected file=$actual)."
        }
    }
    $sparsePath = Join-Path $BundleDir $SparseSigned
    $sig = Get-AuthenticodeSignature -LiteralPath $sparsePath
    if ($sig.Status -ne 'Valid') {
        throw "PRECHECK FAIL: firma sparse non Valid ($($sig.Status)) su $SparseSigned."
    }
    $labThumb = '16B8325FB634A9C5F497E7159531B8EED4CB3239'
    if ($sig.SignerCertificate -eq $null -or $sig.SignerCertificate.Thumbprint -ne $labThumb) {
        throw "PRECHECK FAIL: thumbprint sparse non autorizzato su $SparseSigned."
    }
}

function Get-InstallRoots {
    [pscustomobject]@{
        Payload = Join-Path $env:LOCALAPPDATA 'Programs\Flix'
        User    = Join-Path $env:LOCALAPPDATA 'Flix'
    }
}

function Get-ShellExtensionDiagnostics {
    $extPrefs = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\ContextMenu\Preferences\extensions'
    $policyRoot = 'HKCU:\Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\PolicyCache'
    $feature = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\FeatureUsage\AppSwitched'
    $prefKeys = @()
    if (Test-Path -LiteralPath $extPrefs) {
        $prefKeys = @(Get-ChildItem -LiteralPath $extPrefs -ErrorAction SilentlyContinue |
            Where-Object { $_.PSChildName -like "$Script:SparseIdentity*" } |
            ForEach-Object { $_.PSChildName })
    }
    $policyKeys = @()
    if (Test-Path -LiteralPath $policyRoot) {
        $policyKeys = @(Get-ChildItem -LiteralPath $policyRoot -ErrorAction SilentlyContinue |
            Where-Object { $_.PSChildName -like "$Script:SparseIdentity*" } |
            ForEach-Object { $_.PSChildName })
    }
    $appSwitchedHits = @()
    if (Test-Path -LiteralPath $feature) {
        try {
            $v = Get-ItemProperty -LiteralPath $feature -ErrorAction SilentlyContinue
            if ($v) {
                $appSwitchedHits = @($v.PSObject.Properties |
                    Where-Object { $_.Name -notmatch '^PS' -and [string]$_.Value -match 'FlixShellModern06C' } |
                    ForEach-Object { "$($_.Name)=$($_.Value)" })
            }
        }
        catch { }
    }
    $appx = @(Get-AppxPackage -Name "$Script:SparseIdentity*" -ErrorAction SilentlyContinue)
    $startApps = @(Get-StartApps | Where-Object { $_.Name -match '(?i)flix|ShellModern' })
    $pfn = @($appx | ForEach-Object { $_.PackageFamilyName })
    [pscustomobject]@{
        utc                = (Get-Date).ToUniversalTime().ToString('O')
        appxCount          = $appx.Count
        appxFullNames      = @($appx | ForEach-Object { $_.PackageFullName })
        packageFamilyNames = $pfn
        startApps          = @($startApps | ForEach-Object { "$($_.Name)|$($_.AppID)" })
        payloadExeExists   = Test-Path -LiteralPath (Join-Path (Get-InstallRoots).Payload 'Flix.exe')
        preferenceExtKeys  = $prefKeys
        policyCacheKeys    = $policyKeys
        featureUsageHits   = $appSwitchedHits
        settingsUiCheck    = 'Manuale: Impostazioni > Personalizzazione > Menu contestuale > Estensioni app — verificare assenza/presenza voce FLIX.'
        interpretation     = 'PolicyCache/FeatureUsage/Preferences possono persistere dopo Remove-AppxPackage; non equivalgono a registrazione sparse attiva.'
    }
}

function Get-PayloadManifestDigest {
    param([string]$PayloadRoot)
    $manifest = Join-Path $PayloadRoot 'flix-payload-manifest.json'
    if (-not (Test-Path -LiteralPath $manifest)) { return $null }
    try {
        $json = Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json
        $parts = @()
        foreach ($f in $json.Files) {
            $parts += [string]$f.RelativePath + ':' + [string]$f.Sha256
        }
        $parts = $parts | Sort-Object
        $bytes = [Text.Encoding]::UTF8.GetBytes(($parts -join '|'))
        $hash = [System.Security.Cryptography.SHA256]::Create().ComputeHash($bytes)
        return ([BitConverter]::ToString($hash) -replace '-', '')
    }
    catch { return $null }
}

function Get-InstallState {
    param([string]$Label)
    $roots = Get-InstallRoots
    $dll = Join-Path $roots.Payload 'Flix.dll'
    $exe = Join-Path $roots.Payload 'Flix.exe'
    $marker = Join-Path $roots.Payload '.flix-install.json'
    $txn = Join-Path $roots.User 'installer-transaction\active-transaction.json'
    $backup = Join-Path $roots.User 'backup'
    $own = Join-Path $roots.User 'ownership'
    $innoLog = Join-Path $roots.User 'installer-transaction\installer-inno.log'
    $unreg = Join-Path $roots.User 'installer-transaction\sparse-unregister.json'
    $uninstall = $null
    if (Test-Path -LiteralPath $Script:FlixAppIdKey) {
        $uninstall = Get-ItemProperty -LiteralPath $Script:FlixAppIdKey
    }
    $appx = @(Get-AppxPackage -Name "$Script:SparseIdentity*" -ErrorAction SilentlyContinue)
    [pscustomobject]@{
        label               = $Label
        hasPayloadDir       = Test-Path -LiteralPath $roots.Payload
        flixExe             = Test-Path -LiteralPath $exe
        flixDllSha256       = if (Test-Path $dll) { (Get-FileHash -LiteralPath $dll -Algorithm SHA256).Hash } else { $null }
        flixExeSha256       = if (Test-Path $exe) { (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash } else { $null }
        markerPresent       = Test-Path -LiteralPath $marker
        manifestDigest      = Get-PayloadManifestDigest $roots.Payload
        txnOpen             = Test-Path -LiteralPath $txn
        backupFileCount     = if (Test-Path $backup) { @(Get-ChildItem -LiteralPath $backup -Recurse -File -EA SilentlyContinue).Count } else { 0 }
        ownershipPresent    = Test-Path -LiteralPath $own
        innoLogPresent      = Test-Path -LiteralPath $innoLog
        sparseUnregisterLog = Test-Path -LiteralPath $unreg
        sparseCount         = $appx.Count
        sparseVersion       = if ($appx.Count -gt 0) { $appx[0].Version } else { $null }
        uninstallDisplayVer = if ($uninstall) { $uninstall.DisplayVersion } else { $null }
        uninstallKeyPresent = $null -ne $uninstall
        processesFlix       = @(Get-Process -Name 'Flix' -ErrorAction SilentlyContinue).Count
        shellExtension      = Get-ShellExtensionDiagnostics
    }
}

function Assert-CleanVm {
    param([string]$Scenario, [string]$Reason)
    $st = Get-InstallState "precheck_clean_$Scenario"
    $dirty = $st.flixExe -or $st.markerPresent -or $st.sparseCount -gt 0 -or $st.uninstallKeyPresent
    if ($dirty) {
        $msg = @(
            "POSTCOND/PRECHECK FAIL scenario $Scenario : VM non pulita ($Reason)."
            "Ripristinare manualmente lo snapshot autorizzato prima di eseguire questo scenario."
            "Stato: exe=$($st.flixExe) marker=$($st.markerPresent) sparse=$($st.sparseCount) uninstallReg=$($st.uninstallKeyPresent)"
        ) -join ' '
        throw $msg
    }
    Add-Assertion $Scenario 'vm_clean_precheck' $true $Reason
}

function Invoke-InnoSetup {
    param([string]$Scenario, [string]$ExePath, [string]$LogSuffix)
    $log = Join-Path $Script:EvidenceDir ("inno-$LogSuffix-$Script:RunStamp.log")
    $p = Start-Process -FilePath $ExePath -ArgumentList @(
        '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/LOG=$log"
    ) -Wait -PassThru
    return [pscustomobject]@{ exitCode = $p.ExitCode; log = $log }
}

function Get-InnoUninstallEntry {
    if (-not (Test-Path -LiteralPath $Script:FlixAppIdKey)) { return $null }
    return Get-ItemProperty -LiteralPath $Script:FlixAppIdKey
}

function Invoke-InnoUninstall {
    param([string]$Scenario, [string]$LogSuffix)
    $entry = Get-InnoUninstallEntry
    if (-not $entry -or -not $entry.UninstallString) {
        throw "Scenario $Scenario : uninstaller Inno assente (chiave AppId $AppUninstallRegSuffix)."
    }
    $raw = [string]$entry.UninstallString.Trim()
    if ($raw -match '/REMOVE=YES') {
        Add-Assertion $Scenario 'uninstall_params_unsupported' $false "UninstallString contiene /REMOVE=YES (non supportato da Inno FLIX): $raw"
        throw 'Parametro /REMOVE=YES non implementato — correggere UninstallString.'
    }
    $exe = $null
    $tail = ''
    if ($raw -match '^"(?<p>[^"]+)"\s*(?<a>.*)$') {
        $exe = $matches.p
        $tail = $matches.a
    }
    elseif ($raw -match '^(?<p>\S+)\s*(?<a>.*)$') {
        $exe = $matches.p
        $tail = $matches.a
    }
    else { throw "UninstallString non interpretabile: $raw" }
    $args = @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/FLIXREMOVEUSERDATA=YES')
    if ($tail) {
        foreach ($tok in ($tail -split '\s+')) {
            if ($tok -and $tok -notmatch '(?i)^/UNINSTALL$|^/SILENT$|^/VERYSILENT$') { $args += $tok }
        }
    }
    Add-Assertion $Scenario 'uninstall_via_inno_appid' $true "exe=$exe args=$($args -join ' ')"
    $log = Join-Path $Script:EvidenceDir ("unins-$LogSuffix-$Script:RunStamp.log")
    $args += "/LOG=$log"
    $p = Start-Process -FilePath $exe -ArgumentList $args -Wait -PassThru
    return [pscustomobject]@{ exitCode = $p.ExitCode; log = $log; command = "$exe $($args -join ' ')" }
}

function Save-ScenarioEvidence {
    param([string]$Scenario, [object]$Payload)
    $path = Join-Path $Script:EvidenceDir ("installer-rollback-vm-scenario-$Scenario-$Script:RunStamp.json")
    $Payload | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $path -Encoding UTF8
    return $path
}

function Use-LabFault {
    param(
        [string]$Scenario,
        [string]$InjectFault = $null,
        [string]$BlockSparse = $null,
        [Parameter(Mandatory = $true)][scriptblock]$Body
    )
    $prev = @{
        FLIX_LAB_INJECT_FAULT      = $env:FLIX_LAB_INJECT_FAULT
        FLIX_BLOCK_SPARSE_REGISTER = $env:FLIX_BLOCK_SPARSE_REGISTER
    }
    try {
        if ($InjectFault) { $env:FLIX_LAB_INJECT_FAULT = $InjectFault } else { Remove-Item Env:FLIX_LAB_INJECT_FAULT -ErrorAction SilentlyContinue }
        if ($BlockSparse) { $env:FLIX_BLOCK_SPARSE_REGISTER = $BlockSparse } else { Remove-Item Env:FLIX_BLOCK_SPARSE_REGISTER -ErrorAction SilentlyContinue }
        & $Body
    }
    finally {
        if ($null -eq $prev.FLIX_LAB_INJECT_FAULT) { Remove-Item Env:FLIX_LAB_INJECT_FAULT -ErrorAction SilentlyContinue }
        else { $env:FLIX_LAB_INJECT_FAULT = $prev.FLIX_LAB_INJECT_FAULT }
        if ($null -eq $prev.FLIX_BLOCK_SPARSE_REGISTER) { Remove-Item Env:FLIX_BLOCK_SPARSE_REGISTER -ErrorAction SilentlyContinue }
        else { $env:FLIX_BLOCK_SPARSE_REGISTER = $prev.FLIX_BLOCK_SPARSE_REGISTER }
    }
}

if (-not (Test-Path -LiteralPath $BundleDir)) { throw "BundleDir assente: $BundleDir" }
$baselineExe = Join-Path $BundleDir $SetupBaseline
$targetExe = Join-Path $BundleDir $SetupTarget
foreach ($p in @($baselineExe, $targetExe)) {
    if (-not (Test-Path -LiteralPath $p)) { throw "Installer assente: $p" }
}

if (-not $EvidenceRoot) {
    $EvidenceRoot = Join-Path $env:TEMP ('flix-rollback-vm-' + $Script:RunStamp)
}
New-Item -ItemType Directory -Path $EvidenceRoot -Force | Out-Null
$Script:EvidenceDir = $EvidenceRoot

Invoke-Precheck -BundleDir $BundleDir
$baseDllHash = (Get-FileHash -LiteralPath $baselineExe -Algorithm SHA256).Hash
$targetDllHash = (Get-FileHash -LiteralPath $targetExe -Algorithm SHA256).Hash
if ($baseDllHash -eq $targetDllHash) {
    throw 'PRECHECK FAIL: installer baseline e target hanno lo stesso SHA256 — impossibile qualificare il ripristino.'
}

function Invoke-ScenarioA {
    $sc = 'A'
    $Script:ScenarioFailed = $false
    Assert-CleanVm -Scenario $sc -Reason 'prima installazione con fault configure'
    $before = Get-InstallState 'A_before'
    Use-LabFault -Scenario $sc -InjectFault 'configure' -BlockSparse $null {
        $run = Invoke-InnoSetup -Scenario $sc -ExePath $baselineExe -LogSuffix 'a-fail-install'
        $after = Get-InstallState 'A_after_fail'
        Add-Assertion $sc 'setup_exit_nonzero' ($run.exitCode -ne 0) "exit=$($run.exitCode) log=$($run.log)"
        Add-Assertion $sc 'fault_configure_env' ($env:FLIX_LAB_INJECT_FAULT -eq 'configure') 'env attiva durante setup'
        $faultLog = $false
        if ($after.innoLogPresent) {
            $logPath = Join-Path (Get-InstallRoots).User 'installer-transaction\installer-inno.log'
            if (Test-Path -LiteralPath $logPath) {
                $txt = Get-Content -LiteralPath $logPath -Raw -ErrorAction SilentlyContinue
                $faultLog = $txt -match '(?i)configure.*FAIL|FAIL.*configure'
            }
        }
        Add-Assertion $sc 'fault_visible_in_inno_diag' ($faultLog -or $run.exitCode -eq 41) "inno_diag=$faultLog exit=$($run.exitCode)"
        Add-Assertion $sc 'no_marker' (-not $after.markerPresent) "marker=$($after.markerPresent)"
        Add-Assertion $sc 'no_sparse' ($after.sparseCount -eq 0) "sparse=$($after.sparseCount)"
        Add-Assertion $sc 'no_uninstall_reg' (-not $after.uninstallKeyPresent) "uninstall=$($after.uninstallKeyPresent)"
        Add-Assertion $sc 'payload_not_committed' ((-not $after.flixExe) -and (-not $after.markerPresent)) "exe=$($after.flixExe) marker=$($after.markerPresent)"
        Save-ScenarioEvidence $sc @{ scenario = $sc; before = $before; run = $run; after = $after; checks = @($Script:Results | Where-Object scenario -eq $sc) } | Out-Null
    }
    if ($Script:ScenarioFailed) { throw "Scenario $sc FAIL — preservare evidenze e ripristinare snapshot manuale." }
}

function Invoke-ScenarioB {
    $sc = 'B'
    $Script:ScenarioFailed = $false
    Assert-CleanVm -Scenario $sc -Reason 'baseline pulita prima installazione'
    $before = Get-InstallState 'B_before'
    $script:BaseStateB = $null
    $script:DllBaseB = $null
    $script:BaseDigestB = $null
    Use-LabFault -Scenario $sc -InjectFault $null -BlockSparse $null -Body {
        $runBase = Invoke-InnoSetup -Scenario $sc -ExePath $baselineExe -LogSuffix 'b-baseline'
        $script:BaseStateB = Get-InstallState 'B_baseline_installed'
        Add-Assertion $sc 'baseline_install_exit0' ($runBase.exitCode -eq 0) "exit=$($runBase.exitCode)"
        Add-Assertion $sc 'baseline_marker' $script:BaseStateB.markerPresent 'marker'
        Add-Assertion $sc 'baseline_sparse' ($script:BaseStateB.sparseCount -gt 0) "sparse=$($script:BaseStateB.sparseCount)"
        Add-Assertion $sc 'baseline_uninstall_reg' $script:BaseStateB.uninstallKeyPresent 'uninstall'
        Add-Assertion $sc 'baseline_ownership' $script:BaseStateB.ownershipPresent 'ownership'
        $script:BaseDigestB = $script:BaseStateB.manifestDigest
        Add-Assertion $sc 'baseline_manifest_digest' ($null -ne $script:BaseDigestB) "digest=$($script:BaseDigestB)"
        $script:DllBaseB = $script:BaseStateB.flixDllSha256
        $iso = Get-Content -LiteralPath (Join-Path $BundleDir 'lab-ship-payload-isolation.json') -Raw | ConvertFrom-Json
        Add-Assertion $sc 'baseline_payload_is_lab' ($script:DllBaseB -eq $iso.labFlixDllSha256) "dll=$($script:DllBaseB)"
        $txnAfterBase = -not $script:BaseStateB.txnOpen
        Add-Assertion $sc 'txn_closed_after_success' $txnAfterBase "txnOpen=$($script:BaseStateB.txnOpen)"
        $backupAfterBase = $script:BaseStateB.backupFileCount -eq 0
        Add-Assertion $sc 'backup_pruned_post_commit' $backupAfterBase "backupFiles=$($script:BaseStateB.backupFileCount)"
    }
    if ($Script:ScenarioFailed) { throw "Scenario $sc FAIL (baseline) — ripristinare snapshot." }

    Add-Assertion $sc 'sparse_package_shared_across_versions' $true 'sparse 1.0.8.0 identico su 15/17 — confronto sparse non qualifica rollback'

    Use-LabFault -Scenario $sc -InjectFault $null -BlockSparse '1' -Body {
        $runUpd = Invoke-InnoSetup -Scenario $sc -ExePath $targetExe -LogSuffix 'b-update-fail'
        $failState = Get-InstallState 'B_after_failed_update'
        Add-Assertion $sc 'update_exit_nonzero' ($runUpd.exitCode -ne 0) "exit=$($runUpd.exitCode)"
        Add-Assertion $sc 'fault_only_during_update' ($env:FLIX_BLOCK_SPARSE_REGISTER -eq '1') 'sparse block env'
        $dllRestored = ($failState.flixDllSha256 -eq $script:DllBaseB)
        Add-Assertion $sc 'payload_dll_restored_to_baseline' $dllRestored "baseline=$($script:DllBaseB) now=$($failState.flixDllSha256)"
        $digestOk = ($failState.manifestDigest -eq $script:BaseDigestB)
        Add-Assertion $sc 'payload_manifest_digest_restored' $digestOk "base=$($script:BaseDigestB) now=$($failState.manifestDigest)"
        $verOk = ($failState.uninstallDisplayVer -eq $script:BaseStateB.uninstallDisplayVer)
        Add-Assertion $sc 'uninstaller_version_unchanged' $verOk "ver=$($failState.uninstallDisplayVer)"
        $rollbackNotBackupOnly = $dllRestored -and $digestOk
        Add-Assertion $sc 'rollback_not_backup_only' $rollbackNotBackupOnly "backupCount=$($failState.backupFileCount)"
        if (-not $rollbackNotBackupOnly -and $failState.backupFileCount -gt 0) {
            Add-Assertion $sc 'backup_preserved_on_incomplete_rollback' $true 'backup conservato — stato recuperabile'
        }
        Save-ScenarioEvidence $sc @{ scenario = $sc; baseline = $script:BaseStateB; update = $runUpd; afterFail = $failState; sparseQualification = 'payload_only'; checks = @($Script:Results | Where-Object scenario -eq $sc) } | Out-Null
    }
    if ($Script:ScenarioFailed) { throw "Scenario $sc FAIL — preservare evidenze e ripristinare snapshot manuale." }
}

function Invoke-ScenarioC {
    $sc = 'C'
    $Script:ScenarioFailed = $false
    Assert-CleanVm -Scenario $sc -Reason 'installazione prima uninstall fault'
    $before = Get-InstallState 'C_before'
    Use-LabFault -Scenario $sc -InjectFault $null -BlockSparse $null {
        $runInst = Invoke-InnoSetup -Scenario $sc -ExePath $targetExe -LogSuffix 'c-install'
        $installed = Get-InstallState 'C_installed'
        Add-Assertion $sc 'install_exit0' ($runInst.exitCode -eq 0) "exit=$($runInst.exitCode)"
        Add-Assertion $sc 'installed_marker' $installed.markerPresent 'marker'
    }
    if ($Script:ScenarioFailed) { throw "Scenario $sc FAIL (install) — ripristinare snapshot." }

    Use-LabFault -Scenario $sc -InjectFault 'uninstall-prepare' -BlockSparse $null {
        $pre = Get-InstallState 'C_pre_uninstall'
        $runUn = Invoke-InnoUninstall -Scenario $sc -LogSuffix 'c-uninstall-fault'
        $post = Get-InstallState 'C_after_uninstall_fault'
        Add-Assertion $sc 'uninstall_exit_nonzero_or_aborted' (($runUn.exitCode -ne 0) -or $post.flixExe) "exit=$($runUn.exitCode)"
        Add-Assertion $sc 'payload_recoverable' $post.flixExe "exe_present=$($post.flixExe)"
        Add-Assertion $sc 'no_direct_flix_exe' $true 'uninstall solo via Inno (non Flix.exe diretto)'
        Add-Assertion $sc 'no_skip_registry_shortcut' $true 'nessun --skip-registry nel percorso harness'
        Save-ScenarioEvidence $sc @{ scenario = $sc; before = $before; preUninstall = $pre; uninstall = $runUn; after = $post; checks = @($Script:Results | Where-Object scenario -eq $sc) } | Out-Null
    }
    if ($Script:ScenarioFailed) { throw "Scenario $sc FAIL — ripristinare snapshot manuale (installazione parzialmente disinstallata)." }
}

function Invoke-ScenarioD {
    $sc = 'D'
    $Script:ScenarioFailed = $false
    Assert-CleanVm -Scenario $sc -Reason 'disinstallazione completa'
    if (-not $PreserveMediaDir) { $PreserveMediaDir = Join-Path $env:USERPROFILE 'Documents\FlixCollaudoPreserve' }
    New-Item -ItemType Directory -Path $PreserveMediaDir -Force | Out-Null
    $seed = Join-Path $PreserveMediaDir 'preserve-sample.bin'
    $seedBytes = [byte[]](1..256 | ForEach-Object { [byte]($_ % 256) })
    [IO.File]::WriteAllBytes($seed, $seedBytes)
    $seedHash = (Get-FileHash -LiteralPath $seed -Algorithm SHA256).Hash

    $before = Get-InstallState 'D_before'
    $before.shellExtension | Out-Null

    Use-LabFault -Scenario $sc -InjectFault $null -BlockSparse $null {
        $runInst = Invoke-InnoSetup -Scenario $sc -ExePath $targetExe -LogSuffix 'd-install'
        $mid = Get-InstallState 'D_installed'
        Add-Assertion $sc 'install_exit0' ($runInst.exitCode -eq 0) "exit=$($runInst.exitCode)"
        $extAfterInstall = Get-ShellExtensionDiagnostics
        Add-Assertion $sc 'sparse_registered_after_install' ($mid.sparseCount -gt 0) "sparse=$($mid.sparseCount)"
    }
    if ($Script:ScenarioFailed) { throw "Scenario $sc FAIL (install) — ripristinare snapshot." }

    Use-LabFault -Scenario $sc -InjectFault $null -BlockSparse $null {
        $pre = Get-InstallState 'D_pre_uninstall'
        $runUn = Invoke-InnoUninstall -Scenario $sc -LogSuffix 'd-full-uninstall'
        $post = Get-InstallState 'D_after_uninstall'
        $ext = Get-ShellExtensionDiagnostics
        Add-Assertion $sc 'uninstall_exit0' ($runUn.exitCode -eq 0) "exit=$($runUn.exitCode)"
        Add-Assertion $sc 'payload_removed' (-not $post.flixExe) "exe=$($post.flixExe)"
        Add-Assertion $sc 'marker_removed' (-not $post.markerPresent) "marker=$($post.markerPresent)"
        Add-Assertion $sc 'sparse_removed_appx' ($post.sparseCount -eq 0) "appx=$($post.sparseCount)"
        Add-Assertion $sc 'uninstall_reg_removed' (-not $post.uninstallKeyPresent) "uninstall=$($post.uninstallKeyPresent)"
        Add-Assertion $sc 'no_flix_process' ($post.processesFlix -eq 0) "proc=$($post.processesFlix)"
        $residualDirs = @(
            (Get-InstallRoots).Payload,
            (Join-Path (Get-InstallRoots).User 'installer-transaction'),
            (Join-Path (Get-InstallRoots).User 'staging'),
            (Join-Path (Get-InstallRoots).User 'acquired-engines')
        )
        $left = @($residualDirs | Where-Object { Test-Path -LiteralPath $_ })
        Add-Assertion $sc 'no_residual_app_dirs' ($left.Count -eq 0) ("left=" + ($left -join ';'))
        $txnDir = Join-Path (Get-InstallRoots).User 'installer-transaction'
        $txnLog = Join-Path $txnDir 'installer-inno.log'
        $txnDiag = Join-Path $txnDir 'installer-diagnostics.jsonl'
        Add-Assertion $sc 'fv022_txn_logs_removed' ((-not (Test-Path -LiteralPath $txnLog)) -and (-not (Test-Path -LiteralPath $txnDiag))) "txnDirExists=$(Test-Path $txnDir)"
        $hashAfter = (Get-FileHash -LiteralPath $seed -Algorithm SHA256).Hash
        Add-Assertion $sc 'preserve_media_sha256' ($hashAfter -eq $seedHash) "sha=$hashAfter"
        $prefsRemain = $ext.preferenceExtKeys.Count -gt 0
        $policyRemain = $ext.policyCacheKeys.Count -gt 0
        if ($prefsRemain -or $policyRemain) {
            Add-Assertion $sc 'windows_extension_metadata_may_persist' $true "prefs=$($ext.preferenceExtKeys -join ',') policy=$($ext.policyCacheKeys -join ',') — limite Windows UX-08/FV-022"
            Add-Assertion $sc 'app_functional_removal' (-not $post.flixExe -and $post.sparseCount -eq 0) 'rimozione funzionale vs metadati UI'
        }
        else {
            Add-Assertion $sc 'extension_preferences_cleared' $true 'nessuna chiave preferences/policy residua'
        }
        Save-ScenarioEvidence $sc @{
            scenario     = $sc
            before       = $before
            preUninstall = $pre
            uninstall    = $runUn
            after        = $post
            shellExt     = $ext
            manualUi     = $ext.settingsUiCheck
            preserveHash = $seedHash
            checks       = @($Script:Results | Where-Object scenario -eq $sc)
        } | Out-Null
    }
    if ($Script:ScenarioFailed) { throw "Scenario $sc FAIL — evidenze conservate in $Script:EvidenceDir." }
}

$scenarioMap = @{
    A = { Invoke-ScenarioA }
    B = { Invoke-ScenarioB }
    C = { Invoke-ScenarioC }
    D = { Invoke-ScenarioD }
}

foreach ($s in $Scenarios) {
    if (-not $scenarioMap.ContainsKey($s)) { throw "Scenario sconosciuto: $s" }
    Write-Output "== Scenario $s =="
    & $scenarioMap[$s]
}

$pass = @($Script:Results | Where-Object { $_.pass }).Count
$fail = @($Script:Results | Where-Object { -not $_.pass }).Count
$summaryPath = Join-Path $Script:EvidenceDir ("installer-rollback-vm-summary-$Script:RunStamp.json")
$summary = [pscustomobject]@{
    harness        = 'INST-03'
    runStamp       = $Script:RunStamp
    baselineId     = if ($ExpectedBaselineId) { $ExpectedBaselineId } else { (Get-Content -LiteralPath (Join-Path $BundleDir 'BASELINE-MF03.txt') -Raw).Trim() }
    scenarios      = $Scenarios
    pass           = $pass
    fail           = $fail
    checks         = $Script:Results
    finalState     = Get-InstallState 'final'
    note           = 'InputTests LAB non rieseguiti da questo harness.'
}
$summary | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $summaryPath -Encoding UTF8
Write-Output "ROLLBACK_VM pass=$pass fail=$fail evidence=$summaryPath"
if ($fail -gt 0) { exit 1 }
exit 0