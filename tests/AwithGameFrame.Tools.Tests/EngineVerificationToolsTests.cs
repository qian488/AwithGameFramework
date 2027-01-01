using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

namespace AwithGameFrame.Tests
{
    public sealed class EngineVerificationToolsTests
    {
        private const string PreviousDigest = "Previous passing run.";
        private DirectoryInfo root;
        private DirectoryInfo repository;

        [SetUp]
        public void CreateFixture()
        {
            repository = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
            while (repository != null && !File.Exists(Path.Combine(repository.FullName, "tools", "playtest.ps1")))
                repository = repository.Parent;
            Assert.That(repository, Is.Not.Null);
            root = Directory.CreateTempSubdirectory("AwithVerification-");
            root.CreateSubdirectory("tools");
        }

        [TearDown]
        public void DeleteFixture() => root?.Delete(recursive: true);

        [TestCase("OrdinaryTests", null, false, "No successful L1 test run")]
        [TestCase("PersonaPlaytestTests", "industry-balance-summary.md", false, "Playtest evidence was not generated")]
        [TestCase("PersonaPlaytestTests", null, true, "Playtest evidence was not generated")]
        [TestCase("PersonaPlaytestTests", null, false, null)]
        public async Task PlaytestOnlyPublishesFreshEvidence(string testClass, string omittedReport, bool withUnity, string failure)
        {
            CopyScript("playtest.ps1");
            DirectoryInfo tests = root.CreateSubdirectory("games/Probe/tests/Probe.Application.Tests");
            File.WriteAllText(Path.Combine(tests.FullName, "Probe.Application.Tests.csproj"),
                "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net8.0</TargetFramework>" +
                "<IsTestProject>true</IsTestProject></PropertyGroup><ItemGroup>" +
                "<PackageReference Include=\"Microsoft.NET.Test.Sdk\" Version=\"17.12.0\"/>" +
                "<PackageReference Include=\"NUnit\" Version=\"4.3.2\"/>" +
                "<PackageReference Include=\"NUnit3TestAdapter\" Version=\"5.0.0\"/>" +
                "</ItemGroup></Project>");
            const string Reports = "\"l1-persona-summary.md\", \"industry-balance-summary.md\", \"pvp-ladder-summary.md\"";
            File.WriteAllText(Path.Combine(tests.FullName, "ProbeTests.cs"),
                "using System; using System.IO; using NUnit.Framework;" +
                $"public sealed class {testClass} {{ [Test] public void Reports() {{" +
                "string dir = Environment.GetEnvironmentVariable(\"AWITH_PLAYTEST_DIGEST_DIR\");" +
                $"foreach (string name in new[] {{ {Reports} }})" +
                $"if (name != \"{omittedReport}\") File.WriteAllText(Path.Combine(dir, name), \"Fresh evidence.\");" +
                "} }");
            File.WriteAllText(Path.Combine(root.FullName, "tools", "verify-game-unity.ps1"),
                "param($Name,$EditorPath,[switch]$RunTests,$TestMode,$TestFilter); Write-Host 'UNITY_STUB_RAN'");
            var digest = root.CreateSubdirectory("artifacts/PlaytestDigest");
            string latest = Path.Combine(digest.FullName, "latest.md");
            var output = root.CreateSubdirectory("published");
            string published = Path.Combine(output.FullName, "digest.md");
            File.WriteAllText(latest, PreviousDigest);
            File.WriteAllText(published, PreviousDigest);
            File.WriteAllText(Path.Combine(output.FullName, "industry-balance-summary.md"), "Stale L1 evidence.");
            File.WriteAllText(Path.Combine(output.FullName, "l2-gamefeel-summary.md"), "Stale Unity evidence.");

            var args = new List<string> { "-Name", "Probe", "-OutputDirectory", output.FullName };
            if (withUnity) args.Add("-WithUnity");
            var result = await RunScript("playtest.ps1", withUnity ? Environment.ProcessPath : null, args.ToArray());

            if (withUnity) Assert.That(result.Log, Does.Contain("UNITY_STUB_RAN"));
            if (failure != null)
            {
                Assert.That(result.ExitCode, Is.Not.Zero, result.Log);
                Assert.That(result.Log, Does.Contain(failure));
                Assert.That(File.ReadAllText(latest), Is.EqualTo(PreviousDigest));
                Assert.That(File.ReadAllText(published), Is.EqualTo(PreviousDigest));
                return;
            }

            Assert.That(result.ExitCode, Is.Zero, result.Log);
            Assert.That(File.ReadAllText(latest), Is.EqualTo(File.ReadAllText(published)).And.Contain("Fresh evidence."));
            Assert.That(File.ReadAllText(latest), Does.Not.Contain("Stale Unity evidence."));
            Assert.That(File.Exists(Path.Combine(output.FullName, "l1-tests.trx")), Is.True);
        }

        [Test]
        public async Task PlaytestValidatesUnityBeforeStartingL1()
        {
            CopyScript("playtest.ps1");
            DirectoryInfo tests = root.CreateSubdirectory("games/Probe/tests/Probe.Application.Tests");
            File.WriteAllText(Path.Combine(tests.FullName, "Probe.Application.Tests.csproj"), "<Project/>");

            var result = await RunScript("playtest.ps1", null, "-Name", "Probe", "-WithUnity");

            Assert.That(result.ExitCode, Is.Not.Zero, result.Log);
            Assert.That(result.Log, Does.Contain("AWITH_UNITY_EDITOR").And.Not.Contain("=== L1:"));
            Assert.That(Directory.Exists(Path.Combine(root.FullName, "artifacts")), Is.False, result.Log);
        }

        [TestCase("Write-Output 'PROBE_PASSED'", null, false)]
        [TestCase("Write-Output 'PROBE_PASSED'; Write-Output 'ObjectDB instances leaked at exit'", "logs reported", false)]
        [TestCase("Write-Output 'PROBE_PASSED'; exit 7", "code 7", false)]
        [TestCase("Write-Output 'Started'", "Missing success marker", false)]
        [TestCase("Write-Output 'PROBE_PASSED'; Start-Sleep -Seconds 30", "timed out", true)]
        public async Task WorkspacePlaytestRequiresCleanExitAndFreshSuccessEvidence(string script, string error, bool timedOut)
        {
            CopyScript("playtest.ps1");
            CopyScript("workspace-playtest.ps1");
            var game = root.CreateSubdirectory("games/Probe");
            File.WriteAllText(Path.Combine(game.FullName, "game.json"),
                "{\"schemaVersion\":1,\"name\":\"Probe\",\"engine\":\"godot\"}");
            int timeout = timedOut ? 2 : 10;
            File.WriteAllText(Path.Combine(game.FullName, "playtest.json"),
                "{\"schemaVersion\":1,\"scenarios\":[{\"id\":\"online\",\"kind\":\"server-script\"," +
                "\"script\":\"scripts/verify/probe.ps1\",\"successMarkers\":[\"PROBE_PASSED\"]," +
                $"\"timeoutSeconds\":{timeout}" + "}]}");
            var verification = game.CreateSubdirectory("scripts/verify");
            File.WriteAllText(Path.Combine(verification.FullName, "probe.ps1"),
                "param($ServerAssembly,$OutputDirectory)\n" + script);
            string report = Path.Combine(root.FullName, "dev-report.json");
            string assembly = Path.Combine(root.FullName, "server.dll");
            File.WriteAllText(report, JsonSerializer.Serialize(new { serverAssembly = assembly }));
            File.WriteAllText(Path.Combine(root.FullName, "tools", "game.ps1"),
                "param($Command,$Name,$EditorPath,[switch]$SkipClientStartup)\n" +
                "if (!$SkipClientStartup) { throw 'Playtest preparation must not launch with live user data.' }\n" +
                "Write-Host ('DEVELOPMENT_REPORT ' + " +
                "(Join-Path (Split-Path -Parent $PSScriptRoot) 'dev-report.json'))");
            var output = root.CreateSubdirectory("evidence with spaces");

            var result = await RunScript("playtest.ps1", null, "-Name", "Probe", "-EditorPath",
                Environment.ProcessPath, "-OutputDirectory", output.FullName, "-Scenario", "online");

            Assert.That(result.ExitCode, error == null ? Is.Zero : Is.Not.Zero, result.Log);
            var run = Directory.GetDirectories(output.FullName);
            Assert.That(run, Has.Length.EqualTo(1));
            using var evidence = JsonDocument.Parse(File.ReadAllText(Path.Combine(run[0], "playtest-report.json")));
            Assert.That(evidence.RootElement.GetProperty("preparationReport").GetString(), Is.EqualTo(report));
            var scenario = evidence.RootElement.GetProperty("scenarios")[0];
            Assert.That(scenario.GetProperty("timedOut").GetBoolean(), Is.EqualTo(timedOut));
            var command = scenario.GetProperty("command");
            Assert.That(command[6].GetString(), Is.EqualTo(assembly));
            if (error == null)
                Assert.That(scenario.GetProperty("status").GetString(), Is.EqualTo("passed"));
            else
                Assert.That(scenario.GetProperty("error").GetString(), Does.Contain(error));
        }

        [TestCase("Assets/入口.unity", true)]
        [TestCase("Assets/../Assets/入口.unity", false)]
        public async Task UnitySceneValidationAcceptsUnicodeAndRejectsTraversal(string scene, bool reachesSync)
        {
            CopyScript("verify-game-unity.ps1");
            CopyScript("verify-game-unity-metadata.ps1");
            CopyScript("unity-verification-cleanup.ps1");
            File.WriteAllText(Path.Combine(root.FullName, "tools", "game.ps1"), "throw 'REACHED_SYNC_AFTER_SCENE_VALIDATION'");
            var game = root.CreateSubdirectory("games/Probe");
            File.WriteAllText(Path.Combine(game.FullName, "game.json"), "{\"schemaVersion\":1,\"name\":\"Probe\",\"engine\":\"unity\"}");
            var client = game.CreateSubdirectory("client/Unity");
            var assets = client.CreateSubdirectory("Assets");
            File.WriteAllText(Path.Combine(assets.FullName, "入口.unity"), string.Empty);
            File.WriteAllText(Path.Combine(assets.FullName, "入口.unity.meta"), "guid: 3f6c8d08c8f34336bc8da190c1c12df1\n");
            var packages = client.CreateSubdirectory("Packages");
            File.WriteAllText(Path.Combine(packages.FullName, "manifest.json"), "{\"dependencies\":{}}");
            var settings = client.CreateSubdirectory("ProjectSettings");
            File.WriteAllText(Path.Combine(settings.FullName, "ProjectVersion.txt"), "m_EditorVersion: 2022.3.16f1\n");

            var result = await RunScript("verify-game-unity.ps1", null,
                "-Name", "Probe", "-EditorPath", Environment.ProcessPath, "-BuildScene", scene);

            Assert.That(result.ExitCode, Is.Not.Zero, result.Log);
            Assert.That(result.Log, Does.Contain(reachesSync ? "REACHED_SYNC_AFTER_SCENE_VALIDATION" : "Expected a scene under Assets"));
        }

        private void CopyScript(string name) =>
            File.Copy(Path.Combine(repository.FullName, "tools", name), Path.Combine(root.FullName, "tools", name));

        private async Task<(int ExitCode, string Log)> RunScript(string script, string unityEditor, params string[] arguments)
        {
            var start = new ProcessStartInfo(OperatingSystem.IsWindows() ? "powershell.exe" : "pwsh")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                WorkingDirectory = root.FullName
            };
            start.Environment.Remove("AWITH_UNITY_EDITOR");
            if (unityEditor != null) start.Environment["AWITH_UNITY_EDITOR"] = unityEditor;
            foreach (string argument in new[] { "-NoProfile", "-File", Path.Combine(root.FullName, "tools", script) })
                start.ArgumentList.Add(argument);
            foreach (string argument in arguments) start.ArgumentList.Add(argument);

            using var process = Process.Start(start);
            Task<string> stdout = process.StandardOutput.ReadToEndAsync();
            Task<string> stderr = process.StandardError.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            try { await process.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException) { process.Kill(entireProcessTree: true); throw; }
            return (process.ExitCode, await stdout + await stderr);
        }
    }
}
