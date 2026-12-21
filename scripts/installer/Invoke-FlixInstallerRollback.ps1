#requires -Version 5.1
param(
    [Parameter(Mandatory = $true)][string]$PayloadRoot,
    [Parameter(Mandatory = $true)][string]$UserDataRoot,
    [Parameter(Mandatory = $true)][string]$UninstallRegistryKey,
    [string]$SparseMsix = '',
    [string]$ScriptRoot = '',
    [string]$HostExe = '',
    [string]$HostDestination = '',
    [string]$TracePath = '',
    [switch]$Simulate,
    [string]$SimulatedStorePath = ''
)
$ErrorActionPreference = 'Stop'
$root = if ($ScriptRoot) { $ScriptRoot } else { $PSScriptRoot }
if ($TracePath) { Set-Content -LiteralPath $TracePath -Value @() -Encoding UTF8 }
function Write-Trace([string]$Step) {
    if (-not $TracePath) { return }
    Add-Content -LiteralPath $TracePath -Value $Step -Encoding UTF8
}
function Invoke-Host([string[]]$ArgumentList) {
    $out = Join-Path $env:TEMP ('flix-rb-' + [guid]::NewGuid().ToString('N') + '.out')
    $err = $out + '.err'
    $proc = Start-Process -FilePath $script:HostExe -ArgumentList $ArgumentList -Wait -PassThru -WindowStyle Hidden -RedirectStandardOutput $out -RedirectStandardError $err
    Remove-Item -LiteralPath $out, $err -Force -ErrorAction SilentlyContinue
    return $proc.ExitCode
}
$payloadFull = [IO.Path]::GetFullPath($PayloadRoot)
if (-not $HostExe) {
    if (-not $HostDestination) { throw 'Destinazione dell''host di rollback assente.' }
    $hostFull = [IO.Path]::GetFullPath($HostDestination)
    if ($hostFull.Equals($payloadFull, [StringComparison]::OrdinalIgnoreCase) -or $hostFull.StartsWith($payloadFull + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Host di rollback dentro il payload.'
    }
    & (Join-Path $root 'Copy-FlixTxnHost.ps1') -Source $PayloadRoot -Destination $HostDestination
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    $HostExe = Join-Path $HostDestination 'Flix.exe'
}
$script:HostExe = [IO.Path]::GetFullPath($HostExe)
if ($script:HostExe.StartsWith($payloadFull + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Host di rollback dentro il payload.'
}
$common = @('--payload-root', $PayloadRoot, '--userdata-root', $UserDataRoot, '--uninstall-key', $UninstallRegistryKey)
Write-Trace 'prepare'
$prepare = Invoke-Host (@('--setup-installer-txn-rollback-prepare') + $common)
if ($prepare -ne 0) { exit $prepare }
$attemptPath = Join-Path (Join-Path $UserDataRoot 'installer-transaction') 'restore-attempt.json'
$attempt = Get-Content -LiteralPath $attemptPath -Raw -Encoding UTF8 | ConvertFrom-Json
if (-not $attempt.AttemptId) { throw 'Tentativo di restore senza identificatore.' }
Write-Trace 'sparse-observe'
$unregisterArgs = @{
    RestoreFromTransaction = $true
    UserDataRoot = $UserDataRoot
    ExternalRoot = $PayloadRoot
    RestoreAttemptId = [string]$attempt.AttemptId
}
if ($SparseMsix) { $unregisterArgs.SparseMsix = $SparseMsix }
if ($Simulate) { $unregisterArgs.Simulate = $true }
if ($SimulatedStorePath) { $unregisterArgs.SimulatedStorePath = $SimulatedStorePath }
$unregisterCode = 0
try {
    & (Join-Path $root 'Unregister-FlixSparsePackage.ps1') @unregisterArgs
    if ($null -ne $LASTEXITCODE) { $unregisterCode = $LASTEXITCODE }
}
catch {
    $unregisterCode = 1
}
if ($unregisterCode -ne 0) { exit 5 }
Write-Trace 'core-rollback'
$rollback = Invoke-Host (@('--setup-installer-txn-rollback') + $common)
exit $rollback
