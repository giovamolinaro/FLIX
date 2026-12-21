#requires -Version 5.1
param(
    [string]$LabRoot,
    [string]$PayloadRoot,
    [string]$ComDll,
    [string]$AssetsSource
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
if (-not $LabRoot) {
    $LabRoot = Join-Path $env:USERPROFILE "Documents\Flip-Lab\FLIX-MF03-HF01-$(Get-Date -Format 'yyyyMMddHHmmss')"
}
New-Item -ItemType Directory -Path $LabRoot -Force | Out-Null
$packaging = Join-Path $repo 'scripts\packaging'
$layout = Join-Path $packaging 'msix-layout-desktop5'
if (-not (Test-Path -LiteralPath $layout)) {
    $seed = Join-Path $env:USERPROFILE 'Documents\Flip-Lab\FLIX-MF03-HF01-20261202101500\packaging\msix-layout-desktop5'
    if (-not (Test-Path -LiteralPath $seed)) { throw 'Layout MSIX assente in repo e nel laboratorio HF01.' }
    Copy-Item -LiteralPath $seed -Destination (Join-Path $packaging 'msix-layout-desktop5') -Recurse -Force
    Copy-Item -LiteralPath (Join-Path (Split-Path $seed -Parent) 'manifest-desktop5.fragment.xml') -Destination (Join-Path $packaging 'manifest-desktop5.fragment.xml') -Force
    $layout = Join-Path $packaging 'msix-layout-desktop5'
}
& (Join-Path $packaging 'Generate-ExtensionRegistryFragment.ps1') | Out-Null
& (Join-Path $packaging 'Build-MsixAppIcons.ps1') | Out-Null
foreach ($name in @('manifest-desktop5.fragment.xml', 'com-server.fragment.xml', 'extension-registry.fragment.xml')) {
    $src = Join-Path $packaging $name
    if (-not (Test-Path -LiteralPath $src)) {
        $seed = Join-Path $env:USERPROFILE "Documents\Flip-Lab\FLIX-MF03-HF01-20261202101500\packaging\$name"
        if (Test-Path -LiteralPath $seed) { Copy-Item -LiteralPath $seed -Destination $src -Force }
    }
}
if (-not $PayloadRoot) { $PayloadRoot = Join-Path $LabRoot 'payload-ship' }
if (-not (Test-Path -LiteralPath (Join-Path $PayloadRoot 'Flix.exe'))) {
    throw "Payload SHIP assente: $PayloadRoot"
}
$payloadCopy = Join-Path $LabRoot 'payload-copy'
if (Test-Path -LiteralPath $payloadCopy) { Remove-Item -LiteralPath $payloadCopy -Recurse -Force }
Copy-Item -LiteralPath $PayloadRoot -Destination $payloadCopy -Recurse -Force
if (-not $ComDll) { $ComDll = Join-Path $repo 'native\build\FlixShellModern06A.dll' }
if (-not (Test-Path -LiteralPath $ComDll)) {
    $labDll = Join-Path $env:USERPROFILE 'Documents\Flip-Lab\FLIX-MF03-HF01-20261202101500\build\FlixShellModern06A.dll'
    if (Test-Path -LiteralPath $labDll) { Copy-Item -LiteralPath $labDll -Destination $ComDll -Force }
}
Copy-Item -LiteralPath $ComDll -Destination (Join-Path $payloadCopy 'FlixShellModern06A.dll') -Force
if ($AssetsSource -and (Test-Path -LiteralPath $AssetsSource)) {
    Copy-Item -LiteralPath (Join-Path $AssetsSource '*') -Destination (Join-Path $layout 'Assets') -Force
}
$assets = Join-Path $layout 'Assets'
foreach ($f in @('Square44x44Logo.png', 'Square150x150Logo.png', 'storelogo.png')) {
    $p = Join-Path $assets $f
    if (Test-Path -LiteralPath $p) {
        $b = [IO.File]::ReadAllBytes($p)
        if ($b.Length -le 64) { throw "Asset placeholder rilevato: $p ($($b.Length) byte)." }
    }
}
$sdk = 'C:\Program Files (x86)\Windows Kits\10\bin\10.0.26100.0\x64'
$makeappx = Join-Path $sdk 'makeappx.exe'
if (-not (Test-Path -LiteralPath $makeappx)) { throw "makeappx non trovato: $makeappx" }
$packages = Join-Path $LabRoot 'packages'
New-Item -ItemType Directory -Path $packages -Force | Out-Null
$map = Join-Path $packaging 'mapping-desktop5.txt'
$rows = New-Object System.Collections.Generic.List[string]
$rows.Add('[Files]')
$rows.Add('"' + (Join-Path $layout 'AppxManifest.xml') + '" "AppxManifest.xml"')
Get-ChildItem -LiteralPath $payloadCopy -Recurse -File -Force | ForEach-Object {
    $rel = $_.FullName.Substring($payloadCopy.Length).TrimStart('\')
    if ($rel.StartsWith('Assets\', [StringComparison]::OrdinalIgnoreCase)) { return }
    if ($rel -eq 'AppxManifest.xml') { return }
    $rows.Add('"' + $_.FullName + '" "' + $rel + '"')
}
Get-ChildItem -LiteralPath $assets -File | ForEach-Object {
    $rows.Add('"' + $_.FullName + '" "Assets\' + $_.Name + '"')
}
[System.IO.File]::WriteAllLines($map, $rows, (New-Object System.Text.UnicodeEncoding $false, $true))
$msix = Join-Path $packages 'Flix.ShellModern.Candidate.06C_1.0.0.0_x64_desktop5.msix'
$log = Join-Path $LabRoot 'evidence\makeappx-desktop5.log'
New-Item -ItemType Directory -Path (Split-Path $log -Parent) -Force | Out-Null
cmd.exe /c "`"$makeappx`" pack /v /o /f `"$map`" /p `"$msix`" >> `"$log`" 2>&1"
if ($LASTEXITCODE -ne 0) { Get-Content $log; throw "makeappx exit $LASTEXITCODE" }
$hash = (Get-FileHash -LiteralPath $msix -Algorithm SHA256).Hash
$manifestLines = New-Object System.Collections.Generic.List[string]
Get-ChildItem -LiteralPath $payloadCopy -Recurse -File | ForEach-Object {
    $rel = $_.FullName.Substring($payloadCopy.Length).TrimStart('\').Replace('\', '/')
    $manifestLines.Add('SHA256 ' + $rel + ' ' + (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash)
}
$manifestOut = Join-Path $LabRoot 'MANIFEST-SHA256-msix-desktop5.txt'
$manifestLines | Set-Content -LiteralPath $manifestOut -Encoding UTF8
Write-Output "LAB=$LabRoot"
Write-Output "MSIX=$msix"
Write-Output "SHA256=$hash"
Write-Output "MANIFEST=$manifestOut"