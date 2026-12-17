[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Release',
    [switch]$IncludeGodot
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
    & (Join-Path $PSScriptRoot 'pack-packages.ps1') -Configuration $Configuration -OutputDirectory $feedDir -IncludeGodot:$IncludeGodot

    $portableIds = @('AwithGameFrame.Core', 'AwithGameFrame.Data', 'AwithGameFrame.Gameplay', 'AwithGameFrame.Networking')
    $allIds = if ($IncludeGodot) { $portableIds + @('AwithGameFrame.Godot') } else { $portableIds }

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
            if ($portableIds -contains $id) {
                foreach ($libEntry in @("lib/netstandard2.1/$id.dll", "lib/netstandard2.1/$id.xml")) {
                    if ($entries -notcontains $libEntry) {
                        throw "Portable package $id is missing '$libEntry'."
                    }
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
    Write-Host "External package verification passed (version $version, packages: $($allIds -join ', '))."
}
finally {
    if (Test-Path -LiteralPath $consumerDir) {
        Remove-Item -LiteralPath $consumerDir -Recurse -Force -ErrorAction SilentlyContinue
    }
}
