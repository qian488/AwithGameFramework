[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',
    [switch]$StaticOnly,
    [switch]$CheckFormat,
    [switch]$CollectCoverage
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repositoryRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$sourceRoot = Join-Path $repositoryRoot 'src'
$solutionPath = Join-Path $repositoryRoot 'AwithGameFrame.sln'

function Test-PathWithin {
    param([string]$Path, [string]$Directory)
    $fullPath = [System.IO.Path]::GetFullPath($Path)
    $fullDirectory = [System.IO.Path]::GetFullPath($Directory).TrimEnd([char[]]'\/')
    return $fullPath.Equals($fullDirectory, [System.StringComparison]::OrdinalIgnoreCase) -or
        $fullPath.StartsWith($fullDirectory + [System.IO.Path]::DirectorySeparatorChar, [System.StringComparison]::OrdinalIgnoreCase)
}

function Get-JsonProperty {
    param($Object, [string]$Name)
    $property = $Object.PSObject.Properties[$Name]
    if ($null -ne $property) { return $property.Value }
    return $null
}

function Read-Json {
    param([string]$Path)
    return Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json
}

function Invoke-DotNet {
    param([string[]]$Arguments)
    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet $($Arguments -join ' ') failed with exit code $LASTEXITCODE."
    }
}

& (Join-Path $PSScriptRoot 'verify-docs.ps1')

Write-Host 'Checking portable source and project dependencies...'
$sourceFiles = @(Get-ChildItem -LiteralPath $sourceRoot -Recurse -File | Where-Object {
    $_.FullName -notmatch '[\\/](bin|obj)[\\/]'
})
$projectFiles = @($sourceFiles | Where-Object { $_.Extension -eq '.csproj' })
if ($projectFiles.Count -eq 0) { throw 'No portable projects found under src/.' }

# Strip comments and literals so documentation mentioning an engine is allowed.
$nonCodePattern = '(?s)/\*.*?\*/|//[^\r\n]*|@"(?:""|[^"])*"|"(?:\\.|[^"\\])*"|''(?:\\.|[^''\\])*'''
$enginePattern = '\b(UnityEngine|UnityEditor|UniTask|Cysharp\.Threading\.Tasks|Godot)\b'
foreach ($file in @($sourceFiles | Where-Object { $_.Extension -eq '.cs' })) {
    $code = [regex]::Replace([System.IO.File]::ReadAllText($file.FullName), $nonCodePattern, ' ')
    if ($code -match $enginePattern) { throw "Engine dependency in portable source: $($file.FullName)" }
}
$allowedPortableDependencies = @{
    'AwithGameFrame.Core' = @()
    'AwithGameFrame.Data' = @('AwithGameFrame.Core')
    'AwithGameFrame.Gameplay' = @('AwithGameFrame.Core', 'AwithGameFrame.Data')
    'AwithGameFrame.Networking' = @('AwithGameFrame.Core')
}
$portableDependencies = @{}
foreach ($file in $projectFiles) {
    [xml]$project = Get-Content -LiteralPath $file.FullName -Raw
    $name = $file.BaseName
    if (-not $allowedPortableDependencies.ContainsKey($name)) { throw "Portable dependency policy is missing for $name" }
    $defaultCompile = @($project.SelectNodes("//*[local-name()='EnableDefaultCompileItems']"))
    $compileItems = @($project.SelectNodes("//*[local-name()='Compile']"))
    if ($defaultCompile.Count -ne 1 -or $defaultCompile[0].InnerText -ne 'false' -or
        $defaultCompile[0].SelectNodes('ancestor-or-self::*[@Condition]').Count -gt 0 -or
        $compileItems.Count -ne 1 -or $compileItems[0].Attributes.Count -ne 1 -or
        $compileItems[0].GetAttribute('Include').Replace('\', '/') -cne 'Runtime/**/*.cs' -or
        $compileItems[0].SelectNodes('ancestor::*[@Condition]').Count -gt 0) {
        throw "Portable projects must compile only the shared Runtime/**/*.cs source: $($file.FullName)"
    }
    if ($name -eq 'AwithGameFrame.Core' -and
        $project.SelectNodes("//*[local-name()='Reference' or local-name()='PackageReference' or local-name()='FrameworkReference']").Count -ne 0) {
        throw 'Core must use the standard library only, without external assembly or package references.'
    }
    $dependencies = @()
    foreach ($reference in $project.SelectNodes("//*[local-name()='ProjectReference']")) {
        $target = [System.IO.Path]::GetFullPath((Join-Path $file.DirectoryName $reference.GetAttribute('Include')))
        if (-not (Test-PathWithin $target $sourceRoot)) {
            throw "Portable project references a host project: $($file.FullName) -> $target"
        }
        if (-not (Test-Path -LiteralPath $target -PathType Leaf)) { throw "Missing project reference: $target" }
        $targetName = [IO.Path]::GetFileNameWithoutExtension($target)
        if ($allowedPortableDependencies[$name] -cnotcontains $targetName) {
            throw "Forbidden portable dependency: $name -> $targetName"
        }
        $dependencies += $targetName
    }
    foreach ($reference in $project.SelectNodes("//*[local-name()='Reference' or local-name()='PackageReference']")) {
        if ($reference.GetAttribute('Include') -match '^AwithGameFrame\.') {
            throw "Portable framework dependencies must use ProjectReference: $($file.FullName)"
        }
        if ($reference.GetAttribute('Include') -match '(?i)Unity|UniTask|Cysharp|Godot') {
            throw "Engine assembly or package reference in portable project: $($file.FullName)"
        }
    }
    foreach ($hint in $project.SelectNodes("//*[local-name()='HintPath']")) {
        $target = [System.IO.Path]::GetFullPath((Join-Path $file.DirectoryName $hint.InnerText))
        foreach ($hostDirectory in @('adapters', 'samples')) {
            if (Test-PathWithin $target (Join-Path $repositoryRoot $hostDirectory)) {
                throw "Portable assembly reference points into ${hostDirectory}: $($file.FullName)"
            }
        }
    }
    $portableDependencies[$name] = @($dependencies | Sort-Object -Unique)
}

Write-Host 'Checking Unity import metadata, assembly definitions, and package paths...'
$unityPackageRoots = @(Get-ChildItem -LiteralPath (Join-Path $repositoryRoot 'adapters') -Directory |
    Where-Object { $_.Name -eq 'unity' -or $_.Name.StartsWith('unity-') } | ForEach-Object { $_.FullName })
$packageRoots = @($sourceFiles | Where-Object { $_.Name -eq 'package.json' } | ForEach-Object { $_.DirectoryName }) +
    $unityPackageRoots + @(Join-Path $repositoryRoot 'samples/Shared')
function Assert-UnityImportMetadata {
    param([string[]]$PackageRoots, [string]$SampleAssetsRoot)
    $importRoots = $PackageRoots + @($SampleAssetsRoot)
    $metadataGuids = @{}
    foreach ($importRoot in $importRoots) {
        foreach ($item in Get-ChildItem -LiteralPath $importRoot -Recurse -Force) {
            $relativePath = $item.FullName.Substring($importRoot.Length).TrimStart([char[]]'\/')
            # Unity excludes hidden paths and folders ending in ~ from asset import.
            if ($relativePath -match '(^|[\\/])\.[^\\/]*|(^|[\\/])[^\\/]*~([\\/]|$)') { continue }
            if (($PackageRoots -contains $importRoot) -and $relativePath -match '(^|[\\/])(bin|obj)([\\/]|$)') {
                throw "Build output inside a Unity package: $($item.FullName). Keep .NET outputs under artifacts/."
            }
            if ($item.Extension -eq '.meta') {
                $meta = Get-Content -LiteralPath $item.FullName -Raw
                if ($meta -notmatch '(?m)^guid:[ \t]*([a-fA-F0-9]{32})[ \t]*\r?$') {
                    throw "Missing or invalid Unity GUID: $($item.FullName)"
                }
                $guid = $Matches[1]
                if ($metadataGuids.ContainsKey($guid)) {
                    throw "Duplicate Unity GUID ${guid}: $($metadataGuids[$guid]) and $($item.FullName)"
                }
                $metadataGuids[$guid] = $item.FullName
                continue
            }
            # IDE project files are ignored by Unity and do not require import metadata.
            if (-not $item.PSIsContainer -and $item.Extension -match '^\.(csproj|sln|slnx|suo|user|userprefs|tmp)$') { continue }
            if (-not (Test-Path -LiteralPath ($item.FullName + '.meta') -PathType Leaf)) {
                throw "Unity import asset is missing its .meta file: $($item.FullName)"
            }
        }
    }
}
Assert-UnityImportMetadata -PackageRoots $packageRoots -SampleAssetsRoot (Join-Path $repositoryRoot 'samples/Unity/Assets')
$assemblyDefinitions = @{}
$assemblyGuids = @{}
$scanRoots = @(@('src', 'samples/Unity/Assets', 'samples/Shared') | ForEach-Object { Join-Path $repositoryRoot $_ }) + $unityPackageRoots
foreach ($relativeRoot in $scanRoots) {
    foreach ($file in Get-ChildItem -LiteralPath $relativeRoot -Recurse -Filter '*.asmdef' -File) {
        $definition = Read-Json $file.FullName
        $name = Get-JsonProperty $definition 'name'
        if ([string]::IsNullOrWhiteSpace($name)) { throw "Unnamed assembly definition: $($file.FullName)" }
        if ($assemblyDefinitions.ContainsKey($name)) { throw "Duplicate Unity assembly: $name" }
        $assemblyDefinitions[$name] = @{ Definition = $definition; Path = $file.FullName; Dependencies = @() }
        if (Test-Path -LiteralPath ($file.FullName + '.meta')) {
            $meta = Get-Content -LiteralPath ($file.FullName + '.meta') -Raw
            if ($meta -match '(?m)^guid:\s*([a-fA-F0-9]+)\s*$') { $assemblyGuids[$Matches[1]] = $name }
        }
        if (Test-PathWithin $file.FullName $sourceRoot) {
            if ((Get-JsonProperty $definition 'noEngineReferences') -ne $true) {
                throw "Portable Unity assembly must set noEngineReferences: $($file.FullName)"
            }
            foreach ($reference in @(Get-JsonProperty $definition 'precompiledReferences')) {
                if ($reference -match '(?i)Unity|UniTask|Cysharp|Godot') { throw "Engine reference in portable assembly $name" }
                if ($reference -match '^AwithGameFrame\.') { throw "Portable framework dependencies must use asmdef references: $name -> $reference" }
            }
        }
    }
}
foreach ($name in $assemblyDefinitions.Keys) {
    $entry = $assemblyDefinitions[$name]
    foreach ($reference in @(Get-JsonProperty $entry.Definition 'references')) {
        if ([string]::IsNullOrWhiteSpace($reference)) { continue }
        $targetName = $reference
        if ($reference.StartsWith('GUID:')) {
            $guid = $reference.Substring(5)
            if ($assemblyGuids.ContainsKey($guid)) { $targetName = $assemblyGuids[$guid] }
        }
        if ($assemblyDefinitions.ContainsKey($targetName)) {
            $entry.Dependencies += $targetName
            if ((Test-PathWithin $entry.Path $sourceRoot) -and
                -not (Test-PathWithin $assemblyDefinitions[$targetName].Path $sourceRoot)) {
                throw "Portable Unity assembly depends on a host assembly: $name -> $targetName"
            }
        } elseif ($targetName.StartsWith('AwithGameFrame.')) {
            throw "Missing framework Unity assembly: $name -> $targetName"
        } elseif ((Test-PathWithin $entry.Path $sourceRoot) -and $targetName -match '(?i)Unity|UniTask|Cysharp|Godot') {
            throw "Engine reference in portable Unity assembly: $name -> $targetName"
        }
    }
}
$visited = @{}
$visiting = @{}
function Visit-Assembly {
    param([string]$Name)
    if ($visiting.ContainsKey($Name)) { throw "Unity assembly dependency cycle at $Name" }
    if ($visited.ContainsKey($Name)) { return }
    $visiting[$Name] = $true
    foreach ($dependency in $assemblyDefinitions[$Name].Dependencies) { Visit-Assembly $dependency }
    $visiting.Remove($Name)
    $visited[$Name] = $true
}
foreach ($name in $assemblyDefinitions.Keys) { Visit-Assembly $name }

# A dependency must mean the same thing for .NET, Unity and AgentKit contexts.
foreach ($file in $projectFiles) {
    $name = $file.BaseName
    $dependencies = @($portableDependencies[$name])
    $assembly = $assemblyDefinitions[$name]
    if ($null -eq $assembly -or
        -not (Test-PathWithin $assembly.Path (Join-Path $file.DirectoryName 'Runtime'))) {
        throw "Portable Runtime assembly is missing for $name"
    }
    if (($dependencies -join '|') -cne (@($assembly.Dependencies | Sort-Object -Unique) -join '|')) {
        throw "Project/asmdef dependency mismatch for $name"
    }
    if ($name -eq 'AwithGameFrame.Core' -and
        (@(Get-JsonProperty $assembly.Definition 'references').Count -gt 0 -or
         @(Get-JsonProperty $assembly.Definition 'precompiledReferences').Count -gt 0)) {
        throw 'Core asmdef must not reference external assemblies.'
    }
    $package = Read-Json (Join-Path $file.DirectoryName 'package.json')
    $module = Read-Json (Join-Path $file.DirectoryName 'module.json')
    $id = $name.Substring('AwithGameFrame.'.Length).ToLowerInvariant()
    if ($package.name -cne ('com.awithgameframe.' + $id) -or $module.id -cne $id) {
        throw "Portable package/module identity mismatch for $name"
    }
    $expectedIds = @($dependencies | ForEach-Object { $_.Substring('AwithGameFrame.'.Length).ToLowerInvariant() })
    if (($expectedIds -join '|') -cne (@($module.dependencies | Sort-Object -Unique) -join '|')) {
        throw "Project/module dependency mismatch for $name"
    }
    $packageDependencies = Get-JsonProperty $package 'dependencies'
    $frameworkIds = @()
    if ($null -ne $packageDependencies) {
        foreach ($dependency in $packageDependencies.PSObject.Properties) {
            if ($name -eq 'AwithGameFrame.Core') { throw 'Core UPM package must not depend on external packages.' }
            if (-not $dependency.Name.StartsWith('com.awithgameframe.')) { continue }
            $dependencyId = $dependency.Name.Substring('com.awithgameframe.'.Length)
            $frameworkIds += $dependencyId
            $dependencyName = @($dependencies | Where-Object { $_.Substring('AwithGameFrame.'.Length).ToLowerInvariant() -ceq $dependencyId })
            if ($dependencyName.Count -ne 1) { throw "Forbidden UPM dependency: $name -> $($dependency.Name)" }
            $dependencyPackage = Read-Json (Join-Path $sourceRoot ($dependencyName[0] + '/package.json'))
            if ($dependency.Value -cne $dependencyPackage.version) {
                throw "UPM dependency version mismatch: $name -> $($dependency.Name)"
            }
        }
    }
    if (($expectedIds -join '|') -cne (@($frameworkIds | Sort-Object -Unique) -join '|')) {
        throw "Project/UPM dependency mismatch for $name"
    }
}

foreach ($name in @('AwithGameFrame.Unity', 'AwithGameFrame.Extensions', 'AwithGameFrame.Unity.Editor', 'AwithGameFrame.Unity.Verification')) {
    foreach ($reference in @(Get-JsonProperty $assemblyDefinitions[$name].Definition 'references')) {
        $resolved = $reference
        if ($reference.StartsWith('GUID:') -and $assemblyGuids.ContainsKey($reference.Substring(5))) {
            $resolved = $assemblyGuids[$reference.Substring(5)]
        }
        if ($resolved -match 'Foundation|Legacy|Compatibility|UniTask|DOTween|SQLite') {
            throw "Modern Unity adapter depends on a compatibility/plugin assembly: $name -> $reference"
        }
        if ($name -eq 'AwithGameFrame.Unity.Verification' -and $resolved -match '^AwithGameFrame\.') {
            throw "Standalone Unity verification package must not depend on AwithGameFrame runtime assemblies: $name -> $resolved"
        }
    }
}
foreach ($adapterDir in @('adapters/unity', 'adapters/unity-verification')) {
    foreach ($file in Get-ChildItem -LiteralPath (Join-Path $repositoryRoot $adapterDir) -Recurse -Filter '*.cs' -File) {
        $code = [regex]::Replace([IO.File]::ReadAllText($file.FullName), $nonCodePattern, ' ')
        if ($code -match '\b(Cysharp|DOTween|Sqlite)\b') {
            throw "Modern Unity adapter contains an optional plugin dependency: $($file.FullName)"
        }
    }
}

$manifestPath = Join-Path $repositoryRoot 'samples/Unity/Packages/manifest.json'
$manifest = Read-Json $manifestPath
$localFrameworkPackages = @{}
foreach ($dependency in $manifest.dependencies.PSObject.Properties) {
    if (-not $dependency.Value.StartsWith('file:')) { continue }
    $relativePath = [System.Uri]::UnescapeDataString($dependency.Value.Substring(5))
    $packageDirectory = [System.IO.Path]::GetFullPath((Join-Path (Split-Path $manifestPath) $relativePath))
    if (-not (Test-PathWithin $packageDirectory $repositoryRoot)) { throw "Local UPM package leaves the repository: $($dependency.Name)" }
    $packagePath = Join-Path $packageDirectory 'package.json'
    if (-not (Test-Path -LiteralPath $packagePath -PathType Leaf)) { throw "Missing local UPM package: $packagePath" }
    $package = Read-Json $packagePath
    if ($package.name -ne $dependency.Name) { throw "UPM package name does not match manifest: $($dependency.Name)" }
    $localFrameworkPackages[$package.name] = $true
}
[xml]$rootBuildProps = Get-Content -LiteralPath (Join-Path $repositoryRoot 'Directory.Build.props') -Raw
$versionNode = $rootBuildProps.SelectSingleNode('//PropertyGroup/AwithPackageVersion')
if ($null -eq $versionNode -or [string]::IsNullOrWhiteSpace($versionNode.InnerText)) {
    throw 'Missing <AwithPackageVersion> in Directory.Build.props.'
}
$expectedPackageVersion = $versionNode.InnerText.Trim()
if (-not (Test-Path -LiteralPath (Join-Path $repositoryRoot 'LICENSE') -PathType Leaf)) {
    throw 'Missing repository root LICENSE file.'
}
foreach ($packagePath in (@($sourceFiles | Where-Object { $_.Name -eq 'package.json' }) +
    @($unityPackageRoots | ForEach-Object { Get-Item -LiteralPath (Join-Path $_ 'package.json') }))) {
    $package = Read-Json $packagePath.FullName
    if ($package.version -cne $expectedPackageVersion) {
        throw "UPM package version mismatch in $($packagePath.FullName): expected $expectedPackageVersion, got $($package.version)"
    }
    if ((Get-JsonProperty $package 'license') -cne 'MIT') {
        throw "UPM package must declare MIT license: $($packagePath.FullName)"
    }
    if ([string]::IsNullOrWhiteSpace([string](Get-JsonProperty $package 'description'))) {
        throw "UPM package must declare a description: $($packagePath.FullName)"
    }
    $repoMeta = Get-JsonProperty $package 'repository'
    $expectedRelativeDir = (Split-Path $packagePath.FullName).Substring($repositoryRoot.Length + 1).Replace('\', '/')
    if ($null -eq $repoMeta -or (Get-JsonProperty $repoMeta 'directory') -cne $expectedRelativeDir) {
        throw "UPM package repository.directory mismatch in $($packagePath.FullName): expected $expectedRelativeDir"
    }
    $modulePath = Join-Path (Split-Path $packagePath.FullName) 'module.json'
    if (Test-Path -LiteralPath $modulePath -PathType Leaf) {
        $module = Read-Json $modulePath
        if ($module.PSObject.Properties['optional'] -and $module.optional -eq $true) { continue }
    }
    if (-not $localFrameworkPackages.ContainsKey($package.name)) {
        throw "Unity sample is missing a local framework package: $($package.name)"
    }
}

Write-Host 'Checking game Domain purity and game Unity metadata...'
$domainProjects = @(Get-ChildItem -LiteralPath (Join-Path $repositoryRoot 'games') -Recurse -Filter '*.Domain.csproj' -File) +
    @(Get-Item -LiteralPath (Join-Path $repositoryRoot 'templates/game-workspace/src/__GAME__.Domain/__GAME__.Domain.csproj'))
$forbiddenDomainCodePattern = '\b(UnityEngine|UnityEditor|UniTask|Cysharp\.Threading\.Tasks|Godot|System\.Net|System\.IO)\b'
foreach ($domainProject in $domainProjects) {
    if ($domainProject.FullName -match '[\\/](bin|obj)[\\/]') { continue }
    [xml]$domainXml = Get-Content -LiteralPath $domainProject.FullName -Raw
    foreach ($ref in $domainXml.SelectNodes("//*[local-name()='ProjectReference' or local-name()='Reference' or local-name()='PackageReference']")) {
        $include = $ref.GetAttribute('Include')
        $privateAssets = $ref.GetAttribute('PrivateAssets')
        if ([string]::IsNullOrWhiteSpace($privateAssets)) {
            $paNode = $ref.SelectSingleNode("./*[local-name()='PrivateAssets']")
            if ($null -ne $paNode) { $privateAssets = $paNode.InnerText }
        }
        if ($ref.LocalName -eq 'PackageReference' -and $include -ieq 'AwithGameFrame.Analyzers' -and $privateAssets -ieq 'all') {
            continue
        }
        $outputItemType = $ref.GetAttribute('OutputItemType')
        $refOutputAsm = $ref.GetAttribute('ReferenceOutputAssembly')
        if ($ref.LocalName -eq 'ProjectReference' -and
            $include.Replace('\', '/') -like '*AwithGameFrame.Analyzers.csproj' -and
            $outputItemType -ieq 'Analyzer' -and
            $refOutputAsm -ieq 'false') {
            continue
        }
        if ($include -match 'AwithGameFrame\.|Unity|Godot|UniTask|Cysharp') {
            throw "Domain project must depend on BCL only: $($domainProject.FullName) -> $include"
        }
    }
    $domainRuntime = Join-Path $domainProject.DirectoryName 'Runtime'
    if (Test-Path -LiteralPath $domainRuntime -PathType Container) {
        foreach ($source in Get-ChildItem -LiteralPath $domainRuntime -Recurse -Filter '*.cs' -File) {
            $code = [regex]::Replace([IO.File]::ReadAllText($source.FullName), $nonCodePattern, ' ')
            if ($code -match $forbiddenDomainCodePattern) {
                throw "Forbidden host or engine dependency in Domain source: $($source.FullName)"
            }
        }
    }
}
. (Join-Path $PSScriptRoot 'verify-game-unity-metadata.ps1')
foreach ($gameDirectory in Get-ChildItem -LiteralPath (Join-Path $repositoryRoot 'games') -Directory) {
    $gameAssets = Join-Path $gameDirectory.FullName 'client/Unity/Assets'
    if (Test-Path -LiteralPath $gameAssets -PathType Container) {
        Assert-GameUnityMetadata -AssetsPath $gameAssets
    }
}

if (-not (Test-Path -LiteralPath $solutionPath -PathType Leaf)) { throw "Missing solution: $solutionPath" }
if ($StaticOnly) {
    if ($CheckFormat) {
        Invoke-DotNet -Arguments @('format', $solutionPath, '--verify-no-changes', '--severity', 'warn')
    }
    Write-Host 'Documentation, portable dependency contracts, Domain purity, Unity metadata and package paths passed. Build, generators, tests and runtime checks were not run.'
    return
}
Push-Location $repositoryRoot
try {
    & (Join-Path $PSScriptRoot 'generate-config.ps1') -Check
    foreach ($gameDirectory in Get-ChildItem -LiteralPath (Join-Path $repositoryRoot 'games') -Directory) {
        $gameManifestPath = Join-Path $gameDirectory.FullName 'game.json'
        $hasDeclaredConfigs = $false
        if (Test-Path -LiteralPath $gameManifestPath -PathType Leaf) {
            $gameManifest = [IO.File]::ReadAllText($gameManifestPath) | ConvertFrom-Json
            $hasDeclaredConfigs = $gameManifest.PSObject.Properties['configurations'] -and @($gameManifest.configurations).Count -gt 0
        }
        if ((Test-Path -LiteralPath (Join-Path $gameDirectory.FullName 'configuration/schema.json')) -or
            (Test-Path -LiteralPath (Join-Path $gameDirectory.FullName 'configuration/copies.json')) -or
            $hasDeclaredConfigs) {
            & (Join-Path $PSScriptRoot 'game.ps1') config -Name $gameDirectory.Name -Check
        }
        $hasProtoSchema = Test-Path -LiteralPath (Join-Path $gameDirectory.FullName 'protocol/schema.json') -PathType Leaf
        $hasProtobuf = Test-Path -LiteralPath (Join-Path $gameDirectory.FullName 'protocol/protobuf/buf.yaml') -PathType Leaf
        if ($hasProtoSchema -and (-not $hasProtobuf -or ((Get-Command 'buf' -ErrorAction SilentlyContinue) -and (Get-Command 'protoc' -ErrorAction SilentlyContinue)))) {
            & (Join-Path $PSScriptRoot 'game.ps1') protocol -Name $gameDirectory.Name -Check
        } elseif ($hasProtobuf -and (Get-Command 'buf' -ErrorAction SilentlyContinue) -and (Get-Command 'protoc' -ErrorAction SilentlyContinue)) {
            & (Join-Path $PSScriptRoot 'game.ps1') protocol -Name $gameDirectory.Name -Check
        }
    }
    & (Join-Path $PSScriptRoot 'generate-protocol.ps1') -Check
    if ($CheckFormat) {
        Invoke-DotNet -Arguments @('format', $solutionPath, '--verify-no-changes', '--severity', 'warn')
    }
    Invoke-DotNet -Arguments @('build', $solutionPath, '--configuration', $Configuration, '--nologo')
    Assert-UnityImportMetadata -PackageRoots $packageRoots -SampleAssetsRoot (Join-Path $repositoryRoot 'samples/Unity/Assets')
    Invoke-DotNet -Arguments @('run', '--project', (Join-Path $repositoryRoot 'tools/AgentKit/AwithGameFrame.AgentKit.csproj'), '--configuration', $Configuration, '--no-build', '--no-restore', '--', 'contracts')
    $resultsDirectory = Join-Path $repositoryRoot 'artifacts/TestResults'
    $testProjects = @(
        @{ Name = 'core'; Path = 'tests/AwithGameFrame.Core.Tests/AwithGameFrame.Core.Tests.csproj' },
        @{ Name = 'data'; Path = 'tests/AwithGameFrame.Data.Tests/AwithGameFrame.Data.Tests.csproj' },
        @{ Name = 'gameplay'; Path = 'tests/AwithGameFrame.Gameplay.Tests/AwithGameFrame.Gameplay.Tests.csproj' },
        @{ Name = 'networking'; Path = 'tests/AwithGameFrame.Networking.Tests/AwithGameFrame.Networking.Tests.csproj' },
        @{ Name = 'tools'; Path = 'tests/AwithGameFrame.Tools.Tests/AwithGameFrame.Tools.Tests.csproj' }
    )
    if ($CollectCoverage -and (Test-Path -LiteralPath $resultsDirectory)) {
        Get-ChildItem -LiteralPath $resultsDirectory -Recurse -Filter 'coverage.cobertura.xml' -File | Remove-Item -Force
    }
    foreach ($testProject in $testProjects) {
        $testArgs = @(
            'test', (Join-Path $repositoryRoot $testProject.Path),
            '--configuration', $Configuration, '--no-build', '--no-restore', '--nologo',
            '--logger', "trx;LogFileName=$($testProject.Name).trx",
            '--results-directory', $resultsDirectory
        )
        if ($CollectCoverage -and $testProject.Name -ne 'tools') {
            $testArgs += @('--collect', 'XPlat Code Coverage')
        }
        Invoke-DotNet -Arguments $testArgs
    }
    if ($CollectCoverage) {
        & (Join-Path $PSScriptRoot 'verify-coverage.ps1') -ResultsDirectory $resultsDirectory
    }
    Invoke-DotNet -Arguments @('test', (Join-Path $repositoryRoot 'templates/portable-feature/Tests~/AwithGameFrame.FeatureTemplate.Tests.csproj'), '--configuration', $Configuration, '--nologo', '--logger', 'trx;LogFileName=template.trx', '--results-directory', $resultsDirectory)
    Invoke-DotNet -Arguments @('run', '--project', (Join-Path $repositoryRoot 'samples/Headless/AwithGameFrame.Headless.csproj'), '--configuration', $Configuration, '--no-build', '--no-restore')
} finally {
    Pop-Location
}
Write-Host 'Documentation, architecture checks, agent contracts, build, tests, reusable template, and headless sample passed.'
