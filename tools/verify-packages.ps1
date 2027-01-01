[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Release',
    [switch]$IncludeGodot,
    [switch]$IncludeSuites
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

Add-Type -AssemblyName System.IO.Compression.FileSystem

$repositoryRoot = Split-Path -Parent $PSScriptRoot
[xml]$rootProps = Get-Content -LiteralPath (Join-Path $repositoryRoot 'Directory.Build.props') -Raw
$version = $rootProps.SelectSingleNode('//PropertyGroup/AwithPackageVersion').InnerText.Trim()

$runId = (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)
$feedDir = Join-Path $repositoryRoot "artifacts/package-verification/$runId/feed"
$consumerDir = Join-Path ([IO.Path]::GetTempPath()) "AwithPackageConsumer-$runId"
$utf8 = [Text.UTF8Encoding]::new($false)

try {
    & (Join-Path $PSScriptRoot 'pack-packages.ps1') -Configuration $Configuration -OutputDirectory $feedDir -IncludeGodot:$IncludeGodot -IncludeSuites:$IncludeSuites

    $portableIds = @('AwithGameFrame.Core', 'AwithGameFrame.Data', 'AwithGameFrame.Gameplay', 'AwithGameFrame.Networking')
    $toolIds = @('AwithGameFrame.Analyzers', 'AwithGameFrame.Cli')
    $suitePortableIds = if ($IncludeSuites) { ,@('AwithGameFrame.Simulation') } else { ,@() }
    $suiteServerIds = if ($IncludeSuites) { ,@('AwithGameFrame.Server.Cluster') } else { ,@() }
    $allIds = @($portableIds) + @($toolIds)
    if ($IncludeGodot) { $allIds += @('AwithGameFrame.Godot') }
    if ($IncludeSuites) { $allIds += @('AwithGameFrame.Simulation', 'AwithGameFrame.Server.Cluster') }

    Write-Host 'Inspecting NuGet package archive contents...'
    foreach ($id in $allIds) {
        $nupkg = Join-Path $feedDir "$id.$version.nupkg"
        $archive = [IO.Compression.ZipFile]::OpenRead($nupkg)
        try {
            $entries = @($archive.Entries | ForEach-Object { $_.FullName })
            foreach ($required in @('LICENSE', 'README.md', "$id.nuspec")) {
                if ($entries -notcontains $required) {
                    throw "Package $id is missing required entry '$required'."
                }
            }
            if (($portableIds -contains $id) -or ($suitePortableIds -contains $id)) {
                foreach ($libEntry in @("lib/netstandard2.1/$id.dll", "lib/netstandard2.1/$id.xml")) {
                    if ($entries -notcontains $libEntry) {
                        throw "Portable package $id is missing '$libEntry'."
                    }
                }
            } elseif ($suiteServerIds -contains $id) {
                foreach ($libEntry in @("lib/net8.0/$id.dll", "lib/net8.0/$id.xml")) {
                    if ($entries -notcontains $libEntry) {
                        throw "Server suite package $id is missing '$libEntry'."
                    }
                }
            } elseif ($id -eq 'AwithGameFrame.Analyzers') {
                if ($entries -notcontains 'analyzers/dotnet/cs/AwithGameFrame.Analyzers.dll') {
                    throw "Analyzer package $id is missing 'analyzers/dotnet/cs/AwithGameFrame.Analyzers.dll'."
                }
            } elseif ($id -eq 'AwithGameFrame.Cli') {
                if ($entries -notcontains 'tools/net8.0/any/DotnetToolSettings.xml') {
                    throw "CLI tool package $id is missing 'tools/net8.0/any/DotnetToolSettings.xml'."
                }
            } else {
                if ($entries -notcontains "lib/net8.0/$id.dll") {
                    throw "Adapter package $id is missing 'lib/net8.0/$id.dll'."
                }
            }
        }
        finally {
            $archive.Dispose()
        }
    }

    Write-Host "Creating external NuGet consumer project at $consumerDir..."
    [IO.Directory]::CreateDirectory($consumerDir) | Out-Null

    $nugetConfig = @"
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="local-awith" value="$feedDir" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
</configuration>
"@
    [IO.File]::WriteAllText((Join-Path $consumerDir 'nuget.config'), $nugetConfig, $utf8)

    $csproj = @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net8.0</TargetFramework>
    <Nullable>disable</Nullable>
    <ImplicitUsings>disable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="AwithGameFrame.Core" Version="$version" />
    <PackageReference Include="AwithGameFrame.Data" Version="$version" />
    <PackageReference Include="AwithGameFrame.Gameplay" Version="$version" />
    <PackageReference Include="AwithGameFrame.Networking" Version="$version" />
  </ItemGroup>
</Project>
"@
    [IO.File]::WriteAllText((Join-Path $consumerDir 'ExternalConsumer.csproj'), $csproj, $utf8)

    $programCs = @'
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Core.Hosting;
using AwithGameFrame.Core.Replay;
using AwithGameFrame.Extensions.GameSave;
using AwithGameFrame.Foundation.DataPersistence;
using AwithGameFrame.Networking;

internal static class Program
{
    public static async Task<int> Main()
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), "AwithConsumerData-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);
        try
        {
            var host = new GameHost();
            var started = false;
            host.AddModule(new ProbeModule(() => started = true));
            await host.StartAsync();
            host.Tick(1.0 / 60.0);
            if (!started) throw new InvalidOperationException("GameHost module did not start.");

            string digest = DeterministicDigest.Sha256Hex("awith-package-probe");
            var verifier = new DeterministicTickVerifier(0, digest);
            var divergence = verifier.VerifyNextTick(1, digest, _ => (true, digest, null));
            if (divergence != null) throw new InvalidOperationException("Unexpected replay divergence.");

            var config = new DataPersistenceConfig { DataRootPath = Path.Combine(tempRoot, "data") };
            using (var storage = new JsonFileStorage())
            {
                await storage.InitializeAsync(config);
                var saveResult = await storage.SaveAsync("probe", new ProbePayload { Label = "ok", Value = 42 });
                if (saveResult != DataOperationResult.Success) throw new InvalidOperationException("JsonFileStorage save failed.");
                var (loaded, loadResult) = await storage.LoadAsync<ProbePayload>("probe");
                if (loadResult != DataOperationResult.Success || loaded == null || loaded.Value != 42)
                    throw new InvalidOperationException("JsonFileStorage load mismatch.");
            }

            var saves = new VersionedSaveService<ProbePayload>(Path.Combine(tempRoot, "saves"), new JsonSerializer(), currentVersion: 1);
            await saves.SaveAsync(0, new ProbePayload { Label = "slot0", Value = 99 }, "consumer test", CancellationToken.None);
            var slot = await saves.LoadAsync(0, CancellationToken.None);
            if (slot.Status != SaveLoadStatus.Loaded || slot.Data.Value != 99)
                throw new InvalidOperationException("VersionedSaveService roundtrip failed.");

            var ledger = new SequencedReceiptLedger<ProbeReceipt>(
                Array.Empty<ProbeReceipt>(),
                r => r.Id,
                (_, _) => Task.CompletedTask);
            var first = await ledger.CommitAsync("r1", r => r.Amount == 7,
                seq => new ProbeReceipt { Id = "r1", Amount = 7, Sequence = seq }, CancellationToken.None);
            var duplicate = await ledger.CommitAsync("r1", r => r.Amount == 7,
                seq => new ProbeReceipt { Id = "r1", Amount = 7, Sequence = seq }, CancellationToken.None);
            if (first.Status != ReceiptCommitStatus.Committed || first.Receipt.Sequence != 1 ||
                duplicate.Status != ReceiptCommitStatus.Duplicate || duplicate.Receipt.Sequence != 1)
                throw new InvalidOperationException("SequencedReceiptLedger deduplication failed.");

            await host.StopAsync();
            Console.WriteLine("PACKAGE_CONSUMER_PASSED");
            return 0;
        }
        finally
        {
            if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
        }
    }

    private sealed class ProbeModule : GameModule
    {
        private readonly Action onStart;
        public ProbeModule(Action onStart) => this.onStart = onStart;
        public override string Id => "consumer.probe";
        public override Task StartAsync(GameContext context, CancellationToken token)
        {
            onStart();
            return Task.CompletedTask;
        }
    }

    public sealed class ProbePayload
    {
        public string Label { get; set; }
        public int Value { get; set; }
    }

    public sealed class ProbeReceipt
    {
        public string Id { get; set; }
        public int Amount { get; set; }
        public long Sequence { get; set; }
    }
}
'@
    [IO.File]::WriteAllText((Join-Path $consumerDir 'Program.cs'), $programCs, $utf8)

    $packagesCache = Join-Path $consumerDir 'packages'
    $consumerProject = Join-Path $consumerDir 'ExternalConsumer.csproj'
    & dotnet restore $consumerProject --packages $packagesCache --nologo
    if ($LASTEXITCODE -ne 0) { throw "External consumer restore failed (exit $LASTEXITCODE)." }

    & dotnet build $consumerProject --no-restore --configuration $Configuration --nologo
    if ($LASTEXITCODE -ne 0) { throw "External consumer build failed (exit $LASTEXITCODE)." }

    $output = & dotnet run --project $consumerProject --no-build --configuration $Configuration
    if ($LASTEXITCODE -ne 0) { throw "External consumer run failed (exit $LASTEXITCODE)." }
    $joined = ($output | Out-String)
    if ($joined -notmatch 'PACKAGE_CONSUMER_PASSED') {
        throw "External consumer did not report PACKAGE_CONSUMER_PASSED. Output:`n$joined"
    }

    Write-Host 'Verifying AwithGameFrame.Analyzers guardrail in external Domain project...'
    $analyzerConsumerDir = Join-Path $consumerDir 'Sample.Domain'
    [IO.Directory]::CreateDirectory($analyzerConsumerDir) | Out-Null
    $analyzerCsproj = @"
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
    $analyzerProjectPath = Join-Path $analyzerConsumerDir 'Sample.Domain.csproj'
    [IO.File]::WriteAllText($analyzerProjectPath, $analyzerCsproj, $utf8)
    $badDomainCs = @'
using System.IO;

namespace Sample.Domain
{
    public sealed class BadRule
    {
        public bool Check(string path) => File.Exists(path);
    }
}
'@
    $domainSourcePath = Join-Path $analyzerConsumerDir 'Rule.cs'
    [IO.File]::WriteAllText($domainSourcePath, $badDomainCs, $utf8)

    & dotnet restore $analyzerProjectPath --packages $packagesCache --nologo
    if ($LASTEXITCODE -ne 0) { throw "Analyzer consumer restore failed (exit $LASTEXITCODE)." }

    $previousErrorAction = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    $analyzerBuildOut = & dotnet build $analyzerProjectPath --no-restore --configuration $Configuration --nologo 2>&1
    $analyzerExit = $LASTEXITCODE
    $ErrorActionPreference = $previousErrorAction
    $analyzerText = ($analyzerBuildOut | Out-String)
    if ($analyzerExit -eq 0 -or $analyzerText -notmatch 'AWITH001') {
        throw "Expected AwithGameFrame.Analyzers to fail build with AWITH001 on impure Domain code (exit=$analyzerExit). Output:`n$analyzerText"
    }

    $cleanDomainCs = @'
namespace Sample.Domain
{
    public sealed class CleanRule
    {
        public int Add(int a, int b) => a + b;
    }
}
'@
    [IO.File]::WriteAllText($domainSourcePath, $cleanDomainCs, $utf8)
    & dotnet build $analyzerProjectPath --no-restore --configuration $Configuration --nologo
    if ($LASTEXITCODE -ne 0) { throw "Clean Sample.Domain build failed unexpectedly (exit $LASTEXITCODE)." }

    Write-Host 'Verifying AwithGameFrame.Cli (awith) global tool installation and commands...'
    $toolDir = Join-Path $consumerDir 'tool-bin'
    $nugetConfigPath = Join-Path $consumerDir 'nuget.config'
    & dotnet tool install AwithGameFrame.Cli --tool-path $toolDir --version $version --configfile $nugetConfigPath --no-cache
    if ($LASTEXITCODE -ne 0) { throw "dotnet tool install AwithGameFrame.Cli failed (exit $LASTEXITCODE)." }

    $isWin = [System.Runtime.InteropServices.RuntimeInformation]::IsOSPlatform([System.Runtime.InteropServices.OSPlatform]::Windows)
    $awithBin = Join-Path $toolDir ($(if ($isWin) { 'awith.exe' } else { 'awith' }))
    if (-not (Test-Path -LiteralPath $awithBin -PathType Leaf)) {
        throw "Installed awith executable was not found at $awithBin"
    }

    $verOut = (& $awithBin version | Out-String).Trim()
    if ($LASTEXITCODE -ne 0 -or $verOut -notmatch [Regex]::Escape($version)) {
        throw "awith version check failed (exit=$LASTEXITCODE, output='$verOut')."
    }

    & $awithBin check unity-meta --assets (Join-Path $repositoryRoot 'adapters/unity-verification')
    if ($LASTEXITCODE -ne 0) { throw "awith check unity-meta failed on adapters/unity-verification (exit $LASTEXITCODE)." }

    & $awithBin check docs --root $repositoryRoot
    if ($LASTEXITCODE -ne 0) { throw "awith check docs failed on repository root (exit $LASTEXITCODE)." }

    $skillsOut = (& $awithBin skills list | Out-String)
    if ($LASTEXITCODE -ne 0 -or $skillsOut -notmatch 'awith-architecture-guardrails' -or $skillsOut -notmatch 'awith-unity-verification') {
        throw "awith skills list failed (exit=$LASTEXITCODE, output='$skillsOut')."
    }

    $externalRepoDir = Join-Path $consumerDir 'ExternalGameRepo'
    $externalPackagesDir = Join-Path $externalRepoDir 'Packages'
    [IO.Directory]::CreateDirectory($externalPackagesDir) | Out-Null
    & $awithBin skills init --target all --all-skills --root $externalRepoDir
    if ($LASTEXITCODE -ne 0) { throw "awith skills init failed (exit $LASTEXITCODE)." }
    foreach ($expectedSkill in @(
        '.agents/skills/awith-architecture-guardrails/SKILL.md',
        '.claude/skills/awith-unity-verification/SKILL.md',
        '.cursor/rules/awith-safe-delivery.mdc'
    )) {
        $skillPath = Join-Path $externalRepoDir $expectedSkill
        if (-not (Test-Path -LiteralPath $skillPath -PathType Leaf)) {
            throw "Expected installed skill file not found: $skillPath"
        }
    }

    $externalManifest = Join-Path $externalPackagesDir 'manifest.json'
    [IO.File]::WriteAllText($externalManifest, "{ `"dependencies`": { `"com.unity.ugui`": `"1.0.0`" } }`n", $utf8)
    & $awithBin upm link --manifest $externalManifest --framework $repositoryRoot --verification-only
    if ($LASTEXITCODE -ne 0) { throw "awith upm link failed (exit $LASTEXITCODE)." }
    $manifestContent = Get-Content -LiteralPath $externalManifest -Raw
    if ($manifestContent -notmatch 'com\.awithgameframe\.unity\.verification' -or $manifestContent -notmatch 'file:') {
        throw "awith upm link did not write expected local file: dependency. Manifest:`n$manifestContent"
    }

    if ($IncludeSuites) {
        Write-Host 'Verifying Layer 4 suites external NuGet consumer...'
        $suiteConsumerDir = Join-Path $consumerDir 'SuitesConsumer'
        [IO.Directory]::CreateDirectory($suiteConsumerDir) | Out-Null
        $suiteCsproj = @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net8.0</TargetFramework>
    <Nullable>disable</Nullable>
    <ImplicitUsings>disable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="AwithGameFrame.Simulation" Version="$version" />
    <PackageReference Include="AwithGameFrame.Server.Cluster" Version="$version" />
  </ItemGroup>
</Project>
"@
        $suiteProjectPath = Join-Path $suiteConsumerDir 'SuitesConsumer.csproj'
        [IO.File]::WriteAllText($suiteProjectPath, $suiteCsproj, $utf8)
        $suiteProgramCs = @'
using System;
using System.Text;
using System.Threading.Tasks;
using AwithGameFrame.Core.Hosting;
using AwithGameFrame.Server.Cluster.Battle;
using AwithGameFrame.Server.Cluster.Logic;
using AwithGameFrame.Server.Cluster.Topology;
using AwithGameFrame.Simulation;

internal static class Program
{
    public static async Task<int> Main()
    {
        var world = new SimulationWorld(stepMilliseconds: 33, seed: 7UL);
        EntityId entity = world.CreateEntity();
        world.Step();
        if (!world.IsAlive(entity) || world.Tick != 1)
            throw new InvalidOperationException("SimulationWorld probe failed.");

        var host = new GameHost();
        host.AddModule(new FixedStepSimulationModule(world));
        await host.StartAsync();
        host.Tick(0.04);
        await host.StopAsync();
        if (world.Tick != 2)
            throw new InvalidOperationException("FixedStepSimulationModule probe failed.");

        DateTimeOffset now = DateTimeOffset.UtcNow;
        byte[] secret = Encoding.UTF8.GetBytes("external-suite-consumer-secret!!");
        var registry = new InMemoryClusterRegistry();
        var ledger = new InMemorySettlementLedger();
        await using var battle = new BattleNodeCoordinator("battle-ext", "ws://127.0.0.1:7100", 4, secret, registry, ledger, shardCount: 1, tickRate: 30);
        await battle.StartAsync(now);
        string token = battle.IssueAdmissionToken("room-ext", "player-ext", 0, now.AddMinutes(5));
        if (!battle.TryVerifyAdmission(token, now, out ClusterAdmissionClaim claim) || claim.PlayerId != "player-ext")
            throw new InvalidOperationException("ClusterAdmissionToken probe failed.");

        Console.WriteLine("SUITES_PACKAGE_CONSUMER_PASSED");
        return 0;
    }
}
'@
        [IO.File]::WriteAllText((Join-Path $suiteConsumerDir 'Program.cs'), $suiteProgramCs, $utf8)
        & dotnet restore $suiteProjectPath --packages $packagesCache --configfile $nugetConfigPath --nologo
        if ($LASTEXITCODE -ne 0) { throw "Suites consumer restore failed (exit $LASTEXITCODE)." }
        & dotnet build $suiteProjectPath --no-restore --configuration $Configuration --nologo
        if ($LASTEXITCODE -ne 0) { throw "Suites consumer build failed (exit $LASTEXITCODE)." }
        $suiteOut = (& dotnet run --project $suiteProjectPath --no-build --configuration $Configuration | Out-String)
        if ($LASTEXITCODE -ne 0 -or $suiteOut -notmatch 'SUITES_PACKAGE_CONSUMER_PASSED') {
            throw "Suites consumer run failed (exit=$LASTEXITCODE). Output:`n$suiteOut"
        }
    }

    Write-Host "External package verification passed (version $version, packages: $($allIds -join ', '))."
}
finally {
    if (Test-Path -LiteralPath $consumerDir) {
        Remove-Item -LiteralPath $consumerDir -Recurse -Force -ErrorAction SilentlyContinue
    }
}
