#requires -Version 5.1
param(
    [Parameter(Mandatory = $true)][string]$Source,
    [Parameter(Mandatory = $true)][string]$Destination,
    [string]$UserDataRoot = ''
)
$ErrorActionPreference = 'Stop'

function Test-Reparse([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) { return $false }
    return ((Get-Item -LiteralPath $Path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0
}

if (-not (Test-Path -LiteralPath (Join-Path $Source 'Flix.exe') -PathType Leaf)) { throw 'Flix.exe assente nel payload.' }
if (Test-Reparse $Source) { throw 'Il payload è un reparse point.' }
$stack = New-Object System.Collections.Generic.Stack[string]
$stack.Push([IO.Path]::GetFullPath($Source))
while ($stack.Count -gt 0) {
    $dir = $stack.Pop()
    if (Test-Reparse $dir) { throw "Reparse point: $dir" }
    foreach ($entry in [IO.Directory]::EnumerateFileSystemEntries($dir)) {
        if (Test-Reparse $entry) { throw "Reparse point: $entry" }
        if (([IO.File]::GetAttributes($entry) -band [IO.FileAttributes]::Directory) -ne 0) { $stack.Push($entry) }
    }
}
$destFull = [IO.Path]::GetFullPath($Destination)
$recoveryHost = ''
if ($UserDataRoot) { $recoveryHost = [IO.Path]::GetFullPath((Join-Path $UserDataRoot 'installer-transaction\recovery-host')) }
if ($recoveryHost -and ($destFull -eq $recoveryHost)) {
    $admit = Start-Process -FilePath (Join-Path $Source 'Flix.exe') -ArgumentList @(
        '--setup-recovery-host-admit',
        '--payload-root', $Source,
        '--userdata-root', $UserDataRoot,
        '--recovery-host', $Destination
    ) -Wait -PassThru -WindowStyle Hidden
    if ($admit.ExitCode -ne 0) { throw "Recovery-host non ammissibile (exit $($admit.ExitCode)). Destinazione non modificata." }
}
elseif ($recoveryHost -and ($destFull -ne $recoveryHost) -and $UserDataRoot) {
    throw 'Destinazione recovery-host non contenuta.'
}
if (Test-Path -LiteralPath $Destination) { Remove-Item -LiteralPath $Destination -Recurse -Force }
New-Item -ItemType Directory -Path (Split-Path -Parent $Destination) -Force | Out-Null
Copy-Item -LiteralPath $Source -Destination $Destination -Recurse -Force
$srcDll = Join-Path $Source 'Flix.dll'
$dstDll = Join-Path $Destination 'Flix.dll'
$srcExe = Join-Path $Source 'Flix.exe'
$dstExe = Join-Path $Destination 'Flix.exe'
if ((Get-FileHash -LiteralPath $srcDll -Algorithm SHA256).Hash -ne (Get-FileHash -LiteralPath $dstDll -Algorithm SHA256).Hash) {
    throw 'Copia txn-host: Flix.dll non integra.'
}
if ((Get-FileHash -LiteralPath $srcExe -Algorithm SHA256).Hash -ne (Get-FileHash -LiteralPath $dstExe -Algorithm SHA256).Hash) {
    throw 'Copia txn-host: Flix.exe non integro.'
}
$marker = Join-Path $Destination '.flix-recovery-host-owned.json'
[IO.File]::WriteAllText($marker, '{"owned":true}')
Write-Output "TXN_HOST=$Destination"
exit 0
