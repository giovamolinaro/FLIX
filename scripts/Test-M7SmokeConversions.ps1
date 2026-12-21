#requires -Version 5.1
param(
    [Parameter(Mandatory = $true)][string]$FlixExe,
    [string]$PandocDir,
    [string]$FfmpegPath = 'C:\ffmpeg\bin\ffmpeg.exe',
    [string]$OutputJson,
    [string]$FixtureRoot = $(Join-Path (Split-Path $PSScriptRoot -Parent) 'branding\final-icons-c58\test-evidence\conversion-fixtures-20261127-082908')
)
$ErrorActionPreference = 'Stop'
if (-not $OutputJson) { $OutputJson = Join-Path (Split-Path $FlixExe -Parent) '..\test-results-smoke-conversions.json' }
$work = Join-Path $env:TEMP ('flix-smoke-' + [Guid]::NewGuid().ToString('N'))
if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force }
New-Item -ItemType Directory -Path $work -Force | Out-Null
$payloadDir = Split-Path $FlixExe -Parent
if ($PandocDir) {
    New-Item -ItemType Directory -Path (Join-Path $payloadDir 'tools') -Force | Out-Null
    Copy-Item (Join-Path $PandocDir 'pandoc.exe') (Join-Path $payloadDir 'tools\pandoc.exe') -Force -ErrorAction Stop
}
$results = @()

function Do-Smoke {
    param([string]$Name, [string]$Src, [string]$Formats, [string]$ExpectedExt)
    $srcPath = if (Test-Path $Src) { $Src } else { Join-Path $FixtureRoot $Src }
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $FlixExe
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.CreateNoWindow = $true
    $psi.Arguments = '--convert ' + $Formats + ' --files "' + $srcPath + '"'
    $proc = [System.Diagnostics.Process]::Start($psi)
    $outTask = $proc.StandardOutput.ReadToEndAsync()
    $errTask = $proc.StandardError.ReadToEndAsync()
    $proc.WaitForExit()
    $raw = $outTask.Result + $errTask.Result
    $exit = [int]$proc.ExitCode
    $ok = $false
    $detail = ''
    $outFile = [IO.Path]::ChangeExtension($srcPath, $ExpectedExt)
    try {
        $parsed = $raw | ConvertFrom-Json
        $row = if ($parsed -is [System.Array]) { $parsed[0] } else { $parsed }
        if ($row.Outputs -and $row.Outputs.Count -gt 0) { $outFile = [string]$row.Outputs[0] }
    } catch { }
    if ($exit -eq 0 -and (Test-Path -LiteralPath $outFile) -and ((Get-Item -LiteralPath $outFile).Length -gt 0)) {
        $ok = $true
        $detail = $outFile
    } else { $detail = if ($raw.Trim()) { $raw.Trim() } else { "exit=$exit missing=$outFile" } }
    $script:results += [pscustomobject]@{ name = $Name; exitCode = $exit; status = $(if ($ok) { 'PASS' } else { 'FAIL' }); detail = $detail; output = $outFile }
}

$png = Join-Path $work 'pixel.png'
[IO.File]::WriteAllBytes($png, [Convert]::FromBase64String('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg=='))
Do-Smoke 'png_to_jpg' $png 'JPG' '.jpg'

$csv = Join-Path $FixtureRoot 'utenti.converted.csv'
Do-Smoke 'csv_to_json' $csv 'JSON' '.json'

$md = Join-Path $FixtureRoot 'esempio.md'
Do-Smoke 'md_to_html' $md 'HTML' '.html'

$wav = Join-Path $work 'tone.wav'
if (Test-Path $FfmpegPath) {
    $prevEap = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    & $FfmpegPath -y -f lavfi -i 'sine=frequency=440:duration=1' $wav 2>&1 | Out-Null
    $ErrorActionPreference = $prevEap
    Do-Smoke 'wav_to_mp3' $wav 'MP3' '.mp3'
} else {
    $results += [pscustomobject]@{ name = 'wav_to_mp3'; exitCode = -1; status = 'NOT RUN'; detail = 'ffmpeg assente' }
}

$mdPdf = Join-Path $FixtureRoot 'documento.md'
if (-not (Test-Path $mdPdf)) { $mdPdf = Join-Path $FixtureRoot 'pppppppppppppppppppppppppppppppppppppppppppppppp\documento.md' }
Do-Smoke 'md_to_pdf' $mdPdf 'PDF' '.pdf'

$results | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $OutputJson -Encoding UTF8
Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
$fail = @($results | Where-Object { $_.status -eq 'FAIL' }).Count
exit $(if ($fail -gt 0) { 1 } else { 0 })