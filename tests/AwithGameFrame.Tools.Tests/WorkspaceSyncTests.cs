using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

namespace AwithGameFrame.Tests
{
    public sealed class WorkspaceSyncTests
    {
        [TestCase("sync", "unity", false, "missing Assets")]
        [TestCase("sync", "godot", false, "requires project.godot and one root .csproj")]
        [TestCase("sync", "unity", true, "missing ProjectSettings/ProjectVersion.txt")]
        [TestCase("dev", "unity", false, "missing ProjectSettings/ProjectVersion.txt")]
        public async Task ReportsMissingClientPrerequisitesBeforeBuilding(string command, string engine, bool isolated, string expectedError)
        {
            DirectoryInfo repository = FindRepository();

            var root = Directory.CreateTempSubdirectory("AwithSync-");
            try
            {
                var tools = root.CreateSubdirectory("tools");
                foreach (string script in new[] { "game.ps1", "build-identity.ps1", "workspace-client.ps1", "workspace-dev.ps1" })
                    File.Copy(Path.Combine(repository.FullName, "tools", script), Path.Combine(tools.FullName, script));

                var game = Directory.CreateDirectory(Path.Combine(root.FullName, "games", "Pilot"));
                string manifest =
                    "{\"schemaVersion\":1,\"name\":\"Pilot\",\"engine\":\"" + engine + "\"," +
                    "\"applicationProject\":\"src/Pilot.Application/Pilot.Application.csproj\"," +
                    "\"serverProject\":\"server/Pilot.Server/Pilot.Server.csproj\"}";
                File.WriteAllText(Path.Combine(game.FullName, "game.json"), manifest);

                string[] arguments = { command, "-Name", "Pilot" };
                if (isolated)
                {
                    var fixture = root.CreateSubdirectory("Fixture");
                    File.WriteAllText(Path.Combine(fixture.FullName, "game.json"), manifest);
                    Directory.CreateDirectory(Path.Combine(fixture.FullName, "client", "Probe", "Assets"));
                    arguments = arguments.Concat(new[] { "-ClientGameRoot", fixture.FullName, "-ClientDirectory", "Probe" }).ToArray();
                }
                if (command == "dev")
                    Directory.CreateDirectory(Path.Combine(game.FullName, "client", "Unity", "Assets"));

                (int exitCode, string log) = await RunGameCommand(tools, arguments);
                Assert.That(exitCode, Is.Not.Zero, log);
                Assert.That(log.ReplaceLineEndings(" "), Does.Contain(expectedError), log);
                string artifacts = Path.Combine(root.FullName, "artifacts");
                if (command == "dev")
                {
                    string reportPath = Directory.GetFiles(artifacts, "dev-report.json", SearchOption.AllDirectories).Single();
                    using JsonDocument report = JsonDocument.Parse(File.ReadAllText(reportPath));
                    Assert.That(report.RootElement.GetProperty("failedPhase").GetString(), Is.EqualTo("client-preflight"));
                    JsonElement build = report.RootElement.GetProperty("phases").EnumerateArray()
                        .Single(phase => phase.GetProperty("id").GetString() == "build");
                    Assert.That(build.GetProperty("status").GetString(), Is.EqualTo("not-run"));
                }
                else
                {
                    Assert.That(Directory.Exists(artifacts), Is.False, log);
                }
            }
            finally
            {
                root.Delete(recursive: true);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public async Task CreatesWorkspaceWithConfiguredServerMode(bool clientOnly)
        {
            DirectoryInfo repository = FindRepository();
            var root = Directory.CreateTempSubdirectory("AwithNewWorkspace-");
            try
            {
                var tools = root.CreateSubdirectory("tools");
                foreach (string script in new[] { "game.ps1", "build-identity.ps1" })
                    File.Copy(Path.Combine(repository.FullName, "tools", script), Path.Combine(tools.FullName, script));

                string source = Path.Combine(repository.FullName, "templates", "game-workspace");
                foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
                {
                    string destination = Path.Combine(root.FullName, "templates", "game-workspace", Path.GetRelativePath(source, file));
                    Directory.CreateDirectory(Path.GetDirectoryName(destination));
                    File.Copy(file, destination);
                }

                string[] arguments = { "new", "-Name", "Pilot", "-Engine", "godot" };
                if (clientOnly)
                    arguments = arguments.Append("-ClientOnly").ToArray();
                (int exitCode, string log) = await RunGameCommand(tools, arguments);
                Assert.That(exitCode, Is.Zero, log);

                string game = Path.Combine(root.FullName, "games", "Pilot");
                using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(game, "game.json")));
                using var module = JsonDocument.Parse(File.ReadAllText(Path.Combine(game, "module.json")));
                bool declaresServer = manifest.RootElement.TryGetProperty("serverProject", out JsonElement server);
                Assert.That(declaresServer, Is.EqualTo(!clientOnly));
                Assert.That(Directory.Exists(Path.Combine(game, "server")), Is.EqualTo(!clientOnly));
                Assert.That(module.RootElement.GetProperty("sourcePaths").EnumerateArray().Any(path =>
                    path.GetString() == "games/Pilot/server"), Is.EqualTo(!clientOnly));
                if (clientOnly)
                {
                    (int serverExit, string serverLog) = await RunGameCommand(tools, "run-server", "-Name", "Pilot");
                    Assert.That(serverExit, Is.Not.Zero, serverLog);
                    Assert.That(serverLog.ReplaceLineEndings(" "), Does.Contain("has no serverProject in game.json."), serverLog);
                }
                else
                {
                    Assert.That(server.GetString(), Is.EqualTo("server/Pilot.Server/Pilot.Server.csproj"));
                    Assert.That(File.Exists(Path.Combine(game, server.GetString())), Is.True);
                }
            }
            finally
            {
                root.Delete(recursive: true);
            }
        }

        private static DirectoryInfo FindRepository()
        {
            DirectoryInfo repository = new(TestContext.CurrentContext.TestDirectory);
            while (repository != null && !File.Exists(Path.Combine(repository.FullName, "tools", "game.ps1")))
                repository = repository.Parent;
            Assert.That(repository, Is.Not.Null);
            return repository;
        }

        private static async Task<(int ExitCode, string Log)> RunGameCommand(DirectoryInfo tools, params string[] arguments)
        {
            var start = new ProcessStartInfo(OperatingSystem.IsWindows() ? "powershell.exe" : "pwsh")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            foreach (string argument in new[] { "-NoProfile", "-File", Path.Combine(tools.FullName, "game.ps1") }.Concat(arguments))
                start.ArgumentList.Add(argument);
            using var process = Process.Start(start);
            Task<string> output = process.StandardOutput.ReadToEndAsync();
            Task<string> error = process.StandardError.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            try { await process.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException) { process.Kill(true); throw; }
            return (process.ExitCode, await output + await error);
        }
    }
}
