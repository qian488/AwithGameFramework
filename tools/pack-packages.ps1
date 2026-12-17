[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Release',
    [string]$OutputDirectory,
    [switch]$IncludeGodot
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$repositoryRoot = Split-Path -Parent $PSScriptRoot
[xml]$rootProps = Get-Content -LiteralPath (Join-Path $repositoryRoot 'Directory.Build.props') -Raw
$versionNode = $rootProps.SelectSingleNode('//PropertyGroup/AwithPackageVersion')
if ($null -eq $versionNode -or [string]::IsNullOrWhiteSpace($versionNode.InnerText)) {
    throw 'Missing <AwithPackageVersion> in Directory.Build.props.'
}
$packageVersion = $versionNode.InnerText.Trim()

if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $OutputDirectory = Join-Path $repositoryRoot 'artifacts/packages/nuget'
}
$output = [IO.Path]::GetFullPath($OutputDirectory)
[IO.Directory]::CreateDirectory($output) | Out-Null

$projects = @(
    'src/AwithGameFrame.Core/AwithGameFrame.Core.csproj',
    'src/AwithGameFrame.Data/AwithGameFrame.Data.csproj',
    'src/AwithGameFrame.Gameplay/AwithGameFrame.Gameplay.csproj',
    'src/AwithGameFrame.Networking/AwithGameFrame.Networking.csproj'
)
if ($IncludeGodot) {
    $projects += 'adapters/godot/AwithGameFrame.Godot.csproj'
}

$manifestItems = @()
foreach ($relativeProject in $projects) {
    $projectPath = Join-Path $repositoryRoot $relativeProject
    $packageId = [IO.Path]::GetFileNameWithoutExtension($projectPath)
    Write-Host "Packing $packageId $packageVersion ($Configuration)..."
    & dotnet pack $projectPath --configuration $Configuration --output $output --nologo
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet pack failed for $relativeProject (exit $LASTEXITCODE)."
    }

    $nupkgPath = Join-Path $output "$packageId.$packageVersion.nupkg"
    $snupkgPath = Join-Path $output "$packageId.$packageVersion.snupkg"
    if (-not (Test-Path -LiteralPath $nupkgPath -PathType Leaf)) {
        throw "Expected NuGet package was not produced: $nupkgPath"
    }
    if (-not (Test-Path -LiteralPath $snupkgPath -PathType Leaf)) {
        throw "Expected symbol package was not produced: $snupkgPath"
    }

    $manifestItems += [ordered]@{
        id = $packageId
        version = $packageVersion
        nupkg = [IO.Path]::GetFileName($nupkgPath)
        nupkgSha256 = (Get-FileHash -LiteralPath $nupkgPath -Algorithm SHA256).Hash.ToLowerInvariant()
        snupkg = [IO.Path]::GetFileName($snupkgPath)
        snupkgSha256 = (Get-FileHash -LiteralPath $snupkgPath -Algorithm SHA256).Hash.ToLowerInvariant()
    }
}

$manifest = [ordered]@{
    schemaVersion = 1
    version = $packageVersion
    configuration = $Configuration
    packages = $manifestItems
}
$manifestPath = Join-Path $output 'packages-manifest.json'
$utf8 = [Text.UTF8Encoding]::new($false)
[IO.File]::WriteAllText($manifestPath, ($manifest | ConvertTo-Json -Depth 5) + "`n", $utf8)
Write-Host "Packed $($manifestItems.Count) NuGet packages into $output"
