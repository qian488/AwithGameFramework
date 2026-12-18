[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',
    [switch]$StaticOnly,
    [switch]$CheckFormat
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$repositoryRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$suitesRoot = Join-Path $repositoryRoot 'suites'
$solutionPath = Join-Path $suitesRoot 'AwithGameFrame.Suites.sln'

function Invoke-DotNet {
    param([string[]]$Arguments)
    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet $($Arguments -join ' ') failed with exit code $LASTEXITCODE."
    }
}

function Read-Json {
    param([string]$Path)
    return Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json
}

Write-Host 'Checking Layer 4 one-way dependency boundaries...'
foreach ($protectedDir in @('src', 'adapters', 'samples', 'tools')) {
    $dirPath = Join-Path $repositoryRoot $protectedDir
    if (-not (Test-Path -LiteralPath $dirPath -PathType Container)) { continue }
    foreach ($proj in Get-ChildItem -LiteralPath $dirPath -Recurse -Filter '*.csproj' -File) {
        if ($proj.FullName -match '[\\/](bin|obj)[\\/]') { continue }
        $raw = [IO.File]::ReadAllText($proj.FullName)
        if ($raw -match 'AwithGameFrame\.Simulation|AwithGameFrame\.Server\.Cluster|[\\/]suites[\\/]') {
            throw "Layer 1-3 project must not reference Layer 4 suites: $($proj.FullName)"
        }
    }
    foreach ($asmdef in Get-ChildItem -LiteralPath $dirPath -Recurse -Filter '*.asmdef' -File) {
        $raw = [IO.File]::ReadAllText($asmdef.FullName)
        if ($raw -match 'AwithGameFrame\.Simulation|AwithGameFrame\.Server\.Cluster') {
            throw "Layer 1-3 asmdef must not reference Layer 4 suites: $($asmdef.FullName)"
        }
    }
}

Write-Host 'Checking AwithGameFrame.Simulation purity, UPM metadata, and version parity...'
$simDir = Join-Path $suitesRoot 'AwithGameFrame.Simulation'
$simRuntime = Join-Path $simDir 'Runtime'
$nonCodePattern = '(?s)/\*.*?\*/|//[^\r\n]*|@"(?:""|[^"])*"|"(?:\\.|[^"\\])*"|''(?:\\.|[^''\\])*'''
$forbiddenSimPattern = '\b(UnityEngine|UnityEditor|UniTask|Cysharp\.Threading\.Tasks|Godot|System\.Net)\b'
foreach ($csFile in Get-ChildItem -LiteralPath $simRuntime -Recurse -Filter '*.cs' -File) {
    $code = [regex]::Replace([IO.File]::ReadAllText($csFile.FullName), $nonCodePattern, ' ')
    if ($code -match $forbiddenSimPattern) {
        throw "Engine or network dependency in AwithGameFrame.Simulation source: $($csFile.FullName)"
    }
}

[xml]$simProj = Get-Content -LiteralPath (Join-Path $simDir 'AwithGameFrame.Simulation.csproj') -Raw
$simTfm = $simProj.SelectSingleNode('//PropertyGroup/TargetFramework')
if ($null -eq $simTfm -or $simTfm.InnerText.Trim() -cne 'netstandard2.1') {
    throw 'AwithGameFrame.Simulation must target netstandard2.1.'
}
foreach ($ref in $simProj.SelectNodes("//*[local-name()='ProjectReference']")) {
    $targetName = [IO.Path]::GetFileNameWithoutExtension($ref.GetAttribute('Include'))
    if ($targetName -cne 'AwithGameFrame.Core') {
        throw "AwithGameFrame.Simulation may only depend on AwithGameFrame.Core, found: $targetName"
    }
}

[xml]$rootBuildProps = Get-Content -LiteralPath (Join-Path $repositoryRoot 'Directory.Build.props') -Raw
$expectedVersion = $rootBuildProps.SelectSingleNode('//PropertyGroup/AwithPackageVersion').InnerText.Trim()
$simPackage = Read-Json (Join-Path $simDir 'package.json')
if ($simPackage.version -cne $expectedVersion) {
    throw "AwithGameFrame.Simulation package.json version mismatch: expected $expectedVersion, got $($simPackage.version)"
}
$simAsmdef = Read-Json (Join-Path $simRuntime 'AwithGameFrame.Simulation.asmdef')
if ($simAsmdef.noEngineReferences -ne $true) {
    throw 'AwithGameFrame.Simulation.asmdef must set noEngineReferences=true.'
}

$guids = @{}
foreach ($item in Get-ChildItem -LiteralPath $simDir -Recurse -Force) {
    $relativePath = $item.FullName.Substring($simDir.Length).TrimStart([char[]]'\/')
    if ($relativePath -match '(^|[\\/])\.[^\\/]*|(^|[\\/])[^\\/]*~([\\/]|$)') { continue }
    if ($relativePath -match '(^|[\\/])(bin|obj)([\\/]|$)') {
        throw "Build output inside UPM package directory: $($item.FullName)"
    }
    if ($item.Extension -eq '.meta') {
        $meta = Get-Content -LiteralPath $item.FullName -Raw
        if ($meta -notmatch '(?m)^guid:[ \t]*([a-fA-F0-9]{32})[ \t]*\r?$') {
            throw "Missing or invalid Unity GUID: $($item.FullName)"
        }
        $guid = $Matches[1]
        if ($guids.ContainsKey($guid)) {
            throw "Duplicate Unity GUID ${guid} in AwithGameFrame.Simulation."
        }
        $guids[$guid] = $item.FullName
        continue
    }
    if (-not $item.PSIsContainer -and $item.Extension -match '^\.(csproj|sln|slnx|suo|user|userprefs|tmp)$') { continue }
    if (-not (Test-Path -LiteralPath ($item.FullName + '.meta') -PathType Leaf)) {
        throw "AwithGameFrame.Simulation asset is missing .meta file: $($item.FullName)"
    }
}

Write-Host 'Checking AwithGameFrame.Server.Cluster server-only boundaries...'
$clusterDir = Join-Path $suitesRoot 'AwithGameFrame.Server.Cluster'
if ((Test-Path -LiteralPath (Join-Path $clusterDir 'package.json') -PathType Leaf) -or
    @(Get-ChildItem -LiteralPath $clusterDir -Recurse -Filter '*.asmdef' -File).Count -gt 0) {
    throw 'AwithGameFrame.Server.Cluster is server-only and must not ship Unity package.json or .asmdef files.'
}
[xml]$clusterProj = Get-Content -LiteralPath (Join-Path $clusterDir 'AwithGameFrame.Server.Cluster.csproj') -Raw
$clusterTfm = $clusterProj.SelectSingleNode('//PropertyGroup/TargetFramework')
if ($null -eq $clusterTfm -or $clusterTfm.InnerText.Trim() -notmatch '^net(8|9|10)\.0$') {
    throw 'AwithGameFrame.Server.Cluster must target modern .NET (net8.0+).'
}

if (-not (Test-Path -LiteralPath $solutionPath -PathType Leaf)) {
    throw "Missing Layer 4 suites solution: $solutionPath"
}

if ($StaticOnly) {
    if ($CheckFormat) {
        Invoke-DotNet -Arguments @('format', $solutionPath, '--verify-no-changes', '--severity', 'warn')
    }
    Write-Host 'Layer 4 suites static checks passed.'
    return
}

Push-Location $repositoryRoot
try {
    if ($CheckFormat) {
        Invoke-DotNet -Arguments @('format', $solutionPath, '--verify-no-changes', '--severity', 'warn')
    }
    Invoke-DotNet -Arguments @('build', $solutionPath, '--configuration', $Configuration, '--nologo')
    $resultsDirectory = Join-Path $repositoryRoot 'artifacts/TestResults'
    $testProjects = @(
        @{ Name = 'simulation'; Path = 'suites/tests/AwithGameFrame.Simulation.Tests/AwithGameFrame.Simulation.Tests.csproj' },
        @{ Name = 'server-cluster'; Path = 'suites/tests/AwithGameFrame.Server.Cluster.Tests/AwithGameFrame.Server.Cluster.Tests.csproj' }
    )
    foreach ($testProject in $testProjects) {
        Invoke-DotNet -Arguments @(
            'test', (Join-Path $repositoryRoot $testProject.Path),
            '--configuration', $Configuration, '--no-build', '--no-restore', '--nologo',
            '--logger', "trx;LogFileName=$($testProject.Name).trx",
            '--results-directory', $resultsDirectory
        )
    }
} finally {
    Pop-Location
}

Write-Host 'Layer 4 suites boundaries, build, simulation tests, and cluster 3-node loop tests passed.'
