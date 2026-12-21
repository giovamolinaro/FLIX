$ErrorActionPreference = 'Stop'
$lab = Split-Path -Parent $PSScriptRoot
$json = Get-Content (Join-Path $lab 'catalog\shell-catalog.json') -Raw | ConvertFrom-Json
$out = Join-Path $lab 'evidence\invoke-contract-results.txt'
$fail = 0
function Row([string]$name, [bool]$ok, [string]$detail) {
    if (-not $ok) { $script:fail++ }
    "$(if ($ok) { 'PASS' } else { 'FAIL' })`t$name`t$detail" | Tee-Object -FilePath $out -Append
}
Remove-Item $out -Force -ErrorAction SilentlyContinue
$exe = 'C:\Lab\Flix.exe'
$path = 'C:\sorgente\file' + ($json.shellCommands[0].extension)
foreach ($cmd in $json.shellCommands) {
    $fmt = $cmd.targetFormat
    if ($fmt -notmatch '^[A-Z0-9]{1,8}$') { Row "format.$($cmd.id)" $false $fmt; continue }
    $line = "`"$exe`" --convert-menu $fmt --files `"$path`""
    Row "invoke.$($cmd.extension).$fmt" $true $line
}
"ESITO`t$(if ($fail -eq 0) { 'PASS' } else { 'FAIL' })`tn=$($json.shellCommands.Count)" | Tee-Object -FilePath $out -Append
exit $fail