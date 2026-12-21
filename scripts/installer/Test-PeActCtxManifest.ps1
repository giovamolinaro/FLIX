#requires -Version 5.1
param(
    [Parameter(Mandatory = $true)][string]$FlixExe,
    [string]$EvidencePath,
    [ValidateSet('expectSuccess', 'expectFailure', 'observeOnly')]
    [string]$Mode = 'observeOnly'
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $FlixExe)) { throw "Flix.exe assente: $FlixExe" }
if (-not ([System.Management.Automation.PSTypeName]'FlixPeActCtxNative').Type) {
    Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class FlixPeActCtxNative {
    public const uint ACTCTX_FLAG_RESOURCE_NAME_VALID = 0x8;
    public static readonly IntPtr INVALID_HANDLE_VALUE = new IntPtr(-1);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 8)]
    public struct ACTCTX {
        public int cbSize;
        public uint dwFlags;
        public string lpSource;
        public ushort wProcessorArchitecture;
        public ushort wLangId;
        public string lpAssemblyDirectory;
        public string lpResourceName;
        public string lpApplicationName;
        public IntPtr hModule;
    }
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern IntPtr CreateActCtxW(ref ACTCTX pActCtx);
    [DllImport("kernel32.dll")]
    public static extern void ReleaseActCtx(IntPtr hActCtx);
    public static int ActCtxStructSize { get { return Marshal.SizeOf(typeof(ACTCTX)); } }
}
"@
}
$ctx = New-Object FlixPeActCtxNative+ACTCTX
$ctx.cbSize = [FlixPeActCtxNative]::ActCtxStructSize
$ctx.dwFlags = [FlixPeActCtxNative]::ACTCTX_FLAG_RESOURCE_NAME_VALID
$ctx.lpSource = (Resolve-Path -LiteralPath $FlixExe).Path
$ctx.lpResourceName = '#1'
$handle = [FlixPeActCtxNative]::CreateActCtxW([ref]$ctx)
$lastErr = [Runtime.InteropServices.Marshal]::GetLastWin32Error()
$invalid = [FlixPeActCtxNative]::INVALID_HANDLE_VALUE
$created = ($handle -ne [IntPtr]::Zero -and $handle -ne $invalid)
if ($created) { [FlixPeActCtxNative]::ReleaseActCtx($handle) | Out-Null }
$pass = $true
$note = $null
switch ($Mode) {
    'expectSuccess' {
        $pass = $created
        if (-not $pass) { $note = "CreateActCtxW atteso OK; GetLastError=$lastErr" }
    }
    'expectFailure' {
        $pass = -not $created
        if (-not $pass) {
            $note = 'CreateActCtxW ha avuto successo sul PE difettoso: il test non riproduce Event ID 72 SideBySide in questa macchina.'
        }
    }
    default {
        $pass = $true
    }
}
$result = [pscustomobject]@{
    flixExe = $FlixExe
    mode = $Mode
    createActCtxSucceeded = $created
    getLastError = $lastErr
    invalidHandleChecked = ($handle -eq $invalid -or $created)
    pass = $pass
    limitationNote = $note
}
if ($EvidencePath) {
    New-Item -ItemType Directory -Path (Split-Path $EvidencePath -Parent) -Force | Out-Null
    $result | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $EvidencePath -Encoding UTF8
}
if ($Mode -ne 'observeOnly' -and -not $pass) {
    if ($note) { Write-Warning $note }
    throw 'Test CreateActCtxW: FAIL'
}
Write-Output "ACTCTX_PASS created=$created err=$lastErr mode=$Mode"