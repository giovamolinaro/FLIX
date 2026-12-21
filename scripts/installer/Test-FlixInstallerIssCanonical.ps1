#requires -Version 5.1
param(
    [Parameter(Mandatory = $true)][string]$EvidenceDir,
    [string]$LabBaselineVersion = '1.0.31.0',
    [string]$LabTargetVersion = '1.0.32.0',
    [string]$ShipVersion = '1.0.31.0',
    [string]$LabBaselineStaging,
    [string]$LabTargetStaging,
    [string]$ShipStaging,
    [string]$ProbeStaging,
    [string[]]$ExtraDefines = @()
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Get-InnoSetupCompiler.ps1')
$iscc = Get-InnoSetupCompiler
if (-not $iscc) { throw 'ISCC assente: impossibile acquisire preprocessazione reale.' }
$issPath = Join-Path $PSScriptRoot 'FLIX-Setup-LAB.iss'
$probeIss = if ($ProbeStaging) {
    Join-Path $ProbeStaging 'FLIX-Setup-CanonicalProbe.iss'
} else {
    Join-Path $PSScriptRoot 'FLIX-Setup-CanonicalProbe.iss'
}
New-Item -ItemType Directory -Path $EvidenceDir -Force | Out-Null
$checks = New-Object System.Collections.Generic.List[object]
function Add-Check([string]$Name, [bool]$Ok, [string]$Detail, [string]$Kind = 'preprocess') {
    [void]$checks.Add([pscustomobject]@{ name = $Name; pass = [bool]$Ok; detail = $Detail; kind = $Kind })
}

function Get-StagingDistributionSha([string]$Staging) {
    if (-not $Staging) { throw 'Staging obbligatorio per preprocessazione con hash effettivi.' }
    $manifest = Join-Path $Staging 'distribution-manifest.json'
    if (-not (Test-Path -LiteralPath $manifest -PathType Leaf)) { throw "distribution-manifest.json assente: $manifest" }
    return (Get-FileHash -LiteralPath $manifest -Algorithm SHA256).Hash
}

function Invoke-IssPreprocess {
    param([string]$ScriptPath, [string[]]$Defines, [string]$OutName, [string]$WorkingDirectory)
    $tmpOut = Join-Path $EvidenceDir $OutName
    $stderrPath = Join-Path $EvidenceDir ('iscc-' + $OutName + '.err')
    $cmdPath = Join-Path $EvidenceDir ('iscc-' + $OutName + '.cmd.txt')
    $allArgs = @('/Q', '/E') + $Defines + @($ScriptPath)
    ($iscc + ' ' + ($allArgs -join ' ')) | Set-Content -LiteralPath $cmdPath -Encoding UTF8
    $preOut = $null
    if ($WorkingDirectory) {
        Push-Location $WorkingDirectory
        try { $preOut = & $iscc @allArgs 2>&1 }
        finally { Pop-Location }
    }
    else {
        $preOut = & $iscc @allArgs 2>&1
    }
    $joined = ($preOut | ForEach-Object { [string]$_ }) -join "`n"
    $joined | Set-Content -LiteralPath (Join-Path $EvidenceDir ('iscc-' + $OutName + '.log')) -Encoding UTF8
    if ($LASTEXITCODE -ne 0) {
        $joined | Set-Content -LiteralPath $stderrPath -Encoding UTF8
        throw "Preprocessazione fallita per $ScriptPath rc=$LASTEXITCODE"
    }
    if ([string]::IsNullOrWhiteSpace($joined)) { throw "Preprocessazione vuota: $OutName" }
    $joined | Set-Content -LiteralPath $tmpOut -Encoding UTF8
    return $joined
}

function Get-DirectiveAppId([string]$Text) {
    $m = [regex]::Match($Text, '(?m)^AppId=(\{\{B8E5D0D2-9E4C-4B2A-8F6A-2C8E9F0A1B2C\})$')
    if ($m.Success) { return $m.Groups[1].Value }
    return ''
}

function Get-PascalReconstructedAppId([string]$Text) {
    $m = [regex]::Match($Text, "function InnoCompiledAppIdValue: String;[\s\S]*?Result := '\{' \+ '([0-9A-Fa-f\-]{36})' \+ '\}';")
    if ($m.Success) { return '{' + $m.Groups[1].Value + '}' }
    return ''
}

function Get-EmbeddedDistributionSha([string]$Text) {
    $m = [regex]::Match($Text, 'ExpectedDistributionSha "([0-9A-Fa-f]{64})"')
    if ($m.Success) { return $m.Groups[1].Value.ToUpperInvariant() }
    return ''
}

function Test-PreprocessedUninstallKeyFunctions([string]$Text) {
    $pathOk = [regex]::IsMatch($Text, "function UninstallKeyPath: String;[\s\S]*?'B8E5D0D2-9E4C-4B2A-8F6A-2C8E9F0A1B2C' \+ '\}_is1';")
    $expectedOk = [regex]::IsMatch($Text, "function ExpectedCanonicalUninstallKeyPath: String;[\s\S]*?FlixInnoAppGuidLiteral \+ '\}_is1';")
    return $pathOk -and $expectedOk
}

$guid = 'B8E5D0D2-9E4C-4B2A-8F6A-2C8E9F0A1B2C'
$escapedAppId = '{{B8E5D0D2-9E4C-4B2A-8F6A-2C8E9F0A1B2C}'
$canonical = "Software\Microsoft\Windows\CurrentVersion\Uninstall\{$guid}_is1"
$iss = Get-Content -LiteralPath $issPath -Raw
$sparseName = 'Flix.ShellModern.Candidate.06C_1.0.8.0_neutral_desktop5_sparse.msix'

if (-not $LabBaselineStaging -or -not $LabTargetStaging -or -not $ShipStaging) {
    throw 'I quattro staging effettivi sono obbligatori: LabBaselineStaging, LabTargetStaging, ShipStaging (il probe non ha manifesto).'
}

$labBaselineSha = Get-StagingDistributionSha $LabBaselineStaging
$labTargetSha = Get-StagingDistributionSha $LabTargetStaging
$shipSha = Get-StagingDistributionSha $ShipStaging

function Build-Defines([string]$Version, [string]$OutputBase, [string]$DistributionSha, [string[]]$More = @()) {
    return @(
        "/DMyAppVersion=$Version",
        "/DMySparsePackage=$sparseName",
        "/DMyOutputBaseFilename=$OutputBase",
        "/DMyDistributionSha=$DistributionSha"
    ) + $More + $ExtraDefines
}

$labBaselinePre = Invoke-IssPreprocess -ScriptPath (Join-Path $LabBaselineStaging 'FLIX-Setup-LAB.iss') -Defines (Build-Defines $LabBaselineVersion "FLIX-Setup-LAB-$LabBaselineVersion-x64" $labBaselineSha) -OutName 'FLIX-Setup-LAB-baseline.preprocessed.iss' -WorkingDirectory $LabBaselineStaging
$labTargetPre = Invoke-IssPreprocess -ScriptPath (Join-Path $LabTargetStaging 'FLIX-Setup-LAB.iss') -Defines (Build-Defines $LabTargetVersion "FLIX-Setup-LAB-$LabTargetVersion-x64" $labTargetSha) -OutName 'FLIX-Setup-LAB-target.preprocessed.iss' -WorkingDirectory $LabTargetStaging
$shipPre = Invoke-IssPreprocess -ScriptPath (Join-Path $ShipStaging 'FLIX-Setup-LAB.iss') -Defines (Build-Defines $ShipVersion "FLIX-Setup-$ShipVersion-x64" $shipSha @('/DMyAppPublisher=AxonCode')) -OutName 'FLIX-Setup-SHIP.preprocessed.iss' -WorkingDirectory $ShipStaging
$probePre = Invoke-IssPreprocess -ScriptPath $probeIss -Defines @('/DMyOutputBaseFilename=FLIX-Setup-CanonicalProbe') -OutName 'FLIX-Setup-CanonicalProbe.preprocessed.iss' -WorkingDirectory $(if ($ProbeStaging) { $ProbeStaging } else { $null })

$preFiles = Get-ChildItem -LiteralPath $EvidenceDir -Filter '*.preprocessed.iss'
if ($preFiles.Count -lt 4) { throw "Preprocessati obbligatori mancanti in $EvidenceDir" }
$preManifest = Join-Path $EvidenceDir 'preprocessed-manifest.jsonl'
if (Test-Path -LiteralPath $preManifest) { Remove-Item -LiteralPath $preManifest -Force }
foreach ($pf in $preFiles) {
    $hash = (Get-FileHash -LiteralPath $pf.FullName -Algorithm SHA256).Hash
    [pscustomobject]@{ file = $pf.Name; sha256 = $hash; bytes = $pf.Length } | ConvertTo-Json -Compress |
        Add-Content -LiteralPath $preManifest
}

$observedDirective = Get-DirectiveAppId $labTargetPre
$observedShipDirective = Get-DirectiveAppId $shipPre
$observedProbeDirective = Get-DirectiveAppId $probePre
$observedPascal = Get-PascalReconstructedAppId $labTargetPre
$observedShipShaEmbedded = Get-EmbeddedDistributionSha $shipPre
$observedLabBaselineShaEmbedded = Get-EmbeddedDistributionSha $labBaselinePre
$observedLabTargetShaEmbedded = Get-EmbeddedDistributionSha $labTargetPre
$observedUninstall = if (Test-PreprocessedUninstallKeyFunctions $labTargetPre) { $canonical } else { '' }

Add-Check 'iss_guid_source_without_braces' ($iss -match '#define FlixInnoAppGuid "B8E5D0D2-9E4C-4B2A-8F6A-2C8E9F0A1B2C"') 'GUID sorgente' 'semantic'
Add-Check 'preprocess_appid_directive_literal' ($observedDirective -eq $escapedAppId) "AppIdDirective=$observedDirective"
Add-Check 'preprocess_ship_appid_directive_literal' ($observedShipDirective -eq $escapedAppId) "ShipAppIdDirective=$observedShipDirective"
Add-Check 'preprocess_probe_appid_directive_literal' ($observedProbeDirective -eq $escapedAppId) "ProbeAppIdDirective=$observedProbeDirective"
Add-Check 'preprocess_no_unexpanded_appid_macro' (
    ($labTargetPre -notmatch '(?m)^AppId=.*#FlixInnoAppGuid') -and
    ($shipPre -notmatch '(?m)^AppId=.*#FlixInnoAppGuid') -and
    ($probePre -notmatch '(?m)^AppId=.*#FlixInnoAppGuid')
) 'nessuna direttiva AppId con macro non espansa'
Add-Check 'preprocess_pascal_reconstructed_not_used_as_directive' (
    $observedPascal -eq "{$guid}" -and $observedDirective -eq $escapedAppId -and $observedPascal -ne $observedDirective
) 'Pascal ricostruito distinto dalla direttiva AppId'
Add-Check 'preprocess_uninstall_key_expanded' ($observedUninstall -eq $canonical) "UninstallKey=$observedUninstall"
Add-Check 'preprocess_independent_paths_differ_in_source' (
    ($iss -match 'FlixInstallerUninstallKeyAssert\.inc') -and
    (Test-Path -LiteralPath (Join-Path $PSScriptRoot 'FlixInstallerUninstallKeyAssert.inc')) -and
    (Get-Content -LiteralPath (Join-Path $PSScriptRoot 'FlixInstallerUninstallKeyAssert.inc') -Raw) -match 'FlixInnoAppGuidLiteral'
) 'asserzione indipendente nel sorgente' 'semantic'
Add-Check 'preprocess_ship_lab_same_uninstall_key' (
    (Test-PreprocessedUninstallKeyFunctions $shipPre) -and (Test-PreprocessedUninstallKeyFunctions $labBaselinePre)
) 'SHIP e LAB espandono la stessa chiave'
Add-Check 'preprocess_embedded_sha_matches_lab_baseline_manifest' ($observedLabBaselineShaEmbedded -eq $labBaselineSha) "embedded=$observedLabBaselineShaEmbedded manifest=$labBaselineSha"
Add-Check 'preprocess_embedded_sha_matches_lab_target_manifest' ($observedLabTargetShaEmbedded -eq $labTargetSha) "embedded=$observedLabTargetShaEmbedded manifest=$labTargetSha"
Add-Check 'preprocess_embedded_sha_matches_ship_manifest' ($observedShipShaEmbedded -eq $shipSha) "embedded=$observedShipShaEmbedded manifest=$shipSha"
Add-Check 'iss_no_myappid_in_code_path' (-not ($iss -match 'Uninstall\\\{#MyAppId\}_is1')) 'nessun nesting MyAppId' 'semantic'
Add-Check 'iss_no_kernel_exit_process' (-not ($iss -match 'KernelExitProcess|ExitProcess@kernel32')) 'nessuna terminazione forzata' 'semantic'
Add-Check 'probe_preprocessed' ($probePre -match 'Log\(''ActualAppId=') 'probe log persistente via /LOG'
Add-Check 'probe_custom_exit' ($probePre -match 'GetCustomSetupExitCode' -and $probePre -match 'ProbeExitCode := 2') 'probe exit non zero'
Add-Check 'iss_sparse_restore_from_transaction' ($iss -match 'RestoreFromTransaction') 'restore sparse da snapshot' 'semantic'
Add-Check 'preprocess_ship_publisher_axoncode' ($shipPre -match '(?m)^AppPublisher=AxonCode$') 'SHIP AppPublisher=AxonCode'
Add-Check 'preprocess_lab_publisher_flixlab' (
    ($labBaselinePre -match '(?m)^AppPublisher=FLIX-LAB$') -and
    ($labTargetPre -match '(?m)^AppPublisher=FLIX-LAB$')
) 'LAB AppPublisher=FLIX-LAB'
Add-Check 'preprocess_ship_not_lab_publisher' ($shipPre -notmatch '(?m)^AppPublisher=FLIX-LAB$') 'SHIP senza FLIX-LAB'

$isccHash = (Get-FileHash -LiteralPath $iscc -Algorithm SHA256).Hash
$evidence = [ordered]@{
    FlixInnoAppGuid = $guid
    PreprocessCompiler = $iscc
    PreprocessCompilerSha256 = $isccHash
    LabBaselineVersion = $LabBaselineVersion
    LabTargetVersion = $LabTargetVersion
    ShipVersion = $ShipVersion
    LabBaselineStaging = $LabBaselineStaging
    LabTargetStaging = $LabTargetStaging
    ShipStaging = $ShipStaging
    ProbeStaging = $ProbeStaging
    LabBaselineDistributionSha = $labBaselineSha
    LabTargetDistributionSha = $labTargetSha
    ShipDistributionSha = $shipSha
    ObservedAppIdDirective = $observedDirective
    ObservedShipAppIdDirective = $observedShipDirective
    ObservedProbeAppIdDirective = $observedProbeDirective
    ObservedPascalReconstructedAppId = $observedPascal
    ObservedLabBaselineEmbeddedSha = $observedLabBaselineShaEmbedded
    ObservedLabTargetEmbeddedSha = $observedLabTargetShaEmbedded
    ObservedShipEmbeddedSha = $observedShipShaEmbedded
    ObservedUninstallKeyPath = $observedUninstall
    LabBaselinePreprocessedFile = 'FLIX-Setup-LAB-baseline.preprocessed.iss'
    LabTargetPreprocessedFile = 'FLIX-Setup-LAB-target.preprocessed.iss'
    ShipPreprocessedFile = 'FLIX-Setup-SHIP.preprocessed.iss'
    ProbePreprocessedFile = 'FLIX-Setup-CanonicalProbe.preprocessed.iss'
    Note = 'ObservedAppIdDirective letto dalla direttiva AppId= dopo ISCC /E. ObservedPascalReconstructedAppId e ricostruzione Pascal, non identita uninstall dell''installer.'
}
$evidence | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $EvidenceDir 'iss-canonical-evidence.json') -Encoding UTF8
$checks | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $EvidenceDir 'iss-canonical-checks.json') -Encoding UTF8

$failed = @($checks | Where-Object { -not $_.pass })
if ($failed.Count -gt 0) {
    $failed | Format-Table -AutoSize | Out-String | Write-Output
    throw "Controlli ISS canonici falliti: $($failed.Count)"
}
Write-Output "ISS_CANONICAL_CHECKS=$($checks.Count) PASS"
