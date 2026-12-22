#requires -Version 5.1
<#
.SYNOPSIS
  Firma LAB del pacchetto Full MSIX Isolation A (thumbprint nel Personal store locale).
#>
param(
    [Parameter(Mandatory = $true)][string]$LabRoot,
    [string]$MsixPath,
    [string]$PackageVersion = '1.0.3.0',
    [string]$Thumbprint = '16B8325FB634A9C5F497E7159531B8EED4CB3239',
    [string]$WindowsKitSdk = '10.0.26100.0'
)
$ErrorActionPreference = 'Stop'
$packageName = 'Flix.FullMsix.IsolationA.Lab219'
$LabRoot = [IO.Path]::GetFullPath($LabRoot)
$packagesDir = Join-Path $LabRoot 'packages'
$evidenceDir = Join-Path $LabRoot 'evidence'
New-Item -ItemType Directory -Path $packagesDir, $evidenceDir -Force | Out-Null

if (-not $MsixPath) {
    $MsixPath = Join-Path $packagesDir ($packageName + '_' + $PackageVersion + '_x64_unsigned.msix')
}
if (-not (Test-Path -LiteralPath $MsixPath)) { throw "MSIX da firmare assente: $MsixPath" }

$sdkBin = Join-Path ${env:ProgramFiles(x86)} ("Windows Kits\10\bin\" + $WindowsKitSdk + '\x64')
$signtool = Join-Path $sdkBin 'signtool.exe'
if (-not (Test-Path -LiteralPath $signtool)) { throw "signtool non trovato: $signtool" }

$signedOut = Join-Path $packagesDir ($packageName + '_' + $PackageVersion + '_x64.msix')
$signLog = Join-Path $evidenceDir 'signtool-sign-fullmsix.log'
if (Test-Path -LiteralPath $signedOut) { Remove-Item -LiteralPath $signedOut -Force }

Copy-Item -LiteralPath $MsixPath -Destination $signedOut -Force
cmd.exe /c "`"$signtool`" sign /fd SHA256 /sha1 $Thumbprint `"$signedOut`" >> `"$signLog`" 2>&1"
if ($LASTEXITCODE -ne 0) {
    if (Test-Path -LiteralPath $signLog) { Get-Content -LiteralPath $signLog }
    throw "signtool sign exit $LASTEXITCODE"
}

$authenticode = Get-AuthenticodeSignature -LiteralPath $signedOut
$signerThumb = $null
if ($authenticode.SignerCertificate) {
    $signerThumb = $authenticode.SignerCertificate.Thumbprint.ToUpperInvariant()
}
$expectedThumb = $Thumbprint.ToUpperInvariant()
if (-not $signerThumb -or $signerThumb -ne $expectedThumb) {
    throw "Thumbprint firmatario atteso $expectedThumb, trovato: $signerThumb"
}
$signerIdentity = 'PASS'

$verifyLog = Join-Path $evidenceDir 'signtool-verify-fullmsix.log'
cmd.exe /c "`"$signtool`" verify /pa /v `"$signedOut`" >> `"$verifyLog`" 2>&1"
$verifyExit = $LASTEXITCODE
$verifyText = ''
if (Test-Path -LiteralPath $verifyLog) {
    $verifyText = Get-Content -LiteralPath $verifyLog -Raw
}

$signOperation = 'PASS'
$hostTrustValidation = 'PASS'
$signToolError = ''

if ($verifyExit -eq 0) {
    $hostTrustValidation = 'PASS'
}
else {
    $untrustedRoot = ($verifyText -match '0x800B0109') -or
        ($verifyText -match 'CERT_E_UNTRUSTED_ROOT') -or
        ($verifyText -match 'non presente nell''elenco locale') -or
        ($verifyText -match 'root certificate not trusted') -or
        ($verifyText -match 'trust provider')

    if ($untrustedRoot) {
        $hostTrustValidation = 'FAIL_EXPECTED_UNTRUSTED_ROOT'
        $signToolError = 'root certificate not trusted by trust provider (equivalent to CERT_E_UNTRUSTED_ROOT HRESULT 0x800B0109)'
    }
    else {
        if ($verifyText) { Get-Content -LiteralPath $verifyLog }
        throw "signtool verify exit $verifyExit (errore non atteso su host LAB)"
    }
}

$hash = (Get-FileHash -LiteralPath $signedOut -Algorithm SHA256).Hash
$statusPath = Join-Path $evidenceDir 'SIGNATURE-STATUS.txt'
$statusLines = @(
    "File=$signedOut",
    "Authenticode_Status=$($authenticode.Status)",
    "SignerThumbprint=$signerThumb",
    "SignToolVerifyExit=$verifyExit",
    "SIGN_OPERATION=$signOperation",
    "SIGNER_IDENTITY=$signerIdentity",
    "HOST_TRUST_VALIDATION=$hostTrustValidation",
    'FULL_SIGNATURE_VALIDATION=PENDING_GUEST',
    "SHA256=$hash",
    "THUMBPRINT=$expectedThumb"
)
if ($signToolError) {
    $statusLines += "SignToolError=$signToolError"
}
Set-Content -LiteralPath $statusPath -Value $statusLines -Encoding UTF8

Write-Output "SIGNED_MSIX=$signedOut"
Write-Output "SHA256=$hash"
Write-Output "THUMBPRINT=$expectedThumb"
Write-Output "SIGN_OPERATION=$signOperation"
Write-Output "SIGNER_IDENTITY=$signerIdentity"
Write-Output "HOST_TRUST_VALIDATION=$hostTrustValidation"
Write-Output "SIGNATURE_STATUS=$statusPath"