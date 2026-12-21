#requires -Version 5.1
# Funzioni sparse condivise. Identità = Name MSIX, PFN = PublisherId. Il thumbprint non è PublisherId.
$script:FlixSparseAuthorizedName = 'Flix.ShellModern.Candidate.06C'
$script:FlixSparseObservedPfn = 'Flix.ShellModern.Candidate.06C_vfzsx7f9pq3aw'
$script:FlixSparseAuthorizedVersion = '1.0.8.0'
$script:FlixSparseCertThumbprint = '16B8325FB634A9C5F497E7159531B8EED4CB3239'

function Get-FlixAuthorizedSparseIdentity {
    return [pscustomobject]@{
        Name = $script:FlixSparseAuthorizedName
        PackageFamilyName = $script:FlixSparseObservedPfn
        Version = $script:FlixSparseAuthorizedVersion
    }
}

function Test-FlixSparseThumbprintConfusion([string]$PackageFamilyName) {
    if ([string]::IsNullOrWhiteSpace($PackageFamilyName)) { return $false }
    return $PackageFamilyName.ToUpperInvariant().Contains($script:FlixSparseCertThumbprint.ToUpperInvariant())
}

function Get-FlixCurrentUserSid {
    return [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
}

function Get-FlixObservedExternalLocation {
    param($Package)
    $status = 'not-observable'
    $observed = $null
    try {
        $null = [Windows.Management.Deployment.PackageManager, Windows.Management.Deployment, ContentType = WindowsRuntime]
        $pm = New-Object Windows.Management.Deployment.PackageManager
        $sid = Get-FlixCurrentUserSid
        $full = [string]$Package.PackageFullName
        foreach ($pkg in @($pm.FindPackagesForUser($sid))) {
            if ([string]$pkg.Id.FullName -ne $full) { continue }
            foreach ($propName in @('UserExternalPath', 'EffectiveExternalPath')) {
                try {
                    $prop = $pkg.GetType().GetProperty($propName)
                    if ($prop) {
                        $val = $prop.GetValue($pkg)
                        if ($val) {
                            return [pscustomobject]@{ Status = 'observed'; Path = [string]$val; Property = $propName }
                        }
                    }
                } catch { }
            }
            try {
                if ($pkg.PSObject.Properties['UserExternalLocation'] -and $pkg.UserExternalLocation) {
                    $path = [string]$pkg.UserExternalLocation.Path
                    if ($path) { return [pscustomobject]@{ Status = 'observed'; Path = $path; Property = 'UserExternalLocation' } }
                }
            } catch { }
            try {
                if ($pkg.PSObject.Properties['EffectiveExternalLocation'] -and $pkg.EffectiveExternalLocation) {
                    $path = [string]$pkg.EffectiveExternalLocation.Path
                    if ($path) { return [pscustomobject]@{ Status = 'observed'; Path = $path; Property = 'EffectiveExternalLocation' } }
                }
            } catch { }
        }
    } catch {
        $status = 'not-observable'
    }
    if ($Package.PSObject.Properties['ExternalLocation'] -and $Package.ExternalLocation) {
        return [pscustomobject]@{ Status = 'observed'; Path = [string]$Package.ExternalLocation; Property = 'record' }
    }
    return [pscustomobject]@{ Status = $status; Path = $null; Property = '' }
}

function ConvertTo-FlixSparseRecord {
    param($Package, [string]$ExternalRoot)
    $sid = Get-FlixCurrentUserSid
    $observedExt = Get-FlixObservedExternalLocation -Package $Package
    $record = [ordered]@{
        Name = [string]$Package.Name
        PackageFamilyName = [string]$Package.PackageFamilyName
        PackageFullName = [string]$Package.PackageFullName
        Version = [string]$Package.Version
        Publisher = [string]$Package.Publisher
        User = $(if ($Package.PSObject.Properties['User'] -and $Package.User) { [string]$Package.User } else { $sid })
        InstallLocation = [string]$Package.InstallLocation
        ExternalLocation = $observedExt.Path
        ExternalLocationStatus = [string]$observedExt.Status
        ExpectedExternalLocation = $(if ($ExternalRoot) { [IO.Path]::GetFullPath($ExternalRoot) } else { '' })
    }
    return [pscustomobject]$record
}

function Get-FlixSparseSnapshot {
    param(
        [string]$ExternalRoot = '',
        [string]$SimulatedStorePath = '',
        [switch]$Simulate
    )
    $identity = Get-FlixAuthorizedSparseIdentity
    $captured = $false
    $verifiable = $false
    $enumError = $null
    $enumStatus = $null
    $packageList = New-Object System.Collections.Generic.List[object]
    try {
        $found = New-Object System.Collections.Generic.List[object]
        if ($Simulate) {
            if ($SimulatedStorePath -and (Test-Path -LiteralPath $SimulatedStorePath -PathType Leaf)) {
                $doc = Get-Content -LiteralPath $SimulatedStorePath -Raw -Encoding UTF8 | ConvertFrom-Json
                if ($null -eq $doc) { throw 'Store simulato sparse vuoto o non decodificabile.' }
                $raw = $null
                if ($doc.PSObject.Properties['packages']) { $raw = $doc.packages }
                elseif ($doc.PSObject.Properties['Packages']) { $raw = $doc.Packages }
                foreach ($item in @($raw)) {
                    if ($null -ne $item) { [void]$found.Add($item) }
                }
            }
        }
        else {
            foreach ($pkg in @(Get-AppxPackage -ErrorAction Stop)) {
                if ([string]$pkg.Name -eq $identity.Name) { [void]$found.Add($pkg) }
            }
        }
        foreach ($pkg in $found) {
            $name = [string]$pkg.Name
            if ($name -ne $identity.Name) { continue }
            $pfn = [string]$pkg.PackageFamilyName
            if (Test-FlixSparseThumbprintConfusion $pfn) {
                throw "PFN sparse confonde il thumbprint del certificato con PublisherId: $pfn"
            }
            if ($pfn -ne $identity.PackageFamilyName) {
                throw "PFN sparse non autorizzato (atteso=$($identity.PackageFamilyName), effettivo=$pfn)."
            }
            [void]$packageList.Add((ConvertTo-FlixSparseRecord -Package $pkg -ExternalRoot $ExternalRoot))
        }
        $captured = $true
        $verifiable = $true
        $enumStatus = $(if ($packageList.Count -eq 0) { 'success-empty' } else { 'success-found' })
    }
    catch {
        $captured = $false
        $verifiable = $false
        $enumError = [string]$_.Exception.Message
        throw "Enumerazione sparse non qualificabile: $enumError"
    }
    return [pscustomobject]@{
        Captured = $captured
        Verifiable = $verifiable
        EnumerationError = $enumError
        EnumerationStatus = $enumStatus
        IdentityName = $identity.Name
        AuthorizedPackageFamilyName = $identity.PackageFamilyName
        CaptureSource = $(if ($Simulate) { 'simulate' } else { 'windows-appx' })
        ChangedByTransaction = $false
        UserSid = Get-FlixCurrentUserSid
        ExpectedExternalLocation = $(if ($ExternalRoot) { [IO.Path]::GetFullPath($ExternalRoot) } else { '' })
        Packages = $packageList.ToArray()
    }
}

function Write-FlixSparseObservation {
    param(
        [Parameter(Mandatory = $true)][string]$UserDataRoot,
        [Parameter(Mandatory = $true)]$Snapshot,
        [Parameter(Mandatory = $true)][string]$Kind,
        [string]$TransactionId = '',
        [string]$ExpectedExternalLocation = '',
        [string]$RestoreAttemptId = ''
    )
    $txnDir = Join-Path $UserDataRoot 'installer-transaction'
    New-Item -ItemType Directory -Path $txnDir -Force | Out-Null
    $statePath = Join-Path $txnDir 'active-transaction.json'
    if (-not $TransactionId -and (Test-Path -LiteralPath $statePath -PathType Leaf)) {
        Add-Type -AssemblyName System.Web.Extensions
        $serializer = New-Object System.Web.Script.Serialization.JavaScriptSerializer
        $serializer.MaxJsonLength = 67108864
        $doc = $serializer.DeserializeObject((Get-Content -LiteralPath $statePath -Raw -Encoding UTF8))
        if ($doc -and $doc.ContainsKey('TransactionId')) { $TransactionId = [string]$doc['TransactionId'] }
        elseif ($doc -and $doc.ContainsKey('transactionId')) { $TransactionId = [string]$doc['transactionId'] }
    }
    $packages = @($Snapshot.Packages)
    $extStatus = 'absent'
    $observedExt = $null
    foreach ($pkg in $packages) {
        if ($pkg.PSObject.Properties['ExternalLocationStatus']) { $extStatus = [string]$pkg.ExternalLocationStatus }
        if ($pkg.ExternalLocation) { $observedExt = [string]$pkg.ExternalLocation; break }
    }
    if ($packages.Count -eq 0) { $extStatus = 'absent' }
    $enumStatus = [string]$Snapshot.EnumerationStatus
    if (-not $enumStatus) {
        $enumStatus = $(if ($packages.Count -eq 0) { 'success-empty' } else { 'success-found' })
    }
    $observation = [ordered]@{
        Schema = 'flix-sparse-observation/1'
        TransactionId = $TransactionId
        RestoreAttemptId = $RestoreAttemptId
        Kind = $Kind
        CaptureSource = [string]$Snapshot.CaptureSource
        UserSid = $(if ($Snapshot.PSObject.Properties['UserSid'] -and $Snapshot.UserSid) { [string]$Snapshot.UserSid } else { Get-FlixCurrentUserSid })
        CapturedUtc = (Get-Date).ToUniversalTime().ToString('o')
        EnumerationStatus = $enumStatus
        ExpectedExternalLocation = $(if ($ExpectedExternalLocation) { $ExpectedExternalLocation } elseif ($Snapshot.PSObject.Properties['ExpectedExternalLocation']) { [string]$Snapshot.ExpectedExternalLocation } else { '' })
        ObservedExternalLocation = $observedExt
        ExternalLocationStatus = $extStatus
        Simulated = [bool]([string]$Snapshot.CaptureSource -eq 'simulate')
        Verifiable = [bool]$Snapshot.Verifiable
        EnumerationError = [string]$Snapshot.EnumerationError
        Packages = $packages
    }
    $json = ($observation | ConvertTo-Json -Depth 8)
    $path = Join-Path $txnDir 'sparse-observation.json'
    $tmp = $path + '.tmp'
    [IO.File]::WriteAllText($tmp, $json)
    [IO.File]::Copy($tmp, $path, $true)
    Remove-Item -LiteralPath $tmp -Force -ErrorAction SilentlyContinue
    return $path
}

function Test-FlixSparseSnapshotsEqual($Expected, $Actual) {
    if (-not $Expected -or -not $Actual) { return $false }
    $exp = @($Expected.Packages)
    $act = @($Actual.Packages)
    if ($exp.Count -ne $act.Count) { return $false }
    foreach ($want in $exp) {
        $have = $act | Where-Object { $_.PackageFullName -eq $want.PackageFullName } | Select-Object -First 1
        if (-not $have) { return $false }
        if ($have.Name -cne $want.Name) { return $false }
        if ($have.PackageFamilyName -ne $want.PackageFamilyName) { return $false }
        if ($have.Version -ne $want.Version) { return $false }
        if ($want.User -and ($have.User -ne $want.User)) { return $false }
        if ($want.ExternalLocation -and ($have.ExternalLocation -ne $want.ExternalLocation)) { return $false }
    }
    return $true
}

function Save-FlixSimulatedSparseStore {
    param([string]$Path, $Snapshot)
    $dir = Split-Path -Parent $Path
    if ($dir) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
    $payload = @{ packages = @($Snapshot.Packages) }
    ($payload | ConvertTo-Json -Depth 6) | Set-Content -LiteralPath $Path -Encoding UTF8
}

function Restore-FlixSparseFromSnapshot {
    param(
        $Previous,
        [string]$ExternalRoot = '',
        [string]$SimulatedStorePath = '',
        [switch]$Simulate,
        [string]$SparseMsix = ''
    )
    if (-not $Previous -or -not $Previous.Verifiable) {
        throw 'Snapshot sparse pre-transazione non verificabile. Rollback complessivo incompleto.'
    }
    $identity = Get-FlixAuthorizedSparseIdentity
    $current = Get-FlixSparseSnapshot -ExternalRoot $ExternalRoot -SimulatedStorePath $SimulatedStorePath -Simulate:$Simulate
    $previousFull = @($Previous.Packages | ForEach-Object { [string]$_.PackageFullName })
    $introduced = @($current.Packages | Where-Object { $previousFull -notcontains $_.PackageFullName })
    foreach ($extra in $introduced) {
        if ($Simulate) {
            $kept = @($current.Packages | Where-Object { $_.PackageFullName -ne $extra.PackageFullName })
            $current = [pscustomobject]@{
                Captured = $true
                Verifiable = $true
                Packages = $kept
                IdentityName = $identity.Name
                AuthorizedPackageFamilyName = $identity.PackageFamilyName
            }
            if ($SimulatedStorePath) { Save-FlixSimulatedSparseStore -Path $SimulatedStorePath -Snapshot $current }
        }
        else {
            if (-not $extra.PackageFullName) { throw 'Rimozione sparse rifiutata: PackageFullName assente.' }
            Remove-AppxPackage -Package $extra.PackageFullName -ErrorAction Stop
        }
    }
    $current = Get-FlixSparseSnapshot -ExternalRoot $ExternalRoot -SimulatedStorePath $SimulatedStorePath -Simulate:$Simulate
    $currentFull = @($current.Packages | ForEach-Object { [string]$_.PackageFullName })
    foreach ($missing in @($Previous.Packages)) {
        if ($currentFull -contains $missing.PackageFullName) { continue }
        if ($Simulate) {
            $restored = @($current.Packages) + @($missing)
            $current = [pscustomobject]@{
                Captured = $true
                Verifiable = $true
                Packages = $restored
                IdentityName = $identity.Name
                AuthorizedPackageFamilyName = $identity.PackageFamilyName
            }
            if ($SimulatedStorePath) { Save-FlixSimulatedSparseStore -Path $SimulatedStorePath -Snapshot $current }
            continue
        }
        if (-not $SparseMsix -or -not (Test-Path -LiteralPath $SparseMsix -PathType Leaf)) {
            throw "Pacchetto sparse preesistente assente e MSIX di ripristino non disponibile: $($missing.PackageFullName)"
        }
        $external = $ExternalRoot
        if (-not $external -and $missing.ExternalLocation) { $external = [string]$missing.ExternalLocation }
        if (-not $external) { throw "Radice esterna assente per ripristino sparse $($missing.PackageFullName)." }
        Add-AppxPackage -Path $SparseMsix -ExternalLocation $external -ErrorAction Stop | Out-Null
    }
    $final = Get-FlixSparseSnapshot -ExternalRoot $ExternalRoot -SimulatedStorePath $SimulatedStorePath -Simulate:$Simulate
    if (-not (Test-FlixSparseSnapshotsEqual $Previous $final)) {
        throw 'Postcondizione sparse non verificata dopo restore.'
    }
    return $final
}

function Get-FlixTxnSparseSnapshot([string]$UserDataRoot) {
    $statePath = Join-Path (Join-Path $UserDataRoot 'installer-transaction') 'active-transaction.json'
    if (-not (Test-Path -LiteralPath $statePath -PathType Leaf)) {
        throw 'Stato transazione assente: snapshot sparse non recuperabile.'
    }
    Add-Type -AssemblyName System.Web.Extensions
    $serializer = New-Object System.Web.Script.Serialization.JavaScriptSerializer
    $serializer.MaxJsonLength = 67108864
    $raw = Get-Content -LiteralPath $statePath -Raw -Encoding UTF8
    $doc = $serializer.DeserializeObject($raw)
    if (-not $doc) { throw 'Stato transazione non decodificabile.' }
    $sparse = $null
    if ($doc.ContainsKey('Sparse')) { $sparse = $doc['Sparse'] }
    elseif ($doc.ContainsKey('sparse')) { $sparse = $doc['sparse'] }
    if (-not $sparse) { throw 'Snapshot sparse assente nello stato transazione.' }
    $packages = @()
    $pkgRaw = $null
    if ($sparse.ContainsKey('Packages')) { $pkgRaw = $sparse['Packages'] }
    elseif ($sparse.ContainsKey('packages')) { $pkgRaw = $sparse['packages'] }
    if ($pkgRaw) {
        foreach ($item in @($pkgRaw)) {
            $packages += [pscustomobject]@{
                Name = [string]$item['Name']
                PackageFamilyName = [string]$item['PackageFamilyName']
                PackageFullName = [string]$item['PackageFullName']
                Version = [string]$item['Version']
                Publisher = [string]$item['Publisher']
                User = [string]$item['User']
                InstallLocation = [string]$item['InstallLocation']
                ExternalLocation = [string]$item['ExternalLocation']
            }
        }
    }
    $verifiable = $false
    if ($sparse.ContainsKey('Verifiable')) { $verifiable = [bool]$sparse['Verifiable'] }
    $captured = $false
    if ($sparse.ContainsKey('Captured')) { $captured = [bool]$sparse['Captured'] }
    return [pscustomobject]@{
        Captured = $captured
        Verifiable = $verifiable
        EnumerationError = [string]$sparse['EnumerationError']
        Packages = $packages
        IdentityName = [string]$sparse['IdentityName']
        AuthorizedPackageFamilyName = [string]$sparse['AuthorizedPackageFamilyName']
    }
}
