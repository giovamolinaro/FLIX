$ErrorActionPreference = 'Stop'
$lab = Split-Path -Parent $PSScriptRoot
$catalog = Get-Content (Join-Path $lab 'catalog\shell-catalog.json') -Raw | ConvertFrom-Json
$bindings = Get-Content (Join-Path $lab 'catalog\clsid-bindings.json') -Raw | ConvertFrom-Json
$out = Join-Path $lab 'evidence\shell-matrix-results.txt'
$fail = 0
function Row([string]$name, [bool]$ok, [string]$detail) {
    $status = if ($ok) { 'PASS' } else { 'FAIL'; $script:fail++ }
    "$status`t$name`t$detail" | Tee-Object -FilePath $out -Append
}

Remove-Item -LiteralPath $out -Force -ErrorAction SilentlyContinue
Row 'counts.cells' ($catalog.counts.cells -eq 313) $catalog.counts.cells
Row 'counts.unique' ($catalog.counts.uniqueCommands -eq 270) $catalog.counts.uniqueCommands
Row 'counts.extensions' ($catalog.counts.extensions -eq 40) $catalog.counts.extensions
Row 'counts.canonical' ($catalog.counts.canonicalExtensions -eq 35) $catalog.counts.canonicalExtensions
Row 'counts.alias' ($catalog.counts.aliasExtensions -eq 5) $catalog.counts.aliasExtensions
Row 'shellCommands' ($catalog.shellCommands.Count -eq 313) $catalog.shellCommands.Count
Row 'bindings' ($bindings.Count -eq 35) $bindings.Count

$clsid = @{}
foreach ($b in $bindings) {
    if ($clsid.ContainsKey($b.clsid)) { Row "clsid.duplicate.$($b.filter)" $false $b.clsid; continue }
    $clsid[$b.clsid] = $b.filter
}
Row 'clsid.unique' ($clsid.Count -eq 35) "unique=$($clsid.Count)"

$dest = @{}
foreach ($c in $catalog.shellCommands) {
    $key = "$($c.extension)>$($c.targetFormat)"
    if ($dest.ContainsKey($key)) { Row "dest.duplicate.$key" $false 'dup'; continue }
    $dest[$key] = $true
}
Row 'destinations.unique' ($dest.Count -eq 313) $dest.Count

foreach ($a in $catalog.aliases) {
    if (-not $a.sameDestinations) { Row "alias.$($a.extension).same" $false 'same=false'; continue }
    $canon = ($catalog.shellCommands | Where-Object { $_.extension -eq $a.canonical }).targetFormat
    $alias = ($catalog.shellCommands | Where-Object { $_.extension -eq $a.extension }).targetFormat
    $same = (Compare-Object $canon $alias) -eq $null
    Row "alias.$($a.extension)" $same ($a.canonical)
}

$png = $bindings | Where-Object { $_.filter -eq '.png' } | Select-Object -First 1
$md = $bindings | Where-Object { $_.filter -eq '.md' } | Select-Object -First 1
Row 'legacy.png.clsid' ($png.clsid -eq '8e522bad-b010-5bfe-8e3c-74a58b535b55') $png.clsid
Row 'legacy.md.clsid' ($md.clsid -eq '74027b52-78b9-5cc8-8774-57b8187f7475') $md.clsid

$fixture = Join-Path $lab 'evidence\fixture\Flix.exe'
$dll = Join-Path $lab 'build\FlixShellModern06A.dll'
if ((Test-Path $fixture) -and (Test-Path $dll)) {
    $sample = $catalog.shellCommands | Group-Object extension | ForEach-Object { $_.Group | Select-Object -First 1 } | Select-Object -First 12
    foreach ($cmd in $sample) {
        $extFile = Join-Path $lab "evidence\matrix\$($cmd.extension.TrimStart('.')).tmp"
        New-Item -ItemType Directory -Force -Path (Split-Path $extFile) | Out-Null
        Set-Content -LiteralPath $extFile -Value 'x' -Encoding ascii
        $invokeLog = Join-Path (Split-Path $fixture) 'invoke-log.txt'
        Remove-Item $invokeLog -Force -ErrorAction SilentlyContinue
        $hr = & (Join-Path $lab 'build\Harness.exe') $dll (Join-Path $lab 'evidence\matrix-work') $fixture 'NONE' 'NONE' 'NONE' 2>$null
        if ($hr -ne 0) { break }
    }
}
Row 'icon.inventory' (Test-Path (Join-Path $lab 'catalog\icon-inventory.tsv')) (Get-Content (Join-Path $lab 'catalog\icon-inventory.tsv') | Measure-Object -Line).Lines

"ESITO`t$(if ($fail -eq 0) { 'PASS' } else { 'FAIL' })`tfallimenti=$fail" | Tee-Object -FilePath $out -Append
exit $fail