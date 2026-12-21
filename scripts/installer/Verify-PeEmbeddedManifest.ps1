#requires -Version 5.1
param(
    [Parameter(Mandatory = $true)][string]$FlixExe,
    [string]$EvidencePath,
    [string]$ExpectedPublisher = '',
    [string]$ExpectedPackageName = '',
    [string]$ExpectedApplicationId = '',
    [switch]$RunActCtx,
    [ValidateSet('expectSuccess', 'expectFailure', 'observeOnly')]
    [string]$ActCtxMode = 'expectSuccess',
    [string]$MtExe = 'C:\Program Files (x86)\Windows Kits\10\bin\10.0.26100.0\x64\mt.exe'
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $FlixExe)) { throw "Flix.exe assente: $FlixExe" }
if (-not (Test-Path -LiteralPath $MtExe)) {
    $found = Get-ChildItem -Path 'C:\Program Files (x86)\Windows Kits\10\bin' -Recurse -Filter 'mt.exe' -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -match '\\x64\\' } | Select-Object -First 1
    if ($found) { $MtExe = $found.FullName } else { throw "mt.exe assente: $MtExe" }
}
$extracted = Join-Path ([IO.Path]::GetTempPath()) ('flix-pe-manifest-' + [Guid]::NewGuid().ToString('N') + '.xml')
try {
    $arg = '-nologo -inputresource:"{0};#1" -out:"{1}"' -f $FlixExe, $extracted
    cmd.exe /c "`"$MtExe`" $arg"
    if ($LASTEXITCODE -ne 0) { throw "mt.exe exit $LASTEXITCODE" }
    if (-not (Test-Path -LiteralPath $extracted)) { throw 'Estrazione manifest PE fallita.' }
    [xml]$doc = Get-Content -LiteralPath $extracted
    $nsMsix = 'urn:schemas-microsoft-com:msix.v1'
    $nsAsmV1 = 'urn:schemas-microsoft-com:asm.v1'
    $nsAsmV3 = 'urn:schemas-microsoft-com:asm.v3'
    $nsWin = 'http://schemas.microsoft.com/SMI/2016/WindowsSettings'
    $nsMgr = New-Object System.Xml.XmlNamespaceManager($doc.NameTable)
    $nsMgr.AddNamespace('asm', $nsAsmV1)
    $nsMgr.AddNamespace('asm3', $nsAsmV3)
    $nsMgr.AddNamespace('msix', $nsMsix)
    $allMsix = $doc.SelectNodes('//msix:msix', $nsMgr)
    if ($allMsix.Count -eq 0) { $allMsix = $doc.SelectNodes("//*[local-name()='msix' and namespace-uri()='$nsMsix']") }
    $msix = if ($allMsix.Count -gt 0) { $allMsix.Item(0) } else { $null }
    $exec = $doc.SelectSingleNode("//*[local-name()='requestedExecutionLevel']")
    $dpi = $doc.SelectSingleNode("//*[local-name()='dpiAwareness' and namespace-uri()='$nsWin']")
    $longPath = $doc.SelectSingleNode("//*[local-name()='longPathAware' and namespace-uri()='$nsWin']")
    $app = $doc.SelectSingleNode('//asm3:application', $nsMgr)
    if (-not $app) { $app = $doc.SelectSingleNode("//*[local-name()='application' and namespace-uri()='$nsAsmV3']") }
    $parentOk = $false
    if ($msix -and $msix.ParentNode) {
        $p = $msix.ParentNode
        $parentOk = ($p.LocalName -eq 'assembly') -and ($p.NamespaceURI -eq $nsAsmV1)
    }
    $checks = @{
        asInvoker = ($exec -and $exec.GetAttribute('level') -eq 'asInvoker')
        uiAccessFalse = ($exec -and $exec.GetAttribute('uiAccess') -eq 'false')
        perMonitorV2 = ($dpi -and $dpi.InnerText.Trim() -eq 'PerMonitorV2')
        longPathAware = ($longPath -and $longPath.InnerText.Trim() -eq 'true')
        msixPresent = ($null -ne $msix)
        msixCountOne = ($allMsix.Count -eq 1)
        msixParentIsAssemblyV1 = $parentOk
        applicationAsmV3 = ($null -ne $app)
        noDuplicateMsix = ($allMsix.Count -le 1)
    }
    $attrs = @{}
    if ($msix) {
        $attrs.publisher = $msix.GetAttribute('publisher')
        $attrs.packageName = $msix.GetAttribute('packageName')
        $attrs.applicationId = $msix.GetAttribute('applicationId')
        $checks.msixNamespaceV1 = ($msix.NamespaceURI -eq $nsMsix)
        if ($ExpectedPublisher) { $checks.publisherMatch = ($attrs.publisher -eq $ExpectedPublisher) }
        if ($ExpectedPackageName) { $checks.packageNameMatch = ($attrs.packageName -eq $ExpectedPackageName) }
        if ($ExpectedApplicationId) { $checks.applicationIdMatch = ($attrs.applicationId -eq $ExpectedApplicationId) }
    }
    $expectMsix = [bool]$ExpectedApplicationId
    $pass = $checks.asInvoker -and $checks.uiAccessFalse -and $checks.perMonitorV2 -and $checks.longPathAware -and ($checks.msixPresent -eq $expectMsix)
    if ($expectMsix) {
        $pass = $pass -and $checks.msixCountOne -and $checks.msixParentIsAssemblyV1 -and $checks.applicationAsmV3 `
            -and $checks.noDuplicateMsix -and $checks.msixNamespaceV1 `
            -and $checks.publisherMatch -and $checks.packageNameMatch -and $checks.applicationIdMatch
    }
    $actCtx = $null
    if ($RunActCtx -or $expectMsix) {
        $actCtxEvidence = $null
        if ($EvidencePath) { $actCtxEvidence = $EvidencePath -replace '\.json$', '-actctx.json' }
        & (Join-Path $PSScriptRoot 'Test-PeActCtxManifest.ps1') -FlixExe $FlixExe -EvidencePath $actCtxEvidence -Mode $ActCtxMode 2>&1 | Out-Null
        if ($ActCtxMode -ne 'observeOnly' -and $LASTEXITCODE -ne 0) { $pass = $false }
        if ($actCtxEvidence -and (Test-Path -LiteralPath $actCtxEvidence)) {
            $actCtx = Get-Content -LiteralPath $actCtxEvidence -Raw | ConvertFrom-Json
            if ($ActCtxMode -eq 'expectSuccess' -and -not $actCtx.createActCtxSucceeded) { $pass = $false }
            if ($ActCtxMode -eq 'expectFailure' -and $actCtx.createActCtxSucceeded) {
                $checks.actCtxNegativeLimitation = $actCtx.limitationNote
            }
        }
    }
    $result = [pscustomobject]@{
        flixExe = $FlixExe
        flixSha256 = (Get-FileHash -LiteralPath $FlixExe -Algorithm SHA256).Hash
        extractedManifest = $extracted
        extractedXml = ([IO.File]::ReadAllText($extracted))
        msixAttributes = $attrs
        msixParent = if ($msix) { $msix.ParentNode.LocalName } else { $null }
        checks = $checks
        actCtx = $actCtx
        pass = $pass
    }
    if ($EvidencePath) {
        New-Item -ItemType Directory -Path (Split-Path $EvidencePath -Parent) -Force | Out-Null
        $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $EvidencePath -Encoding UTF8
        Copy-Item -LiteralPath $extracted -Destination ($EvidencePath -replace '\.json$', '.xml') -Force
    }
    if (-not $pass) { throw 'Verifica manifest PE incorporato: FAIL' }
    Write-Output 'PE_EMBEDDED_MANIFEST_PASS'
}
finally {
    if (Test-Path -LiteralPath $extracted) { Remove-Item -LiteralPath $extracted -Force -ErrorAction SilentlyContinue }
}