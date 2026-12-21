#requires -Version 5.1
$ErrorActionPreference = 'Stop'

function Get-FlixInstallRoots {
    param([string]$LabRoot)
    if ($LabRoot) {
        $full = [IO.Path]::GetFullPath($LabRoot)
        return [pscustomobject]@{
            PayloadRoot  = Join-Path $full 'Programs\Flix'
            UserDataRoot = Join-Path $full 'Flix'
        }
    }
    return [pscustomobject]@{
        PayloadRoot  = Join-Path $env:LOCALAPPDATA 'Programs\Flix'
        UserDataRoot = Join-Path $env:LOCALAPPDATA 'Flix'
    }
}

function Get-FlixEngineCatalogPath {
    param($Roots)
    $candidates = @()
    if ($Roots -and $Roots.PayloadRoot) {
        $candidates += (Join-Path $Roots.PayloadRoot 'contracts\engine-catalog.json')
    }
    if ($script:FlixSourcePayload) {
        $candidates += (Join-Path $script:FlixSourcePayload 'contracts\engine-catalog.json')
    }
    $repo = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
    $candidates += (Join-Path $repo 'contracts\engine-catalog.json')
    foreach ($p in $candidates) {
        if ($p -and (Test-Path -LiteralPath $p)) { return $p }
    }
    throw 'engine-catalog.json non trovato.'
}

function Test-FlixEngineCatalog {
    param($Roots)
    $json = Get-Content -LiteralPath (Get-FlixEngineCatalogPath -Roots $Roots) -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($json.schemaVersion -ne 1) { throw 'Schema catalogo motori non supportato.' }
  foreach ($engine in @($json.engines)) {
        if ($engine.acquisitionEnabled -and [string]::IsNullOrWhiteSpace($engine.downloadUrl)) {
            throw ('Acquisizione attiva senza URL qualificato: ' + $engine.id)
        }
        foreach ($hostName in @($engine.allowedHosts)) {
      if ($hostName -match '[\*\?]') { throw ('Host wildcard non consentito: ' + $hostName) }
        }
    if ($engine.downloadUrl) {
            $uri = $null
            if (-not [Uri]::TryCreate([string]$engine.downloadUrl, [UriKind]::Absolute, [ref]$uri)) {
                throw ('URL download non valido: ' + $engine.id)
            }
            $hostOk = $false
            foreach ($hostName in @($engine.allowedHosts)) {
                if ($uri.Host -eq $hostName) { $hostOk = $true; break }
            }
            if (-not $hostOk) { throw ('Host URL non in allowedHosts: ' + $engine.id) }
        }
    }
    return $true
}

function Test-FlixPathUnderRoot {
    param([string]$Root, [string]$Path)
    $rootFull = [IO.Path]::GetFullPath($Root).TrimEnd('\') + '\'
    $pathFull = [IO.Path]::GetFullPath($Path)
    return $pathFull.StartsWith($rootFull, [StringComparison]::OrdinalIgnoreCase)
}

function Test-ReparsePoint {
    param([string]$Path)
    if (-not $Path) { throw 'Percorso reparse point assente.' }
    try {
        $item = Get-Item -LiteralPath $Path -Force -ErrorAction Stop
        return (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0)
    } catch {
        throw ('Impossibile verificare reparse point (fail-closed): ' + $Path + ' — ' + $_.Exception.Message)
    }
}

function Test-FlixReparseAncestors {
    param([string]$Path)
    $current = $Path
    while ($current) {
        if (Test-ReparsePoint -Path $current) { return $true }
        $parent = Split-Path $current -Parent
        if (-not $parent -or $parent -eq $current) { break }
        $current = $parent
    }
    return $false
}

function Get-FlixDotNetFrameworkRequest {
    param([string]$RuntimeConfigPath)
    if (-not (Test-Path -LiteralPath $RuntimeConfigPath)) { return $null }
    $doc = Get-Content -LiteralPath $RuntimeConfigPath -Raw -Encoding UTF8 | ConvertFrom-Json
    $desktop = $null
    if ($doc.runtimeOptions.includedFrameworks) {
        $desktop = @($doc.runtimeOptions.includedFrameworks | Where-Object { $_.name -eq 'Microsoft.WindowsDesktop.App' } | Select-Object -First 1)
    }
    elseif ($doc.runtimeOptions.framework) { $desktop = $doc.runtimeOptions.framework }
    elseif ($doc.runtimeOptions.frameworks) {
        $desktop = @($doc.runtimeOptions.frameworks | Where-Object { $_.name -eq 'Microsoft.WindowsDesktop.App' } | Select-Object -First 1)
    }
    if (-not $desktop -or $desktop.name -ne 'Microsoft.WindowsDesktop.App') { return $null }
    return [pscustomobject]@{ Name = $desktop.name; Version = [string]$desktop.version }
}

function Test-FlixDotNetHostCompatible {
    param([string]$HostPath, [string]$RequestedVersion)
    if (-not (Test-Path -LiteralPath $HostPath)) { return $false }
    $output = & $HostPath --list-runtimes 2>&1 | Out-String
    if ($output -notmatch 'Microsoft\.WindowsDesktop\.App') { return $false }
    if (-not $RequestedVersion) { return $true }
    $major = ($RequestedVersion -split '\.')[0]
    foreach ($line in ($output -split "`n")) {
        if ($line -match '^Microsoft\.WindowsDesktop\.App\s+([\d\.]+)') {
            $found = $Matches[1]
            $foundMajor = ($found -split '\.')[0]
            if ($foundMajor -eq $major) { return $true }
        }
    }
    return $false
}

function Test-FlixSelfContainedPayload {
    param([string]$PayloadRoot)
    if (-not $PayloadRoot) { return $false }
    $cfg = Join-Path $PayloadRoot 'Flix.runtimeconfig.json'
    if (-not (Test-Path -LiteralPath $cfg)) { return $false }
    try {
        $doc = Get-Content -LiteralPath $cfg -Raw -Encoding UTF8 | ConvertFrom-Json
        return $null -ne $doc.runtimeOptions.includedFrameworks
    } catch { return $false }
}

function Resolve-FlixDotNetBootstrap {
    param(
        $Roots,
        [switch]$SimulateOnly,
        [switch]$AllowAcquire,
        [string]$ConfigRoot = $null
    )
    if (-not $ConfigRoot) {
        if (Test-Path -LiteralPath (Join-Path $Roots.PayloadRoot 'Flix.runtimeconfig.json')) {
            $ConfigRoot = $Roots.PayloadRoot
        } elseif ($script:FlixSourcePayload) {
            $ConfigRoot = $script:FlixSourcePayload
        } else {
            $ConfigRoot = $Roots.PayloadRoot
        }
    }
    $cfg = Join-Path $ConfigRoot 'Flix.runtimeconfig.json'
    if (Test-FlixSelfContainedPayload -PayloadRoot $ConfigRoot) {
        $exe = Join-Path $ConfigRoot 'Flix.exe'
        if (-not (Test-Path -LiteralPath $exe)) { $exe = Join-Path $Roots.PayloadRoot 'Flix.exe' }
        return [pscustomobject]@{
            Resolution = 'CompatibleSelfContained'
            Message = 'Runtime incluso nel payload self-contained. Bootstrap non necessario.'
            HostPath = $exe
            DotNetRootX64 = $null
            SelfContained = $true
        }
    }
    $request = Get-FlixDotNetFrameworkRequest -RuntimeConfigPath $cfg
    if (-not $request) {
        return [pscustomobject]@{
            Resolution = 'Incompatible'
            Message = 'Framework Microsoft.WindowsDesktop.App non dichiarato o Flix.runtimeconfig.json assente.'
            HostPath = $null
            DotNetRootX64 = $null
        }
    }
    $privateRoot = Join-Path $Roots.UserDataRoot 'runtime'
    $privateHost = Join-Path $privateRoot 'dotnet.exe'
    if ((Test-Path -LiteralPath $privateHost) -and (Test-FlixDotNetHostCompatible -HostPath $privateHost -RequestedVersion $request.Version)) {
        return [pscustomobject]@{
            Resolution = 'CompatiblePrivate'
            Message = 'Runtime privato compatibile.'
            HostPath = $privateHost
            DotNetRootX64 = $privateRoot
        }
    }
    $systemHost = Join-Path ${env:ProgramFiles} 'dotnet\dotnet.exe'
    if ((Test-Path -LiteralPath $systemHost) -and (Test-FlixDotNetHostCompatible -HostPath $systemHost -RequestedVersion $request.Version)) {
        return [pscustomobject]@{
            Resolution = 'CompatibleSystem'
            Message = 'Runtime di sistema compatibile.'
            HostPath = $systemHost
            DotNetRootX64 = $null
        }
    }
    if ($AllowAcquire -and -not $SimulateOnly) {
        $acquired = Invoke-FlixDotNetAcquire -Roots $Roots -RequestedVersion $request.Version
        if ($acquired) { return Resolve-FlixDotNetBootstrap -Roots $Roots }
    }
    if ($SimulateOnly) {
        return [pscustomobject]@{
            Resolution = 'Absent'
            Message = 'Runtime assente (simulazione). Nessun download eseguito.'
            HostPath = $null
            DotNetRootX64 = $null
        }
    }
    return [pscustomobject]@{
        Resolution = 'InstallFailed'
        Message = 'Runtime assente o incompatibile. Usare -AllowRuntimeAcquisition o dotnet-install.ps1 in scripts\runtime.'
        HostPath = $null
        DotNetRootX64 = $null
    }
}

function Get-FlixDotNetInstallScript {
    param($Roots, [string]$SourcePayload)
    $candidates = @(
        (Join-Path $Roots.PayloadRoot 'scripts\runtime\dotnet-install.ps1'),
        (Join-Path $SourcePayload 'scripts\runtime\dotnet-install.ps1'),
        (Join-Path (Split-Path $PSScriptRoot -Parent) 'runtime\dotnet-install.ps1')
    )
    foreach ($p in $candidates) {
        if ($p -and (Test-Path -LiteralPath $p)) { return $p }
    }
    throw 'dotnet-install.ps1 non trovato.'
}

function Invoke-FlixDotNetAcquire {
    param($Roots, [string]$RequestedVersion)
    $installDir = Join-Path $Roots.UserDataRoot 'runtime'
    New-Item -ItemType Directory -Path $installDir -Force | Out-Null
    $script = Get-FlixDotNetInstallScript -Roots $Roots -SourcePayload $script:FlixSourcePayload
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $script `
        -Runtime windowsdesktop -Version $RequestedVersion -InstallDir $installDir -Architecture x64 -NoPath
    if ($LASTEXITCODE -ne 0) { throw ('dotnet-install.ps1 fallito con exit code ' + $LASTEXITCODE + '.') }
    return (Test-Path -LiteralPath (Join-Path $installDir 'dotnet.exe'))
}

function Get-FlixSetupSourcePayload {
    param([string]$Explicit)
    if ($Explicit) {
        $full = [IO.Path]::GetFullPath($Explicit)
        if (-not (Test-Path -LiteralPath (Join-Path $full 'Flix.dll'))) {
            throw 'SourcePayload non valido: Flix.dll assente.'
        }
        $script:FlixSourcePayload = $full
        return $full
    }
    $installed = Get-FlixInstallRoots
    if (Test-Path -LiteralPath (Join-Path $installed.PayloadRoot 'Flix.dll')) {
        $script:FlixSourcePayload = $installed.PayloadRoot
        return $installed.PayloadRoot
    }
    $build = Join-Path (Split-Path (Split-Path $PSScriptRoot -Parent) -Parent) 'app'
    if (Test-Path -LiteralPath (Join-Path $build 'Flix.dll')) {
        $script:FlixSourcePayload = $build
        return $build
    }
    throw 'Specificare -SourcePayload con un payload completo.'
}

function Get-FlixCoreDllPath {
    param([string]$SourcePayload, $Roots)
    # Usare sempre il payload sorgente per i comandi setup: evita hostpolicy quando
    # l'installazione locale è parziale (es. Flix.dll residuo dopo disinstallazione in-process).
    $order = @()
    if ($SourcePayload) { $order += $SourcePayload }
    if ($Roots -and $Roots.PayloadRoot -and $Roots.PayloadRoot -ne $SourcePayload) { $order += $Roots.PayloadRoot }
    foreach ($base in $order) {
        $dll = Join-Path $base 'Flix.dll'
        $rtc = Join-Path $base 'Flix.runtimeconfig.json'
        if ((Test-Path -LiteralPath $dll) -and (Test-Path -LiteralPath $rtc)) { return $dll }
    }
    throw 'Flix.dll non trovato per il core setup (serve coppia Flix.dll + Flix.runtimeconfig.json).'
}

function Escape-FlixProcessArgument {
    param([AllowEmptyString()][string]$Text)
    if ($null -eq $Text) { return '""' }
    if ($Text.Length -eq 0) { return '""' }
    if ($Text -notmatch '[\s"]' -and -not $Text.EndsWith('\')) { return $Text }
    $suffix = ''
    if ($Text.EndsWith('\')) {
        $suffix = $Text -replace '.*(?=\\+$)', ''
        $Text = $Text.Substring(0, $Text.Length - $suffix.Length)
    }
    return '"' + ($Text -replace '"', '\"') + $suffix + '"'
}

function Start-FlixNativeProcess {
    param(
        [string]$ExePath,
        [string[]]$Arguments,
        [string]$WorkingDirectory
    )
    $argumentString = (@($Arguments) | ForEach-Object { Escape-FlixProcessArgument $_ }) -join ' '
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $ExePath
    $psi.UseShellExecute = $false
    $psi.WorkingDirectory = $WorkingDirectory
    $psi.Arguments = $argumentString
    $p = [System.Diagnostics.Process]::Start($psi)
    if (-not $p) { throw 'Avvio processo FLIX fallito.' }
    $p.WaitForExit()
    return $p.ExitCode
}

function Start-FlixManagedProcess {
    param(
        [string]$HostPath,
        [string]$DllPath,
        [string[]]$Arguments,
        [string]$WorkingDirectory,
        [string]$DotNetRoot = $null
    )
    $quoted = @($DllPath) + @($Arguments)
    $argumentString = ($quoted | ForEach-Object { Escape-FlixProcessArgument $_ }) -join ' '
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $HostPath
    $psi.UseShellExecute = $false
    $psi.WorkingDirectory = $WorkingDirectory
    $psi.Arguments = $argumentString
    if ($DotNetRoot) {
        $psi.EnvironmentVariables['DOTNET_ROOT_X64'] = $DotNetRoot
        $psi.EnvironmentVariables['DOTNET_ROOT'] = $DotNetRoot
    }
    $p = [System.Diagnostics.Process]::Start($psi)
    if (-not $p) { throw 'Avvio processo FLIX fallito.' }
    $p.WaitForExit()
    return $p.ExitCode
}

function Invoke-FlixCoreSetup {
    param(
        [string[]]$CoreArgs,
        $Roots,
        [string]$SourcePayload,
        [switch]$SimulateRuntimeAcquisition,
        [switch]$AllowRuntimeAcquisition
    )
    $dll = Get-FlixCoreDllPath -SourcePayload $SourcePayload -Roots $Roots
    $workDir = Split-Path $dll -Parent
    $plan = Resolve-FlixDotNetBootstrap -Roots $Roots -ConfigRoot $SourcePayload `
        -SimulateOnly:($SimulateRuntimeAcquisition.IsPresent) `
        -AllowAcquire:($AllowRuntimeAcquisition.IsPresent)
    if ($plan.Resolution -eq 'Incompatible') { throw $plan.Message }
    if ($plan.Resolution -eq 'CompatibleSelfContained' -or $plan.SelfContained) {
        $exe = Join-Path $workDir 'Flix.exe'
        if (-not (Test-Path -LiteralPath $exe)) { throw 'Flix.exe assente nel payload self-contained.' }
        if ($env:FLIX_SETUP_DEBUG -eq '1') {
            Write-Host ('[FlixSetup] self-contained exe=' + $exe + ' args=' + ($CoreArgs -join ' '))
        }
        $exitNative = Start-FlixNativeProcess -ExePath $exe -Arguments $CoreArgs -WorkingDirectory $workDir
        if ($exitNative -ne 0) { throw ('Comando setup FLIX fallito (exit ' + $exitNative + ').') }
        return $exitNative
    }
    if ([string]::IsNullOrWhiteSpace($plan.HostPath)) {
        if ($SimulateRuntimeAcquisition) {
            Write-Warning $plan.Message
            return 2
        }
        throw $plan.Message
    }
    $labArg = $null
    $labRoot = $env:FLIX_LAB_ROOT
    if (-not $labRoot) {
        foreach ($pair in $CoreArgs) { if ($pair -eq '--lab-root') { $idx = [Array]::IndexOf($CoreArgs, '--lab-root'); if ($idx -ge 0 -and $idx + 1 -lt $CoreArgs.Length) { $labRoot = $CoreArgs[$idx + 1] } } }
    }
    if ($env:FLIX_SETUP_DEBUG -eq '1') {
        Write-Host ('[FlixSetup] host=' + $plan.HostPath + ' dll=' + $dll + ' args=' + ($CoreArgs -join ' '))
    }
    $exit = Start-FlixManagedProcess -HostPath $plan.HostPath -DllPath $dll -Arguments $CoreArgs `
        -WorkingDirectory $workDir -DotNetRoot $plan.DotNetRootX64
    if ($exit -ne 0) { throw ('Comando setup FLIX fallito (exit ' + $exit + ').') }
    return $exit
}

function Assert-FlixSourcePayload {
    param([string]$Source)
    if (-not (Test-Path -LiteralPath $Source)) { throw 'Payload sorgente assente.' }
    if (Test-ReparsePoint -Path $Source) { throw 'Sorgente payload è un reparse point.' }
    if (Test-FlixReparseAncestors -Path $Source) { throw 'Antenato reparse point nella sorgente.' }
    foreach ($required in @('Flix.exe', 'Flix.dll', 'Flix.runtimeconfig.json')) {
        $p = Join-Path $Source $required
        if (-not (Test-Path -LiteralPath $p)) { throw ('Payload incompleto: ' + $required) }
    }
    $manifest = Join-Path $Source 'flix-payload-manifest.json'
    if (Test-Path -LiteralPath $manifest) {
        $doc = Get-Content -LiteralPath $manifest -Raw -Encoding UTF8 | ConvertFrom-Json
        foreach ($entry in @($doc.files)) {
            if (-not $entry.owned) { continue }
            $rel = $entry.relativePath -replace '/', '\'
            $path = Join-Path $Source $rel
            if (-not (Test-Path -LiteralPath $path)) { throw ('Manifesto: file owned mancante: ' + $entry.relativePath) }
            $hash = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
            if ($hash -ne $entry.sha256) { throw ('SHA256 non corrispondente: ' + $entry.relativePath) }
        }
    }
}