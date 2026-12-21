#requires -Version 5.1
# Limitazione Windows PowerShell 5.1: se le Execution Policy della sessione
# sono Undefined, l'avvio di Setup.ps1 è impedito. L'utente può autorizzare
# soltanto la sessione corrente con:
#   Set-ExecutionPolicy RemoteSigned -Scope Process
# FLIX non modifica la Execution Policy e Setup.ps1 non usa Bypass.
param(
    [string]$LabRoot,
    [string]$SourcePayload,
    [switch]$SkipRegistry,
    [switch]$NonInteractive,
    [switch]$SimulateRuntimeAcquisition,
    [switch]$AllowRuntimeAcquisition,
    [ValidateSet('', 'Install', 'Update', 'Repair', 'Uninstall', 'Status', 'ToggleMenus')]
    [string]$Action
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'lib\FlixSetup.Library.ps1')

if ($LabRoot) { $env:FLIX_LAB_ROOT = $LabRoot }
$script:LabRoot = $LabRoot
$script:SkipRegistry = $SkipRegistry
$script:SimulateRuntimeAcquisition = $SimulateRuntimeAcquisition
$script:AllowRuntimeAcquisition = $AllowRuntimeAcquisition

function Get-SetupCoreArgs {
    param([string[]]$Extra)
    $coreArgs = [System.Collections.Generic.List[string]]::new()
    if ($script:LabRoot) { $coreArgs.Add('--lab-root'); $coreArgs.Add($script:LabRoot) }
    if ($script:SkipRegistry) { $coreArgs.Add('--skip-registry') }
    $coreArgs.AddRange($Extra)
    return $coreArgs.ToArray()
}

function Invoke-SetupCore {
    param([string[]]$CoreArgs)
    Invoke-FlixCoreSetup -CoreArgs $CoreArgs -Roots $script:roots -SourcePayload $script:payload `
        -SimulateRuntimeAcquisition:($script:SimulateRuntimeAcquisition.IsPresent) `
        -AllowRuntimeAcquisition:($script:AllowRuntimeAcquisition.IsPresent)
}

function Show-FlixMenu {
    param($Roots)
    $marker = Join-Path $Roots.PayloadRoot '.flix-install.json'
    $installed = Test-Path -LiteralPath $marker
    $menus = $false
    if ($installed) {
        try {
            $m = Get-Content -LiteralPath $marker -Raw -Encoding UTF8 | ConvertFrom-Json
            $menus = [bool]$m.contextMenusEnabled
        } catch { $menus = $false }
    }
    Write-Host ''
    Write-Host '=== FLIX Setup Manager ==='
    Write-Host '[1] Installa FLIX'
    Write-Host '[2] Aggiorna FLIX'
    if ($installed) {
        Write-Host '[3] Gestisci menu contestuali'
    } else {
        Write-Host '[3] Gestisci menu contestuali (eseguire prima [1])'
    }
    Write-Host '[4] Ripara FLIX'
    Write-Host '[5] Disinstalla FLIX'
    Write-Host '[6] Stato installazione'
    Write-Host '[0] Esci'
    return [pscustomobject]@{ Installed = $installed; MenusEnabled = $menus }
}

function Show-ContextMenuSubMenu {
    param($State)
    Write-Host ''
    Write-Host '--- Menu contestuali ---'
    Write-Host '[1] Consulta stato'
    if ($State.MenusEnabled) { Write-Host '[2] Disattiva' } else { Write-Host '[2] Attiva' }
    Write-Host '[3] Reinstalla'
    Write-Host '[0] Menu principale'
}

function Invoke-FlixSetupAction {
    param([string]$Choice, $Roots, [string]$Payload)
    switch ($Choice) {
        '1' {
            Assert-FlixSourcePayload -Source $Payload
            try {
                Invoke-SetupCore -CoreArgs (Get-SetupCoreArgs -Extra @('--setup-install', '--source-payload', $Payload))
            } catch {
                Write-Error $_.Exception.Message
                exit 1
            }
        }
        '2' {
            Assert-FlixSourcePayload -Source $Payload
            try {
                Invoke-SetupCore -CoreArgs (Get-SetupCoreArgs -Extra @('--setup-update', '--source-payload', $Payload))
            } catch {
                Write-Error $_.Exception.Message
                exit 1
            }
            Write-Host 'Aggiornamento completato.'
        }
        '3' {
            if (-not (Test-Path -LiteralPath (Join-Path $Roots.PayloadRoot 'Flix.dll'))) {
                Write-Host 'Eseguire prima [1] Installa FLIX.'
                return $true
            }
            if ($NonInteractive) {
                $state = Show-FlixMenu -Roots $Roots
                $mode = if ($state.MenusEnabled) { 'disable' } else { 'enable' }
                try {
                    Invoke-SetupCore -CoreArgs (Get-SetupCoreArgs -Extra @('--setup-menus', $mode))
                    Write-Host $(if ($mode -eq 'enable') { 'Menu attivati.' } else { 'Menu disattivati.' })
                } catch { Write-Error $_.Exception.Message; exit 1 }
                return $true
            }
            do {
                $sub = Read-Host 'Sottomenu menu (0=indietro)'
                if ($sub -eq '0') { break }
                switch ($sub) {
                    '1' {
                        try { Invoke-SetupCore -CoreArgs (Get-SetupCoreArgs -Extra @('--setup-menus', 'status')) }
                        catch { Write-Error $_.Exception.Message }
                    }
                    '2' {
                        $state = Show-FlixMenu -Roots $Roots
                        $mode = if ($state.MenusEnabled) { 'disable' } else { 'enable' }
                        try {
                            Invoke-SetupCore -CoreArgs (Get-SetupCoreArgs -Extra @('--setup-menus', $mode))
                            Write-Host $(if ($mode -eq 'enable') { 'Menu attivati.' } else { 'Menu disattivati.' })
                        } catch { Write-Error $_.Exception.Message }
                    }
                    '3' {
                        try {
                            Invoke-SetupCore -CoreArgs (Get-SetupCoreArgs -Extra @('--setup-menus', 'reinstall'))
                            Write-Host 'Menu reinstallati.'
                        } catch { Write-Error $_.Exception.Message }
                    }
                    default { Write-Host 'Scelta non valida.' }
                }
            } while (-not $NonInteractive)
        }
        '4' {
            Assert-FlixSourcePayload -Source $Payload
            try {
                Invoke-SetupCore -CoreArgs (Get-SetupCoreArgs -Extra @('--setup-repair', '--source-payload', $Payload))
                Write-Host 'Riparazione completata.'
            } catch { Write-Error $_.Exception.Message; exit 1 }
        }
        '5' {
            $src = [IO.Path]::GetFullPath($Payload).TrimEnd('\')
            $dst = [IO.Path]::GetFullPath($Roots.PayloadRoot).TrimEnd('\')
            if ($src.Equals($dst, [StringComparison]::OrdinalIgnoreCase)) {
                Write-Error 'SourcePayload coincide con la directory da rimuovere. Specificare un payload esterno.'
                exit 1
            }
            $prefs = $false; $logs = $false
            if (-not $NonInteractive) {
                $prefs = ((Read-Host 'Rimuovere anche preferences.json? (s/N)') -match '^[sS]')
                $logs = ((Read-Host 'Rimuovere anche i log? (s/N)') -match '^[sS]')
            }
            $extra = @('--setup-uninstall', '--source-payload', $Payload)
            if ($prefs) { $extra += '--remove-preferences' }
            if ($logs) { $extra += '--remove-logs' }
            try {
                Invoke-SetupCore -CoreArgs (Get-SetupCoreArgs -Extra $extra)
                Write-Host 'Disinstallazione selettiva completata.'
            } catch { Write-Error $_.Exception.Message; exit 1 }
        }
        '6' {
            try {
                Invoke-SetupCore -CoreArgs (Get-SetupCoreArgs -Extra @('--setup-status'))
                Test-FlixEngineCatalog -Roots $Roots | Out-Null
                Write-Host 'Catalogo motori: validato.'
            } catch { Write-Error $_.Exception.Message }
        }
        '0' { return $false }
        default { Write-Host 'Scelta non valida.' }
    }
    return $true
}

try { Test-FlixEngineCatalog -Roots $null | Out-Null } catch { Write-Warning $_.Exception.Message }

$script:roots = Get-FlixInstallRoots -LabRoot $LabRoot
$script:payload = Get-FlixSetupSourcePayload -Explicit $SourcePayload
$roots = $script:roots
$payload = $script:payload

if ($Action) {
    $map = @{ Install = '1'; Update = '2'; ToggleMenus = '3'; Repair = '4'; Uninstall = '5'; Status = '6' }
    $cont = Invoke-FlixSetupAction -Choice $map[$Action] -Roots $roots -Payload $payload
    if ($cont -eq $false) { exit 0 }
    exit 0
}

do {
    $state = Show-FlixMenu -Roots $roots
    if ($NonInteractive) { break }
    $choice = Read-Host 'Seleziona opzione'
    if ($choice -eq '3') { Show-ContextMenuSubMenu -State $state }
    $cont = Invoke-FlixSetupAction -Choice $choice -Roots $roots -Payload $payload
} while ($cont -ne $false)