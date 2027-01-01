[CmdletBinding()]
param(
    [string]$OutputDir,
    [string]$GodotPath,
    [string]$UnityEditorPath,
    [string]$RainPassPlayer,
    [switch]$BuildRainPass,
    [switch]$SkipBBads,
    [switch]$SkipTrunkDuel,
    [switch]$SkipRainPass,
    [int]$TimeoutSeconds = 180
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

Add-Type -AssemblyName System.Drawing

$repoRoot = Split-Path -Parent $PSScriptRoot
if (-not $OutputDir) {
    $runId = Get-Date -Format 'yyyyMMdd-HHmmss'
    $OutputDir = Join-Path $repoRoot "artifacts/VisualReview/$runId"
}
New-Item -ItemType Directory -Path $OutputDir -Force | Out-Null
$OutputDir = (Get-Item -LiteralPath $OutputDir).FullName

function Resolve-GodotExecutable {
    param([string]$Explicit)
    if ($Explicit) { return (Get-Item -LiteralPath $Explicit).FullName }
    $candidates = @(
        (Join-Path $repoRoot 'artifacts/tools/godot/Godot_v4.5.2-stable_mono_win64/Godot_v4.5.2-stable_mono_win64_console.exe'),
        (Join-Path $repoRoot 'artifacts/tools/godot/Godot_v4.5.2-stable_mono_win64/Godot_v4.5.2-stable_mono_win64.exe')
    )
    foreach ($candidate in $candidates) {
        if (Test-Path -LiteralPath $candidate -PathType Leaf) { return $candidate }
    }
    throw 'Godot 4.5.2 .NET executable not found. Pass -GodotPath.'
}

function Resolve-LatestRainPassPlayer {
    param([string]$Explicit)
    if ($Explicit) { return (Get-Item -LiteralPath $Explicit).FullName }
    $searchRoot = Join-Path $repoRoot 'artifacts/game-unity/RainPass'
    if (Test-Path -LiteralPath $searchRoot -PathType Container) {
        $latest = Get-ChildItem -LiteralPath $searchRoot -Filter 'RainPass.exe' -Recurse -File -ErrorAction SilentlyContinue |
            Sort-Object LastWriteTimeUtc -Descending |
            Select-Object -First 1
        if ($latest) { return $latest.FullName }
    }
    return $null
}

function Invoke-TimedProcess {
    param(
        [string]$FilePath,
        [string[]]$Arguments,
        [string]$Label,
        [int]$TimeoutSec
    )
    Write-Host "[$Label] Launching: $FilePath $($Arguments -join ' ')"
    $proc = Start-Process -FilePath $FilePath -ArgumentList $Arguments -PassThru -NoNewWindow
    $null = $proc.Handle
    if (-not $proc.WaitForExit($TimeoutSec * 1000)) {
        try { $proc.Kill() } catch {}
        throw "[$Label] Timed out after ${TimeoutSec}s."
    }
    $proc.WaitForExit()
    if ($proc.ExitCode -ne 0) {
        throw "[$Label] Exited with code $($proc.ExitCode)."
    }
}

function Measure-FrameQuality {
    param(
        [string]$Path,
        [string]$Game,
        [string]$ShotName
    )
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) {
        return [ordered]@{
            game = $Game
            shot = $ShotName
            path = $Path
            passed = $false
            reason = 'Missing screenshot file'
        }
    }

    $bmp = [System.Drawing.Bitmap]::new($Path)
    try {
        $w = $bmp.Width
        $h = $bmp.Height
        $stepX = [Math]::Max(1, [int]($w / 160))
        $stepY = [Math]::Max(1, [int]($h / 90))
        $lumSum = 0.0
        $lumSqSum = 0.0
        $count = 0
        $magentaCount = 0
        $buckets = New-Object 'System.Collections.Generic.HashSet[int]'

        for ($y = 0; $y -lt $h; $y += $stepY) {
            for ($x = 0; $x -lt $w; $x += $stepX) {
                $px = $bmp.GetPixel($x, $y)
                $lum = 0.2126 * $px.R + 0.7152 * $px.G + 0.0722 * $px.B
                $lumSum += $lum
                $lumSqSum += ($lum * $lum)
                $count++
                if ($px.R -gt 220 -and $px.G -lt 35 -and $px.B -gt 220) {
                    $magentaCount++
                }
                $bucket = (([int]($px.R / 16)) -shl 8) -bor (([int]($px.G / 16)) -shl 4) -bor ([int]($px.B / 16))
                [void]$buckets.Add($bucket)
            }
        }

        $meanLum = $lumSum / [Math]::Max(1, $count)
        $variance = [Math]::Max(0.0, ($lumSqSum / [Math]::Max(1, $count)) - ($meanLum * $meanLum))
        $stdDev = [Math]::Sqrt($variance)
        $magentaPct = ($magentaCount * 100.0) / [Math]::Max(1, $count)
        $reasons = New-Object 'System.Collections.Generic.List[string]'

        if ($w -lt 1280 -or $h -lt 720) { $reasons.Add("Resolution ${w}x${h} below 1280x720") }
        if ($stdDev -lt 18.0) { $reasons.Add("Low contrast/flat frame (stdDev=$([Math]::Round($stdDev, 2)))") }
        if ($buckets.Count -lt 48) { $reasons.Add("Low color richness (buckets=$($buckets.Count))") }
        if ($magentaPct -gt 0.10) { $reasons.Add("Broken shader magenta pixels detected ($([Math]::Round($magentaPct, 3))%)") }

        return [ordered]@{
            game = $Game
            shot = $ShotName
            path = $Path
            width = $w
            height = $h
            meanLuminance = [Math]::Round($meanLum, 2)
            luminanceStdDev = [Math]::Round($stdDev, 2)
            colorBuckets = $buckets.Count
            magentaPercent = [Math]::Round($magentaPct, 4)
            passed = ($reasons.Count -eq 0)
            reason = if ($reasons.Count -eq 0) { 'OK' } else { ($reasons -join '; ') }
        }
    }
    finally {
        $bmp.Dispose()
    }
}

$results = New-Object 'System.Collections.Generic.List[object]'
$godot = $null
if (-not $SkipBBads -or -not $SkipTrunkDuel) {
    $godot = Resolve-GodotExecutable -Explicit $GodotPath
}

if (-not $SkipBBads) {
    $bbadsProj = Join-Path $repoRoot 'games/BBads/client/Godot'
    Invoke-TimedProcess -FilePath 'dotnet' -Arguments @('build', (Join-Path $bbadsProj 'BBads.Client.csproj'), '-c', 'Debug', '--nologo') -Label 'BBads Build' -TimeoutSec $TimeoutSeconds
    Invoke-TimedProcess -FilePath $godot -Arguments @('--path', $bbadsProj, '--', "--capture-frames=$OutputDir") -Label 'BBads GPU Capture' -TimeoutSec $TimeoutSeconds
    $results.Add((Measure-FrameQuality -Path (Join-Path $OutputDir 'bbads-shop-1280x720.png') -Game 'BBads' -ShotName 'Shop'))
    $results.Add((Measure-FrameQuality -Path (Join-Path $OutputDir 'bbads-battle-1280x720.png') -Game 'BBads' -ShotName 'Battle'))
}

if (-not $SkipTrunkDuel) {
    $tdProj = Join-Path $repoRoot 'games/TrunkDuel/client/Godot'
    Invoke-TimedProcess -FilePath 'dotnet' -Arguments @('build', (Join-Path $tdProj 'TrunkDuel.Godot.csproj'), '-c', 'Debug', '--nologo') -Label 'TrunkDuel Build' -TimeoutSec $TimeoutSeconds
    Invoke-TimedProcess -FilePath $godot -Arguments @('--path', $tdProj, '--', "--capture-frames=$OutputDir") -Label 'TrunkDuel GPU Capture' -TimeoutSec $TimeoutSeconds
    $results.Add((Measure-FrameQuality -Path (Join-Path $OutputDir 'trunkduel-prep-1280x720.png') -Game 'TrunkDuel' -ShotName 'Prep'))
    $results.Add((Measure-FrameQuality -Path (Join-Path $OutputDir 'trunkduel-combat-1280x720.png') -Game 'TrunkDuel' -ShotName 'Combat'))
    $results.Add((Measure-FrameQuality -Path (Join-Path $OutputDir 'trunkduel-campaign-1280x720.png') -Game 'TrunkDuel' -ShotName 'Campaign'))
}

if (-not $SkipRainPass) {
    if ($BuildRainPass) {
        if (-not $UnityEditorPath) { throw '-BuildRainPass requires -UnityEditorPath.' }
        & (Join-Path $PSScriptRoot 'verify-game-unity.ps1') -Name RainPass -EditorPath $UnityEditorPath `
            -BuildScene 'Assets/Scenes/ShowcaseHub.unity' -PlayerTarget Windows64 `
            -AdditionalBuildScenes @('Assets/Scenes/CombatShowcase.unity','Assets/Scenes/RainPassCamp.unity','Assets/Scenes/RainPassRaid.unity','Assets/Scenes/RainPassCoopExpedition.unity') `
            -TimeoutSeconds 600
    }
    $playerExe = Resolve-LatestRainPassPlayer -Explicit $RainPassPlayer
    if (-not $playerExe) {
        throw 'RainPass Windows64 Player not found. Pass -RainPassPlayer <exe> or -BuildRainPass -UnityEditorPath <Unity.exe>.'
    }
    Invoke-TimedProcess -FilePath $playerExe -Arguments @('-screen-width', '1280', '-screen-height', '720', '-screen-fullscreen', '0', '-visual-capture', $OutputDir) -Label 'RainPass D3D11 Capture' -TimeoutSec $TimeoutSeconds
    $results.Add((Measure-FrameQuality -Path (Join-Path $OutputDir 'rainpass-lobby-1280x720.png') -Game 'RainPass' -ShotName 'Lobby'))
    $results.Add((Measure-FrameQuality -Path (Join-Path $OutputDir 'rainpass-combat-1280x720.png') -Game 'RainPass' -ShotName 'Combat'))
    $results.Add((Measure-FrameQuality -Path (Join-Path $OutputDir 'rainpass-rainlane-1280x720.png') -Game 'RainPass' -ShotName 'RainLane'))
}

$allPassed = ($results.Count -gt 0) -and (@($results | Where-Object { -not $_.passed }).Count -eq 0)
$report = [ordered]@{
    timestamp = (Get-Date).ToString('o')
    outputDir = $OutputDir
    passed = $allPassed
    frames = $results
}

$jsonPath = Join-Path $OutputDir 'visual-quality-report.json'
$report | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $jsonPath -Encoding UTF8

$mdLines = New-Object 'System.Collections.Generic.List[string]'
$mdLines.Add('# Real GPU Visual Quality Gate Report')
$mdLines.Add('')
$mdLines.Add("- Output directory: ``$OutputDir``")
$mdLines.Add("- Pixel gate status: **$(if ($allPassed) { 'PASSED' } else { 'FAILED' })**")
$mdLines.Add('')
$mdLines.Add('| Game | Shot | Resolution | Mean Lum | Contrast (StdDev) | Color Buckets | Magenta % | Gate |')
$mdLines.Add('| --- | --- | --- | ---: | ---: | ---: | ---: | --- |')
foreach ($r in $results) {
    $res = if ($r.Contains('width')) { "$($r.width)x$($r.height)" } else { 'n/a' }
    $lum = if ($r.Contains('meanLuminance')) { $r.meanLuminance } else { '-' }
    $std = if ($r.Contains('luminanceStdDev')) { $r.luminanceStdDev } else { '-' }
    $col = if ($r.Contains('colorBuckets')) { $r.colorBuckets } else { '-' }
    $mag = if ($r.Contains('magentaPercent')) { "$($r.magentaPercent)%" } else { '-' }
    $status = if ($r.passed) { 'PASS' } else { "FAIL ($($r.reason))" }
    $mdLines.Add("| $($r.game) | $($r.shot) | $res | $lum | $std | $col | $mag | $status |")
}
$mdLines.Add('')
$mdLines.Add('## Mandatory Multimodal / Human Inspection Checklist')
$mdLines.Add('- Inspect every PNG above visually (never rely on automated pixel heuristics alone).')
$mdLines.Add('- Confirm zero clipped/overlapping UI text, zero missing/placeholder artwork, crisp silhouette readability, and genre-benchmark visual cohesion.')
$mdPath = Join-Path $OutputDir 'review.md'
$mdLines -join "`r`n" | Set-Content -LiteralPath $mdPath -Encoding UTF8

Write-Host "Visual quality report written: $mdPath"
if (-not $allPassed) {
    throw "Visual quality gate failed. Inspect $mdPath"
}
Write-Host 'VISUAL_QUALITY_GATE_PASSED'
