#requires -Version 5.1
param(
    [Parameter(Mandatory = $true)][string]$PayloadRoot,
    [Parameter(Mandatory = $true)][string]$UserDataRoot,
    [Parameter(Mandatory = $true)][string]$DistributionManifest,
    [string]$ExpectedDistributionSha = '',
    [string]$UninstallRegistryKey = '',
    [string]$ResumeTransactionId = ''
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'FlixSparsePackageState.ps1')
$script:BackupToClean = $null
trap {
    if ($script:BackupToClean -and (Test-Path -LiteralPath $script:BackupToClean)) {
        Remove-Item -LiteralPath $script:BackupToClean -Recurse -Force -ErrorAction SilentlyContinue
    }
    Write-Error -ErrorAction Continue $_
    exit 1
}
Add-Type -AssemblyName System.Web.Extensions
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
public sealed class FlixTxnEntry {
    public string RelativePath { get; set; }
    public string Role { get; set; }
    public string Action { get; set; }
    public string PreSha256 { get; set; }
    public string PostSha256 { get; set; }
    public string BackupRelative { get; set; }
    public bool ExistedBefore { get; set; }
}
public sealed class FlixTxnValue {
    public string Name { get; set; }
    public string Data { get; set; }
    public string Kind { get; set; }
}
public sealed class FlixTxnState {
    public string Schema { get; set; }
    public string Phase { get; set; }
    public string Kind { get; set; }
    public string BackupRoot { get; set; }
    public string OpenedUtc { get; set; }
    public int BackedUpFileCount { get; set; }
    public string PayloadRoot { get; set; }
    public string DistributionSha256 { get; set; }
    public bool PayloadDirectoryExisted { get; set; }
    public string UninstallRegistryKey { get; set; }
    public bool UninstallKeyExisted { get; set; }
    public List<FlixTxnValue> UninstallValues { get; set; }
    public List<string> PreExistingDirectories { get; set; }
    public List<FlixTxnEntry> Entries { get; set; }
    public string SealedUtc { get; set; }
    public string RolledBackUtc { get; set; }
    public bool MenusEnabledBefore { get; set; }
    public FlixSparseSnapshot Sparse { get; set; }
    public string TransactionId { get; set; }
    public string OperationType { get; set; }
    public string UserSid { get; set; }
    public string LogicalState { get; set; }
    public int JournalGeneration { get; set; }
    public string PayloadRootAuthorized { get; set; }
    public string UserDataRootAuthorized { get; set; }
}
public sealed class FlixSparsePackageRecord {
    public string Name { get; set; }
    public string PackageFamilyName { get; set; }
    public string PackageFullName { get; set; }
    public string Version { get; set; }
    public string Publisher { get; set; }
    public string User { get; set; }
    public string InstallLocation { get; set; }
    public string ExternalLocation { get; set; }
}
public sealed class FlixSparseSnapshot {
    public bool Captured { get; set; }
    public bool Verifiable { get; set; }
    public string EnumerationError { get; set; }
    public string IdentityName { get; set; }
    public string AuthorizedPackageFamilyName { get; set; }
    public string CaptureSource { get; set; }
    public bool ChangedByTransaction { get; set; }
    public List<FlixSparsePackageRecord> Packages { get; set; }
}
'@

function Test-Reparse([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) { return $false }
    $item = Get-Item -LiteralPath $Path -Force
    return (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0)
}

function Get-FullDir([string]$Path) {
    return [IO.Path]::GetFullPath($Path).TrimEnd('\')
}

function Test-Nested([string]$Left, [string]$Right) {
    $a = Get-FullDir $Left
    $b = Get-FullDir $Right
    return $a.StartsWith($b + '\', [StringComparison]::OrdinalIgnoreCase) -or $b.StartsWith($a + '\', [StringComparison]::OrdinalIgnoreCase)
}

function Resolve-Under([string]$Root, [string]$Relative) {
    $norm = ($Relative -replace '/', '\')
    if ([IO.Path]::IsPathRooted($norm) -or $norm.Contains(':') -or $norm.StartsWith('\') -or $norm.StartsWith('/')) {
        throw "Percorso assoluto non consentito: $Relative"
    }
    foreach ($segment in ($norm.Split('\') | Where-Object { $_ -ne '' })) {
        if ($segment -eq '.' -or $segment -eq '..') { throw "Path traversal: $Relative" }
        if ($segment.IndexOfAny([IO.Path]::GetInvalidFileNameChars()) -ge 0) { throw "Percorso non valido: $Relative" }
    }
    $full = [IO.Path]::GetFullPath((Join-Path (Get-FullDir $Root) $norm))
    $rootFull = Get-FullDir $Root
    if (-not ($full.Equals($rootFull, [StringComparison]::OrdinalIgnoreCase) -or $full.StartsWith($rootFull + '\', [StringComparison]::OrdinalIgnoreCase))) {
        throw "Percorso fuori root: $Relative"
    }
    return $full
}

function Get-Sha([string]$Path) {
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash
}

function Get-Rel([string]$Root, [string]$Full) {
    $rootFull = (Get-FullDir $Root) + '\'
    $fullPath = [IO.Path]::GetFullPath($Full)
    if (-not $fullPath.StartsWith($rootFull, [StringComparison]::OrdinalIgnoreCase)) { throw "Percorso fuori root: $Full" }
    return $fullPath.Substring($rootFull.Length).Replace('\', '/')
}

function Test-RegularFile([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { return $false }
    return -not (Test-Reparse $Path)
}

function Get-SafeFiles([string]$Root) {
    $files = New-Object System.Collections.Generic.List[string]
    $stack = New-Object System.Collections.Generic.Stack[string]
    $stack.Push((Get-FullDir $Root))
    while ($stack.Count -gt 0) {
        $dir = $stack.Pop()
        if (Test-Reparse $dir) { throw "Reparse point: $dir" }
        foreach ($entry in [IO.Directory]::EnumerateFileSystemEntries($dir)) {
            if (Test-Reparse $entry) { throw "Reparse point: $entry" }
            if (([IO.File]::GetAttributes($entry) -band [IO.FileAttributes]::Directory) -ne 0) { $stack.Push($entry) }
            else { [void]$files.Add($entry) }
        }
    }
    return $files
}

function Get-SafeDirs([string]$Root) {
    $dirs = New-Object System.Collections.Generic.List[string]
    if (-not (Test-Path -LiteralPath $Root)) { return $dirs }
    $stack = New-Object System.Collections.Generic.Stack[string]
    $stack.Push((Get-FullDir $Root))
    while ($stack.Count -gt 0) {
        $dir = $stack.Pop()
        foreach ($child in [IO.Directory]::EnumerateDirectories($dir)) {
            if (Test-Reparse $child) { throw "Reparse point: $child" }
            [void]$dirs.Add((Get-Rel $Root $child))
            $stack.Push($child)
        }
    }
    return ,$dirs
}

$serializer = New-Object System.Web.Script.Serialization.JavaScriptSerializer
$serializer.MaxJsonLength = 67108864
$payload = Get-FullDir $PayloadRoot
$user = Get-FullDir $UserDataRoot
if (Test-Nested $payload $user) { throw 'Payload e dati utente non possono essere annidati.' }
if ((Test-Path -LiteralPath $payload) -and (Test-Reparse $payload)) { throw 'La directory payload è un reparse point.' }
if ((Test-Path -LiteralPath $user) -and (Test-Reparse $user)) { throw 'La directory dati utente è un reparse point.' }
if (-not (Test-Path -LiteralPath $DistributionManifest -PathType Leaf)) { throw 'Manifesto di distribuzione assente.' }
if (Test-Reparse $DistributionManifest) { throw 'Il manifesto di distribuzione è un reparse point.' }
$distributionSha = Get-Sha $DistributionManifest
if ($ExpectedDistributionSha -and ($distributionSha -ne $ExpectedDistributionSha.Trim().ToUpperInvariant()) -and ($distributionSha -ne $ExpectedDistributionSha.Trim())) {
    throw 'Integrità del manifesto di distribuzione non valida.'
}
$doc = Get-Content -LiteralPath $DistributionManifest -Raw -Encoding UTF8 | ConvertFrom-Json
$schema = [string]$doc.Schema
if (-not $schema) { $schema = [string]$doc.schema }
if ($schema -ne 'flix-installer-distribution/1') { throw 'Schema del manifesto di distribuzione non valido.' }
$declared = @()
if ($doc.Files) { $declared = @($doc.Files) }
elseif ($doc.files) { $declared = @($doc.files) }
if ($declared.Count -eq 0) { throw 'Manifesto di distribuzione vuoto.' }

$txnDir = Join-Path $user 'installer-transaction'
$statePath = Join-Path $txnDir 'active-transaction.json'
function Test-FlixTxnStateComplete([FlixTxnState]$State, [string]$ExpectedSha) {
    if (-not $State) { throw 'Stato transazione assente.' }
    if ($State.Schema -ne 'flix-installer-transaction/2' -and $State.Schema -ne 'flix-installer-transaction/3' -and $State.Schema -ne 'flix-installer-transaction/4') { throw 'Schema transazione non è 2/3/4.' }
    if (-not $State.Phase) { throw 'Fase transazione assente.' }
    if (-not $State.Entries) { throw 'Stato incompleto: Entries assente.' }
    if ($null -eq $State.UninstallValues) { throw 'Stato incompleto: UninstallValues assente.' }
    if ($null -eq $State.PreExistingDirectories) { throw 'Stato incompleto: PreExistingDirectories assente.' }
    if (-not $State.UninstallRegistryKey) { throw 'Chiave uninstall obbligatoria assente nello stato.' }
    if (-not $State.Sparse -or -not $State.Sparse.Captured -or -not $State.Sparse.Verifiable) {
        throw 'Snapshot sparse assente o non verificabile nello stato.'
    }
    if ($ExpectedSha -and ($State.DistributionSha256 -ne $ExpectedSha)) {
        throw 'Distribution hash nello stato non coincide.'
    }
    $guid = 'B8E5D0D2-9E4C-4B2A-8F6A-2C8E9F0A1B2C'
    $canonical = "Software\Microsoft\Windows\CurrentVersion\Uninstall\{$guid}_is1"
    if ($State.UninstallRegistryKey -cne $canonical) {
        throw 'Chiave uninstall nello stato non canonica.'
    }
}
if (Test-Path -LiteralPath $statePath -PathType Leaf) {
    try {
        $current = $serializer.Deserialize((Get-Content -LiteralPath $statePath -Raw -Encoding UTF8), [FlixTxnState])
    }
    catch {
        throw 'Journal illeggibile. Nessuna sovrascrittura e nessuna compensazione distruttiva.'
    }
    $active = @('open', 'sealed', 'seal-partial', 'committed', 'cleanup-pending', 'rolling-back', 'recovery-required')
    $schemas = @('flix-installer-transaction/2', 'flix-installer-transaction/3', 'flix-installer-transaction/4')
    if ($current -and ($active -contains $current.Phase) -and ($schemas -contains $current.Schema)) {
        $sid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
        $resume = $ResumeTransactionId -and ($current.TransactionId -eq $ResumeTransactionId) -and ($current.DistributionSha256 -eq $distributionSha) -and ($current.UserSid -eq $sid) -and ($current.PayloadRoot -eq $payload) -and (($current.Phase -eq 'open') -or ($current.Phase -eq 'sealed'))
        if ($resume) {
            Test-FlixTxnStateComplete $current $distributionSha
            Write-Output 'Transazione ripresa.'
            exit 0
        }
        throw 'Esiste già una transazione irrisolta. L''hash del manifesto non autorizza una nuova transazione.'
    }
}

$marker = Join-Path $payload '.flix-install.json'
$ownedManifest = Join-Path $payload 'flix-payload-manifest.json'
$hasMarker = Test-RegularFile $marker
$hasManifest = Test-RegularFile $ownedManifest
if ($hasMarker -ne $hasManifest) { throw 'Marker e manifesto di ownership non sono coerenti. Transazione non aperta.' }
$kind = $(if ($hasMarker) { 'update' } else { 'first-install' })
$backupRoot = Join-Path (Join-Path $user 'backup') ('pre-overwrite-' + [DateTime]::UtcNow.ToString('yyyyMMddHHmmssfff'))
New-Item -ItemType Directory -Path $backupRoot -Force | Out-Null
$script:BackupToClean = $backupRoot
if (Test-Reparse $backupRoot) { throw 'La directory di backup è un reparse point.' }

$distributionSet = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
$planned = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
foreach ($raw in $declared) {
    $rel = ([string]$raw).Replace('\', '/').Trim()
    if (-not $distributionSet.Add($rel)) { throw "Percorso duplicato nel manifesto di distribuzione: $rel" }
    [void]$planned.Add($rel)
}
foreach ($name in @('.flix-install.json', 'flix-payload-manifest.json', 'unins000.exe', 'unins000.dat', 'unins000.msg')) {
    [void]$planned.Add($name)
}

$entries = New-Object System.Collections.Generic.List[FlixTxnEntry]
$backedUp = 0
foreach ($relative in $planned) {
    $full = Resolve-Under $payload $relative
    $role = 'distribution'
    if (-not $distributionSet.Contains($relative)) {
        if ($relative -eq '.flix-install.json' -or $relative -eq 'flix-payload-manifest.json') { $role = 'install-metadata' }
        elseif ($relative -like 'unins000.*') { $role = 'inno-uninstaller' }
    }
    $exists = Test-RegularFile $full
    $entry = New-Object FlixTxnEntry
    $entry.RelativePath = $relative.Replace('\', '/')
    $entry.Role = $role
    $entry.ExistedBefore = [bool]$exists
    $entry.Action = $(if ($exists) { 'overwrite-planned' } else { 'create-planned' })
    $entry.PreSha256 = ''
    $entry.PostSha256 = ''
    $entry.BackupRelative = ''
    if ($exists) {
        if (Test-Reparse $full) { throw "Reparse point: $relative" }
        $entry.PreSha256 = Get-Sha $full
        $entry.BackupRelative = $entry.RelativePath
        $dest = Resolve-Under $backupRoot $entry.BackupRelative
        New-Item -ItemType Directory -Path (Split-Path -Parent $dest) -Force | Out-Null
        Copy-Item -LiteralPath $full -Destination $dest -Force
        if ((Get-Sha $dest) -ne $entry.PreSha256) { throw "Backup non integro: $relative" }
        $backedUp++
    }
    [void]$entries.Add($entry)
}

if (Test-Path -LiteralPath $payload) {
    foreach ($file in (Get-SafeFiles $payload)) {
        $relative = Get-Rel $payload $file
        if ($planned.Contains($relative)) { continue }
        $foreign = New-Object FlixTxnEntry
        $foreign.RelativePath = $relative
        $foreign.Role = 'foreign'
        $foreign.Action = 'foreign'
        $foreign.PreSha256 = Get-Sha $file
        $foreign.PostSha256 = ''
        $foreign.BackupRelative = ''
        $foreign.ExistedBefore = $true
        [void]$entries.Add($foreign)
    }
}

$state = New-Object FlixTxnState
$state.Schema = 'flix-installer-transaction/4'
$state.Phase = 'open'
$state.Kind = $kind
$state.OperationType = $kind
$state.TransactionId = [guid]::NewGuid().ToString('N')
$state.UserSid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
$state.LogicalState = 'PREPARED'
$state.JournalGeneration = 0
$state.PayloadRootAuthorized = $payload
$state.UserDataRootAuthorized = $user
$state.BackupRoot = [IO.Path]::GetFullPath($backupRoot)
$state.OpenedUtc = [DateTime]::UtcNow.ToString('o')
$state.BackedUpFileCount = $backedUp
$state.PayloadRoot = $payload
$state.DistributionSha256 = $distributionSha
$state.PayloadDirectoryExisted = [bool](Test-Path -LiteralPath $payload)
function Test-FlixUninstallRegistryKey([string]$Key) {
    $guid = 'B8E5D0D2-9E4C-4B2A-8F6A-2C8E9F0A1B2C'
    $canonical = "Software\Microsoft\Windows\CurrentVersion\Uninstall\{$guid}_is1"
    if (-not $Key) { throw 'Chiave uninstall installer FLIX obbligatoria assente.' }
    if ($Key -cne $Key.Trim()) { throw 'Chiave uninstall FLIX non canonica: spazi o caratteri aggiuntivi.' }
    $trim = $Key
    if ($trim -ieq $canonical) { return $canonical }
    $unbraced = "Software\Microsoft\Windows\CurrentVersion\Uninstall\${guid}_is1"
    $doubleOpen = "Software\Microsoft\Windows\CurrentVersion\Uninstall\{{$guid}_is1"
    if ($trim -ieq $unbraced) { throw 'Chiave uninstall FLIX non canonica: mancano le parentesi graffe sul GUID AppId.' }
    if ($trim -ieq $doubleOpen -or $trim -like "*Uninstall\{{$guid}*") {
        throw 'Chiave uninstall FLIX non canonica: doppia graffa iniziale sul GUID AppId.'
    }
    if ($trim -notlike 'Software\Microsoft\Windows\CurrentVersion\Uninstall\*') {
        throw 'Chiave uninstall FLIX non canonica: percorso registry non previsto.'
    }
    if (-not $trim.EndsWith('_is1')) { throw 'Chiave uninstall FLIX non canonica: suffisso atteso _is1.' }
    throw 'Chiave uninstall FLIX non canonica: non coincide con il percorso previsto da AppId Inno.'
}
$state.UninstallRegistryKey = Test-FlixUninstallRegistryKey $UninstallRegistryKey
$state.UninstallKeyExisted = $false
$state.UninstallValues = New-Object System.Collections.Generic.List[FlixTxnValue]
$state.PreExistingDirectories = New-Object System.Collections.Generic.List[string]
$gotDirs = Get-SafeDirs $payload
if ($gotDirs -is [System.Collections.Generic.List[string]]) {
    $state.PreExistingDirectories = $gotDirs
}
elseif ($null -ne $gotDirs) {
    foreach ($d in @($gotDirs)) {
        if ($null -ne $d -and "$d".Length -gt 0) { [void]$state.PreExistingDirectories.Add([string]$d) }
    }
}
$state.Entries = $entries
$state.SealedUtc = ''
$state.RolledBackUtc = ''
$state.MenusEnabledBefore = $false
if ($hasMarker) {
    try {
        $markerDoc = Get-Content -LiteralPath $marker -Raw -Encoding UTF8 | ConvertFrom-Json
        $state.MenusEnabledBefore = [bool]$markerDoc.ContextMenusEnabled
    }
    catch {
        $state.MenusEnabledBefore = $false
    }
}
$liveSparse = Get-FlixSparseSnapshot -ExternalRoot $payload
$state.Sparse = New-Object FlixSparseSnapshot
$state.Sparse.Captured = [bool]$liveSparse.Captured
$state.Sparse.Verifiable = [bool]$liveSparse.Verifiable
$state.Sparse.EnumerationError = [string]$liveSparse.EnumerationError
$state.Sparse.IdentityName = [string]$liveSparse.IdentityName
$state.Sparse.AuthorizedPackageFamilyName = [string]$liveSparse.AuthorizedPackageFamilyName
$state.Sparse.CaptureSource = [string]$liveSparse.CaptureSource
$state.Sparse.ChangedByTransaction = $false
$state.Sparse.Packages = New-Object System.Collections.Generic.List[FlixSparsePackageRecord]
foreach ($pkg in @($liveSparse.Packages)) {
    $rec = New-Object FlixSparsePackageRecord
    $rec.Name = [string]$pkg.Name
    $rec.PackageFamilyName = [string]$pkg.PackageFamilyName
    $rec.PackageFullName = [string]$pkg.PackageFullName
    $rec.Version = [string]$pkg.Version
    $rec.Publisher = [string]$pkg.Publisher
    $rec.User = [string]$pkg.User
    $rec.InstallLocation = [string]$pkg.InstallLocation
    $rec.ExternalLocation = [string]$pkg.ExternalLocation
    [void]$state.Sparse.Packages.Add($rec)
}
if ($state.UninstallRegistryKey) {
    $rk = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey($state.UninstallRegistryKey)
    if ($rk) {
        $state.UninstallKeyExisted = $true
        $seenNames = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
        foreach ($name in $rk.GetValueNames()) {
            if (-not $seenNames.Add([string]$name)) { throw "Snapshot registry duplicato: $name" }
            $kind = $rk.GetValueKind($name)
            $snap = New-Object FlixTxnValue
            $snap.Name = [string]$name
            switch ($kind) {
                'String' {
                    $snap.Kind = 'Sz'
                    $snap.Data = [string]$rk.GetValue($name, $null, [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
                }
                'ExpandString' {
                    $snap.Kind = 'ExpandSz'
                    $snap.Data = [string]$rk.GetValue($name, $null, [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
                }
                'DWord' {
                    $snap.Kind = 'DWord'
                    $snap.Data = [string]$rk.GetValue($name)
                }
                default {
                    throw "Tipo registry non supportato per snapshot uninstall: $name ($kind)"
                }
            }
            [void]$state.UninstallValues.Add($snap)
        }
        $rk.Close()
    }
}
New-Item -ItemType Directory -Path $txnDir -Force | Out-Null
$copy = Join-Path $txnDir 'distribution-manifest.json'
Copy-Item -LiteralPath $DistributionManifest -Destination $copy -Force
if ((Get-Sha $copy) -ne $distributionSha) { throw 'Copia del manifesto di distribuzione non integra.' }
$json = $serializer.Serialize($state)
$tmp = $statePath + '.tmp'
$utf8 = New-Object System.Text.UTF8Encoding $false
[IO.File]::WriteAllText($tmp, $json, $utf8)
if (Test-Path -LiteralPath $statePath) {
    [IO.File]::Replace($tmp, $statePath, ($statePath + '.bak'), $true)
}
else {
    [IO.File]::Move($tmp, $statePath)
}
$genPath = Join-Path $txnDir 'active-transaction.gen.0001.json'
try { [IO.File]::Copy($statePath, $genPath, $true) } catch { Write-Warning "Generazione journal non copiata: $($_.Exception.Message)" }
Write-FlixSparseObservation -UserDataRoot $user -Snapshot $liveSparse -Kind 'baseline' -TransactionId $state.TransactionId -ExpectedExternalLocation $payload | Out-Null
$script:BackupToClean = $null
Write-Output "Transazione $kind aperta; backup in $($state.BackupRoot) ($backedUp file)."
exit 0
