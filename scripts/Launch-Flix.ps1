#requires -Version 5.1
param(
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]]$Forwarded,
    [string]$LabRoot,
    [switch]$SimulateRuntimeAcquisition,
    [switch]$AllowRuntimeAcquisition
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'lib\FlixSetup.Library.ps1')

if ($LabRoot) { $env:FLIX_LAB_ROOT = $LabRoot }
$roots = Get-FlixInstallRoots -LabRoot $LabRoot
$payloadDll = Join-Path $roots.PayloadRoot 'Flix.dll'
$payloadExe = Join-Path $roots.PayloadRoot 'Flix.exe'
if (-not (Test-Path -LiteralPath $payloadDll)) { throw 'FLIX non installato o payload incompleto.' }

if (Test-FlixSelfContainedPayload -PayloadRoot $roots.PayloadRoot) {
    if (-not (Test-Path -LiteralPath $payloadExe)) { throw 'Payload self-contained incompleto: Flix.exe assente.' }
    $exitNative = Start-FlixNativeProcess -ExePath $payloadExe -Arguments $Forwarded -WorkingDirectory $roots.PayloadRoot
    exit $exitNative
}

$simulate = $SimulateRuntimeAcquisition.IsPresent
$acquire = $AllowRuntimeAcquisition.IsPresent
$plan = Resolve-FlixDotNetBootstrap -Roots $roots -SimulateOnly:$simulate -AllowAcquire:$acquire
if ($plan.Resolution -eq 'Incompatible') { throw $plan.Message }

$launcher = $plan.HostPath
if ([string]::IsNullOrWhiteSpace($launcher)) {
    if ($simulate) {
        Write-Host $plan.Message
        exit 2
    }
    throw ($plan.Message + ' Usare -AllowRuntimeAcquisition per acquisire il runtime privato.')
}

$exit = Start-FlixManagedProcess -HostPath $launcher -DllPath $payloadDll -Arguments $Forwarded `
    -WorkingDirectory $roots.PayloadRoot -DotNetRoot $plan.DotNetRootX64
exit $exit