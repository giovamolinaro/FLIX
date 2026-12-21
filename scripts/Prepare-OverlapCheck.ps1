param(
    [Parameter(Mandatory = $true)][string]$Build,
    [Parameter(Mandatory = $true)][string]$Source,
    [Parameter(Mandatory = $true)][string]$Destination
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$buildExe = [IO.Path]::GetFullPath($Build)
$sourceFile = [IO.Path]::GetFullPath($Source)
$folder = [IO.Path]::GetFullPath($Destination)
if ($folder.StartsWith($repo, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'La cartella di collaudo deve stare fuori dal repository.'
}
if ($folder -match 'FLIX-final-validation-20261124') {
    throw 'Non riutilizzare FLIX-final-validation-20261124.'
}
if (-not (Test-Path -LiteralPath $buildExe)) { throw 'Flix.exe non trovato.' }
if ([IO.Path]::GetFileName($buildExe) -ne 'Flix.exe') { throw 'Il collaudo usa Flix.exe.' }
if (-not (Test-Path -LiteralPath $sourceFile)) { throw 'Video sorgente non trovato.' }
if (Test-Path -LiteralPath $folder) { throw 'La cartella di destinazione esiste già. Scegline una nuova.' }
New-Item -ItemType Directory -Path $folder | Out-Null
$extension = [IO.Path]::GetExtension($sourceFile)
if ([string]::IsNullOrWhiteSpace($extension)) { throw 'Il video di prova non ha un''estensione.' }
$first = Join-Path $folder ("overlap-a" + $extension)
$second = Join-Path $folder ("overlap-b" + $extension)
Copy-Item -LiteralPath $sourceFile -Destination $first
Copy-Item -LiteralPath $sourceFile -Destination $second
function Hash([string]$path) {
    $sha = [Security.Cryptography.SHA256]::Create()
    $stream = [IO.File]::OpenRead($path)
    try { return ([BitConverter]::ToString($sha.ComputeHash($stream))).Replace('-', '') }
    finally { $stream.Dispose(); $sha.Dispose() }
}
$hashA = Hash $first
$hashB = Hash $second
$note = @"
Collaudo manuale di due conversioni sovrapposte.
Non usa gli originali M6: queste sono copie dedicate.
Non avviare questa procedura nell'account ITC.
Questo script non ha avviato Flix.exe.

File:
- $first
  SHA-256 $hashA
- $second
  SHA-256 $hashB

Build:
- $buildExe

In FlipLab, da due console, avviare senza attendere la fine:

"$buildExe" --convert-menu MKV --files "$first"
"$buildExe" --convert-menu MP3 --files "$second"

Verificare, mentre entrambe sono ancora in corso:
- due processi Flix.exe
- due finestre M4
- se la conversione usa FFmpeg, due processi ffmpeg sovrapposti

Attendere che entrambe mostrino 100% e il pulsante Chiudi.
Non si chiudono da sole. Premere Chiudi su ciascuna.

Poi controllare:
- overlap-a.converted.mkv e overlap-b.converted.mp3 presenti, distinti e non vuoti
- gli SHA-256 dei due file copiati sono ancora quelli sopra
- nessun Flix.exe rimasto
- nessun ffmpeg rimasto
- nessuna cartella .flix-job-* rimasta
"@
$notePath = Join-Path $folder 'PROCEDURA.txt'
Set-Content -LiteralPath $notePath -Value $note -Encoding UTF8
Write-Output $notePath
Write-Output "Copie pronte. Nessuna conversione è stata avviata."
