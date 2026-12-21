#requires -Version 5.1
param(
    [Parameter(Mandatory = $true)][string]$BaseManifest,
    [Parameter(Mandatory = $true)][string]$OutputPath,
    [string]$Publisher = '',
    [string]$PackageName = '',
    [string]$ApplicationId = ''
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $BaseManifest)) { throw "Manifest base assente: $BaseManifest" }
$text = [IO.File]::ReadAllText($BaseManifest)
$text = [regex]::Replace($text, '\s*<msix xmlns="urn:schemas-microsoft-com:msix\.v1"[^/]*/>\s*', "`n")
if ($ApplicationId) {
    if (-not $Publisher -or -not $PackageName) { throw 'Con ApplicationId servono Publisher e PackageName.' }
    $escapedPub = [System.Security.SecurityElement]::Escape($Publisher)
    $escapedPkg = [System.Security.SecurityElement]::Escape($PackageName)
    $escapedApp = [System.Security.SecurityElement]::Escape($ApplicationId)
    $msix = "  <msix xmlns=`"urn:schemas-microsoft-com:msix.v1`" publisher=`"$escapedPub`" packageName=`"$escapedPkg`" applicationId=`"$escapedApp`" />"
    if ($text -notmatch '</windowsSettings>') { throw 'Manifest base: windowsSettings assente.' }
    if ($text -notmatch '</assembly>\s*$') { throw 'Manifest base: chiusura assembly assente.' }
    $text = $text -replace '(\r?\n\s*</assembly>\s*)$', "`r`n$msix`r`n</assembly>`r`n"
}
$dir = Split-Path $OutputPath -Parent
if ($dir -and -not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
$utf8 = New-Object System.Text.UTF8Encoding $false
[IO.File]::WriteAllText($OutputPath, $text, $utf8)
Write-Output "PE_MANIFEST=$OutputPath"