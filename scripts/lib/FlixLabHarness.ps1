function Invoke-FlixExe {
    param([Parameter(Mandatory = $true)][string]$Exe, [string[]]$Arguments)
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $Exe
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.CreateNoWindow = $true
    $quoted = @()
    foreach ($arg in $Arguments) { $quoted += (Escape-FlixProcessArgument $arg) }
    $psi.Arguments = $quoted -join ' '
    $proc = [System.Diagnostics.Process]::Start($psi)
    if (-not $proc) { throw 'Avvio processo fallito.' }
    $outTask = $proc.StandardOutput.ReadToEndAsync()
    $errTask = $proc.StandardError.ReadToEndAsync()
    $proc.WaitForExit()
    $out = $outTask.Result
    $err = $errTask.Result
    [pscustomobject]@{ Exit = [int]$proc.ExitCode; Out = $out; Err = $err; Text = (($out + "`n" + $err).Trim()) }
}

function Get-FlixPayloadDir {
    param([string]$Lab)
    Join-Path $Lab 'Programs\Flix'
}

function Get-SetupMutexName {
    param([string]$PayloadRoot)
    $full = [IO.Path]::GetFullPath($PayloadRoot).TrimEnd('\', '/').ToUpperInvariant()
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        $bytes = $sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($full))
    } finally { $sha.Dispose() }
    return 'Local\Flix.Setup.' + (($bytes | ForEach-Object { $_.ToString('X2') }) -join '')
}

function New-DirectoryJunction {
    param([string]$Link, [string]$Target)
    if (Test-Path -LiteralPath $Link) { throw "Il collegamento esiste già: $Link" }
    $p = Start-Process -FilePath "$env:SystemRoot\System32\cmd.exe" -ArgumentList @('/c', 'mklink', '/J', $Link, $Target) -Wait -PassThru -WindowStyle Hidden
    if ($p.ExitCode -ne 0 -or -not (Test-Path -LiteralPath $Link)) {
        throw "mklink /J non riuscito (exit $($p.ExitCode)) per $Link"
    }
}

function Remove-DirectoryJunction {
    param([string]$Link)
    if (-not (Test-Path -LiteralPath $Link)) { return }
    $item = Get-Item -LiteralPath $Link -Force
    if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -eq 0) { return }
    $p = Start-Process -FilePath "$env:SystemRoot\System32\cmd.exe" -ArgumentList @('/c', 'rmdir', $Link) -Wait -PassThru -WindowStyle Hidden
    if ($p.ExitCode -ne 0) { throw "rmdir del junction non riuscito: $Link" }
}
