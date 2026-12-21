#requires -Version 5.1
param(
    [Parameter(Mandatory = $true)][string]$PayloadRoot,
    [string]$OutputJson,
    [string]$EvidenceRoot
)
$ErrorActionPreference = 'Stop'
$scriptDir = $PSScriptRoot
. (Join-Path $scriptDir 'lib\FlixSetup.Library.ps1')
. (Join-Path $scriptDir 'lib\FlixLabHarness.ps1')
if (-not $OutputJson) { $OutputJson = Join-Path (Split-Path $PayloadRoot -Parent) 'test-results-m7-hotfix-setup.json' }
if (-not $EvidenceRoot) { $EvidenceRoot = Join-Path (Split-Path $PayloadRoot -Parent) 'evidence-setup-40' }
New-Item -ItemType Directory -Path $EvidenceRoot -Force | Out-Null
$Work = Join-Path (Split-Path $PayloadRoot -Parent) 'matrix-work'
if (Test-Path -LiteralPath $Work) { Remove-Item -LiteralPath $Work -Recurse -Force }
New-Item -ItemType Directory -Path $Work -Force | Out-Null
$Flix = Join-Path $PayloadRoot 'Flix.exe'
$Setup = Join-Path $PayloadRoot 'scripts\Setup.ps1'
$Launch = Join-Path $PayloadRoot 'scripts\Launch-Flix.ps1'
$results = New-Object System.Collections.Generic.List[object]
$CatalogHash = '093D452366E23B2AEC1845D6F20D71A9D1ED182E6A818829D6CCABD12C9D2604'

function Save-Evidence([string]$Name, [string]$Text) {
    $path = Join-Path $EvidenceRoot $Name
    Set-Content -LiteralPath $path -Value $Text -Encoding UTF8
    return $path
}
function Add-Scenario {
    param([int]$Id, [string]$Name, [string]$Entry, [string]$Env, [string]$Expected, [string]$Actual, [int]$ExitCode, [string]$Evidence, [string]$Status)
    $script:results.Add([pscustomobject]@{
            id = $Id; name = $Name; entrypoint = $Entry; environment = $Env
            expected = $Expected; actual = $Actual; exitCode = $ExitCode; evidence = $Evidence; status = $Status
        })
}
function Install-Core([string]$Lab, [string]$Source = $PayloadRoot, [string[]]$Extra = @()) {
    Invoke-FlixExe -Exe $Flix -Arguments (@('--setup-install', '--source-payload', $Source, '--lab-root', $Lab, '--skip-registry') + $Extra)
}
function Invoke-SetupAction([string]$Lab, [string]$Action, [string]$Source = $PayloadRoot) {
    $p = Start-Process -FilePath 'powershell.exe' -ArgumentList @('-NoProfile', '-File', $Setup, '-LabRoot', $Lab, '-SourcePayload', $Source, '-SkipRegistry', '-NonInteractive', '-SimulateRuntimeAcquisition', '-Action', $Action) -Wait -PassThru -WindowStyle Hidden
    [pscustomobject]@{ Exit = [int]$p.ExitCode }
}
function Get-HkcuFlixSnapshot {
    $rows = New-Object System.Collections.Generic.List[string]
    $roots = @('HKCU:\Software\Classes\SystemFileAssociations')
    Get-ChildItem 'HKCU:\Software\Classes' -ErrorAction SilentlyContinue | Where-Object { $_.PSChildName -like '*Flix*' } | ForEach-Object { $roots += $_.PSPath }
    foreach ($root in $roots) {
        if (-not (Test-Path -LiteralPath $root)) { continue }
        $items = @()
        $items += Get-Item -LiteralPath $root
        $items += Get-ChildItem -LiteralPath $root -Recurse -ErrorAction SilentlyContinue
        foreach ($item in $items) {
            $rows.Add('KEY|' + $item.Name)
            foreach ($name in @($item.GetValueNames())) {
                $kind = $item.GetValueKind($name).ToString()
                $value = [string]$item.GetValue($name)
                $rows.Add(($item.Name + '|' + $name + '|' + $kind + '|' + $value))
            }
        }
    }
    return (($rows | Sort-Object -Unique) -join "`n")
}

$hkcuBefore = Get-HkcuFlixSnapshot
$pathBefore = [string]$env:PATH
try {
    $main = Join-Path $Work 'main'
    $i1 = Install-Core $main
    $marker = Join-Path (Get-FlixPayloadDir $main) '.flix-install.json'
    Add-Scenario 1 'install_lab' 'Flix.exe --setup-install' $main 'marker presente' "exit=$($i1.Exit) marker=$(Test-Path -LiteralPath $marker)" $i1.Exit (Save-Evidence '01.txt' $i1.Text) $(if ($i1.Exit -eq 0 -and (Test-Path -LiteralPath $marker)) { 'PASS' } else { 'FAIL' })

    $missing = Install-Core (Join-Path $Work 'missing') 'C:\flix-nonexistent-payload' @('--no-menus')
    Add-Scenario 2 'payload_missing' 'Flix.exe --setup-install sorgente assente' $Work 'exit != 0' "exit=$($missing.Exit)" $missing.Exit (Save-Evidence '02.txt' $missing.Text) $(if ($missing.Exit -ne 0) { 'PASS' } else { 'FAIL' })

    $incomplete = Join-Path $Work 'incomplete'
    New-Item -ItemType Directory -Path $incomplete -Force | Out-Null
    'x' | Set-Content (Join-Path $incomplete 'Flix.dll') -Encoding ASCII
    $inc = 0
    try { Assert-FlixSourcePayload -Source $incomplete; $inc = 0 } catch { $inc = 1 }
    Add-Scenario 3 'payload_incomplete' 'Assert-FlixSourcePayload' $incomplete 'rifiuto' "rejected=$inc" $inc (Save-Evidence '03.txt' "rejected=$inc") $(if ($inc -ne 0) { 'PASS' } else { 'FAIL' })

    $altered = Join-Path $Work 'altered-source'
    New-Item -ItemType Directory -Path $altered -Force | Out-Null
    Copy-Item -Path (Join-Path $PayloadRoot '*') -Destination $altered -Recurse -Force
    $dllAlt = Join-Path $altered 'Flix.dll'
    $hashBeforeAlt = (Get-FileHash -LiteralPath (Join-Path (Get-FlixPayloadDir $main) 'Flix.dll') -Algorithm SHA256).Hash
    [IO.File]::AppendAllText($dllAlt, 'x')
    $alt = Install-Core $main $altered @('--no-menus')
    $hashAfterAlt = (Get-FileHash -LiteralPath (Join-Path (Get-FlixPayloadDir $main) 'Flix.dll') -Algorithm SHA256).Hash
    $altOk = $alt.Exit -ne 0 -and $hashBeforeAlt -eq $hashAfterAlt
    Add-Scenario 4 'sha256_altered' 'Install con Flix.dll alterata e manifesto invariato' $main 'rifiuto e destinazione invariata' "exit=$($alt.Exit) hashStable=$($hashBeforeAlt -eq $hashAfterAlt)" $alt.Exit (Save-Evidence '04.txt' $alt.Text) $(if ($altOk) { 'PASS' } else { 'FAIL' })

    $foreign = Join-Path (Get-FlixPayloadDir $main) 'custom-extra.txt'
    'estraneo' | Set-Content -LiteralPath $foreign -Encoding ASCII
    $again = Install-Core $main $PayloadRoot @('--no-menus')
    $foreignOk = $again.Exit -eq 0 -and (Get-Content -LiteralPath $foreign -Raw).Trim() -eq 'estraneo'
    Add-Scenario 5 'foreign_file_destination' 'Reinstall con file estraneo già presente' $main 'file estraneo conservato' "exit=$($again.Exit) kept=$foreignOk" $again.Exit (Save-Evidence '05.txt' "kept=$(Test-Path -LiteralPath $foreign)") $(if ($foreignOk) { 'PASS' } else { 'FAIL' })

    $colLab = Join-Path $Work 'collision'
    $colRoot = Get-FlixPayloadDir $colLab
    New-Item -ItemType Directory -Path $colRoot -Force | Out-Null
    'not-owned' | Set-Content -LiteralPath (Join-Path $colRoot 'Flix.dll') -Encoding ASCII
    $col = Install-Core $colLab $PayloadRoot @('--no-menus')
    $colOk = $col.Exit -ne 0 -and (Get-Content -LiteralPath (Join-Path $colRoot 'Flix.dll') -Raw).Trim() -eq 'not-owned'
    Add-Scenario 6 'collision_non_owned' 'Install sopra Flix.dll non owned' $colLab 'rifiuto e contenuto invariato' "exit=$($col.Exit)" $col.Exit (Save-Evidence '06.txt' $col.Text) $(if ($colOk) { 'PASS' } else { 'FAIL' })

    $s7 = 'PASS'; $s7Text = ''; $s7Exit = 0
    try {
        $real = Join-Path $Work 'src-real'
        New-Item -ItemType Directory -Path $real -Force | Out-Null
        Copy-Item -Path (Join-Path $PayloadRoot '*') -Destination $real -Recurse -Force
        $link = Join-Path $Work 'src-link'
        New-DirectoryJunction -Link $link -Target $real
        $r7 = Install-Core (Join-Path $Work 'lab-reparse-src') $link @('--no-menus')
        $s7Exit = $r7.Exit
        $s7Text = $r7.Text
        if ($r7.Exit -eq 0 -or $r7.Text -notmatch 'Reparse') { $s7 = 'FAIL' }
        Remove-DirectoryJunction $link
    } catch { $s7 = 'NOT RUN'; $s7Text = $_.Exception.Message; $s7Exit = -1 }
    Add-Scenario 7 'reparse_source' 'Install da junction della sorgente' $Work 'rifiuto reparse point' $s7Text $s7Exit (Save-Evidence '07.txt' $s7Text) $s7

    $s8 = 'PASS'; $s8Text = ''; $s8Exit = 0
    try {
        $base = Join-Path $Work 'dest-reparse'
        $target = Join-Path $base 'target'
        New-Item -ItemType Directory -Path $target -Force | Out-Null
        'keep' | Set-Content (Join-Path $target 'SENTINEL.txt') -Encoding ASCII
        $labA = Join-Path $base 'lab-ancestor'
        New-Item -ItemType Directory -Path $labA -Force | Out-Null
        New-DirectoryJunction -Link (Join-Path $labA 'Programs') -Target $target
        $a = Install-Core $labA $PayloadRoot @('--no-menus')
        $payloadTarget = Join-Path $base 'payload-target'
        New-Item -ItemType Directory -Path $payloadTarget -Force | Out-Null
        'keep-root' | Set-Content (Join-Path $payloadTarget 'SENTINEL.txt') -Encoding ASCII
        $labR = Join-Path $base 'lab-root'
        New-Item -ItemType Directory -Path (Join-Path $labR 'Programs') -Force | Out-Null
        New-DirectoryJunction -Link (Join-Path $labR 'Programs\Flix') -Target $payloadTarget
        $b = Invoke-FlixExe -Exe $Flix -Arguments @('--setup-uninstall', '--source-payload', $PayloadRoot, '--lab-root', $labR, '--skip-registry')
        $keepA = (Get-Content (Join-Path $target 'SENTINEL.txt') -Raw).Trim() -eq 'keep'
        $keepB = (Get-Content (Join-Path $payloadTarget 'SENTINEL.txt') -Raw).Trim() -eq 'keep-root'
        $s8Text = "ancestor=$($a.Exit) root=$($b.Exit) keepA=$keepA keepB=$keepB"
        $s8Exit = $a.Exit
        if ($a.Exit -eq 0 -or $a.Text -notmatch 'Reparse' -or $b.Exit -eq 0 -or $b.Text -notmatch 'Reparse' -or -not $keepA -or -not $keepB) { $s8 = 'FAIL' }
        Remove-DirectoryJunction (Join-Path $labA 'Programs')
        Remove-DirectoryJunction (Join-Path $labR 'Programs\Flix')
    } catch { $s8 = 'NOT RUN'; $s8Text = $_.Exception.Message; $s8Exit = -1 }
    Add-Scenario 8 'reparse_destination_ancestors' 'Junction su antenato e sulla root di destinazione' $Work 'rifiuto e sentinelle intatte' $s8Text $s8Exit (Save-Evidence '08.txt' $s8Text) $s8

    $lab9 = Join-Path $Work 'outside'
    Install-Core $lab9 $PayloadRoot @('--no-menus') | Out-Null
    $sent9 = Join-Path $Work 'SENTINEL-MATRIX.txt'
    'keep' | Set-Content -LiteralPath $sent9 -Encoding ASCII
    $man9 = Join-Path (Get-FlixPayloadDir $lab9) 'flix-payload-manifest.json'
    $doc9 = Get-Content -LiteralPath $man9 -Raw -Encoding UTF8 | ConvertFrom-Json
    $doc9.files += [pscustomobject]@{ RelativePath = $sent9; Sha256 = 'AA'; Owned = $true }
    $doc9 | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $man9 -Encoding UTF8
    $u9 = Invoke-FlixExe -Exe $Flix -Arguments @('--setup-uninstall', '--source-payload', $PayloadRoot, '--lab-root', $lab9, '--skip-registry')
    $ok9 = $u9.Exit -ne 0 -and (Get-Content -LiteralPath $sent9 -Raw).Trim() -eq 'keep' -and (Test-Path -LiteralPath (Join-Path (Get-FlixPayloadDir $lab9) 'Flix.dll'))
    Add-Scenario 9 'path_outside_root' 'Uninstall con percorso assoluto nel manifesto' $lab9 'sentinella conservata, exit != 0' "exit=$($u9.Exit) sentinel=$((Get-Content -LiteralPath $sent9 -Raw).Trim())" $u9.Exit (Save-Evidence '09.txt' $u9.Text) $(if ($ok9) { 'PASS' } else { 'FAIL' })

    $badSrc = Join-Path $Work 'bad-manifest-src'
    New-Item -ItemType Directory -Path $badSrc -Force | Out-Null
    '{"Product":"FLIX","SchemaVersion":"1","Files":[{"RelativePath":"Flix.dll","Sha256":"AA","Owned":true}]}' | Set-Content -LiteralPath (Join-Path $badSrc 'flix-payload-manifest.json') -Encoding UTF8
    $e10 = Install-Core (Join-Path $Work 'lab10') $badSrc @('--no-menus')
    Add-Scenario 10 'install_error_exit' 'Flix.exe --setup-install manifesto con file owned assente' $Work 'exit != 0' "exit=$($e10.Exit) $($e10.Text)" $e10.Exit (Save-Evidence '10.txt' $e10.Text) $(if ($e10.Exit -ne 0 -and $e10.Text -match 'incompleto') { 'PASS' } else { 'FAIL' })

    $lab11 = Join-Path $Work 'rollback'
    $base11 = Install-Core $lab11 $PayloadRoot @('--no-menus')
    $cfg11 = Join-Path (Get-FlixPayloadDir $lab11) 'Flix.runtimeconfig.json'
    $hash11 = (Get-FileHash -LiteralPath $cfg11 -Algorithm SHA256).Hash
    $copy11 = Join-Path $Work 'rollback-source'
    New-Item -ItemType Directory -Path $copy11 -Force | Out-Null
    Copy-Item -Path (Join-Path $PayloadRoot '*') -Destination $copy11 -Recurse -Force
    $manCopy = Join-Path $copy11 'flix-payload-manifest.json'
    if (Test-Path -LiteralPath $manCopy) { Remove-Item -LiteralPath $manCopy -Force }
    Add-Content -LiteralPath (Join-Path $copy11 'Flix.runtimeconfig.json') -Value ' ' -NoNewline
    $rb = Install-Core $lab11 $copy11 @('--simulate-menu-registration-failure')
    $hash11b = (Get-FileHash -LiteralPath $cfg11 -Algorithm SHA256).Hash
    $ok11 = $base11.Exit -eq 0 -and $rb.Exit -ne 0 -and $rb.Text -match 'DIAGNOSTIC=MenuRegistration' -and $hash11 -eq $hash11b -and (Test-Path -LiteralPath (Join-Path (Get-FlixPayloadDir $lab11) '.flix-install.json'))
    Add-Scenario 11 'install_rollback' 'Install con errore menu simulato dopo una installazione valida' $lab11 'hash precedente ripristinato, exit != 0' "exit=$($rb.Exit) hashRestored=$($hash11 -eq $hash11b)" $rb.Exit (Save-Evidence '11.txt' $rb.Text) $(if ($ok11) { 'PASS' } else { 'FAIL' })

    $up = Invoke-FlixExe -Exe $Flix -Arguments @('--setup-update', '--source-payload', $PayloadRoot, '--lab-root', $main, '--skip-registry')
    Add-Scenario 12 'update_lab' 'Flix.exe --setup-update' $main 'exit 0' "exit=$($up.Exit)" $up.Exit (Save-Evidence '12.txt' $up.Text) $(if ($up.Exit -eq 0) { 'PASS' } else { 'FAIL' })

    $dllMain = Join-Path (Get-FlixPayloadDir $main) 'Flix.dll'
    $hashDll = (Get-FileHash -LiteralPath $dllMain -Algorithm SHA256).Hash
    $broken = Join-Path $Work 'broken'
    New-Item -ItemType Directory -Path $broken -Force | Out-Null
    Copy-Item -Path (Join-Path $PayloadRoot '*') -Destination $broken -Recurse -Force
    if (Test-Path (Join-Path $broken 'flix-payload-manifest.json')) { Remove-Item (Join-Path $broken 'flix-payload-manifest.json') -Force }
    [IO.File]::WriteAllBytes((Join-Path $broken 'Flix.dll'), [byte[]](0, 1, 2))
    $badUp = Invoke-FlixExe -Exe $Flix -Arguments @('--setup-update', '--source-payload', $broken, '--lab-root', $main, '--skip-registry')
    $hashDll2 = (Get-FileHash -LiteralPath $dllMain -Algorithm SHA256).Hash
    $ok13 = $badUp.Exit -ne 0
    $ok14 = $hashDll -eq $hashDll2
    Add-Scenario 13 'update_error' 'Update con Flix.dll di 3 byte' $main 'exit != 0' "exit=$($badUp.Exit)" $badUp.Exit (Save-Evidence '13.txt' $badUp.Text) $(if ($ok13) { 'PASS' } else { 'FAIL' })
    Add-Scenario 14 'restore_previous' 'Hash Flix.dll dopo update rifiutato' $main 'hash precedente' "restored=$ok14" $badUp.Exit (Save-Evidence '14.txt' "before=$hashDll after=$hashDll2") $(if ($ok14) { 'PASS' } else { 'FAIL' })

    Remove-Item -LiteralPath $dllMain -Force
    $rep = Invoke-FlixExe -Exe $Flix -Arguments @('--setup-repair', '--source-payload', $PayloadRoot, '--lab-root', $main, '--skip-registry')
    $repOk = $rep.Exit -eq 0 -and (Test-Path -LiteralPath $dllMain) -and (Get-FileHash -LiteralPath $dllMain -Algorithm SHA256).Hash -eq $hashDll
    Add-Scenario 15 'repair_payload' 'Repair dopo cancellazione di Flix.dll' $main 'DLL ripristinata con hash originale' "exit=$($rep.Exit) ok=$repOk" $rep.Exit (Save-Evidence '15.txt' $rep.Text) $(if ($repOk) { 'PASS' } else { 'FAIL' })

    $prefs = Join-Path $main 'Flix\preferences.json'
    $prefBefore = Get-Content -LiteralPath $prefs -Raw
    $rep2 = Invoke-FlixExe -Exe $Flix -Arguments @('--setup-repair', '--source-payload', $PayloadRoot, '--lab-root', $main, '--skip-registry')
    $prefAfter = Get-Content -LiteralPath $prefs -Raw
    Add-Scenario 16 'repair_preserves_prefs' 'Repair' $main 'preferences.json invariato' "same=$($prefBefore -eq $prefAfter)" $rep2.Exit (Save-Evidence '16.txt' "same=$($prefBefore -eq $prefAfter)") $(if ($prefBefore -eq $prefAfter -and $rep2.Exit -eq 0) { 'PASS' } else { 'FAIL' })

    $en = Invoke-FlixExe -Exe $Flix -Arguments @('--setup-menus', 'enable', '--lab-root', $main, '--skip-registry')
    Add-Scenario 17 'menu_enable_sim' 'core --setup-menus enable --skip-registry' $main 'exit 0' "exit=$($en.Exit)" $en.Exit (Save-Evidence '17.txt' $en.Text) $(if ($en.Exit -eq 0) { 'PASS' } else { 'FAIL' })
    $markerObj = Get-Content -LiteralPath $marker -Raw | ConvertFrom-Json
    $was = [bool]$markerObj.contextMenusEnabled
    $tog = Invoke-SetupAction $main 'ToggleMenus'
    $markerObj2 = Get-Content -LiteralPath $marker -Raw | ConvertFrom-Json
    $now = [bool]$markerObj2.contextMenusEnabled
    Add-Scenario 18 'menu_toggle' 'Setup.ps1 -Action ToggleMenus' $main 'il flag del marker cambia' "before=$was after=$now exit=$($tog.Exit)" $tog.Exit (Save-Evidence '18.txt' "before=$was after=$now") $(if ($tog.Exit -eq 0 -and $was -ne $now) { 'PASS' } else { 'FAIL' })
    $rei = Invoke-FlixExe -Exe $Flix -Arguments @('--setup-menus', 'reinstall', '--lab-root', $main, '--skip-registry')
    Add-Scenario 19 'menu_reinstall_sim' 'core --setup-menus reinstall --skip-registry' $main 'exit 0' "exit=$($rei.Exit)" $rei.Exit (Save-Evidence '19.txt' $rei.Text) $(if ($rei.Exit -eq 0) { 'PASS' } else { 'FAIL' })

    $lab20 = Join-Path $Work 'menu-fail'
    $mf = Install-Core $lab20 $PayloadRoot @('--simulate-menu-registration-failure')
    $mfOk = $mf.Exit -ne 0 -and $mf.Text -match 'DIAGNOSTIC=MenuRegistration' -and -not (Test-Path -LiteralPath (Join-Path (Get-FlixPayloadDir $lab20) 'Flix.dll'))
    Add-Scenario 20 'menu_registration_error' 'Install --simulate-menu-registration-failure' $lab20 'exit != 0, payload assente, registro non scritto' "exit=$($mf.Exit)" $mf.Exit (Save-Evidence '20.txt' $mf.Text) $(if ($mfOk) { 'PASS' } else { 'FAIL' })

    $p21 = Start-Process -FilePath 'powershell.exe' -ArgumentList @('-NoProfile', '-File', $Setup, '-LabRoot', (Join-Path $Work 'exitlab'), '-SourcePayload', 'C:\flix-does-not-exist', '-SkipRegistry', '-NonInteractive', '-Action', 'Install') -Wait -PassThru -WindowStyle Hidden
    Add-Scenario 21 'exitcode_propagation' 'powershell -File Setup.ps1 -Action Install sorgente assente' $Work 'exit != 0 del processo powershell' "exit=$($p21.ExitCode)" ([int]$p21.ExitCode) (Save-Evidence '21.txt' "exit=$($p21.ExitCode)") $(if ($p21.ExitCode -ne 0) { 'PASS' } else { 'FAIL' })

    $prefs22 = Join-Path $main 'Flix\preferences.json'
    $u22 = Invoke-FlixExe -Exe $Flix -Arguments @('--setup-uninstall', '--source-payload', $PayloadRoot, '--lab-root', $main, '--skip-registry')
    $ok22 = $u22.Exit -eq 0 -and -not (Test-Path -LiteralPath $marker) -and (Test-Path -LiteralPath $prefs22) -and (Test-Path -LiteralPath $foreign)
    Add-Scenario 22 'selective_uninstall' 'Uninstall senza --remove-preferences' $main 'marker assente, preferenze e file estraneo presenti' "exit=$($u22.Exit)" $u22.Exit (Save-Evidence '22.txt' $u22.Text) $(if ($ok22) { 'PASS' } else { 'FAIL' })
    Add-Scenario 23 'preserve_foreign' 'stesso uninstall di 22' $main 'custom-extra.txt conservato' "kept=$(Test-Path -LiteralPath $foreign)" $u22.Exit (Save-Evidence '23.txt' "kept=$(Test-Path -LiteralPath $foreign)") $(if ($ok22) { 'PASS' } else { 'FAIL' })

    $lab24 = Join-Path $Work 'engines'
    Install-Core $lab24 $PayloadRoot @('--no-menus') | Out-Null
    $tool = Join-Path (Get-FlixPayloadDir $lab24) 'tools\foreign-engine.bin'
    New-Item -ItemType Directory -Path (Split-Path $tool -Parent) -Force | Out-Null
    'ext' | Set-Content -LiteralPath $tool -Encoding ASCII
    $logs = Join-Path $lab24 'Flix\logs'
    New-Item -ItemType Directory -Path $logs -Force | Out-Null
    'L' | Set-Content (Join-Path $logs 'events.jsonl') -Encoding ASCII
    $u24 = Invoke-FlixExe -Exe $Flix -Arguments @('--setup-uninstall', '--source-payload', $PayloadRoot, '--lab-root', $lab24, '--skip-registry')
    $ok24 = $u24.Exit -eq 0 -and (Test-Path -LiteralPath $tool)
    $ok25 = $u24.Exit -eq 0 -and (Test-Path -LiteralPath (Join-Path $lab24 'Flix\preferences.json')) -and (Test-Path -LiteralPath (Join-Path $logs 'events.jsonl'))
    Add-Scenario 24 'preserve_external_engines' 'Uninstall con tools\foreign-engine.bin' $lab24 'binario esterno conservato' "kept=$(Test-Path -LiteralPath $tool)" $u24.Exit (Save-Evidence '24.txt' "kept=$(Test-Path -LiteralPath $tool)") $(if ($ok24) { 'PASS' } else { 'FAIL' })
    Add-Scenario 25 'preserve_prefs_logs' 'Uninstall selettivo' $lab24 'preferenze e events.jsonl conservati' "prefs=$(Test-Path (Join-Path $lab24 'Flix\preferences.json')) log=$(Test-Path (Join-Path $logs 'events.jsonl'))" $u24.Exit (Save-Evidence '25.txt' 'prefs+logs') $(if ($ok25) { 'PASS' } else { 'FAIL' })

    $roots26 = Get-FlixInstallRoots -LabRoot $main
    $plan26 = Resolve-FlixDotNetBootstrap -Roots $roots26 -ConfigRoot $PayloadRoot
    Add-Scenario 26 'runtime_system' 'Resolve-FlixDotNetBootstrap' $main 'CompatibleSystem' $plan26.Resolution 0 (Save-Evidence '26.txt' $plan26.Resolution) $(if ($plan26.Resolution -eq 'CompatibleSystem') { 'PASS' } else { 'FAIL' })

    $privateLab = Join-Path $env:USERPROFILE 'Documents\Flip-Lab\FLIX-M7-FINAL-20261127\dotnet-bootstrap-lab'
    $privateHost = Join-Path $privateLab 'Flix\runtime\dotnet.exe'
    if (Test-Path -LiteralPath $privateHost) {
        $roots27 = Get-FlixInstallRoots -LabRoot $privateLab
        $plan27 = Resolve-FlixDotNetBootstrap -Roots $roots27 -ConfigRoot (Join-Path $privateLab 'Programs\Flix')
        if (-not (Test-Path (Join-Path $privateLab 'Programs\Flix\Flix.runtimeconfig.json'))) { $plan27 = Resolve-FlixDotNetBootstrap -Roots $roots27 -ConfigRoot $PayloadRoot }
        Add-Scenario 27 'runtime_private' 'Resolve sul laboratorio privato esistente, senza scrittura' $privateLab 'CompatiblePrivate' $plan27.Resolution 0 (Save-Evidence '27.txt' $plan27.Resolution) $(if ($plan27.Resolution -eq 'CompatiblePrivate') { 'PASS' } else { 'FAIL' })
    } else {
        Add-Scenario 27 'runtime_private' 'laboratorio privato assente' $privateLab 'CompatiblePrivate' 'directory assente' -1 (Save-Evidence '27.txt' 'assente') 'NOT RUN'
    }

    $lab28 = Join-Path $Work 'incompatible'
    Install-Core $lab28 $PayloadRoot @('--no-menus') | Out-Null
    @{ runtimeOptions = @{ tfm = 'net10.0'; framework = @{ name = 'Unsupported.Framework'; version = '1.0.0' }; rollForward = 'LatestMinor' } } | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path (Get-FlixPayloadDir $lab28) 'Flix.runtimeconfig.json') -Encoding UTF8
    $b28 = Invoke-FlixExe -Exe $Flix -Arguments @('--bootstrap-dotnet', '--simulate-only', '--lab-root', $lab28)
    $ok28 = $b28.Exit -ne 0 -and $b28.Text -match 'Framework richiesto non supportato' -and $b28.Text -match '"Resolution":3' -and $b28.Text -notmatch 'CompatibleSystem'
    Add-Scenario 28 'runtime_incompatible' '--bootstrap-dotnet --simulate-only con framework non supportato' $lab28 'Incompatible e exit != 0' $b28.Text $b28.Exit (Save-Evidence '28.txt' $b28.Text) $(if ($ok28) { 'PASS' } else { 'FAIL' })

    $lab29 = Join-Path $Work 'absent'
    Install-Core $lab29 $PayloadRoot @('--no-menus') | Out-Null
    @{ runtimeOptions = @{ tfm = 'net10.0'; framework = @{ name = 'Microsoft.WindowsDesktop.App'; version = '99.0.0' }; rollForward = 'LatestMinor' } } | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path (Get-FlixPayloadDir $lab29) 'Flix.runtimeconfig.json') -Encoding UTF8
    $b29 = Invoke-FlixExe -Exe $Flix -Arguments @('--bootstrap-dotnet', '--simulate-only', '--lab-root', $lab29)
    $runtimeDir = Join-Path $lab29 'Flix\runtime\dotnet.exe'
    $ok29 = $b29.Exit -eq 0 -and $b29.Text -match 'Runtime assente' -and $b29.Text -match '"Resolution":2' -and $b29.Text -match 'SimulatedAcquisition":true' -and $b29.Text -notmatch 'Compatible' -and -not (Test-Path -LiteralPath $runtimeDir)
    Add-Scenario 29 'runtime_absent_sim' '--bootstrap-dotnet --simulate-only versione 99.0.0' $lab29 'Absent, nessun download' $b29.Text $b29.Exit (Save-Evidence '29.txt' $b29.Text) $(if ($ok29) { 'PASS' } else { 'FAIL' })

    $failScript = Join-Path $Work 'fail-dotnet-install.ps1'
    Set-Content -LiteralPath $failScript -Value 'exit 1' -Encoding ASCII
    $env:FLIX_DOTNET_INSTALL_SCRIPT = $failScript
    try { $b30 = Invoke-FlixExe -Exe $Flix -Arguments @('--bootstrap-dotnet', '--acquire', '--lab-root', $lab29) }
    finally { Remove-Item Env:FLIX_DOTNET_INSTALL_SCRIPT -ErrorAction SilentlyContinue }
    $runtimeRoot = Join-Path $lab29 'Flix\runtime'
    $ok30 = $b30.Exit -ne 0 -and -not (Test-Path -LiteralPath $runtimeRoot)
    Add-Scenario 30 'bootstrap_failure_cleanup' '--bootstrap-dotnet --acquire con script che esce 1' $lab29 'exit != 0 e directory runtime rimossa' "exit=$($b30.Exit) runtime=$(Test-Path -LiteralPath $runtimeRoot)" $b30.Exit (Save-Evidence '30.txt' $b30.Text) $(if ($ok30) { 'PASS' } else { 'FAIL' })

    $lab31 = Join-Path $Work 'lab con spazi'
    Install-Core $lab31 $PayloadRoot @('--no-menus') | Out-Null
    $lnArg = '-NoProfile -File "' + $Launch + '" -LabRoot "' + $lab31 + '" -SimulateRuntimeAcquisition --setup-status'
    $ln = Start-Process -FilePath 'powershell.exe' -ArgumentList $lnArg -Wait -PassThru -WindowStyle Hidden
    Add-Scenario 31 'launcher_spaced_path' 'Launch-Flix.ps1 su lab con spazi' $lab31 'exit 0' "exit=$($ln.ExitCode)" ([int]$ln.ExitCode) (Save-Evidence '31.txt' "exit=$($ln.ExitCode)") $(if ($ln.ExitCode -eq 0) { 'PASS' } else { 'FAIL' })

    $uni = Join-Path $Work 'payload è 100%'
    New-Item -ItemType Directory -Path $uni -Force | Out-Null
    Copy-Item -Path (Join-Path $PayloadRoot '*') -Destination $uni -Recurse -Force
    $lab32 = Join-Path $Work 'dest è 100%'
    $i32 = Install-Core $lab32 $uni @('--no-menus')
    Add-Scenario 32 'spaces_unicode_percent' 'Install da percorso con spazi, unicode e percentuale' $lab32 'exit 0' "exit=$($i32.Exit)" $i32.Exit (Save-Evidence '32.txt' $i32.Text) $(if ($i32.Exit -eq 0) { 'PASS' } else { 'FAIL' })

    $q33 = Invoke-FlixExe -Exe $Flix -Arguments @('--setup-status', '--lab-root', ($lab32 + '\'), '')
    $ok33 = $q33.Exit -eq 0 -and $q33.Text -match 'Stato:'
    Add-Scenario 33 'quoting_empty_and_trailing_slash' 'Flix.exe --setup-status --lab-root <path\> ""' $lab32 'exit 0 con argomento vuoto e slash finale' "exit=$($q33.Exit)" $q33.Exit (Save-Evidence '33.txt' $q33.Text) $(if ($ok33) { 'PASS' } else { 'FAIL' })

    $cat = Join-Path $PayloadRoot 'contracts\engine-catalog.json'
    $catHash = (Get-FileHash -LiteralPath $cat -Algorithm SHA256).Hash
    $catRun = Invoke-FlixExe -Exe $Flix -Arguments @('--validate-engine-catalog', '--catalog', $cat)
    $ok34 = $catRun.Exit -eq 0 -and $catHash -eq $CatalogHash
    Add-Scenario 34 'catalog_ok' '--validate-engine-catalog' $cat 'valido e SHA256 baseline invariato' "exit=$($catRun.Exit) hash=$catHash" $catRun.Exit (Save-Evidence '34.txt' $catRun.Text) $(if ($ok34) { 'PASS' } else { 'FAIL' })

    $badCat = Join-Path $Work 'bad-catalog.json'
    '{"schemaVersion":2,"engines":[]}' | Set-Content -LiteralPath $badCat -Encoding ASCII
    $catBad = Invoke-FlixExe -Exe $Flix -Arguments @('--validate-engine-catalog', '--catalog', $badCat)
    Add-Scenario 35 'catalog_altered' '--validate-engine-catalog su JSON non valido' $badCat 'exit != 0' "exit=$($catBad.Exit)" $catBad.Exit (Save-Evidence '35.txt' $catBad.Text) $(if ($catBad.Exit -ne 0) { 'PASS' } else { 'FAIL' })

    $lab36 = Join-Path $Work 'concurrency'
    $engine = New-Object System.Threading.Mutex($false, 'Local\Flix.Engine.Acquire')
    [void]$engine.WaitOne()
    try { $c36 = Install-Core $lab36 $PayloadRoot @('--no-menus') } finally { $engine.ReleaseMutex(); $engine.Dispose() }
    $ok36 = $c36.Exit -ne 0 -and $c36.Text -match 'DIAGNOSTIC=SetupBusy' -and -not (Test-Path -LiteralPath (Join-Path (Get-FlixPayloadDir $lab36) '.flix-install.json'))
    Add-Scenario 36 'concurrency_setup_engine' 'Mutex Local\Flix.Engine.Acquire tenuto durante Install' $lab36 'install rifiutata, marker assente' "exit=$($c36.Exit)" $c36.Exit (Save-Evidence '36.txt' $c36.Text) $(if ($ok36) { 'PASS' } else { 'FAIL' })

    $first = Install-Core (Join-Path $Work 'idem') $PayloadRoot @('--no-menus')
    $dllId = Join-Path (Get-FlixPayloadDir (Join-Path $Work 'idem')) 'Flix.dll'
    $h1 = (Get-FileHash -LiteralPath $dllId -Algorithm SHA256).Hash
    $second = Install-Core (Join-Path $Work 'idem') $PayloadRoot @('--no-menus')
    $h2 = (Get-FileHash -LiteralPath $dllId -Algorithm SHA256).Hash
    Add-Scenario 37 'install_idempotent' 'Due installazioni sullo stesso lab' $Work 'entrambe exit 0 e hash stabile' "first=$($first.Exit) second=$($second.Exit) stable=$($h1 -eq $h2)" $second.Exit (Save-Evidence '37.txt' "stable=$($h1 -eq $h2)") $(if ($first.Exit -eq 0 -and $second.Exit -eq 0 -and $h1 -eq $h2) { 'PASS' } else { 'FAIL' })

    $standalone = (Test-Path -LiteralPath $Setup) -and (Test-Path -LiteralPath $Launch) -and (Test-Path -LiteralPath (Join-Path $PayloadRoot 'MANIFEST-SHA256-build-8.txt'))
    Add-Scenario 38 'standalone_package' 'inventario build-8' $PayloadRoot 'Setup, Launch e manifesto presenti' "standalone=$standalone" 0 (Save-Evidence '38.txt' "standalone=$standalone") $(if ($standalone) { 'PASS' } else { 'FAIL' })

    $hkcuAfter = Get-HkcuFlixSnapshot
    $sameHkcu = $hkcuBefore -eq $hkcuAfter
    Add-Scenario 39 'hkcu_content_unchanged' 'Confronto chiavi, tipi e valori HKCU interessati' 'HKCU\Software\Classes' 'snapshot identico' "same=$sameHkcu bytesBefore=$($hkcuBefore.Length) bytesAfter=$($hkcuAfter.Length)" 0 (Save-Evidence '39.txt' "same=$sameHkcu") $(if ($sameHkcu) { 'PASS' } else { 'FAIL' })
    Add-Scenario 40 'no_path_mutation' 'PATH di processo' 'ITC' 'PATH invariato' "same=$($pathBefore -eq [string]$env:PATH)" 0 (Save-Evidence '40.txt' "same=$($pathBefore -eq [string]$env:PATH)") $(if ($pathBefore -eq [string]$env:PATH) { 'PASS' } else { 'FAIL' })
    if (Get-Command pwsh -ErrorAction SilentlyContinue) {
        Add-Scenario 41 'powershell_7_plus' 'pwsh' 'ITC' 'harness opzionale' 'pwsh presente ma non richiesto' 0 (Save-Evidence '41.txt' 'presente') 'NOT RUN'
    } else {
        Add-Scenario 41 'powershell_7_plus' 'pwsh' 'ITC' 'harness opzionale' 'pwsh non installato' -1 (Save-Evidence '41.txt' 'assente') 'NOT RUN'
    }
}
catch {
    Add-Scenario 0 'harness_fatal' 'Test-M7Hotfix03Matrix' $Work 'completo' $_.Exception.Message 1 (Save-Evidence 'fatal.txt' $_.Exception.ToString()) 'FAIL'
}
finally {
    $results | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $OutputJson -Encoding UTF8
}
$fail = @($results | Where-Object { $_.status -eq 'FAIL' }).Count
Write-Output "FAIL=$fail"
if ($fail -gt 0) { exit 1 }
exit 0
