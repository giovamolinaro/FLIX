#requires -Version 5.1
param(
    [Parameter(Mandatory = $true)][string]$SparseMsix,
    [Parameter(Mandatory = $true)][string]$ExternalRoot,
    [switch]$Simulate,
    [string]$SimulatedStorePath,
    [string]$UserDataRoot
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'FlixSparsePackageState.ps1')
if (-not (Test-Path -LiteralPath $SparseMsix)) { throw "MSIX sparse assente: $SparseMsix" }
$external = [IO.Path]::GetFullPath($ExternalRoot)
if (-not (Test-Path -LiteralPath (Join-Path $external 'Flix.exe'))) {
    throw "Payload esterno incompleto: Flix.exe assente in $external"
}
if (-not (Test-Path -LiteralPath (Join-Path $external 'FlixShellModern06A.dll'))) {
    throw "Payload esterno incompleto: COM FlixShellModern06A.dll assente in $external"
}
if (-not $UserDataRoot) { $UserDataRoot = Join-Path $env:LOCALAPPDATA 'Flix' }
$txnDir = Join-Path $UserDataRoot 'installer-transaction'
New-Item -ItemType Directory -Path $txnDir -Force | Out-Null
$identity = Get-FlixAuthorizedSparseIdentity
$pre = Get-FlixSparseSnapshot -ExternalRoot $external -SimulatedStorePath $SimulatedStorePath -Simulate:$Simulate
$evidence = @{
    sparseMsix = $SparseMsix
    externalRoot = $external
    simulate = [bool]$Simulate
    identityName = $identity.Name
    packageFamilyName = $identity.PackageFamilyName
    registerCommand = "Add-AppxPackage -Path `"$SparseMsix`" -ExternalLocation `"$external`""
    prePackageCount = @($pre.Packages).Count
    faultBeforeAdd = $false
    registered = $false
}
$labFaultMarker = Join-Path $external '.flix-lab-fault-enabled'
if ($env:FLIX_BLOCK_SPARSE_REGISTER -eq '1') {
    if (-not (Test-Path -LiteralPath $labFaultMarker)) {
        Write-Warning 'FLIX_BLOCK_SPARSE_REGISTER ignorato: payload non LAB-FAULT (nessun marker).'
    }
    else {
        $evidence.faultBeforeAdd = $true
        $evidence.result = 'FAULT_BEFORE_ADD'
        $evidence | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $txnDir 'sparse-register-result.json') -Encoding UTF8
        throw 'Registrazione sparse bloccata (FLIX_BLOCK_SPARSE_REGISTER=1, LAB-FAULT).'
    }
}
if ($Simulate) {
    $evidence.result = 'SIMULATED'
    $record = [pscustomobject]@{
        Name = $identity.Name
        PackageFamilyName = $identity.PackageFamilyName
        PackageFullName = ($identity.Name + '_' + $identity.Version + '_neutral__' + ($identity.PackageFamilyName.Split('_')[-1]))
        Version = $identity.Version
        Publisher = 'CN=FLIX-LAB-06C-CANDIDATE'
        User = 'simulated-user'
        InstallLocation = $external
        ExternalLocation = $external
    }
    $already = @($pre.Packages | Where-Object { $_.PackageFullName -eq $record.PackageFullName })
    if ($already.Count -eq 0) {
        $newSnap = [pscustomobject]@{ Captured = $true; Verifiable = $true; Packages = (@($pre.Packages) + @($record)) }
        if ($SimulatedStorePath) { Save-FlixSimulatedSparseStore -Path $SimulatedStorePath -Snapshot $newSnap }
    }
    $evidence.registered = $true
    $post = Get-FlixSparseSnapshot -ExternalRoot $external -SimulatedStorePath $SimulatedStorePath -Simulate:$Simulate
    if (@($post.Packages).Count -lt 1) { throw 'Postcondizione sparse: registrazione simulata non visibile.' }
    $evidence | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $txnDir 'sparse-register-result.json') -Encoding UTF8
    Write-Output 'SIMULATE_OK'
    exit 0
}
Add-AppxPackage -Path $SparseMsix -ExternalLocation $external -ErrorAction Stop | Out-Null
$evidence.registered = $true
$post = Get-FlixSparseSnapshot -ExternalRoot $external
if (-not $post.Verifiable) { throw 'Postcondizione sparse: enumerazione non qualificabile dopo registrazione.' }
$match = @($post.Packages | Where-Object {
        $_.Name -eq $identity.Name -and $_.PackageFamilyName -eq $identity.PackageFamilyName
    })
if ($match.Count -lt 1) { throw 'Postcondizione sparse: identità autorizzata assente dopo Add-AppxPackage.' }
$evidence.postPackageFullName = [string]$match[0].PackageFullName
$evidence.postVersion = [string]$match[0].Version
if ($match[0].PSObject.Properties['ExternalLocationStatus'] -and $match[0].ExternalLocationStatus -eq 'not-observable') {
    throw 'ExternalLocation sparse non osservabile dopo registrazione. Gate NOT VERIFIED.'
}
$evidence | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $txnDir 'sparse-register-result.json') -Encoding UTF8
Write-FlixSparseObservation -UserDataRoot $UserDataRoot -Snapshot $post -Kind 'post-register' -ExpectedExternalLocation $external | Out-Null
Write-Output 'REGISTER_OK'
exit 0
