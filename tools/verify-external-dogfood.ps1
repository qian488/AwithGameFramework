[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Release',
    [string]$EditorPath,
    [switch]$KeepWorkspace
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$repositoryRoot = Split-Path -Parent $PSScriptRoot
[xml]$rootProps = Get-Content -LiteralPath (Join-Path $repositoryRoot 'Directory.Build.props') -Raw
$version = $rootProps.SelectSingleNode('//PropertyGroup/AwithPackageVersion').InnerText.Trim()

$runId = (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)
$artifactDir = Join-Path $repositoryRoot "artifacts/ExternalDogfoodValidation/$runId"
$feedDir = Join-Path $artifactDir 'feed'
$dogfoodRoot = Join-Path ([IO.Path]::GetTempPath()) "AwithExternalDogfood-$runId"
$utf8 = [Text.UTF8Encoding]::new($false)

[IO.Directory]::CreateDirectory($artifactDir) | Out-Null

function Write-Utf8File([string]$Path, [string]$Content) {
    $parent = Split-Path -Parent $Path
    if ($parent) { [IO.Directory]::CreateDirectory($parent) | Out-Null }
    [IO.File]::WriteAllText($Path, $Content.Replace("`r`n", "`n"), $utf8)
}

function Write-UnityMeta([string]$AssetPath, [bool]$IsFolder) {
    $guid = [Guid]::NewGuid().ToString('N')
    $content = if ($IsFolder) {
        "fileFormatVersion: 2`nguid: $guid`nfolderAsset: yes`nDefaultImporter:`n  externalObjects: {}`n  userData: `n  assetBundleName: `n  assetBundleVariant: `n"
    } else {
        "fileFormatVersion: 2`nguid: $guid`nMonoImporter:`n  externalObjects: {}`n  serializedVersion: 2`n  defaultReferences: []`n  executionOrder: 0`n  icon: {instanceID: 0}`n  userData: `n  assetBundleName: `n  assetBundleVariant: `n"
    }
    Write-Utf8File "$AssetPath.meta" $content
}

$report = [ordered]@{
    schemaVersion = 1
    runId = $runId
    frameworkVersion = $version
    configuration = $Configuration
    externalRepoPath = $dogfoodRoot
    dotnetVerified = $false
    analyzerBlockedImpureDomain = $false
    skillsInitializedCount = 0
    unityVerified = $false
    unityEditorVersion = $null
    unityCleanReleaseBuilt = $false
    verificationDllStripped = $false
    runtimeDllPresent = $false
    upmGitDryRunVerified = $false
}

try {
    Write-Host "[1/6] Packing NuGet packages (v$version) into $feedDir..."
    & (Join-Path $PSScriptRoot 'pack-packages.ps1') -Configuration $Configuration -OutputDirectory $feedDir

    Write-Host "[2/6] Initializing standalone external repository at $dogfoodRoot..."
    [IO.Directory]::CreateDirectory($dogfoodRoot) | Out-Null

    $nugetConfigPath = Join-Path $dogfoodRoot 'nuget.config'
    Write-Utf8File $nugetConfigPath @"
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="local-awith" value="$feedDir" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
</configuration>
"@

    $toolDir = Join-Path $dogfoodRoot '.tools'
    & dotnet tool install AwithGameFrame.Cli --tool-path $toolDir --version $version --configfile $nugetConfigPath --no-cache
    if ($LASTEXITCODE -ne 0) { throw "Failed to install AwithGameFrame.Cli (exit $LASTEXITCODE)." }

    $isWin = [System.Runtime.InteropServices.RuntimeInformation]::IsOSPlatform([System.Runtime.InteropServices.OSPlatform]::Windows)
    $awithBin = Join-Path $toolDir ($(if ($isWin) { 'awith.exe' } else { 'awith' }))

    & $awithBin skills init --target all --all-skills --root $dogfoodRoot
    if ($LASTEXITCODE -ne 0) { throw "awith skills init failed (exit $LASTEXITCODE)." }
    $installedSkills = @(
        Get-ChildItem -LiteralPath (Join-Path $dogfoodRoot '.agents/skills') -Recurse -File
        Get-ChildItem -LiteralPath (Join-Path $dogfoodRoot '.claude/skills') -Recurse -File
        Get-ChildItem -LiteralPath (Join-Path $dogfoodRoot '.cursor/rules') -Recurse -File
    )
    $report.skillsInitializedCount = $installedSkills.Count
    if ($report.skillsInitializedCount -lt 12) {
        throw "Expected at least 12 installed skill files, found $($report.skillsInitializedCount)."
    }

    Write-Utf8File (Join-Path $dogfoodRoot 'README.md') "# DogfoodGame`n`nExternal game repository verifying AwithGameFrame v$version. See [Architecture](docs/architecture.md).`n"
    Write-Utf8File (Join-Path $dogfoodRoot 'docs/architecture.md') "# Architecture`n`nBack to [README](../README.md).`n"

    Write-Host '[3/6] Creating external Domain / Application / Tests projects and verifying Analyzers + Coverage...'
    $domainCsproj = Join-Path $dogfoodRoot 'src/DogfoodGame.Domain/DogfoodGame.Domain.csproj'
    Write-Utf8File $domainCsproj @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>netstandard2.1</TargetFramework>
    <Nullable>disable</Nullable>
    <ImplicitUsings>disable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="AwithGameFrame.Analyzers" Version="$version" PrivateAssets="all" />
  </ItemGroup>
</Project>
"@
    $domainRulePath = Join-Path $dogfoodRoot 'src/DogfoodGame.Domain/CombatRule.cs'
    Write-Utf8File $domainRulePath @"
using System.IO;

namespace DogfoodGame.Domain
{
    public sealed class CombatRule
    {
        public bool HasReplayFile(string path) => File.Exists(path);
    }
}
"@

    $packagesCache = Join-Path $dogfoodRoot '.nuget-packages'
    & dotnet restore $domainCsproj --packages $packagesCache --nologo
    if ($LASTEXITCODE -ne 0) { throw "Domain restore failed." }

    $prevPref = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    $impureBuildOut = & dotnet build $domainCsproj --no-restore --configuration $Configuration --nologo 2>&1
    $impureExit = $LASTEXITCODE
    $ErrorActionPreference = $prevPref
    if ($impureExit -eq 0 -or ($impureBuildOut | Out-String) -notmatch 'AWITH001') {
        throw "Expected AWITH001 compile failure on impure Domain code (exit=$impureExit)."
    }
    $report.analyzerBlockedImpureDomain = $true

    Write-Utf8File $domainRulePath @"
namespace DogfoodGame.Domain
{
    public sealed class CombatRule
    {
        public int ComputeDamage(int attack, int armor)
        {
            int raw = attack - armor;
            return raw < 1 ? 1 : raw;
        }
    }
}
"@

    $appCsproj = Join-Path $dogfoodRoot 'src/DogfoodGame.Application/DogfoodGame.Application.csproj'
    Write-Utf8File $appCsproj @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>netstandard2.1</TargetFramework>
    <Nullable>disable</Nullable>
    <ImplicitUsings>disable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="..\DogfoodGame.Domain\DogfoodGame.Domain.csproj" />
    <PackageReference Include="AwithGameFrame.Core" Version="$version" />
    <PackageReference Include="AwithGameFrame.Data" Version="$version" />
    <PackageReference Include="AwithGameFrame.Gameplay" Version="$version" />
    <PackageReference Include="AwithGameFrame.Analyzers" Version="$version" PrivateAssets="all" />
  </ItemGroup>
</Project>
"@
    Write-Utf8File (Join-Path $dogfoodRoot 'src/DogfoodGame.Application/BattleSession.cs') @"
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Core.Hosting;
using AwithGameFrame.Core.Replay;
using AwithGameFrame.Extensions.GameSave;
using AwithGameFrame.Foundation.DataPersistence;
using DogfoodGame.Domain;

namespace DogfoodGame.Application
{
    public sealed class BattleSnapshot
    {
        public int LastDamage { get; set; }
        public string Digest { get; set; }
    }

    public sealed class BattleSession
    {
        private readonly CombatRule rule = new CombatRule();

        public async Task<BattleSnapshot> ExecuteAndSaveAsync(string saveDir, int attack, int armor)
        {
            var host = new GameHost();
            await host.StartAsync();
            host.Tick(1.0 / 60.0);
            int damage = rule.ComputeDamage(attack, armor);
            string digest = DeterministicDigest.Sha256Hex("dmg:" + damage);

            var saves = new VersionedSaveService<BattleSnapshot>(saveDir, new JsonSerializer(), currentVersion: 1);
            var payload = new BattleSnapshot { LastDamage = damage, Digest = digest };
            await saves.SaveAsync(0, payload, "dogfood", CancellationToken.None);
            var loaded = await saves.LoadAsync(0, CancellationToken.None);
            await host.StopAsync();
            return loaded.Data;
        }
    }
}
"@

    $testsCsproj = Join-Path $dogfoodRoot 'tests/DogfoodGame.Tests/DogfoodGame.Tests.csproj'
    Write-Utf8File $testsCsproj @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
    <IsPackable>false</IsPackable>
    <Nullable>disable</Nullable>
    <ImplicitUsings>disable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="..\..\src\DogfoodGame.Domain\DogfoodGame.Domain.csproj" />
    <ProjectReference Include="..\..\src\DogfoodGame.Application\DogfoodGame.Application.csproj" />
    <PackageReference Include="Microsoft.NET.Test.Sdk" Version="17.11.1" />
    <PackageReference Include="NUnit" Version="4.2.2" />
    <PackageReference Include="NUnit3TestAdapter" Version="4.6.0" />
    <PackageReference Include="coverlet.collector" Version="6.0.2" />
  </ItemGroup>
</Project>
"@
    Write-Utf8File (Join-Path $dogfoodRoot 'tests/DogfoodGame.Tests/BattleSessionTests.cs') @"
using System;
using System.IO;
using System.Threading.Tasks;
using DogfoodGame.Application;
using NUnit.Framework;

namespace DogfoodGame.Tests
{
    public sealed class BattleSessionTests
    {
        [Test]
        public async Task ExecutesDeterministicCombatAndPersistsSnapshot()
        {
            string saveDir = Path.Combine(Path.GetTempPath(), "DogfoodSave-" + Guid.NewGuid().ToString("N"));
            try
            {
                var session = new BattleSession();
                var high = await session.ExecuteAndSaveAsync(saveDir, 25, 10);
                Assert.That(high.LastDamage, Is.EqualTo(15));
                Assert.That(high.Digest, Is.Not.Empty);

                var clamped = await session.ExecuteAndSaveAsync(saveDir, 5, 20);
                Assert.That(clamped.LastDamage, Is.EqualTo(1));
            }
            finally
            {
                if (Directory.Exists(saveDir)) Directory.Delete(saveDir, true);
            }
        }
    }
}
"@

    $testResultsDir = Join-Path $dogfoodRoot 'artifacts/TestResults'
    & dotnet restore $testsCsproj --packages $packagesCache --nologo
    if ($LASTEXITCODE -ne 0) { throw "Dogfood tests restore failed." }
    & dotnet test $testsCsproj --no-restore --configuration $Configuration --nologo --collect "XPlat Code Coverage" --results-directory $testResultsDir
    if ($LASTEXITCODE -ne 0) { throw "Dogfood tests failed." }

    & $awithBin check domain --path $dogfoodRoot
    if ($LASTEXITCODE -ne 0) { throw "awith check domain failed." }
    & $awithBin check docs --root $dogfoodRoot
    if ($LASTEXITCODE -ne 0) { throw "awith check docs failed." }
    & $awithBin check coverage --results $testResultsDir --threshold DogfoodGame.Domain=0.80 --threshold DogfoodGame.Application=0.80
    if ($LASTEXITCODE -ne 0) { throw "awith check coverage failed." }
    $report.dotnetVerified = $true

    Write-Host '[4/6] Creating external Unity client project and linking UPM packages via awith upm link...'
    $unityRoot = Join-Path $dogfoodRoot 'client/Unity'
    $unityPackagesDir = Join-Path $unityRoot 'Packages'
    $unityAssetsDir = Join-Path $unityRoot 'Assets'
    $unityProjectSettings = Join-Path $unityRoot 'ProjectSettings'
    [IO.Directory]::CreateDirectory($unityPackagesDir) | Out-Null
    [IO.Directory]::CreateDirectory($unityProjectSettings) | Out-Null

    $manifestPath = Join-Path $unityPackagesDir 'manifest.json'
    Write-Utf8File $manifestPath @"
{
  "dependencies": {
    "com.unity.ugui": "1.0.0",
    "com.unity.modules.animation": "1.0.0",
    "com.unity.modules.assetbundle": "1.0.0",
    "com.unity.modules.audio": "1.0.0",
    "com.unity.modules.imgui": "1.0.0",
    "com.unity.modules.jsonserialize": "1.0.0",
    "com.unity.modules.particlesystem": "1.0.0",
    "com.unity.modules.physics": "1.0.0",
    "com.unity.modules.physics2d": "1.0.0",
    "com.unity.modules.ui": "1.0.0",
    "com.unity.modules.uielements": "1.0.0",
    "com.unity.modules.unitywebrequest": "1.0.0"
  }
}
"@

    & $awithBin upm link --manifest $manifestPath --framework $repositoryRoot --packages core,data,gameplay,unity,unity-verification
    if ($LASTEXITCODE -ne 0) { throw "awith upm link (file mode) failed." }

    & $awithBin upm link --manifest $manifestPath --mode git --ref "v$version" --packages core,data,gameplay,unity,unity-verification --dry-run
    if ($LASTEXITCODE -ne 0) { throw "awith upm link (git dry-run) failed." }
    $report.upmGitDryRunVerified = $true

    $scriptsRoot = Join-Path $unityAssetsDir 'Scripts'
    $runtimeDir = Join-Path $scriptsRoot 'Runtime'
    $verificationDir = Join-Path $scriptsRoot 'Verification'
    $editorDir = Join-Path $scriptsRoot 'Editor'
    foreach ($dir in @($scriptsRoot, $runtimeDir, $verificationDir, $editorDir)) {
        [IO.Directory]::CreateDirectory($dir) | Out-Null
        Write-UnityMeta $dir $true
    }

    $runtimeAsmdef = Join-Path $runtimeDir 'DogfoodGame.Client.Runtime.asmdef'
    Write-Utf8File $runtimeAsmdef @"
{
  "name": "DogfoodGame.Client.Runtime",
  "references": [
    "AwithGameFrame.Core",
    "AwithGameFrame.Unity"
  ]
}
"@
    Write-UnityMeta $runtimeAsmdef $false

    $runtimeCs = Join-Path $runtimeDir 'DogfoodBootstrap.cs'
    Write-Utf8File $runtimeCs @"
using AwithGameFrame.Core.Replay;
using AwithGameFrame.Unity.Hosting;
using UnityEngine;

namespace DogfoodGame.Client
{
    public sealed class DogfoodBootstrap : MonoBehaviour
    {
        public string BootDigest { get; private set; }

        private void Awake()
        {
            BootDigest = DeterministicDigest.Sha256Hex("dogfood-runtime");
            var host = gameObject.AddComponent<GameHostBehaviour>();
            Debug.Log("DOGFOOD_BOOT_READY:" + (host != null) + ":" + BootDigest);
        }
    }
}
"@
    Write-UnityMeta $runtimeCs $false

    $verifyAsmdef = Join-Path $verificationDir 'DogfoodGame.Client.Verification.asmdef'
    Write-Utf8File $verifyAsmdef @"
{
  "name": "DogfoodGame.Client.Verification",
  "references": [
    "DogfoodGame.Client.Runtime"
  ],
  "defineConstraints": [
    "!AWITH_STRIP_VERIFICATION"
  ]
}
"@
    Write-UnityMeta $verifyAsmdef $false

    $verifyCs = Join-Path $verificationDir 'DogfoodVerificationProbe.cs'
    Write-Utf8File $verifyCs @"
using UnityEngine;

namespace DogfoodGame.Client.Verification
{
    public sealed class DogfoodVerificationProbe : MonoBehaviour
    {
        public static string Marker => "SHOULD_BE_STRIPPED_IN_CLEAN_RELEASE";
    }
}
"@
    Write-UnityMeta $verifyCs $false

    $editorAsmdef = Join-Path $editorDir 'DogfoodGame.Client.Editor.asmdef'
    Write-Utf8File $editorAsmdef @"
{
  "name": "DogfoodGame.Client.Editor",
  "includePlatforms": [
    "Editor"
  ],
  "references": [
    "DogfoodGame.Client.Runtime",
    "AwithGameFrame.Unity.Verification"
  ]
}
"@
    Write-UnityMeta $editorAsmdef $false

    $editorCs = Join-Path $editorDir 'DogfoodReleaseBuilder.cs'
    Write-Utf8File $editorCs @"
using System;
using System.IO;
using AwithGameFrame.Unity.Editor;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DogfoodGame.Client.Editor
{
    public static class DogfoodReleaseBuilder
    {
        public static void BuildCleanRelease()
        {
            string outArg = GetArg("-dogfood-out");
            if (string.IsNullOrWhiteSpace(outArg))
                throw new InvalidOperationException("Missing -dogfood-out argument.");

            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var go = new GameObject("DogfoodRoot");
            go.AddComponent<DogfoodGame.Client.DogfoodBootstrap>();
            Directory.CreateDirectory("Assets/Scenes");
            string scenePath = "Assets/Scenes/Main.unity";
            EditorSceneManager.SaveScene(scene, scenePath);

            // Reference a type from com.awithgameframe.unity.verification to confirm UPM compilation
            var checkType = typeof(UnityMigrationAudit);
            Debug.Log("DOGFOOD_VERIFICATION_PKG_TYPE=" + checkType.FullName);

            var options = new BuildPlayerOptions
            {
                scenes = new[] { scenePath },
                locationPathName = outArg,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
                extraScriptingDefines = new[] { "AWITH_STRIP_VERIFICATION" }
            };

            BuildReport buildReport = BuildPipeline.BuildPlayer(options);
            if (buildReport.summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException("Clean release build failed: " + buildReport.summary.result);

            Debug.Log("DOGFOOD_CLEAN_RELEASE_SUCCEEDED");
        }

        private static string GetArg(string key)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], key, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            }
            return null;
        }
    }
}
"@
    Write-UnityMeta $editorCs $false

    & $awithBin check unity-meta --assets $unityAssetsDir
    if ($LASTEXITCODE -ne 0) { throw "awith check unity-meta failed on external Unity project." }

    if (-not [string]::IsNullOrWhiteSpace($EditorPath)) {
        if (-not (Test-Path -LiteralPath $EditorPath -PathType Leaf)) {
            throw "Unity editor not found at $EditorPath"
        }
        Write-Host "[5/6] Running real Unity batchmode import + clean release build (AWITH_STRIP_VERIFICATION)..."
        $playerDir = Join-Path $dogfoodRoot 'build/Player'
        [IO.Directory]::CreateDirectory($playerDir) | Out-Null
        $playerExe = Join-Path $playerDir 'DogfoodPlayer.exe'
        $unityLog = Join-Path $artifactDir 'UnityCleanRelease.log'

        $unityArgs = @(
            '-batchmode',
            '-nographics',
            '-quit',
            '-projectPath', $unityRoot,
            '-executeMethod', 'DogfoodGame.Client.Editor.DogfoodReleaseBuilder.BuildCleanRelease',
            '-dogfood-out', $playerExe,
            '-logFile', $unityLog
        )
        $proc = Start-Process -FilePath $EditorPath -ArgumentList $unityArgs -PassThru -Wait -NoNewWindow
        $logText = if (Test-Path -LiteralPath $unityLog) { Get-Content -LiteralPath $unityLog -Raw } else { '' }
        if ($logText -match 'Unity Editor version:\s*([^\r\n]+)') {
            $report.unityEditorVersion = $Matches[1].Trim()
        } elseif ($logText -match '(\d{4}\.\d+\.\d+[a-z]\d+(?:c\d+)?)') {
            $report.unityEditorVersion = $Matches[1].Trim()
        }

        if ($proc.ExitCode -ne 0 -or $logText -notmatch 'DOGFOOD_CLEAN_RELEASE_SUCCEEDED') {
            throw "Unity external dogfood build failed (exit=$($proc.ExitCode)). Check log: $unityLog"
        }

        $managedDir = Join-Path $playerDir 'DogfoodPlayer_Data/Managed'
        $runtimeDll = Join-Path $managedDir 'DogfoodGame.Client.Runtime.dll'
        $verifyDll = Join-Path $managedDir 'DogfoodGame.Client.Verification.dll'

        $report.unityCleanReleaseBuilt = Test-Path -LiteralPath $playerExe -PathType Leaf
        $report.runtimeDllPresent = Test-Path -LiteralPath $runtimeDll -PathType Leaf
        $report.verificationDllStripped = -not (Test-Path -LiteralPath $verifyDll -PathType Leaf)

        if (-not $report.unityCleanReleaseBuilt -or -not $report.runtimeDllPresent -or -not $report.verificationDllStripped) {
            throw "Clean release Managed/ verification failed: player=$($report.unityCleanReleaseBuilt), runtimeDll=$($report.runtimeDllPresent), verificationStripped=$($report.verificationDllStripped)"
        }
        $report.unityVerified = $true
    } else {
        Write-Host '[5/6] Skipping real Unity build (-EditorPath not specified).'
    }

    Write-Host '[6/6] Writing verification report...'
    $reportPath = Join-Path $artifactDir 'report.json'
    Write-Utf8File $reportPath (($report | ConvertTo-Json -Depth 5) + "`n")
    Write-Host "EXTERNAL_DOGFOOD_PASSED report=$reportPath unityVerified=$($report.unityVerified)"
}
finally {
    if (-not $KeepWorkspace -and (Test-Path -LiteralPath $dogfoodRoot)) {
        Remove-Item -LiteralPath $dogfoodRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
}
