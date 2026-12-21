#requires -Version 5.1
param(
    [string]$SparseMsix,
    [string]$ExternalRoot,
    [string]$UserDataRoot,
    [switch]$RestoreFromTransaction,
    [string]$RestoreAttemptId = '',
    [switch]$Simulate,
    [string]$SimulatedStorePath
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'FlixSparsePackageState.ps1')
$identity = Get-FlixAuthorizedSparseIdentity
if (-not $UserDataRoot) {
    $UserDataRoot = Join-Path $env:LOCALAPPDATA 'Flix'
}
$txnRoot = Join-Path $UserDataRoot 'installer-transaction'
if (-not $ExternalRoot) {
    $txnRoot = Join-Path $env:TEMP 'flix-sparse-unregister'
}
New-Item -ItemType Directory -Path $txnRoot -Force | Out-Null
$report = Join-Path $txnRoot 'sparse-unregister.json'
$errors = New-Object System.Collections.Generic.List[string]
$removed = New-Object System.Collections.Generic.List[string]
$restored = $false
$preserved = $false
$finalSnapshot = $null
try {
    if ($RestoreFromTransaction) {
        $previous = Get-FlixTxnSparseSnapshot -UserDataRoot $UserDataRoot
        if (-not $previous.Verifiable -or -not $previous.Captured) {
            throw 'Snapshot sparse pre-transazione non verificabile. Rollback complessivo incompleto; backup da conservare.'
        }
        $before = Get-FlixSparseSnapshot -ExternalRoot $ExternalRoot -SimulatedStorePath $SimulatedStorePath -Simulate:$Simulate
        if (Test-FlixSparseSnapshotsEqual $previous $before) {
            $preserved = $true
            $finalSnapshot = $before
        }
        else {
            $finalSnapshot = Restore-FlixSparseFromSnapshot -Previous $previous -ExternalRoot $ExternalRoot -SimulatedStorePath $SimulatedStorePath -Simulate:$Simulate -SparseMsix $SparseMsix
            $restored = $true
        }
        if (-not (Test-FlixSparseSnapshotsEqual $previous $finalSnapshot)) {
            throw 'Postcondizione sparse non verificata dopo restore.'
        }
    }
    else {
        $current = Get-FlixSparseSnapshot -ExternalRoot $ExternalRoot -SimulatedStorePath $SimulatedStorePath -Simulate:$Simulate
        foreach ($pkg in @($current.Packages)) {
            $full = [string]$pkg.PackageFullName
            if (-not $full) { throw 'Rimozione sparse rifiutata: PackageFullName assente.' }
            if ([string]$pkg.Name -ne $identity.Name) { throw "Rimozione rifiutata: identità non autorizzata $($pkg.Name)." }
            if ([string]$pkg.PackageFamilyName -ne $identity.PackageFamilyName) {
                throw "Rimozione rifiutata: PFN non autorizzato $($pkg.PackageFamilyName)."
            }
            if ($Simulate) {
                $kept = @($current.Packages | Where-Object { $_.PackageFullName -ne $full })
                $current = [pscustomobject]@{ Captured = $true; Verifiable = $true; Packages = $kept }
                if ($SimulatedStorePath) { Save-FlixSimulatedSparseStore -Path $SimulatedStorePath -Snapshot $current }
            }
            else {
                Remove-AppxPackage -Package $full -ErrorAction Stop
            }
            [void]$removed.Add($full)
        }
        $finalSnapshot = Get-FlixSparseSnapshot -ExternalRoot $ExternalRoot -SimulatedStorePath $SimulatedStorePath -Simulate:$Simulate
        if (@($finalSnapshot.Packages).Count -ne 0) {
            throw 'Postcondizione sparse: pacchetto autorizzato ancora presente dopo unregister.'
        }
    }
}
catch {
    [void]$errors.Add([string]$_.Exception.Message)
}
[pscustomobject]@{
    utc = (Get-Date).ToUniversalTime().ToString('o')
    mode = $(if ($RestoreFromTransaction) { 'restore' } else { 'unregister' })
    identityName = $identity.Name
    packageFamilyName = $identity.PackageFamilyName
    removed = @($removed)
    restored = $restored
    preserved = $preserved
    simulate = [bool]$Simulate
    errors = @($errors)
    success = ($errors.Count -eq 0)
    verifiable = [bool]($finalSnapshot -and $finalSnapshot.Verifiable)
    packageCount = $(if ($finalSnapshot) { @($finalSnapshot.Packages).Count } else { -1 })
    reportPath = $report
} | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $report -Encoding UTF8
if ($errors.Count -eq 0 -and $finalSnapshot) {
    $obsKind = $(if ($RestoreFromTransaction) { 'post-restore' } else { 'post-unregister' })
    Write-FlixSparseObservation -UserDataRoot $UserDataRoot -Snapshot $finalSnapshot -Kind $obsKind -ExpectedExternalLocation $ExternalRoot -RestoreAttemptId $RestoreAttemptId | Out-Null
}
if ($errors.Count -gt 0) {
    Write-Error ($errors -join '; ')
    exit 1
}
if ($RestoreFromTransaction -and $preserved) {
    Write-Output 'SPARSE_PRESERVED'
}
elseif ($RestoreFromTransaction) {
    Write-Output 'SPARSE_RESTORED'
}
else {
    Write-Output "UNREGISTER_OK count=$($removed.Count)"
}
exit 0
