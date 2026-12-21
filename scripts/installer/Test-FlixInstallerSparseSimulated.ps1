#requires -Version 5.1
param(
    [Parameter(Mandatory = $true)][string]$EvidenceDir
)
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Path $EvidenceDir -Force | Out-Null
. (Join-Path $PSScriptRoot 'FlixSparsePackageState.ps1')
$unreg = Join-Path $PSScriptRoot 'Unregister-FlixSparsePackage.ps1'
$regLab = Join-Path $PSScriptRoot 'Register-FlixSparsePackage.lab.ps1'
$checks = New-Object System.Collections.Generic.List[object]
function Add-Check([string]$Name, [bool]$Ok, [string]$Detail) {
    [void]$checks.Add([pscustomobject]@{ name = $Name; pass = [bool]$Ok; detail = $Detail; kind = 'simulated' })
}

$work = Join-Path $env:TEMP ('flix-sparse-sim-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work -Force | Out-Null
try {
    $identity = Get-FlixAuthorizedSparseIdentity
    $baselinePkg = [pscustomobject]@{
        Name = $identity.Name
        PackageFamilyName = $identity.PackageFamilyName
        PackageFullName = ($identity.Name + '_' + $identity.Version + '_neutral__vfzsx7f9pq3aw')
        Version = $identity.Version
        Publisher = 'CN=FLIX-LAB-06C-CANDIDATE'
        User = 'simulated-user'
        InstallLocation = $work
        ExternalLocation = $work
    }
    $store = Join-Path $work 'appx-store.json'
    Save-FlixSimulatedSparseStore -Path $store -Snapshot ([pscustomobject]@{ Packages = @($baselinePkg) })

    $user = Join-Path $work 'userdata'
    $txn = Join-Path $user 'installer-transaction'
    New-Item -ItemType Directory -Path $txn -Force | Out-Null
    $pre = Get-FlixSparseSnapshot -ExternalRoot $work -SimulatedStorePath $store -Simulate
    $state = @{
        Schema = 'flix-installer-transaction/2'
        Phase = 'sealed'
        Sparse = @{
            Captured = $true
            Verifiable = $true
            IdentityName = $identity.Name
            AuthorizedPackageFamilyName = $identity.PackageFamilyName
            CaptureSource = 'simulate'
            ChangedByTransaction = $false
            Packages = @($baselinePkg)
        }
    }
    ($state | ConvertTo-Json -Depth 8) | Set-Content -LiteralPath (Join-Path $txn 'active-transaction.json') -Encoding UTF8

    & $unreg -RestoreFromTransaction -Simulate -SimulatedStorePath $store -UserDataRoot $user -ExternalRoot $work
    $preserveRc = $LASTEXITCODE
    $afterPreserve = Get-FlixSparseSnapshot -ExternalRoot $work -SimulatedStorePath $store -Simulate
    Add-Check 'update_fault_before_add_preserves_baseline' (
        $preserveRc -eq 0 -and (Test-FlixSparseSnapshotsEqual $pre $afterPreserve) -and @($afterPreserve.Packages).Count -eq 1
    ) "rc=$preserveRc count=$(@($afterPreserve.Packages).Count)"

    $introduced = [pscustomobject]@{
        Name = $identity.Name
        PackageFamilyName = $identity.PackageFamilyName
        PackageFullName = ($identity.Name + '_' + $identity.Version + '_neutral_txn_vfzsx7f9pq3aw')
        Version = $identity.Version
        Publisher = 'CN=FLIX-LAB-06C-CANDIDATE'
        User = 'simulated-user'
        InstallLocation = $work
        ExternalLocation = $work
    }
    Save-FlixSimulatedSparseStore -Path $store -Snapshot ([pscustomobject]@{ Packages = @($baselinePkg, $introduced) })
    & $unreg -RestoreFromTransaction -Simulate -SimulatedStorePath $store -UserDataRoot $user -ExternalRoot $work
    $restoreRc = $LASTEXITCODE
    $afterRestore = Get-FlixSparseSnapshot -ExternalRoot $work -SimulatedStorePath $store -Simulate
    Add-Check 'sparse_modified_restored_to_baseline' (
        $restoreRc -eq 0 -and @($afterRestore.Packages).Count -eq 1 -and $afterRestore.Packages[0].PackageFullName -eq $baselinePkg.PackageFullName
    ) "rc=$restoreRc count=$(@($afterRestore.Packages).Count)"

    Save-FlixSimulatedSparseStore -Path $store -Snapshot ([pscustomobject]@{ Packages = @() })
    $emptyState = Join-Path $txn 'active-transaction.json'
    $first = @{
        Schema = 'flix-installer-transaction/2'
        Phase = 'open'
        Sparse = @{
            Captured = $true
            Verifiable = $true
            IdentityName = $identity.Name
            AuthorizedPackageFamilyName = $identity.PackageFamilyName
            CaptureSource = 'simulate'
            ChangedByTransaction = $false
            Packages = @()
        }
    }
    ($first | ConvertTo-Json -Depth 8) | Set-Content -LiteralPath $emptyState -Encoding UTF8
    & $unreg -RestoreFromTransaction -Simulate -SimulatedStorePath $store -UserDataRoot $user -ExternalRoot $work
    $firstRc = $LASTEXITCODE
    $afterFirst = Get-FlixSparseSnapshot -ExternalRoot $work -SimulatedStorePath $store -Simulate
    Add-Check 'first_install_rollback_without_sparse' (
        $firstRc -eq 0 -and @($afterFirst.Packages).Count -eq 0
    ) "rc=$firstRc count=$(@($afterFirst.Packages).Count)"

    $unregSrc = Get-Content -LiteralPath $unreg -Raw
    $labReg = Get-Content -LiteralPath $regLab -Raw
    $libSrc = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'FlixSparsePackageState.ps1') -Raw
    Add-Check 'no_wildcard_authorization' ($unregSrc -notmatch 'Candidate\.06C\*' -and $libSrc -notmatch 'Candidate\.06C\*') 'nessuna wildcard come criterio di rimozione'
    Add-Check 'no_thumbprint_as_pfn' ($unregSrc -notmatch '16b8325fb634a9c5f497e7159531b8eed4cb3239') 'nessun thumbprint usato come PFN'
    Add-Check 'lab_fault_before_add' ($labReg -match 'FLIX_BLOCK_SPARSE_REGISTER' -and $labReg -match 'faultBeforeAdd') 'fault LAB prima di Add-AppxPackage'
    Add-Check 'exact_authorized_name' ($libSrc -match 'Flix\.ShellModern\.Candidate\.06C' -and $libSrc -match 'vfzsx7f9pq3aw') 'identita e PFN osservato'
}
finally {
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}

$checks | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $EvidenceDir 'sparse-simulated-checks.json') -Encoding UTF8
$failed = @($checks | Where-Object { -not $_.pass })
if ($failed.Count -gt 0) {
    $failed | Format-Table -AutoSize | Out-String | Write-Output
    throw "Controlli sparse simulati falliti: $($failed.Count)"
}
Write-Output "SPARSE_SIMULATED_CHECKS=$($checks.Count) PASS"
