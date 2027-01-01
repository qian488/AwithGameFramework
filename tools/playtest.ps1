[CmdletBinding()]
param(
    [ValidatePattern('^[A-Za-z][A-Za-z0-9_]*$')][string]$Name = 'Test',
    [string]$EditorPath,
    [switch]$WithUnity,
    [string]$OutputDirectory,
    [string]$PlayerPath,
    [string]$Scenario
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

function Read-PlaytestEvidence([string]$Path) {
    if (!(Test-Path -LiteralPath $Path -PathType Leaf)) { throw "Playtest evidence was not generated: $Path" }
    $evidence = [IO.File]::ReadAllText($Path)
    if ([string]::IsNullOrWhiteSpace($evidence)) { throw "Playtest evidence is empty: $Path" }
    return $evidence.TrimEnd()
}

function Publish-Digest([string]$Path, [string]$Content) {
    $temporary = "$Path.$runId.tmp"
    try {
        [IO.File]::WriteAllText($temporary, $Content, [Text.UTF8Encoding]::new($false))
        if (![IO.File]::Exists($Path)) {
            try { [IO.File]::Move($temporary, $Path); return }
            catch [IO.IOException] { if (![IO.File]::Exists($Path)) { throw } }
        }
        [IO.File]::Replace($temporary, $Path, [NullString]::Value)
    }
    finally {
        if ([IO.File]::Exists($temporary)) { [IO.File]::Delete($temporary) }
    }
}

$repository = Split-Path -Parent $PSScriptRoot
$configuration = Join-Path $repository "games/$Name/playtest.json"
if (Test-Path -LiteralPath $configuration -PathType Leaf) {
    if ($WithUnity) { throw 'Use -EditorPath or -PlayerPath for a game with playtest.json.' }
    & (Join-Path $PSScriptRoot 'workspace-playtest.ps1') -Name $Name -EditorPath $EditorPath `
        -PlayerPath $PlayerPath -Scenario $Scenario -OutputDirectory $OutputDirectory
    return
}
if ($PlayerPath -or $Scenario) { throw '-PlayerPath and -Scenario require a game with playtest.json.' }
$appTests = Join-Path $repository "games/$Name/tests/$Name.Application.Tests/$Name.Application.Tests.csproj"
if (!(Test-Path -LiteralPath $appTests -PathType Leaf)) { throw "Application tests project not found: $appTests" }
if ($WithUnity) {
    if (!$EditorPath) { $EditorPath = $env:AWITH_UNITY_EDITOR }
    if ([string]::IsNullOrWhiteSpace($EditorPath)) { throw '-WithUnity requires -EditorPath <Unity executable> or AWITH_UNITY_EDITOR.' }
    if (!(Test-Path -LiteralPath $EditorPath -PathType Leaf)) { throw "Unity editor executable was not found at: $EditorPath" }
    $EditorPath = (Get-Item -LiteralPath $EditorPath).FullName
}

$runId = (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)
$digestRoot = Join-Path $repository 'artifacts/PlaytestDigest'
$runDir = Join-Path $digestRoot $runId
$digestDir = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else { $runDir }
$latestPath = Join-Path $digestRoot 'latest.md'
[IO.Directory]::CreateDirectory($runDir) | Out-Null
Write-Host "Playtest evidence: $runDir"

$previousEnv = $env:AWITH_PLAYTEST_DIGEST_DIR
$env:AWITH_PLAYTEST_DIGEST_DIR = $runDir
try {
    Write-Host "=== L1: Headless Persona, Meta Balance Delta & PvP Ladder Suite ($Name) ==="
    $testResults = 'l1-tests.trx'
    $testResultsPath = Join-Path $runDir $testResults
    $filter = 'FullyQualifiedName~PersonaPlaytest|FullyQualifiedName~IndustryBalanceAuditTests|FullyQualifiedName~PvpDifficultyLadderTests'
    & dotnet test $appTests -c Release --filter $filter --logger "trx;LogFileName=$testResults" --results-directory $runDir
    if ($LASTEXITCODE -ne 0) {
        throw "L1 Persona / Industry Balance / PvP Ladder suite failed (exit $LASTEXITCODE). See $testResultsPath"
    }
    $results = [xml](Read-PlaytestEvidence $testResultsPath)
    $counters = $results.SelectSingleNode("/*[local-name()='TestRun']/*[local-name()='ResultSummary']/*[local-name()='Counters']")
    if (!$counters -or [int]$counters.GetAttribute('executed') -le 0 -or [int]$counters.GetAttribute('passed') -le 0 -or [int]$counters.GetAttribute('failed') -gt 0) {
        throw "No successful L1 test run was recorded. Check the test filter and results at $testResultsPath"
    }
    $l1Reports = [ordered]@{
        'L1 · Persona Balance & Zero-Softlock Matrix' = 'l1-persona-summary.md'
        'Industry Meta & Build Balance Delta' = 'industry-balance-summary.md'
        'PvP 3-Tier Bot Difficulty Ladders' = 'pvp-ladder-summary.md'
    }
    $l1Evidence = foreach ($report in $l1Reports.GetEnumerator()) {
        "## $($report.Key)"
        ''
        Read-PlaytestEvidence (Join-Path $runDir $report.Value)
        ''
    }

    $unityStatus = 'Skipped (use -WithUnity with -EditorPath or AWITH_UNITY_EDITOR)'
    $l2Evidence = "_$($unityStatus)_"
    if ($WithUnity) {
        Write-Host "=== L2/L3: Unity Real-Engine Game-Feel Telemetry Suite ($Name) ==="
        & (Join-Path $PSScriptRoot 'verify-game-unity.ps1') -Name $Name -EditorPath $EditorPath -RunTests -TestMode PlayMode -TestFilter 'Test.Client.Tests.BoutiqueGameFeelTelemetryTests'
        if ($LASTEXITCODE -ne 0) {
            throw "L2/L3 Unity Game-Feel telemetry suite failed (exit $LASTEXITCODE)."
        }
        $l2Evidence = Read-PlaytestEvidence (Join-Path $runDir 'l2-gamefeel-summary.md')
        $unityStatus = 'PASSED (BoutiqueGameFeelTelemetryTests)'
    }

    $digestPath = Join-Path $digestDir 'digest.md'
    $lines = @(
        "# Automated Playtest Digest ($Name)"
        ''
        "- Generated: $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss zzz')"
        "- Run ID: ``$runId``"
        '- L1 Headless Persona Bots, Balance Delta & PvP Ladders: **PASSED**'
        "- L2/L3 Unity Game-Feel Telemetry: **$unityStatus**"
        ''
        $l1Evidence
        '## L2/L3 · Real-Engine Game-Feel Telemetry'
        ''
        $l2Evidence
        ''
        '## Interpreting the results'
        ''
        '- PASS means the configured automated thresholds were met. Check first-clear and progress distributions to locate friction when the full-campaign win rate is low.'
        '- Simulated seconds describe the test model. Player onboarding, physical controls, and effective playtime require separate human playtest evidence.'
    )
    $content = ($lines -join [Environment]::NewLine) + [Environment]::NewLine
    Publish-Digest (Join-Path $runDir 'digest.md') $content
    if ($digestDir -ne $runDir) {
        [IO.Directory]::CreateDirectory($digestDir) | Out-Null
        foreach ($file in Get-ChildItem -LiteralPath $runDir -File | Where-Object Name -ne 'digest.md') {
            Copy-Item -LiteralPath $file.FullName -Destination $digestDir -Force
        }
        Publish-Digest $digestPath $content
    }
    Publish-Digest $latestPath $content
    Write-Host "Playtest digest written: $digestPath"
    Write-Host "Latest digest updated:   $latestPath"
}
finally {
    $env:AWITH_PLAYTEST_DIGEST_DIR = $previousEnv
}
