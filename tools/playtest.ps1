[CmdletBinding()]
param(
    [ValidatePattern('^[A-Za-z][A-Za-z0-9_]*$')][string]$Name = 'Test',
    [string]$EditorPath,
    [switch]$WithUnity,
    [string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$repository = Split-Path -Parent $PSScriptRoot
$runId = (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)
$digestDir = if ($OutputDirectory) {
    [IO.Path]::GetFullPath($OutputDirectory)
} else {
    Join-Path $repository "artifacts/PlaytestDigest/$runId"
}
$latestPath = Join-Path $repository 'artifacts/PlaytestDigest/latest.md'
[IO.Directory]::CreateDirectory($digestDir) | Out-Null

$previousEnv = $env:AWITH_PLAYTEST_DIGEST_DIR
$env:AWITH_PLAYTEST_DIGEST_DIR = $digestDir
try {
    Write-Host "=== L1: Headless Persona Monte-Carlo Balance Suite ($Name) ==="
    $appTests = Join-Path $repository "games/$Name/tests/$Name.Application.Tests/$Name.Application.Tests.csproj"
    if (-not (Test-Path -LiteralPath $appTests -PathType Leaf)) {
        throw "Application tests project not found: $appTests"
    }

    & dotnet test $appTests -c Release --filter "FullyQualifiedName~PersonaPlaytest"
    if ($LASTEXITCODE -ne 0) {
        throw "L1 Persona Playtest suite failed (exit $LASTEXITCODE)."
    }

    $unityStatus = 'Skipped (pass -WithUnity -EditorPath <Unity.exe> to run real-engine L2/L3 telemetry)'
    if ($WithUnity) {
        if (-not $EditorPath) {
            throw '-WithUnity requires -EditorPath <Unity.exe>.'
        }
        Write-Host "=== L2/L3: Unity Real-Engine Game-Feel Telemetry Suite ($Name) ==="
        & (Join-Path $PSScriptRoot 'verify-game-unity.ps1') `
            -Name $Name `
            -EditorPath $EditorPath `
            -RunTests `
            -TestMode PlayMode `
            -TestFilter 'Test.Client.Tests.BoutiqueGameFeelTelemetryTests'
        if ($LASTEXITCODE -ne 0) {
            throw "L2/L3 Unity Game-Feel telemetry suite failed (exit $LASTEXITCODE)."
        }
        $unityStatus = 'PASSED (BoutiqueGameFeelTelemetryTests)'
    }

    # Build L4 1-Minute Executive Playtest Digest
    $l1Path = Join-Path $digestDir 'l1-persona-summary.md'
    $l2Path = Join-Path $digestDir 'l2-gamefeel-summary.md'
    $digestPath = Join-Path $digestDir 'digest.md'

    $lines = New-Object System.Collections.Generic.List[string]
    $lines.Add("# Automated Playtest Digest ($Name)")
    $lines.Add('')
    $lines.Add("- Generated: $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss zzz')")
    $lines.Add("- Run ID: ``$runId``")
    $lines.Add("- L1 Headless Persona Bots: **PASSED**")
    $lines.Add("- L2/L3 Unity Game-Feel Telemetry: **$unityStatus**")
    $lines.Add('')
    $lines.Add('## L1 · Persona Balance & Zero-Softlock Matrix')
    $lines.Add('')
    if (Test-Path -LiteralPath $l1Path -PathType Leaf) {
        foreach ($line in (Get-Content -LiteralPath $l1Path -Encoding UTF8)) {
            $lines.Add($line)
        }
    } else {
        $lines.Add('_No L1 persona summary generated._')
    }

    $lines.Add('')
    $lines.Add('## L2/L3 · Real-Engine Game-Feel Telemetry')
    $lines.Add('')
    if (Test-Path -LiteralPath $l2Path -PathType Leaf) {
        foreach ($line in (Get-Content -LiteralPath $l2Path -Encoding UTF8)) {
            $lines.Add($line)
        }
    } else {
        $lines.Add("_${unityStatus}_")
    }

    $lines.Add('')
    $lines.Add('## Actionable Next Gate')
    $lines.Add('')
    $lines.Add('- All automated balance gates and soft-lock checks passed; no manual playtest block required for routine code iteration.')
    $lines.Add('- Escalate to human taste review only on milestone transitions or when any gate flips to `FAIL`.')

    $content = ($lines -join [Environment]::NewLine) + [Environment]::NewLine
    [IO.File]::WriteAllText($digestPath, $content, [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText($latestPath, $content, [Text.UTF8Encoding]::new($false))

    Write-Host "Playtest digest written: $digestPath"
    Write-Host "Latest digest updated:   $latestPath"
}
finally {
    $env:AWITH_PLAYTEST_DIGEST_DIR = $previousEnv
}
