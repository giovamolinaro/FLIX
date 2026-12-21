#requires -Version 5.1
param(
    [Parameter(Mandatory = $true)][string]$MsixPath,
    [string]$Thumbprint = '16B8325FB634A9C5F497E7159531B8EED4CB3239',
    [string]$Signtool = 'C:\Program Files (x86)\Windows Kits\10\bin\10.0.26100.0\x64\signtool.exe'
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $MsixPath)) { throw "MSIX assente: $MsixPath" }
if (-not (Test-Path -LiteralPath $Signtool)) { throw "Signtool assente: $Signtool" }
$cert = $null
try { $cert = Get-Item -LiteralPath ("Cert:\CurrentUser\My\" + $Thumbprint) }
catch { $cert = Get-ChildItem Cert:\CurrentUser\My | Where-Object { $_.Thumbprint -eq $Thumbprint } | Select-Object -First 1 }
if (-not $cert) { throw "Certificato LAB assente: $Thumbprint" }
if (-not $cert.HasPrivateKey) { throw 'Chiave privata non disponibile nel profilo corrente.' }
if ($cert.Subject -notmatch 'FLIX-LAB-06C-CANDIDATE') { throw 'Subject certificato non atteso.' }
if ($cert.EnhancedKeyUsageList.Count -gt 0) {
    $ekuOids = @($cert.EnhancedKeyUsageList | ForEach-Object { $_.ObjectId.Value })
    if ($ekuOids -notcontains '1.3.6.1.5.5.7.3.3') { Write-Warning 'EKU Code Signing non rilevato via EnhancedKeyUsageList; si procede con signtool.' }
}
$unsignedCopy = $MsixPath -replace '\.msix$', '.unsigned.msix'
$hashBefore = if (Test-Path -LiteralPath $unsignedCopy) {
    (Get-FileHash -LiteralPath $unsignedCopy -Algorithm SHA256).Hash
} else {
    (Get-FileHash -LiteralPath $MsixPath -Algorithm SHA256).Hash
}
if (-not (Test-Path -LiteralPath $unsignedCopy)) {
    Copy-Item -LiteralPath $MsixPath -Destination $unsignedCopy -Force
}
& $Signtool sign /fd SHA256 /sha1 $Thumbprint /v $MsixPath 2>&1 | Out-String | Write-Verbose
if ($LASTEXITCODE -ne 0) { throw "signtool sign exit $LASTEXITCODE" }
$auth = Get-AuthenticodeSignature -LiteralPath $MsixPath
if (-not $auth.SignerCertificate -or $auth.SignerCertificate.Thumbprint -ne $Thumbprint) {
    throw 'Firma Authenticode assente o thumbprint non corrispondente.'
}
$trustedChain = $false
$prevEap = $ErrorActionPreference
$ErrorActionPreference = 'Continue'
cmd.exe /c "`"$Signtool`" verify /pa /v `"$MsixPath`" >nul 2>&1"
$trustedChain = ($LASTEXITCODE -eq 0)
$ErrorActionPreference = $prevEap
$hashAfter = (Get-FileHash -LiteralPath $MsixPath -Algorithm SHA256).Hash
[pscustomobject]@{
    msix = $MsixPath
    thumbprint = $Thumbprint
    sha256_unsigned = $hashBefore
    sha256_signed = $hashAfter
    verifyTrustedChain = $trustedChain
    signerThumbprint = $auth.SignerCertificate.Thumbprint
} | ConvertTo-Json | Write-Output