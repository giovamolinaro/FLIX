param([switch]$DocumentEngine,[string]$PandocArchive,[switch]$MediaEngine,[string]$FfmpegExe,[string]$FfmpegLicense,[string]$FfmpegSource,[string]$Output,[switch]$SelfContained)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$project=Join-Path $root 'src\Flix\Flix.csproj'
if(!$Output){$Output=Join-Path $root 'app'}
$Output=[IO.Path]::GetFullPath($Output)
$FfmpegSha256='C25CA9014CE4617C6485F803CE74287B0AA77587B2D58525B370D029DBC6EA39'
$FfmpegBuild='N-119546-g87b0561c88-20250516'
if(Test-Path -LiteralPath (Join-Path $Output 'Flip.exe')){throw 'La cartella di destinazione contiene una build precedente. Scegli -Output su una cartella nuova. Nessun file è stato cancellato.'}
$existing=Join-Path $Output 'Flix.dll'
if(Test-Path -LiteralPath $existing){
    try{$probe=[IO.File]::Open($existing,[IO.FileMode]::Open,[IO.FileAccess]::ReadWrite,[IO.FileShare]::None);$probe.Dispose()}
    catch{throw 'Output is in use or not writable. Close FLIX or choose -Output with a new folder before building.'}
}
if($MediaEngine){
    if(!$FfmpegExe){$FfmpegExe=Join-Path $root 'tools\ffmpeg-gpl\ffmpeg.exe'}
    if(!$FfmpegLicense){$FfmpegLicense=Join-Path $root 'tools\ffmpeg-gpl\LICENSE.txt'}
    if(!$FfmpegSource){$FfmpegSource=Join-Path $root 'tools\ffmpeg-gpl\corresponding-source'}
    $missing=@()
    if(!(Test-Path -LiteralPath $FfmpegExe)){$missing+='ffmpeg.exe'}
    if(!(Test-Path -LiteralPath $FfmpegLicense)){$missing+='LICENSE.txt GPL-3'}
    if(!(Test-Path -LiteralPath $FfmpegSource)){$missing+='corresponding source'}
    if($missing.Count -gt 0){
        throw ("Pacchetto multimediale interrotto prima della pubblicazione. Manca: " + ($missing -join ', ') + ". FFmpeg resta opzionale: questa modalità non copia un eseguibile e non dichiara il pacchetto completo. Percorsi attesi: " + $FfmpegExe + " ; " + $FfmpegLicense + " ; " + $FfmpegSource)
    }
    $sha=(Get-FileHash -LiteralPath $FfmpegExe -Algorithm SHA256).Hash
    if($sha -ne $FfmpegSha256){throw ("Pacchetto multimediale interrotto: SHA-256 di ffmpeg.exe è " + $sha + ", atteso " + $FfmpegSha256 + ". Nessun file è stato copiato.")}
    $banner=& $FfmpegExe -version 2>&1 | Out-String
    if($banner -notlike ('*' + $FfmpegBuild + '*') -or $banner -notmatch '--enable-gpl' -or $banner -notmatch '--enable-version3'){
        throw 'Pacchetto multimediale interrotto: la build FFmpeg non è N-119546-g87b0561c88-20250516 con --enable-gpl e --enable-version3. Nessun file è stato copiato.'
    }
    $licenseText=[IO.File]::ReadAllText($FfmpegLicense)
    if($licenseText -notlike '*GNU GENERAL PUBLIC LICENSE*' -or $licenseText -notlike '*Version 3, 29 June 2007*'){
        throw 'Pacchetto multimediale interrotto: il file di licenza non è il testo della GNU GPL versione 3. Copiarlo non basta se non è quel testo, e il sorgente corrispondente è comunque obbligatorio.'
    }
    $sourceBytes=0L
    if((Get-Item -LiteralPath $FfmpegSource).PSIsContainer){
        $measured=(Get-ChildItem -LiteralPath $FfmpegSource -Recurse -File -ErrorAction SilentlyContinue | Measure-Object -Property Length -Sum).Sum
        if($null -ne $measured){$sourceBytes=[int64]$measured}
    } else {
        $sourceBytes=[int64](Get-Item -LiteralPath $FfmpegSource).Length
    }
    if($sourceBytes -lt 1MB){
        throw 'Pacchetto multimediale interrotto: manca il sorgente corrispondente della build GPL-3 (archivio o cartella di almeno 1 MB). Il testo della licenza, da solo, non assolve l''obbligo di fornire il sorgente. Nessun eseguibile è stato copiato.'
    }
}
if($DocumentEngine){
    $toolRoot=Join-Path $root 'tools'
    New-Item -ItemType Directory -Path $toolRoot -Force | Out-Null
    if(!$PandocArchive){
        $PandocArchive=Join-Path $toolRoot 'pandoc-3.12.1-windows-x86_64.zip'
        if(!(Test-Path -LiteralPath $PandocArchive)){
            Invoke-WebRequest -Uri 'https://github.com/jgm/pandoc/releases/download/3.12.1/pandoc-3.12.1-windows-x86_64.zip' -OutFile $PandocArchive
        }
    }
    $stream=[IO.File]::OpenRead($PandocArchive)
    $sha=[Security.Cryptography.SHA256]::Create()
    try{$hash=([BitConverter]::ToString($sha.ComputeHash($stream))).Replace('-','').ToLowerInvariant()}
    finally{$sha.Dispose();$stream.Dispose()}
    if($hash -ne '6ef431cb20b2c24a0371fc19200dc49d452be54b1b5c9239f3462841ef53e587'){throw 'Pandoc archive SHA256 mismatch.'}
    $destination=Join-Path $toolRoot 'pandoc'
    if(!(Test-Path -LiteralPath (Join-Path $destination 'pandoc-3.12.1\pandoc.exe'))){
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        [IO.Compression.ZipFile]::ExtractToDirectory($PandocArchive,$destination)
    }
}
Push-Location $root
try{
    & dotnet restore $project --configfile (Join-Path $root 'NuGet.Config') --locked-mode -r win-x64
    if($LASTEXITCODE -ne 0){throw 'Restore failed.'}
    $selfContainedFlag = if ($SelfContained) { 'true' } else { 'false' }
    $publishArgs = @($project, '-c', 'Release', '-r', 'win-x64', '--self-contained', $selfContainedFlag, '--no-restore', '-o', $output, '-p:TreatWarningsAsErrors=true')
    if ($SelfContained) {
        $publishArgs += @('-p:SelfContained=true', '-p:PublishSingleFile=false', '-p:PublishTrimmed=false', '-p:PublishAot=false')
    }
    & dotnet publish @publishArgs
    if($LASTEXITCODE -ne 0){throw 'Publish failed. Close FLIX or choose a new -Output folder before rebuilding.'}
    $pandoc=Get-ChildItem -Path (Join-Path $root 'tools\pandoc') -Filter pandoc.exe -Recurse -ErrorAction SilentlyContinue | Select-Object -First 1
    if($DocumentEngine -and $pandoc){
        New-Item -ItemType Directory -Path (Join-Path $output 'tools'),(Join-Path $output 'licenses\pandoc') -Force | Out-Null
        Copy-Item -LiteralPath $pandoc.FullName -Destination (Join-Path $output 'tools\pandoc.exe')
        foreach($name in @('COPYING.rtf','COPYRIGHT.txt')){
            $notice=Join-Path $pandoc.Directory.FullName $name
            if(Test-Path -LiteralPath $notice){Copy-Item -LiteralPath $notice -Destination (Join-Path $output 'licenses\pandoc')}
        }
    }
    if($MediaEngine){
        New-Item -ItemType Directory -Path (Join-Path $output 'tools'),(Join-Path $output 'licenses\ffmpeg') -Force | Out-Null
        Copy-Item -LiteralPath $FfmpegExe -Destination (Join-Path $output 'tools\ffmpeg.exe')
        Copy-Item -LiteralPath $FfmpegLicense -Destination (Join-Path $output 'licenses\ffmpeg\LICENSE.txt')
        $sourceDestination=Join-Path $output 'licenses\ffmpeg\corresponding-source'
        if((Get-Item -LiteralPath $FfmpegSource).PSIsContainer){
            New-Item -ItemType Directory -Path $sourceDestination -Force | Out-Null
            Copy-Item -Path (Join-Path $FfmpegSource '*') -Destination $sourceDestination -Recurse -Force
        } else {
            New-Item -ItemType Directory -Path (Join-Path $output 'licenses\ffmpeg') -Force | Out-Null
            Copy-Item -LiteralPath $FfmpegSource -Destination (Join-Path $output 'licenses\ffmpeg' ([IO.Path]::GetFileName($FfmpegSource)))
        }
        $copied=(Get-FileHash -LiteralPath (Join-Path $output 'tools\ffmpeg.exe') -Algorithm SHA256).Hash
        if($copied -ne $FfmpegSha256){throw 'Pacchetto multimediale interrotto dopo la copia: SHA-256 di tools\ffmpeg.exe non coincide.'}
        @(
            'FFmpeg build: '+$FfmpegBuild
            'SHA-256: '+$FfmpegSha256
            'Configuration includes --enable-gpl and --enable-version3.'
            'License: GNU GPL version 3. This binary is not LGPL.'
            'FLIX starts ffmpeg.exe as a separate process. The FLIX source license stays the MIT text in LICENSE.'
            'Corresponding source for this FFmpeg build is included beside this file.'
            'Identity string from the executable: N-119546-g87b0561c88-20250516.'
        ) | Set-Content -LiteralPath (Join-Path $output 'licenses\ffmpeg\PROVENANCE.txt') -Encoding utf8
    }
    Copy-Item -LiteralPath (Join-Path $root 'LICENSE'),(Join-Path $root 'THIRD_PARTY_NOTICES.md') -Destination $output
    if($MediaEngine){
        $shipped=Join-Path $output 'tools\ffmpeg.exe'
        if(!(Test-Path -LiteralPath $shipped)){throw 'Pacchetto multimediale incompleto: tools\ffmpeg.exe assente dopo la pubblicazione.'}
        Write-Output ('Built '+$output+'\Flix.exe with tools\ffmpeg.exe.')
    } else {
        Write-Output ('Built '+$output+'\Flix.exe. FFmpeg non incluso: dipendenza opzionale.')
    }
}
finally{Pop-Location}
