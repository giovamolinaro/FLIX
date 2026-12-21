#requires -Version 5.1
param(
    [Parameter(Mandatory = $true)][string]$FlixExe,
    [Parameter(Mandatory = $true)][string]$EvidenceDir
)
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Path $EvidenceDir -Force | Out-Null
$canonical = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{B8E5D0D2-9E4C-4B2A-8F6A-2C8E9F0A1B2C}_is1'
$exeHash = (Get-FileHash -LiteralPath $FlixExe -Algorithm SHA256).Hash
$dll = Join-Path (Split-Path -Parent $FlixExe) 'Flix.dll'
$dllHash = (Get-FileHash -LiteralPath $dll -Algorithm SHA256).Hash
$results = New-Object System.Collections.Generic.List[object]
function Add-Result($Id, $Ok, $Detail, $Extra) {
    $row = [ordered]@{ id = $Id; pass = [bool]$Ok; detail = $Detail; exe = $script:exeHash; dll = $script:dllHash }
    if ($Extra) { foreach ($p in $Extra.PSObject.Properties) { $row[$p.Name] = $p.Value } }
    $script:results.Add([pscustomobject]$row)
}
function New-Lab {
    $work = Join-Path $env:TEMP ('flix-cfg-' + [guid]::NewGuid().ToString('N'))
    $payload = Join-Path $work 'payload'
    $data = Join-Path $work 'data'
    New-Item -ItemType Directory -Path $payload -Force | Out-Null
    Set-Content -LiteralPath (Join-Path $payload 'foreign.bin') -Value 'keep' -Encoding ASCII
    return [pscustomobject]@{ Work = $work; Payload = $payload; Data = $data; Foreign = (Get-FileHash -LiteralPath (Join-Path $payload 'foreign.bin') -Algorithm SHA256).Hash }
}
function Open-Txn($Lab, [string]$Kind) {
    if ($Kind -eq 'update') {
        Set-Content -LiteralPath (Join-Path $Lab.Payload '.flix-install.json') -Value '{"ContextMenusEnabled":false}' -Encoding ASCII
        Set-Content -LiteralPath (Join-Path $Lab.Payload 'flix-payload-manifest.json') -Value '{"owned":true}' -Encoding ASCII
        Set-Content -LiteralPath (Join-Path $Lab.Payload 'owned.txt') -Value 'previous' -Encoding ASCII
    }
    $manifest = Join-Path $Lab.Work 'distribution-manifest.json'
    [IO.File]::WriteAllText($manifest, '{"Schema":"flix-installer-distribution/1","Files":["owned.txt"]}')
    $sha = (Get-FileHash -LiteralPath $manifest -Algorithm SHA256).Hash
    & (Join-Path $PSScriptRoot 'Open-FlixInstallerTransaction.ps1') -PayloadRoot $Lab.Payload -UserDataRoot $Lab.Data -DistributionManifest $manifest -ExpectedDistributionSha $sha -UninstallRegistryKey $script:canonical
    if ($LASTEXITCODE -ne 0) { throw "Open exit $LASTEXITCODE" }
}
function Invoke-Seal($Lab) {
    $proc = Start-Process -FilePath $FlixExe -ArgumentList @('--setup-installer-txn-seal','--payload-root',$Lab.Payload,'--userdata-root',$Lab.Data,'--uninstall-key',$script:canonical) -Wait -PassThru -WindowStyle Hidden
    if ($proc.ExitCode -ne 0) { throw "Seal exit $($proc.ExitCode)" }
}
function Invoke-Orchestrator($Lab, [string]$Key, [string]$Trace, [hashtable]$More) {
    $args = @{
        PayloadRoot = $Lab.Payload
        UserDataRoot = $Lab.Data
        UninstallRegistryKey = $Key
        HostExe = $FlixExe
        TracePath = $Trace
    }
    if ($More) { foreach ($k in $More.Keys) { $args[$k] = $More[$k] } }
    & (Join-Path $PSScriptRoot 'Invoke-FlixInstallerRollback.ps1') @args | Out-Null
    return [int]$LASTEXITCODE
}
function Read-State($Lab) {
    $path = Join-Path $Lab.Data 'installer-transaction\active-transaction.json'
    if (-not (Test-Path -LiteralPath $path)) { return $null }
    return Get-Content -LiteralPath $path -Raw -Encoding UTF8 | ConvertFrom-Json
}
function Read-Verdict($Lab) {
    $path = Join-Path $Lab.Data 'installer-transaction\rollback-verdict.txt'
    if (-not (Test-Path -LiteralPath $path)) { return '' }
    return (Get-Content -LiteralPath $path -TotalCount 1).Trim()
}
function Remove-Lab($Lab) { Remove-Item -LiteralPath $Lab.Work -Recurse -Force -ErrorAction SilentlyContinue }

$lab = New-Lab
try {
    Open-Txn $lab 'first'
    $baseline = Get-Content -LiteralPath (Join-Path $lab.Data 'installer-transaction\sparse-observation.json') -Raw | ConvertFrom-Json
    Set-Content -LiteralPath (Join-Path $lab.Payload 'owned.txt') -Value 'installed' -Encoding ASCII
    Invoke-Seal $lab
    $trace = Join-Path $EvidenceDir 't01-trace.txt'
    $code = Invoke-Orchestrator $lab $canonical $trace $null
    $state = Read-State $lab
    $verdict = Read-Verdict $lab
    $obs = Get-Content -LiteralPath (Join-Path $lab.Data 'installer-transaction\sparse-observation.json') -Raw | ConvertFrom-Json
    $attempt = Get-Content -LiteralPath (Join-Path $lab.Data 'installer-transaction\restore-attempt.json') -Raw | ConvertFrom-Json
    $foreign = (Get-FileHash -LiteralPath (Join-Path $lab.Payload 'foreign.bin') -Algorithm SHA256).Hash
    $backupGone = -not (Test-Path -LiteralPath $state.BackupRoot)
    Add-Result 'T01' ($baseline.Kind -eq 'baseline' -and $code -eq 0 -and $verdict -eq 'ROLLED_BACK' -and $obs.Kind -eq 'post-restore' -and $obs.RestoreAttemptId -eq $attempt.AttemptId -and -not (Test-Path (Join-Path $lab.Payload 'owned.txt')) -and $foreign -eq $lab.Foreign -and $backupGone -and $state.Phase -eq 'rolled-back') "rc=$code verdict=$verdict kind=$($obs.Kind)" ([pscustomobject]@{ exit = $code; verdict = $verdict; phase = $state.Phase; trace = ((Get-Content -LiteralPath $trace) -join '>') })
}
catch { Add-Result 'T01' $false $_.Exception.Message $null }
finally { Remove-Lab $lab }

$lab = New-Lab
try {
    Open-Txn $lab 'first'
    Set-Content -LiteralPath (Join-Path $lab.Payload 'owned.txt') -Value 'installed' -Encoding ASCII
    $code = Invoke-Orchestrator $lab $canonical (Join-Path $EvidenceDir 't03-trace.txt') $null
    $state = Read-State $lab
    $owned = Test-Path (Join-Path $lab.Payload 'owned.txt')
    $obs = Get-Content -LiteralPath (Join-Path $lab.Data 'installer-transaction\sparse-observation.json') -Raw | ConvertFrom-Json
    Add-Result 'T03' ($code -eq 1 -and (Read-Verdict $lab) -eq '' -and $owned -and $obs.Kind -eq 'post-restore' -and $state.Phase -eq 'rolling-back' -and (Test-Path -LiteralPath $state.BackupRoot)) "rc=$code phase=$state.Phase owned=$owned obs=$($obs.Kind)" $null
}
catch { Add-Result 'T03' $false $_.Exception.Message $null }
finally { Remove-Lab $lab }

$lab = New-Lab
try {
    Open-Txn $lab 'first'
    Set-Content -LiteralPath (Join-Path $lab.Payload 'owned.txt') -Value 'installed' -Encoding ASCII
    Invoke-Seal $lab
    $code = Invoke-Orchestrator $lab 'Software\Wrong' (Join-Path $EvidenceDir 't04-trace.txt') $null
    $owned = Test-Path (Join-Path $lab.Payload 'owned.txt')
    $attempt = Test-Path (Join-Path $lab.Data 'installer-transaction\restore-attempt.json')
    Add-Result 'T04' ($code -ne 0 -and (Read-Verdict $lab) -eq '' -and $owned -and -not $attempt) "rc=$code owned=$owned" $null
}
catch { Add-Result 'T04' $false $_.Exception.Message $null }
finally { Remove-Lab $lab }

$lab = New-Lab
try {
    Open-Txn $lab 'update'
    Set-Content -LiteralPath (Join-Path $lab.Payload 'owned.txt') -Value 'replacement' -Encoding ASCII
    Invoke-Seal $lab
    $stateBefore = Read-State $lab
    $code = Invoke-Orchestrator $lab $canonical (Join-Path $EvidenceDir 't05-trace.txt') $null
    $text = Get-Content -LiteralPath (Join-Path $lab.Payload 'owned.txt') -Raw
    Add-Result 'T05' ($stateBefore.Kind -eq 'update' -and $code -eq 0 -and (Read-Verdict $lab) -eq 'ROLLED_BACK' -and $text.Trim() -eq 'previous') "rc=$code kind=$($stateBefore.Kind) text=$($text.Trim())" $null
}
catch { Add-Result 'T05' $false $_.Exception.Message $null }
finally { Remove-Lab $lab }

$lab = New-Lab
try {
    Open-Txn $lab 'first'
    Set-Content -LiteralPath (Join-Path $lab.Payload 'owned.txt') -Value 'installed' -Encoding ASCII
    Invoke-Seal $lab
    $store = Join-Path $lab.Work 'bad-store.json'
    [IO.File]::WriteAllText($store, '{"packages":[{"Name":"Flix.ShellModern.Candidate.06C","PackageFamilyName":"WRONG","PackageFullName":"x"}]}')
    $code = Invoke-Orchestrator $lab $canonical (Join-Path $EvidenceDir 't09-trace.txt') @{ Simulate = $true; SimulatedStorePath = $store }
    $owned = Test-Path (Join-Path $lab.Payload 'owned.txt')
    $phase = (Read-State $lab).Phase
    Add-Result 'T09' ($code -eq 5 -and (Read-Verdict $lab) -eq '' -and $owned -and $phase -ne 'rolled-back') "rc=$code phase=$phase owned=$owned" $null
}
catch { Add-Result 'T09' $false $_.Exception.Message $null }
finally { Remove-Lab $lab }

$lab = New-Lab
try {
    Open-Txn $lab 'first'
    Set-Content -LiteralPath (Join-Path $lab.Payload 'owned.txt') -Value 'installed' -Encoding ASCII
    Invoke-Seal $lab
    $prep = Start-Process -FilePath $FlixExe -ArgumentList @('--setup-installer-txn-rollback-prepare','--payload-root',$lab.Payload,'--userdata-root',$lab.Data,'--uninstall-key',$canonical) -Wait -PassThru -WindowStyle Hidden
    $midVerdict = Read-Verdict $lab
    $code = Invoke-Orchestrator $lab $canonical (Join-Path $EvidenceDir 't11-trace.txt') $null
    Add-Result 'T11' ($prep.ExitCode -eq 0 -and $midVerdict -eq '' -and $code -eq 0 -and (Read-Verdict $lab) -eq 'ROLLED_BACK' -and -not (Test-Path (Join-Path $lab.Payload 'owned.txt'))) "prepare=$($prep.ExitCode) rc=$code" $null
}
catch { Add-Result 'T11' $false $_.Exception.Message $null }
finally { Remove-Lab $lab }

$lab = New-Lab
try {
    Open-Txn $lab 'first'
    Set-Content -LiteralPath (Join-Path $lab.Payload 'owned.txt') -Value 'installed' -Encoding ASCII
    Invoke-Seal $lab
    $statePath = Join-Path $lab.Data 'installer-transaction\active-transaction.json'
    $raw = [IO.File]::ReadAllText($statePath).Replace('"Phase": "sealed"', '"Phase": "committed"').Replace('"CommitDecision": ""', '"CommitDecision": "accepted"')
    [IO.File]::WriteAllText($statePath, $raw)
    $backup = (Read-State $lab).BackupRoot
    $code = Invoke-Orchestrator $lab $canonical (Join-Path $EvidenceDir 't12-trace.txt') $null
    $attempt = Test-Path (Join-Path $lab.Data 'installer-transaction\restore-attempt.json')
    Add-Result 'T12' ($code -eq 4 -and (Read-Verdict $lab) -eq '' -and (Get-Content (Join-Path $lab.Payload 'owned.txt') -Raw).Trim() -eq 'installed' -and -not $attempt -and (Test-Path -LiteralPath $backup)) "rc=$code attempt=$attempt" $null
}
catch { Add-Result 'T12' $false $_.Exception.Message $null }
finally { Remove-Lab $lab }

$lab = New-Lab
try {
    $build = Split-Path -Parent $FlixExe
    Copy-Item -Path (Join-Path $build '*') -Destination $lab.Payload -Recurse -Force
    Set-Content -LiteralPath (Join-Path $lab.Payload 'foreign.bin') -Value 'keep' -Encoding ASCII
    Open-Txn $lab 'first'
    Set-Content -LiteralPath (Join-Path $lab.Payload 'owned.txt') -Value 'installed' -Encoding ASCII
    Invoke-Seal $lab
    $hostDir = Join-Path $lab.Work 'host'
    & (Join-Path $PSScriptRoot 'Invoke-FlixInstallerRollback.ps1') -PayloadRoot $lab.Payload -UserDataRoot $lab.Data -UninstallRegistryKey $canonical -HostDestination $hostDir -TracePath (Join-Path $EvidenceDir 't14-trace.txt') | Out-Null
    $code = $LASTEXITCODE
    $hostExe = [IO.Path]::GetFullPath((Join-Path $hostDir 'Flix.exe'))
    $payloadFull = [IO.Path]::GetFullPath($lab.Payload)
    $outside = -not $hostExe.StartsWith($payloadFull + '\', [StringComparison]::OrdinalIgnoreCase)
    Add-Result 'T14' ($code -eq 0 -and $outside -and (Test-Path -LiteralPath $hostExe) -and (Read-Verdict $lab) -eq 'ROLLED_BACK') "rc=$code host=$hostExe" $null
}
catch { Add-Result 'T14' $false $_.Exception.Message $null }
finally { Remove-Lab $lab }

$iss = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'FLIX-Setup-LAB.iss') -Raw
$post = ($iss -split 'if CurStep = ssPostInstall then')[1] -split 'if CurStep = ssDone then' | Select-Object -First 1
$script = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'Invoke-FlixInstallerRollback.ps1') -Raw
$sites = @('uninstall-key-assert','txn-seal','configure','sparse-register','txn-commit')
$siteOk = $true
foreach ($site in $sites) { if ($post -notmatch [regex]::Escape("RollbackFromHost('$site')")) { $siteOk = $false } }
$code4 = [regex]::Match($post, 'if Code = 4 then\s+begin\s+([\s\S]*?)\r?\n\s*end\b').Groups[1].Value
$prepareAt = $script.IndexOf("'--setup-installer-txn-rollback-prepare'")
$restoreAt = $script.IndexOf('RestoreFromTransaction')
$coreAt = $script.IndexOf("'--setup-installer-txn-rollback'")
$order = $prepareAt -ge 0 -and $prepareAt -lt $restoreAt -and $restoreAt -lt $coreAt
$traceOk = ((Get-Content -LiteralPath (Join-Path $EvidenceDir 't01-trace.txt') -ErrorAction SilentlyContinue) -join '>') -eq 'prepare>sparse-observe>core-rollback'
$inline = $post -match 'RunChild\(''sparse-rollback'''
Add-Result 'T15' ($siteOk -and $order -and $traceOk -and -not $inline -and $code4 -notmatch 'RollbackFromHost') 'preprocesso e traccia; evento Inno non eseguito' ([pscustomobject]@{ innoRuntime = $false; sites = ($sites -join ',') })

$results | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $EvidenceDir 'cfg-rollback-results.json') -Encoding UTF8
$failed = @($results | Where-Object { -not $_.pass })
if ($failed.Count -gt 0) {
    $failed | Format-Table id, detail -AutoSize | Out-String | Write-Output
    throw "CFG-ROLLBACK FAIL=$($failed.Count)"
}
Write-Output "CFG_ROLLBACK=$($results.Count) PASS exe=$exeHash"
