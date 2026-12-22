#requires -Version 5.1
param(
    [Parameter(Mandatory = $true)][string]$ManifestPath
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $ManifestPath)) { throw "Manifest assente: $ManifestPath" }

$bytes = [IO.File]::ReadAllBytes($ManifestPath)
if ($bytes.Length -lt 4 -or $bytes[0] -ne 0xFF -or $bytes[1] -ne 0xFE) {
    throw 'AppxManifest.xml deve essere UTF-16 LE con BOM.'
}
$text = (New-Object System.Text.UnicodeEncoding $false, $true).GetString($bytes)

$expectedName = 'Flix.FullMsix.IsolationA.Lab219'
$expectedPublisher = 'CN=FLIX-LAB-06C-CANDIDATE'
$expectedAppId = 'FlixFullMsixPoc217'
$errors = [System.Collections.Generic.List[string]]::new()

if ($text -notmatch 'Identity[^>]*Name="' + [regex]::Escape($expectedName) + '"') {
    $errors.Add("Identity Name atteso: $expectedName")
}
if ($text -notmatch 'Publisher="' + [regex]::Escape($expectedPublisher) + '"') {
    $errors.Add("Publisher atteso: $expectedPublisher")
}
if ($text -notmatch 'ProcessorArchitecture="x64"') {
    $errors.Add('ProcessorArchitecture x64 assente')
}
if ($text -notmatch '<Application Id="' + [regex]::Escape($expectedAppId) + '"') {
    $errors.Add("Application Id atteso: $expectedAppId")
}
if ($text -notmatch '<rescap:Capability Name="runFullTrust"\s*/>') {
    $errors.Add('Capability runFullTrust assente')
}
if ($text -notmatch 'uap10:TrustLevel="mediumIL"') {
    $errors.Add('TrustLevel mediumIL assente')
}
if ($text -notmatch 'uap10:RuntimeBehavior="win32App"') {
    $errors.Add('RuntimeBehavior win32App assente')
}
if ($text -match '<desktop6:[\w]+' -or $text -match '</desktop6:' ) {
    $errors.Add('Elementi desktop6: non ammessi (Isolation A)')
}
if ($text -match 'unvirtualizedResources') {
    $errors.Add('unvirtualizedResources non ammesso')
}
if ($text -notmatch 'desktop4:Extension Category="windows\.fileExplorerContextMenus"') {
    $errors.Add('Estensione desktop4 fileExplorerContextMenus assente')
}
if ($text -notmatch '<desktop5:ItemType') {
    $errors.Add('Estensioni desktop5 assenti')
}
if ($text -notmatch 'com:Extension Category="windows\.comServer"') {
    $errors.Add('Estensione COM assente')
}
if ($text -notmatch 'Path="FlixShellModern06A\.dll"') {
    $errors.Add('FlixShellModern06A.dll non referenziato nel manifest COM')
}
if ($text -match '<uap10:AllowExternalContent>') {
    $errors.Add('AllowExternalContent non previsto per Full MSIX Isolation A')
}

$ver = if ($text -match 'Identity[^>]*Version="([^"]+)"') { $matches[1] } else { '?' }
if ($errors.Count -gt 0) {
    throw ($errors -join '; ')
}
Write-Output "VALIDATE_PASS package=$expectedName version=$ver arch=x64 appId=$expectedAppId"