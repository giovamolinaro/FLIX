#requires -Version 5.1
<#
.SYNOPSIS
  Orchestrazione LAB Full MSIX Isolation A (payload self-contained + mapping + MakeAppx pack /v /f).
.NOTES
  Output solo sotto LabRoot. Identità PE/package LAB — non sparse 06C.
#>
param(
    [Parameter(Mandatory = $true)][string]$LabRoot,
    [string]$PackageVersion = '1.0.3.0',
    [string]$PayloadRoot,
    [switch]$Publish,
    [string]$ComDll,
    [string]$WindowsKitSdk = '10.0.26100.0'
)
$ErrorActionPreference = 'Stop'

$LabIdentity = @{
    PackageName     = 'Flix.FullMsix.IsolationA.Lab219'
    Publisher       = 'CN=FLIX-LAB-06C-CANDIDATE'
    ApplicationId   = 'FlixFullMsixPoc217'
    Architecture    = 'x64'
}

$repo = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$packaging = $PSScriptRoot
$layoutSource = Join-Path $packaging 'msix-layout-fullmsix-isolation-a'
$manifestSource = Join-Path $layoutSource 'AppxManifest.xml'
if (-not (Test-Path -LiteralPath $manifestSource)) { throw "Layout Isolation A assente: $layoutSource" }

$LabRoot = [IO.Path]::GetFullPath($LabRoot)
New-Item -ItemType Directory -Path $LabRoot -Force | Out-Null
$payloadDir = Join-Path $LabRoot 'payload'
$layoutDir = Join-Path $LabRoot 'msix-layout'
$packagesDir = Join-Path $LabRoot 'packages'
$evidenceDir = Join-Path $LabRoot 'evidence'
foreach ($d in @($payloadDir, $layoutDir, $packagesDir, $evidenceDir)) {
    New-Item -ItemType Directory -Path $d -Force | Out-Null
}

function Set-IdentityVersionInManifest {
    param([string]$SourcePath, [string]$DestPath, [string]$Version)
    $bytes = [IO.File]::ReadAllBytes($SourcePath)
    if ($bytes[0] -ne 0xFF -or $bytes[1] -ne 0xFE) { throw 'Manifest sorgente non UTF-16 LE BOM.' }
    $enc = New-Object System.Text.UnicodeEncoding $false, $true
    $text = $enc.GetString($bytes)
    $idOpen = $text.IndexOf('<Identity')
    if ($idOpen -lt 0) { throw 'Tag Identity assente.' }
    $idClose = $text.IndexOf('>', $idOpen)
    if ($idClose -lt 0) { throw 'Tag Identity malformato.' }
    $segment = $text.Substring($idOpen, $idClose - $idOpen + 1)
    if ($segment -notmatch 'Version="[^"]+"') { throw 'Version assente in Identity.' }
    $newSegment = [regex]::Replace($segment, 'Version="[^"]+"', ('Version="' + $Version + '"'), 1)
    $newText = $text.Substring(0, $idOpen) + $newSegment + $text.Substring($idClose + 1)
    [IO.File]::WriteAllBytes($DestPath, $enc.GetBytes($newText))
}

function Invoke-FullMsixIsolationAPublish {
    param([string]$OutPublish)
    if (Test-Path -LiteralPath $OutPublish) { Remove-Item -LiteralPath $OutPublish -Recurse -Force }
    New-Item -ItemType Directory -Path $OutPublish -Force | Out-Null
    $project = Join-Path $repo 'src\Flix\Flix.csproj'
    $installer = Join-Path $repo 'scripts\installer'
    $generatedManifest = Join-Path $evidenceDir 'pe-application-fullmsix.manifest'
    & (Join-Path $installer 'Write-PeApplicationManifest.ps1') `
        -BaseManifest (Join-Path $repo 'src\Flix\app.manifest') `
        -OutputPath $generatedManifest `
        -Publisher $LabIdentity.Publisher `
        -PackageName $LabIdentity.PackageName `
        -ApplicationId $LabIdentity.ApplicationId | Out-Null
    $publishArgs = @(
        'publish', $project, '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true',
        '-o', $OutPublish, '-p:FlixLabBuild=false', '-p:TreatWarningsAsErrors=false',
        '-p:PublishSingleFile=false', '-p:PublishTrimmed=false',
        ('-p:ApplicationManifest=' + $generatedManifest)
    )
    Push-Location $repo
    try {
        & dotnet restore $project --configfile (Join-Path $repo 'NuGet.Config') --locked-mode -r win-x64
        if ($LASTEXITCODE -ne 0) { throw 'Restore fallito.' }
        & dotnet @publishArgs --no-restore
        if ($LASTEXITCODE -ne 0) { throw 'Publish self-contained Isolation A fallito.' }
    }
    finally { Pop-Location }
    if (-not (Test-Path -LiteralPath (Join-Path $OutPublish 'Flix.exe'))) {
        throw 'Publish senza Flix.exe.'
    }
    & (Join-Path $installer 'Verify-PeEmbeddedManifest.ps1') `
        -FlixExe (Join-Path $OutPublish 'Flix.exe') `
        -ExpectedPublisher $LabIdentity.Publisher `
        -ExpectedPackageName $LabIdentity.PackageName `
        -ExpectedApplicationId $LabIdentity.ApplicationId `
        -EvidencePath (Join-Path $evidenceDir 'pe-embedded-publish-fullmsix.json') | Out-Null
}

function Sync-PayloadTree {
    param([string]$SourceRoot, [string]$DestRoot)
    if (Test-Path -LiteralPath $DestRoot) { Remove-Item -LiteralPath $DestRoot -Recurse -Force }
    New-Item -ItemType Directory -Path $DestRoot -Force | Out-Null
    Copy-Item -Path (Join-Path $SourceRoot '*') -Destination $DestRoot -Recurse -Force
}

function Add-FullMsixPayloadComplements {
    param([string]$Payload)
    if (-not $ComDll) { $ComDll = Join-Path $repo 'native\build\FlixShellModern06A.dll' }
    if (-not (Test-Path -LiteralPath $ComDll)) {
        throw "COM DLL assente: $ComDll"
    }
    Copy-Item -LiteralPath $ComDll -Destination (Join-Path $Payload 'FlixShellModern06A.dll') -Force
    $licensePairs = @(
        @{ S = Join-Path $repo 'LICENSE'; D = 'LICENSE' },
        @{ S = Join-Path $repo 'THIRD_PARTY_NOTICES.md'; D = 'THIRD_PARTY_NOTICES.md' },
        @{ S = Join-Path $repo 'licenses\pdfpig\LICENSE.txt'; D = 'licenses\pdfpig\LICENSE.txt' },
        @{ S = Join-Path $repo 'licenses\pdfpig\NOTICES.txt'; D = 'licenses\pdfpig\NOTICES.txt' },
        @{ S = Join-Path $repo 'licenses\pdftoimage\LICENSE.txt'; D = 'licenses\pdftoimage\LICENSE.txt' }
    )
    foreach ($pair in $licensePairs) {
        if (-not (Test-Path -LiteralPath $pair.S)) { throw "File licenza assente: $($pair.S)" }
        $dest = Join-Path $Payload $pair.D
        $parent = Split-Path -Parent $dest
        if (-not (Test-Path -LiteralPath $parent)) { New-Item -ItemType Directory -Path $parent -Force | Out-Null }
        Copy-Item -LiteralPath $pair.S -Destination $dest -Force
    }
    & (Join-Path $packaging 'Copy-FullMsixIsolationAAssets.ps1') -PayloadRoot $Payload | Out-Null
}

$stagedManifest = Join-Path $layoutDir 'AppxManifest.xml'
Set-IdentityVersionInManifest -SourcePath $manifestSource -DestPath $stagedManifest -Version $PackageVersion
& (Join-Path $packaging 'Validate-FullMsixIsolationAManifest.ps1') -ManifestPath $stagedManifest | Out-Null

if ($Publish) {
    $publishOut = Join-Path $LabRoot 'publish-fullmsix-sc'
    Invoke-FullMsixIsolationAPublish -OutPublish $publishOut
    Sync-PayloadTree -SourceRoot $publishOut -DestRoot $payloadDir
}
elseif ($PayloadRoot) {
    if (-not (Test-Path -LiteralPath (Join-Path $PayloadRoot 'Flix.exe'))) {
        throw "PayloadRoot senza Flix.exe: $PayloadRoot"
    }
    Sync-PayloadTree -SourceRoot $PayloadRoot -DestRoot $payloadDir
}
elseif (-not (Test-Path -LiteralPath (Join-Path $payloadDir 'Flix.exe'))) {
    throw 'Specificare -Publish, -PayloadRoot oppure predisporre payload\Flix.exe nel LabRoot.'
}

Add-FullMsixPayloadComplements -Payload $payloadDir

$payloadFiles = @(Get-ChildItem -LiteralPath $payloadDir -Recurse -File -Force)
$payloadCount = $payloadFiles.Count
Write-Output "PAYLOAD_FILE_COUNT=$payloadCount"

$mappingFile = Join-Path $evidenceDir ('mapping-' + $PackageVersion + '.txt')
$rows = New-Object System.Collections.Generic.List[string]
$rows.Add('[Files]')
$rows.Add('"' + $stagedManifest + '" "AppxManifest.xml"')
$seen = @{}
foreach ($f in $payloadFiles) {
    $rel = $f.FullName.Substring($payloadDir.Length).TrimStart('\')
    if ($rel -match '\.\.') { throw "Percorso non valido nel payload: $rel" }
    $key = $rel.ToLowerInvariant()
    if ($seen.ContainsKey($key)) { throw "Duplicato payload: $rel" }
    $seen[$key] = $true
    if ($rel -ieq 'AppxManifest.xml') { continue }
    $rows.Add('"' + $f.FullName + '" "' + $rel + '"')
}
$utf16 = New-Object System.Text.UnicodeEncoding $false, $true
[System.IO.File]::WriteAllLines($mappingFile, $rows, $utf16)
Write-Output "MAPPING=$mappingFile"
Write-Output "MAPPING_ENTRIES=$($rows.Count)"

$sdkBin = Join-Path ${env:ProgramFiles(x86)} ("Windows Kits\10\bin\" + $WindowsKitSdk + '\x64')
$makeappx = Join-Path $sdkBin 'makeappx.exe'
if (-not (Test-Path -LiteralPath $makeappx)) { throw "makeappx non trovato: $makeappx" }

$msixOut = Join-Path $packagesDir ($LabIdentity.PackageName + '_' + $PackageVersion + '_x64_unsigned.msix')
$packLog = Join-Path $evidenceDir 'makeappx-pack-fullmsix.log'
$packCmd = "`"$makeappx`" pack /v /f `"$mappingFile`" /p `"$msixOut`""
cmd.exe /c "$packCmd >> `"$packLog`" 2>&1"
if ($LASTEXITCODE -ne 0) {
    if (Test-Path -LiteralPath $packLog) { Get-Content -LiteralPath $packLog }
    throw "makeappx pack exit $LASTEXITCODE"
}
$hash = (Get-FileHash -LiteralPath $msixOut -Algorithm SHA256).Hash
Write-Output "LAB=$LabRoot"
Write-Output "MSIX=$msixOut"
Write-Output "SHA256=$hash"
Write-Output "PACKAGE_VERSION=$PackageVersion"