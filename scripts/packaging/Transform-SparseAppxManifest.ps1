#requires -Version 5.1
param(
    [Parameter(Mandatory = $true)][string]$SourceManifest,
    [Parameter(Mandatory = $true)][string]$OutputManifest,
    [Parameter(Mandatory = $true)][string]$PackageVersion
)
$ErrorActionPreference = 'Stop'
$text = [IO.File]::ReadAllText($SourceManifest)
$text = [regex]::Replace($text, 'ProcessorArchitecture="x64"', 'ProcessorArchitecture="neutral"')
$text = [regex]::Replace($text, '(<Identity[^>]*Version=")[^"]+(")', '${1}' + $PackageVersion + '${2}')
$text = $text.Replace('FLIX Shell Modern Candidate 06C', 'FLIX')
if ($text -notmatch 'uap10:AllowExternalContent') {
    $text = $text -replace '(<Logo>Assets\\storelogo\.png</Logo>)', "`$1`r`n    <uap10:AllowExternalContent>true</uap10:AllowExternalContent>"
}
if ($text -notmatch 'ProcessorArchitecture="neutral"') { throw 'Sparse manifest: ProcessorArchitecture neutral assente.' }
if ($text -notmatch '<uap10:AllowExternalContent>true</uap10:AllowExternalContent>') { throw 'Sparse manifest: AllowExternalContent assente.' }
$utf8 = New-Object System.Text.UTF8Encoding $false
[IO.File]::WriteAllText($OutputManifest, $text, $utf8)
Write-Output "SPARSE_MANIFEST=$OutputManifest"