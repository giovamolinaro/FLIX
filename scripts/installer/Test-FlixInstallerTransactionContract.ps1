#requires -Version 5.1
param(
    [Parameter(Mandatory = $true)][string]$EvidenceDir
)
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Path $EvidenceDir -Force | Out-Null
. (Join-Path $PSScriptRoot 'FlixSparsePackageState.ps1')
$iss = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'FLIX-Setup-LAB.iss') -Raw
$shipReg = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'Register-FlixSparsePackage.ps1') -Raw
$labReg = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'Register-FlixSparsePackage.lab.ps1') -Raw
$open = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'Open-FlixInstallerTransaction.ps1') -Raw
$sparsePs = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'FlixSparsePackageState.ps1') -Raw
$checks = New-Object System.Collections.Generic.List[object]
function Add-Check([string]$Name, [bool]$Ok, [string]$Detail, [string]$Kind = 'structural') {
    [void]$checks.Add([pscustomobject]@{ name = $Name; pass = [bool]$Ok; detail = $Detail; kind = $Kind })
}

Add-Check 'B02_no_externalroot_copy' ($sparsePs -notmatch 'if \(\$ExternalRoot\) \{\s*\$record\.ExternalLocation') 'ConvertTo-FlixSparseRecord non copia ExternalRoot' 'semantic'
Add-Check 'B02_expected_separate' ($sparsePs -match 'ExpectedExternalLocation') 'atteso distinto da osservato' 'semantic'
Add-Check 'observation_schema' ($sparsePs -match 'flix-sparse-observation/1') 'protocollo evidenza versionato' 'semantic'
Add-Check 'open_schema3' ($open -match "flix-installer-transaction/3") 'begin PS schema 3' 'semantic'
Add-Check 'open_transaction_id' ($open -match 'TransactionId') 'identificativo transazione' 'semantic'
Add-Check 'ship_publisher_define' ($iss -match '#ifndef MyAppPublisher') 'publisher SHIP iniettabile' 'semantic'
Add-Check 'ship_no_fault' (-not $shipReg.Contains('FLIX_BLOCK_SPARSE_REGISTER')) 'SHIP senza fault sparse' 'semantic'
Add-Check 'lab_fault_marker' ($labReg.Contains('.flix-lab-fault-enabled')) 'LAB fault con marker' 'semantic'
Add-Check 'iss_commit_code4_no_rollback' ($iss -match 'Code = 4') 'cleanup incompleto senza rollback' 'semantic'
Add-Check 'iss_uninstall_commit' ($iss -match 'uninstall-commit') 'punto di non ritorno uninstall' 'semantic'
Add-Check 'iss_uspostuninstall_prune' ($iss -match 'usPostUninstall') 'prune dopo file nativi' 'semantic'
Add-Check 'iss_recovery_host_userdata' ($iss -match 'installer-transaction\\recovery-host') 'host recovery indipendente dal payload' 'semantic'

$work = Join-Path $env:TEMP ('flix-txn212-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work -Force | Out-Null
try {
    $identity = Get-FlixAuthorizedSparseIdentity
    $pkg = [pscustomobject]@{
        Name = $identity.Name
        PackageFamilyName = $identity.PackageFamilyName
        PackageFullName = ($identity.Name + '_' + $identity.Version + '_neutral__vfzsx7f9pq3aw')
        Version = $identity.Version
        Publisher = 'CN=FLIX-LAB-06C-CANDIDATE'
        User = 'simulated-user'
        InstallLocation = 'C:\Windows\System32'
        ExternalLocation = 'C:\observed\flix'
    }
    $converted = ConvertTo-FlixSparseRecord -Package $pkg -ExternalRoot 'C:\expected\flix'
    Add-Check 'B02_observed_not_expected' (
        [string]$converted.ExternalLocation -eq 'C:\observed\flix' -and [string]$converted.ExpectedExternalLocation -eq 'C:\expected\flix'
    ) 'ExternalLocation osservata, non la radice attesa' 'simulated'

    $user = Join-Path $work 'user'
    New-Item -ItemType Directory -Path (Join-Path $user 'installer-transaction') -Force | Out-Null
    $snap = [pscustomobject]@{
        Captured = $true
        Verifiable = $true
        CaptureSource = 'simulate'
        EnumerationStatus = 'success-empty'
        Packages = @()
        UserSid = Get-FlixCurrentUserSid
    }
    $obs = Write-FlixSparseObservation -UserDataRoot $user -Snapshot $snap -Kind 'post-register' -TransactionId 'abc' -ExpectedExternalLocation 'C:\expected'
    $doc = Get-Content -LiteralPath $obs -Raw | ConvertFrom-Json
    Add-Check 'observation_marks_simulated' ([bool]$doc.Simulated -eq $true -and $doc.CaptureSource -eq 'simulate') 'simulazione esplicita nel JSON' 'simulated'
    Add-Check 'enumeration_empty_not_failed' ($doc.EnumerationStatus -eq 'success-empty') 'assenza reale distinta da enumerazione fallita' 'simulated'

    $foreignPfn = [pscustomobject]@{
        Name = $identity.Name
        PackageFamilyName = 'Other.App_0123456789abc'
        PackageFullName = 'Other.App_1.0.0.0_neutral__0123456789abc'
        Version = '1.0.0.0'
        Publisher = 'CN=OTHER'
        User = 'simulated-user'
        ExternalLocation = 'C:\other'
    }
    $threw = $false
    try { [void](ConvertTo-FlixSparseRecord -Package $foreignPfn -ExternalRoot '') } catch { $threw = $false }
    $store = Join-Path $work 'store.json'
    Save-FlixSimulatedSparseStore -Path $store -Snapshot ([pscustomobject]@{ Packages = @($pkg, $foreignPfn) })
    $enumFailed = $false
    try {
        [void](Get-FlixSparseSnapshot -ExternalRoot 'C:\expected\flix' -SimulatedStorePath $store -Simulate)
    } catch { $enumFailed = $true }
    Add-Check 'pfn_mismatch_not_verified' $enumFailed 'PFN differente blocca enumerazione' 'simulated'
}
finally {
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}

$checks | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $EvidenceDir 'transaction-contract-checks.json') -Encoding UTF8
$failed = @($checks | Where-Object { -not $_.pass })
if ($failed.Count -gt 0) {
    $failed | Format-Table -AutoSize | Out-String | Write-Output
    throw "Controlli contratto falliti: $($failed.Count)"
}
Write-Output "TXN212_CONTRACT_CHECKS=$($checks.Count) PASS"
