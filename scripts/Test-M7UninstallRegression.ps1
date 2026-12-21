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
if (-not $OutputJson) { $OutputJson = Join-Path (Split-Path $PayloadRoot -Parent) 'test-results-uninstall-regression.json' }
if (-not $EvidenceRoot) { $EvidenceRoot = Join-Path (Split-Path $PayloadRoot -Parent) 'evidence-uninstall-regression' }
New-Item -ItemType Directory -Path $EvidenceRoot -Force | Out-Null
$Work = Join-Path (Split-Path $PayloadRoot -Parent) 'regression-work'
if (Test-Path -LiteralPath $Work) { Remove-Item -LiteralPath $Work -Recurse -Force }
New-Item -ItemType Directory -Path $Work -Force | Out-Null
$Flix = Join-Path $PayloadRoot 'Flix.exe'
$results = New-Object System.Collections.Generic.List[object]
$scriptsAtStart = @(Get-ChildItem -Path $env:TEMP -Filter 'flix-del-*.cmd' -ErrorAction SilentlyContinue | ForEach-Object { $_.FullName })

function Save-Evidence {
    param([string]$Name, [string]$Text)
    $path = Join-Path $EvidenceRoot $Name
    Set-Content -LiteralPath $path -Value $Text -Encoding UTF8
    return $path
}

function Add-Result {
    param(
        [string]$Id, [string]$Command, [string]$Initial, [string]$Expected,
        [string]$Actual, [int]$ExitCode, [string]$Evidence, [string]$Status
    )
    $script:results.Add([pscustomobject]@{
            id = $Id; command = $Command; initial = $Initial; expected = $Expected
            actual = $Actual; exitCode = $ExitCode; evidence = $Evidence; status = $Status
        })
}

function Install-Lab {
    param([string]$Lab, [string]$Source = $PayloadRoot)
    Invoke-FlixExe -Exe $Flix -Arguments @('--setup-install', '--source-payload', $Source, '--lab-root', $Lab, '--skip-registry', '--no-menus')
}

function Uninstall-Lab {
    param([string]$Lab, [string]$Source = $PayloadRoot, [string[]]$Extra = @())
    $args = @('--setup-uninstall', '--source-payload', $Source, '--lab-root', $Lab, '--skip-registry') + $Extra
    Invoke-FlixExe -Exe $Flix -Arguments $args
}

try {
    $lab1 = Join-Path $Work 't01'
    New-Item -ItemType Directory -Path $lab1 -Force | Out-Null
    $inst = Install-Lab -Lab $lab1
    $payload = Get-FlixPayloadDir $lab1
    $dll = Join-Path $payload 'Flix.dll'
    $marker = Join-Path $payload '.flix-install.json'
    $manifest = Join-Path $payload 'flix-payload-manifest.json'
    $same = Uninstall-Lab -Lab $lab1 -Source $payload
    $ext = Uninstall-Lab -Lab $lab1 -Source $PayloadRoot
    $ok = $inst.Exit -eq 0 -and $same.Exit -ne 0 -and $same.Text -match 'DIAGNOSTIC=CoreInsideTree' -and $ext.Exit -eq 0 -and -not (Test-Path -LiteralPath $marker) -and -not (Test-Path -LiteralPath $dll)
    $ev = Save-Evidence 'T01.txt' "install=$($inst.Exit)`ncoincide=$($same.Exit) $($same.Text)`nexternal=$($ext.Exit) $($ext.Text)"
    Add-Result 'T01' "$Flix --setup-uninstall --source-payload <payload esterno> --lab-root $lab1 --skip-registry" 'Installazione da payload esterno completata' 'Rifiuto se SourcePayload coincide; disinstallazione sincrona da payload esterno' "coincide=$($same.Exit); external=$($ext.Exit); marker=$(Test-Path -LiteralPath $marker); dll=$(Test-Path -LiteralPath $dll)" $ext.Exit $ev $(if ($ok) { 'PASS' } else { 'FAIL' })

    $lab2 = Join-Path $Work 't02'
    New-Item -ItemType Directory -Path $lab2 -Force | Out-Null
    Install-Lab -Lab $lab2 | Out-Null
    $dll2 = Join-Path (Get-FlixPayloadDir $lab2) 'Flix.dll'
    $marker2 = Join-Path (Get-FlixPayloadDir $lab2) '.flix-install.json'
    $manifest2 = Join-Path (Get-FlixPayloadDir $lab2) 'flix-payload-manifest.json'
    $handle = [IO.File]::Open($dll2, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::None)
    try {
        $locked = Uninstall-Lab -Lab $lab2
    } finally { }
    $preserved = (Test-Path -LiteralPath $dll2) -and (Test-Path -LiteralPath $manifest2) -and (Test-Path -LiteralPath $marker2)
    $noSuccess = $locked.Exit -ne 0 -and $locked.Text -match 'DIAGNOSTIC=FileLocked' -and $locked.Text -match 'File in uso'
    $ev = Save-Evidence 'T02-T04.txt' $locked.Text
    Add-Result 'T02' "$Flix --setup-uninstall con handle aperto su Flix.dll" 'Flix.dll aperto in lettura esclusiva' 'Blocco identificato, nessun successo' $locked.Text $locked.Exit $ev $(if ($noSuccess) { 'PASS' } else { 'FAIL' })
    Add-Result 'T03' 'stesso comando di T02' 'Handle ancora aperto' 'ExitCode non zero e DIAGNOSTIC=FileLocked' "exit=$($locked.Exit)" $locked.Exit $ev $(if ($noSuccess) { 'PASS' } else { 'FAIL' })
    Add-Result 'T04' 'stato filesystem dopo T02' 'Manifesto, marker e DLL presenti' 'Ownership residua e manifesto conservati' "dll=$preserved marker=$(Test-Path -LiteralPath $marker2) manifest=$(Test-Path -LiteralPath $manifest2)" $locked.Exit $ev $(if ($preserved) { 'PASS' } else { 'FAIL' })
    $handle.Dispose()
    $retry = Uninstall-Lab -Lab $lab2
    $gone = $retry.Exit -eq 0 -and -not (Test-Path -LiteralPath $dll2) -and -not (Test-Path -LiteralPath $marker2)
    $ev = Save-Evidence 'T05.txt' $retry.Text
    Add-Result 'T05' "$Flix --setup-uninstall dopo Dispose dell'handle" 'Handle rilasciato, installazione ancora presente' 'Disinstallazione ripetuta con successo' "exit=$($retry.Exit) dll=$(Test-Path -LiteralPath $dll2)" $retry.Exit $ev $(if ($gone) { 'PASS' } else { 'FAIL' })

    $lab6 = Join-Path $Work 't06'
    New-Item -ItemType Directory -Path $lab6 -Force | Out-Null
    Install-Lab -Lab $lab6 | Out-Null
    $u6 = Uninstall-Lab -Lab $lab6
    $i6 = Install-Lab -Lab $lab6
    $dll6 = Join-Path (Get-FlixPayloadDir $lab6) 'Flix.dll'
    $immediateOk = $u6.Exit -eq 0 -and $i6.Exit -eq 0 -and (Test-Path -LiteralPath $dll6)
    $ev = Save-Evidence 'T06.txt' "uninstall=$($u6.Exit)`nreinstall=$($i6.Exit)`n$($i6.Text)"
    Add-Result 'T06' 'Uninstall immediato seguito da Install sullo stesso lab' 'Installazione completa' 'Reinstallazione immediata exit 0' "uninstall=$($u6.Exit) reinstall=$($i6.Exit)" $i6.Exit $ev $(if ($immediateOk) { 'PASS' } else { 'FAIL' })
    Start-Sleep -Seconds 6
    $bad = @()
    $man = Get-Content -LiteralPath (Join-Path (Get-FlixPayloadDir $lab6) 'flix-payload-manifest.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    foreach ($entry in @($man.files)) {
        if (-not $entry.owned) { continue }
        $rel = [string]$entry.relativePath
        $src = Join-Path $PayloadRoot ($rel -replace '/', '\')
        $dst = Join-Path (Get-FlixPayloadDir $lab6) ($rel -replace '/', '\')
        if (-not (Test-Path -LiteralPath $src) -or -not (Test-Path -LiteralPath $dst)) { $bad += "missing $rel"; continue }
        $hs = (Get-FileHash -LiteralPath $src -Algorithm SHA256).Hash
        $hd = (Get-FileHash -LiteralPath $dst -Algorithm SHA256).Hash
        if ($hs -ne $hd) { $bad += $rel }
    }
    $intact = $bad.Count -eq 0 -and $immediateOk
    $ev = Save-Evidence 'T07.txt' ("attesa=6s`nmismatch=" + ($bad -join ', '))
    Add-Result 'T07' 'Confronto hash dopo attesa di 6 secondi (superiore al vecchio ping -n 3)' 'Installazione di T06' 'Nessun file owned alterato. Race non osservata.' $(if ($bad.Count -eq 0) { 'hash coincidenti' } else { ($bad -join ', ') }) 0 $ev $(if ($intact) { 'PASS' } else { 'FAIL' })

    $lab8 = Join-Path $Work 't08'
    $cycleOk = $true
    $cycleText = ''
    for ($n = 1; $n -le 3; $n++) {
        $a = Install-Lab -Lab $lab8
        $b = Uninstall-Lab -Lab $lab8
        $cycleText += "cycle $n install=$($a.Exit) uninstall=$($b.Exit)`n  installText=$($a.Text)`n  uninstallText=$($b.Text)`n"
        if ($a.Exit -ne 0 -or $b.Exit -ne 0) { $cycleOk = $false }
    }
    $final = Install-Lab -Lab $lab8
    $cycleOk = $cycleOk -and $final.Exit -eq 0 -and (Test-Path -LiteralPath (Join-Path (Get-FlixPayloadDir $lab8) 'Flix.dll'))
    $ev = Save-Evidence 'T08.txt' ($cycleText + "final=$($final.Exit)")
    Add-Result 'T08' 'Tre cicli uninstall/reinstall poi un install finale' 'Lab vuoto' 'Ogni ciclo exit 0 e DLL finale presente' $cycleText.Trim() $final.Exit $ev $(if ($cycleOk) { 'PASS' } else { 'FAIL' })

    $lab9 = Join-Path $Work 't09'
    New-Item -ItemType Directory -Path $lab9 -Force | Out-Null
    Install-Lab -Lab $lab9 | Out-Null
    $root9 = Get-FlixPayloadDir $lab9
    $mutexName = Get-SetupMutexName $root9
    $mutex = New-Object System.Threading.Mutex($false, $mutexName)
    [void]$mutex.WaitOne()
    try { $busy = Uninstall-Lab -Lab $lab9 } finally { $mutex.ReleaseMutex(); $mutex.Dispose() }
    $still = Test-Path -LiteralPath (Join-Path $root9 'Flix.dll')
    $busyOk = $busy.Exit -ne 0 -and $busy.Text -match 'DIAGNOSTIC=SetupBusy' -and $still
    $ev = Save-Evidence 'T09.txt' "mutex=$mutexName`n$($busy.Text)"
    Add-Result 'T09' "Mutex $mutexName tenuto, poi --setup-uninstall" 'Installazione presente e mutex setup acquisito dal test' 'Rifiuto SetupBusy, DLL non cancellata' "exit=$($busy.Exit) dll=$still" $busy.Exit $ev $(if ($busyOk) { 'PASS' } else { 'FAIL' })

    $lab10 = Join-Path $Work 't10'
    $engine = New-Object System.Threading.Mutex($false, 'Local\Flix.Engine.Acquire')
    [void]$engine.WaitOne()
    try { $eng = Install-Lab -Lab $lab10 } finally { $engine.ReleaseMutex(); $engine.Dispose() }
    $marker10 = Join-Path (Get-FlixPayloadDir $lab10) '.flix-install.json'
    $engOk = $eng.Exit -ne 0 -and $eng.Text -match 'DIAGNOSTIC=SetupBusy' -and -not (Test-Path -LiteralPath $marker10)
    $ev = Save-Evidence 'T10.txt' $eng.Text
    Add-Result 'T10' 'Mutex Local\Flix.Engine.Acquire tenuto durante --setup-install' 'Nessuna installazione nel lab' 'Installazione non avviata, marker assente' "exit=$($eng.Exit) marker=$(Test-Path -LiteralPath $marker10)" $eng.Exit $ev $(if ($engOk) { 'PASS' } else { 'FAIL' })

    $lab11a = Join-Path $Work 't11-missing'
    New-Item -ItemType Directory -Path $lab11a -Force | Out-Null
    Install-Lab -Lab $lab11a | Out-Null
    $root11 = Get-FlixPayloadDir $lab11a
    Remove-Item -LiteralPath (Join-Path $root11 'flix-payload-manifest.json') -Force
    $miss = Uninstall-Lab -Lab $lab11a
    $missOk = $miss.Exit -ne 0 -and $miss.Text -match 'DIAGNOSTIC=ManifestMissing' -and (Test-Path -LiteralPath (Join-Path $root11 'Flix.dll'))
    $lab11b = Join-Path $Work 't11-corrupt'
    New-Item -ItemType Directory -Path $lab11b -Force | Out-Null
    Install-Lab -Lab $lab11b | Out-Null
    $root11b = Get-FlixPayloadDir $lab11b
    Set-Content -LiteralPath (Join-Path $root11b 'flix-payload-manifest.json') -Value '{' -Encoding UTF8
    $corrupt = Uninstall-Lab -Lab $lab11b
    $corruptOk = $corrupt.Exit -ne 0 -and $corrupt.Text -match 'DIAGNOSTIC=ManifestCorrupt' -and (Test-Path -LiteralPath (Join-Path $root11b 'Flix.dll'))
    $ev = Save-Evidence 'T11.txt' "missing=$($miss.Exit) $($miss.Text)`ncorrupt=$($corrupt.Exit) $($corrupt.Text)"
    Add-Result 'T11' '--setup-uninstall su manifesto assente e su manifesto corrotto' 'Installazione con DLL presente' 'Rifiuto fail-closed, DLL conservata' "missing=$($miss.Exit) corrupt=$($corrupt.Exit)" $corrupt.Exit $ev $(if ($missOk -and $corruptOk) { 'PASS' } else { 'FAIL' })

    $lab12 = Join-Path $Work 't12'
    New-Item -ItemType Directory -Path $lab12 -Force | Out-Null
    Install-Lab -Lab $lab12 | Out-Null
    $sentinel = Join-Path $lab12 'SENTINEL.txt'
    $outside = Join-Path $Work 'SENTINEL-OUTSIDE.txt'
    'keep-inside' | Set-Content -LiteralPath $sentinel -Encoding UTF8
    'keep-outside' | Set-Content -LiteralPath $outside -Encoding UTF8
    $manPath = Join-Path (Get-FlixPayloadDir $lab12) 'flix-payload-manifest.json'
    $doc = Get-Content -LiteralPath $manPath -Raw -Encoding UTF8 | ConvertFrom-Json
    $doc.files += [pscustomobject]@{ RelativePath = '../../SENTINEL.txt'; Sha256 = 'AA'; Owned = $true }
    $doc.files += [pscustomobject]@{ RelativePath = $outside; Sha256 = 'BB'; Owned = $true }
    $doc | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $manPath -Encoding UTF8
    $trav = Uninstall-Lab -Lab $lab12
    $travOk = $trav.Exit -ne 0 -and $trav.Text -match 'DIAGNOSTIC=PathOutsideRoot' -and (Get-Content -LiteralPath $sentinel -Raw) -eq "keep-inside`r`n" -or (Get-Content -LiteralPath $sentinel -Raw).Trim() -eq 'keep-inside'
    $outsideOk = (Get-Content -LiteralPath $outside -Raw).Trim() -eq 'keep-outside'
    $dllKept = Test-Path -LiteralPath (Join-Path (Get-FlixPayloadDir $lab12) 'Flix.dll')
    $ev = Save-Evidence 'T12.txt' $trav.Text
    Add-Result 'T12' 'Manifesto con percorso relativo fuori root e percorso assoluto' 'Sentinelle create apposta' 'Sentinelle e DLL conservate, exit non zero' "exit=$($trav.Exit) inside=$((Get-Content -LiteralPath $sentinel -Raw).Trim()) outside=$((Get-Content -LiteralPath $outside -Raw).Trim()) dll=$dllKept" $trav.Exit $ev $(if ($trav.Exit -ne 0 -and $outsideOk -and $dllKept -and ((Get-Content -LiteralPath $sentinel -Raw).Trim() -eq 'keep-inside')) { 'PASS' } else { 'FAIL' })

    $t13 = 'PASS'
    $t13Actual = ''
    $t13Exit = 0
    try {
        $base13 = Join-Path $Work 't13'
        $targetPrograms = Join-Path $base13 'programs-target'
        $sentinelDir = Join-Path $base13 'sentinel-dir'
        New-Item -ItemType Directory -Path $targetPrograms, $sentinelDir -Force | Out-Null
        'ancestor' | Set-Content -LiteralPath (Join-Path $targetPrograms 'SENTINEL.txt') -Encoding ASCII
        'inside' | Set-Content -LiteralPath (Join-Path $sentinelDir 'KEEP.txt') -Encoding ASCII
        $labAncestor = Join-Path $base13 'lab-ancestor'
        New-Item -ItemType Directory -Path $labAncestor -Force | Out-Null
        New-DirectoryJunction -Link (Join-Path $labAncestor 'Programs') -Target $targetPrograms
        $anc = Install-Lab -Lab $labAncestor
        $srcReal = Join-Path $base13 'source-real'
        New-Item -ItemType Directory -Path $srcReal -Force | Out-Null
        Copy-Item -Path (Join-Path $PayloadRoot '*') -Destination $srcReal -Recurse -Force
        $srcLink = Join-Path $base13 'source-link'
        New-DirectoryJunction -Link $srcLink -Target $srcReal
        $labSrc = Join-Path $base13 'lab-source'
        $srcInst = Install-Lab -Lab $labSrc -Source $srcLink
        $labIn = Join-Path $base13 'lab-inside'
        Install-Lab -Lab $labIn | Out-Null
        $linkIn = Join-Path (Get-FlixPayloadDir $labIn) 'linked-dir'
        New-DirectoryJunction -Link $linkIn -Target $sentinelDir
        $unIn = Uninstall-Lab -Lab $labIn
        $keepInside = (Get-Content -LiteralPath (Join-Path $sentinelDir 'KEEP.txt') -Raw).Trim() -eq 'inside'
        $keepAncestor = (Get-Content -LiteralPath (Join-Path $targetPrograms 'SENTINEL.txt') -Raw).Trim() -eq 'ancestor'
        $t13Actual = "ancestorExit=$($anc.Exit) sourceExit=$($srcInst.Exit) insideExit=$($unIn.Exit) sentinelAncestor=$keepAncestor sentinelInside=$keepInside"
        $t13Exit = $anc.Exit
        if ($anc.Exit -eq 0 -or $anc.Text -notmatch 'Reparse' -or $srcInst.Exit -eq 0 -or $srcInst.Text -notmatch 'Reparse' -or -not $keepAncestor -or -not $keepInside) { $t13 = 'FAIL' }
        Remove-DirectoryJunction (Join-Path $labAncestor 'Programs')
        Remove-DirectoryJunction $srcLink
        Remove-DirectoryJunction $linkIn
    } catch {
        $t13 = 'NOT RUN'
        $t13Actual = $_.Exception.Message
        $t13Exit = -1
    }
    $ev = Save-Evidence 'T13.txt' $t13Actual
    Add-Result 'T13' 'mklink /J su antenato, sorgente e directory interna, con sentinelle' 'Sentinelle fuori dagli alberi da cancellare' 'Rifiuto dei reparse point e sentinelle intatte' $t13Actual $t13Exit $ev $t13

    $lab14 = Join-Path $Work 't14'
    New-Item -ItemType Directory -Path $lab14 -Force | Out-Null
    Install-Lab -Lab $lab14 | Out-Null
    $foreign = Join-Path (Get-FlixPayloadDir $lab14) 'custom-extra.txt'
    'estraneo' | Set-Content -LiteralPath $foreign -Encoding ASCII
    $u14 = Uninstall-Lab -Lab $lab14
    $f14 = $u14.Exit -eq 0 -and (Test-Path -LiteralPath $foreign) -and -not (Test-Path -LiteralPath (Join-Path (Get-FlixPayloadDir $lab14) 'Flix.dll'))
    $ev = Save-Evidence 'T14.txt' "exit=$($u14.Exit) foreign=$(Test-Path -LiteralPath $foreign)"
    Add-Result 'T14' '--setup-uninstall con custom-extra.txt non owned' 'File estraneo nella destinazione' 'File estraneo conservato, payload owned rimosso' "exit=$($u14.Exit)" $u14.Exit $ev $(if ($f14) { 'PASS' } else { 'FAIL' })

    $lab15 = Join-Path $Work 't15'
    New-Item -ItemType Directory -Path $lab15 -Force | Out-Null
    Install-Lab -Lab $lab15 | Out-Null
    $cfg = Join-Path (Get-FlixPayloadDir $lab15) 'Flix.runtimeconfig.json'
    Add-Content -LiteralPath $cfg -Value ' ' -Encoding UTF8 -NoNewline
    $before = Get-Content -LiteralPath $cfg -Raw
    $u15 = Uninstall-Lab -Lab $lab15
    $f15 = $u15.Exit -ne 0 -and $u15.Text -match 'DIAGNOSTIC=OwnershipConflict' -and (Get-Content -LiteralPath $cfg -Raw) -eq $before -and (Test-Path -LiteralPath (Join-Path (Get-FlixPayloadDir $lab15) 'Flix.dll'))
    $ev = Save-Evidence 'T15.txt' $u15.Text
    Add-Result 'T15' '--setup-uninstall dopo modifica di Flix.runtimeconfig.json' 'Hash owned non più coincidente' 'File modificato preservato, nessun successo' "exit=$($u15.Exit)" $u15.Exit $ev $(if ($f15) { 'PASS' } else { 'FAIL' })

    $lab16 = Join-Path $Work 't16'
    New-Item -ItemType Directory -Path $lab16 -Force | Out-Null
    Install-Lab -Lab $lab16 | Out-Null
    $empty = Join-Path (Get-FlixPayloadDir $lab16) 'empty-foreign'
    New-Item -ItemType Directory -Path $empty -Force | Out-Null
    $u16 = Uninstall-Lab -Lab $lab16
    $f16 = $u16.Exit -eq 0 -and (Test-Path -LiteralPath $empty) -and -not (Test-Path -LiteralPath (Join-Path (Get-FlixPayloadDir $lab16) 'Flix.dll'))
    $ev = Save-Evidence 'T16.txt' "exit=$($u16.Exit) empty=$(Test-Path -LiteralPath $empty)"
    Add-Result 'T16' '--setup-uninstall con directory estranea vuota' 'empty-foreign creata nel payload' 'Directory estranea vuota conservata' "exit=$($u16.Exit)" $u16.Exit $ev $(if ($f16) { 'PASS' } else { 'FAIL' })

    $lab17 = Join-Path $Work 'è 100% (lab)'
    New-Item -ItemType Directory -Path $lab17 -Force | Out-Null
    $i17 = Install-Lab -Lab $lab17
    $u17 = Uninstall-Lab -Lab $lab17
    $marker17 = Join-Path (Get-FlixPayloadDir $lab17) '.flix-install.json'
    $f17 = $i17.Exit -eq 0 -and $u17.Exit -eq 0 -and -not (Test-Path -LiteralPath $marker17)
    $ev = Save-Evidence 'T17.txt' "install=$($i17.Exit)`nuninstall=$($u17.Exit)`npath=$lab17"
    Add-Result 'T17' "--setup-install/--setup-uninstall --lab-root `"$lab17`"" 'Percorso con Unicode, spazi, percentuale e parentesi' 'Installazione e disinstallazione exit 0' "install=$($i17.Exit) uninstall=$($u17.Exit)" $u17.Exit $ev $(if ($f17) { 'PASS' } else { 'FAIL' })

    $scriptsNow = @(Get-ChildItem -Path $env:TEMP -Filter 'flix-del-*.cmd' -ErrorAction SilentlyContinue | ForEach-Object { $_.FullName })
    $newScripts = @($scriptsNow | Where-Object { $scriptsAtStart -notcontains $_ })
    $cmdLeft = @(Get-CimInstance Win32_Process -Filter "Name = 'cmd.exe'" -ErrorAction SilentlyContinue | Where-Object { $_.CommandLine -like '*flix-del-*' })
    $f18 = $newScripts.Count -eq 0 -and $cmdLeft.Count -eq 0
    $ev = Save-Evidence 'T18.txt' "newScripts=$($newScripts.Count)`ncmd=$($cmdLeft.Count)"
    Add-Result 'T18' 'Confronto di %TEMP%\flix-del-*.cmd e dei processi cmd.exe residui' "Script iniziali: $($scriptsAtStart.Count)" 'Nessuno script nuovo e nessun cmd di cancellazione' "nuovi=$($newScripts.Count) cmd=$($cmdLeft.Count)" 0 $ev $(if ($f18) { 'PASS' } else { 'FAIL' })

    $diagOk = ($results | Where-Object { $_.id -in @('T02', 'T05', 'T11', 'T15') -and $_.status -eq 'PASS' }).Count -eq 4
    $ev = Save-Evidence 'T19.txt' (($results | Where-Object { $_.id -in @('T02', 'T03', 'T05', 'T11', 'T15') } | ForEach-Object { "$($_.id) exit=$($_.exitCode) $($_.status)" }) -join "`n")
    Add-Result 'T19' 'ExitCode e DIAGNOSTIC dei casi di blocco, manifesto e conflitto' 'T02 T03 T05 T11 T15 già eseguiti' 'Exit non zero sui fallimenti e 0 sul ritento' 'vedi evidenza' $(if ($diagOk) { 0 } else { 1 }) $ev $(if ($diagOk) { 'PASS' } else { 'FAIL' })

    $dotnet = Join-Path $env:ProgramFiles 'dotnet\dotnet.exe'
    $lab20 = Join-Path $Work 't20'
    New-Item -ItemType Directory -Path $lab20 -Force | Out-Null
    Install-Lab -Lab $lab20 | Out-Null
    Uninstall-Lab -Lab $lab20 | Out-Null
    $re = Install-Lab -Lab $lab20
    $srcDll = Join-Path $PayloadRoot 'Flix.dll'
    $srcExe = Join-Path $PayloadRoot 'Flix.exe'
    $instExe = Join-Path (Get-FlixPayloadDir $lab20) 'Flix.exe'
    $selfContained = Test-FlixSelfContainedPayload -PayloadRoot $PayloadRoot
    if ($selfContained) {
        $fromSource = Invoke-FlixExe -Exe $srcExe -Arguments @('--setup-status', '--lab-root', $lab20)
        $sourceCommand = 'Flix.exe (self-contained source)'
    } else {
        $fromSource = Invoke-FlixExe -Exe $dotnet -Arguments @($srcDll, '--setup-status', '--lab-root', $lab20)
        $sourceCommand = 'dotnet Flix.dll'
    }
    $fromInstalled = Invoke-FlixExe -Exe $instExe -Arguments @('--setup-status', '--lab-root', $lab20)
    $hostBad = ($fromSource.Text + $fromInstalled.Text) -match 'hostpolicy'
    $pair = (Test-Path -LiteralPath (Join-Path (Get-FlixPayloadDir $lab20) 'Flix.dll')) -and (Test-Path -LiteralPath (Join-Path (Get-FlixPayloadDir $lab20) 'Flix.runtimeconfig.json'))
    $statusOk = $fromSource.Exit -eq 0 -and $fromInstalled.Exit -eq 0 -and ($fromSource.Text -match 'Stato: installato') -and ($fromInstalled.Text -match 'Stato: installato')
    $f20 = $re.Exit -eq 0 -and $statusOk -and -not $hostBad -and $pair
    $ev = Save-Evidence 'T20.txt' "mode=$(if ($selfContained) { 'self-contained' } else { 'fdd' })`nsource=$($fromSource.Exit) $($fromSource.Text)`ninstalled=$($fromInstalled.Exit) $($fromInstalled.Text)"
    Add-Result 'T20' "$sourceCommand --setup-status e Flix.exe installato --setup-status" 'Uninstall e reinstall dal payload esterno' 'Nessun hostpolicy, coppia dll+runtimeconfig presente, stato installato' "source=$($fromSource.Exit) installed=$($fromInstalled.Exit) hostpolicy=$hostBad sc=$selfContained" $fromInstalled.Exit $ev $(if ($f20) { 'PASS' } else { 'FAIL' })

    $lab21 = Join-Path $Work 't21'
    New-Item -ItemType Directory -Path $lab21 -Force | Out-Null
    Install-Lab -Lab $lab21 | Out-Null
    $prefs = Join-Path $lab21 'Flix\preferences.json'
    $logs = Join-Path $lab21 'Flix\logs'
    New-Item -ItemType Directory -Path $logs -Force | Out-Null
    'log' | Set-Content -LiteralPath (Join-Path $logs 'events.jsonl') -Encoding ASCII
    'custom' | Set-Content -LiteralPath (Join-Path $logs 'custom.log') -Encoding ASCII
    $tool = Join-Path (Get-FlixPayloadDir $lab21) 'tools\foreign-engine.bin'
    New-Item -ItemType Directory -Path (Split-Path $tool -Parent) -Force | Out-Null
    'engine' | Set-Content -LiteralPath $tool -Encoding ASCII
    $u21 = Uninstall-Lab -Lab $lab21
    $keepDefault = $u21.Exit -eq 0 -and (Test-Path -LiteralPath $prefs) -and (Test-Path -LiteralPath (Join-Path $logs 'events.jsonl')) -and (Test-Path -LiteralPath (Join-Path $logs 'custom.log')) -and (Test-Path -LiteralPath $tool) -and -not (Test-Path -LiteralPath (Join-Path (Get-FlixPayloadDir $lab21) 'Flix.dll'))
    $lab21b = Join-Path $Work 't21b'
    New-Item -ItemType Directory -Path $lab21b -Force | Out-Null
    Install-Lab -Lab $lab21b | Out-Null
    $logsB = Join-Path $lab21b 'Flix\logs'
    New-Item -ItemType Directory -Path $logsB -Force | Out-Null
    'log' | Set-Content -LiteralPath (Join-Path $logsB 'events.jsonl') -Encoding ASCII
    'custom' | Set-Content -LiteralPath (Join-Path $logsB 'custom.log') -Encoding ASCII
    $toolB = Join-Path (Get-FlixPayloadDir $lab21b) 'tools\foreign-engine.bin'
    New-Item -ItemType Directory -Path (Split-Path $toolB -Parent) -Force | Out-Null
    'engine' | Set-Content -LiteralPath $toolB -Encoding ASCII
    $u21b = Uninstall-Lab -Lab $lab21b -Extra @('--remove-logs')
    $selective = $u21b.Exit -eq 0 -and -not (Test-Path -LiteralPath (Join-Path $logsB 'events.jsonl')) -and (Test-Path -LiteralPath (Join-Path $logsB 'custom.log')) -and (Test-Path -LiteralPath (Join-Path $lab21b 'Flix\preferences.json')) -and (Test-Path -LiteralPath $toolB)
    $ev = Save-Evidence 'T21.txt' "default=$($u21.Exit) removeLogs=$($u21b.Exit) selective=$selective"
    Add-Result 'T21' '--setup-uninstall predefinito e --remove-logs' 'Preferenze, log owned, log estraneo e motore esterno' 'Preferenze e file estranei conservati; events.jsonl rimosso solo con --remove-logs' "defaultKeep=$keepDefault selective=$selective" $u21b.Exit $ev $(if ($keepDefault -and $selective) { 'PASS' } else { 'FAIL' })

    $hostFake = Join-Path $Work 'runtime privato\dotnet.exe'
    New-Item -ItemType Directory -Path (Split-Path $hostFake -Parent) -Force | Out-Null
    [IO.File]::WriteAllBytes($hostFake, [byte[]](0x4D, 0x5A))
    $lab22 = Join-Path $Work 't22'
    New-Item -ItemType Directory -Path (Join-Path $lab22 'Programs\Flix') -Force | Out-Null
    'exe' | Set-Content -LiteralPath (Join-Path $lab22 'Programs\Flix\Flix.exe') -Encoding ASCII
    $desc = Invoke-FlixExe -Exe $Flix -Arguments @('--describe-explorer-command', '--lab-root', $lab22, '--format', 'PNG', '--private-runtime-host', $hostFake)
    $cmd = ($desc.Out -split "`n" | Select-Object -First 1).Trim()
    $f22 = $desc.Exit -eq 0 -and $desc.Text -match 'STORE=simulated' -and $cmd.Contains($hostFake) -and $cmd.Contains('Flix.dll') -and $cmd.Contains('--convert-menu PNG') -and $cmd.Contains('%1') -and $cmd.StartsWith('"')
    $ev = Save-Evidence 'T22.txt' $desc.Text
    Add-Result 'T22' "$Flix --describe-explorer-command --private-runtime-host <store simulato>" 'Host privato fittizio, nessuno scritto su HKCU' 'Comando quotato con host, dll, formato e %1' $cmd $desc.Exit $ev $(if ($f22) { 'PASS' } else { 'FAIL' })

    $setupScript = Join-Path $PayloadRoot 'scripts\Setup.ps1'
    $launchScript = Join-Path $PayloadRoot 'scripts\Launch-Flix.ps1'
    if ((Test-Path -LiteralPath $setupScript) -and (Test-Path -LiteralPath $launchScript)) {
        $lab23 = Join-Path $Work 't23'
        Install-Lab -Lab $lab23 | Out-Null
        $st = Start-Process -FilePath 'powershell.exe' -ArgumentList @('-NoProfile', '-File', $setupScript, '-LabRoot', $lab23, '-SourcePayload', $PayloadRoot, '-SkipRegistry', '-NonInteractive', '-SimulateRuntimeAcquisition', '-Action', 'Status') -Wait -PassThru -WindowStyle Hidden
        $ln = Start-Process -FilePath 'powershell.exe' -ArgumentList @('-NoProfile', '-File', $launchScript, '-LabRoot', $lab23, '-SimulateRuntimeAcquisition', '--setup-status') -Wait -PassThru -WindowStyle Hidden
        $f23 = $st.ExitCode -eq 0 -and $ln.ExitCode -eq 0
        $ev = Save-Evidence 'T23.txt' "setup=$($st.ExitCode) launch=$($ln.ExitCode)"
        Add-Result 'T23' "powershell -File build\scripts\Setup.ps1 -Action Status; Launch-Flix.ps1 --setup-status" 'Pacchetto standalone con FLIX installato nel lab' 'Entrambi gli entrypoint exit 0' "setup=$($st.ExitCode) launch=$($ln.ExitCode)" $ln.ExitCode $ev $(if ($f23) { 'PASS' } else { 'FAIL' })
    } else {
        Add-Result 'T23' 'Setup.ps1 e Launch-Flix.ps1 nel payload' 'Script assenti nel payload indicato' 'Entrypoint standalone' 'script non presenti' -1 '' 'NOT RUN'
    }
}
catch {
    Add-Result 'FATAL' 'Test-M7UninstallRegression.ps1' 'esecuzione completa' 'nessuna eccezione non gestita' $_.Exception.Message 1 '' 'FAIL'
}
finally {
    $results | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $OutputJson -Encoding UTF8
}

$fail = @($results | Where-Object { $_.status -eq 'FAIL' }).Count
$notRun = @($results | Where-Object { $_.status -eq 'NOT RUN' }).Count
Write-Output "FAIL=$fail NOT_RUN=$notRun PASS=$((@($results | Where-Object { $_.status -eq 'PASS' })).Count)"
if ($fail -gt 0 -or $notRun -gt 0) { exit 1 }
exit 0
