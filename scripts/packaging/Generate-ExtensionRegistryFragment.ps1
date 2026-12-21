#requires -Version 5.1
# FV-020: classi HKCR dichiarative per le 40 estensioni del catalogo shell (desktop6:Registry).
param(
    [string]$CatalogPath,
    [string]$OutputPath,
    [string]$FragmentPath
)
$ErrorActionPreference = 'Stop'
$root = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
if (-not $FragmentPath) {
    $FragmentPath = Join-Path $PSScriptRoot 'manifest-desktop5.fragment.xml'
}
if (-not $OutputPath) {
    $OutputPath = Join-Path $PSScriptRoot 'extension-registry.fragment.xml'
}
$types = [regex]::Matches(
    [IO.File]::ReadAllText($FragmentPath),
    'Type="(\.[^"]+)"') | ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique
if ($types.Count -lt 40) { throw "Attese 40 estensioni nel fragment, trovate $($types.Count)." }
$sb = New-Object System.Text.StringBuilder
[void]$sb.AppendLine('        <desktop6:Extension Category="windows.registry">')
[void]$sb.AppendLine('          <desktop6:Registry>')
foreach ($ext in $types) {
    $token = ($ext.TrimStart('.') -replace '[^a-zA-Z0-9]', '').ToLowerInvariant()
    if ([string]::IsNullOrWhiteSpace($token)) { throw "Estensione non valida: $ext" }
    $prog = "Flix.File.$token"
    [void]$sb.AppendLine("            <desktop6:Key Path=`"HKCR\$ext`">")
    [void]$sb.AppendLine("              <desktop6:Value Name=`"`" Value=`"$prog`" Type=`"REG_SZ`" />")
    [void]$sb.AppendLine('            </desktop6:Key>')
    [void]$sb.AppendLine("            <desktop6:Key Path=`"HKCR\$prog`">")
    [void]$sb.AppendLine('              <desktop6:Value Name="" Value="Flix Shell Type" Type="REG_SZ" />')
    [void]$sb.AppendLine('            </desktop6:Key>')
}
[void]$sb.AppendLine('          </desktop6:Registry>')
[void]$sb.AppendLine('        </desktop6:Extension>')
$utf8 = New-Object System.Text.UTF8Encoding $false
[IO.File]::WriteAllText($OutputPath, $sb.ToString(), $utf8)
Write-Output "EXTENSION_REGISTRY_FRAGMENT=$OutputPath COUNT=$($types.Count)"