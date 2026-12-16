using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

namespace AwithGameFrame.Tests
{
    public sealed class ConfigurationCopyTests
    {
        [Test]
        public async Task CheckReportsFirstStaleLineAndRefreshPreservesUnityMetadata()
        {
            string root = Path.Combine(Path.GetTempPath(), "AwithConfigurationCopy", Guid.NewGuid().ToString("N"));
            var location = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
            while (location != null && !File.Exists(Path.Combine(location.FullName, "tools", "game.ps1")))
                location = location.Parent;
            Assert.That(location, Is.Not.Null);
            try
            {
                var tools = Directory.CreateDirectory(Path.Combine(root, "tools"));
                foreach (string name in new[] { "game.ps1", "build-identity.ps1" })
                    File.Copy(Path.Combine(location.FullName, "tools", name), Path.Combine(tools.FullName, name));
                var game = Directory.CreateDirectory(Path.Combine(root, "games", "Pilot"));
                File.WriteAllText(Path.Combine(game.FullName, "game.json"),
                    "{\"schemaVersion\":1,\"name\":\"Pilot\",\"engine\":\"unity\"," +
                    "\"applicationProject\":\"src/Pilot.Application/Pilot.Application.csproj\"," +
                    "\"serverProject\":\"server/Pilot.Server/Pilot.Server.csproj\"}");
                var configuration = game.CreateSubdirectory("configuration");
                string source = Path.Combine(configuration.FullName, "items.csv");
                const string destination = "client/Unity/Assets/Resources/items.csv";
                string copy = Path.Combine(game.FullName, destination);
                Directory.CreateDirectory(Path.GetDirectoryName(copy));
                File.WriteAllText(Path.Combine(configuration.FullName, "copies.json"),
                    "[{\"source\":\"configuration/items.csv\",\"destination\":\"" + destination + "\"}]");
                File.WriteAllText(source, "Id,Name\r\n1,New\r\n");
                File.WriteAllText(copy, "Id,Name\r\n1,Old\r\n");
                File.WriteAllText(copy + ".meta", "guid: 8af3b138f7794e11ac83dcc95677d603\n");

                var stale = await Run(tools.FullName, "-Check");
                Assert.That(stale.ExitCode, Is.Not.Zero, stale.Output);
                Assert.That(stale.Output, Does.Contain(destination + ":2"));
                Assert.That(File.ReadAllText(copy), Does.Contain("Old"));

                var refreshed = await Run(tools.FullName);
                Assert.That(refreshed.ExitCode, Is.Zero, refreshed.Output);
                Assert.That(File.ReadAllBytes(copy), Is.EqualTo(File.ReadAllBytes(source)));
                Assert.That(File.ReadAllText(copy + ".meta"), Is.EqualTo("guid: 8af3b138f7794e11ac83dcc95677d603\n"));

                var current = await Run(tools.FullName, "-Check");
                Assert.That(current.ExitCode, Is.Zero, current.Output);
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        [Test]
        public async Task DeclaredConfigurationGroupsGenerateCheckAndRejectDuplicateOutputs()
        {
            string root = Path.Combine(Path.GetTempPath(), "AwithMultiConfig", Guid.NewGuid().ToString("N"));
            var location = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
            while (location != null && !File.Exists(Path.Combine(location.FullName, "tools", "game.ps1")))
                location = location.Parent;
            Assert.That(location, Is.Not.Null);
            try
            {
                var tools = Directory.CreateDirectory(Path.Combine(root, "tools"));
                foreach (string name in new[] { "game.ps1", "build-identity.ps1" })
                    File.Copy(Path.Combine(location.FullName, "tools", name), Path.Combine(tools.FullName, name));
                CopyDirectory(Path.Combine(location.FullName, "tools", "ConfigGen"), Path.Combine(tools.FullName, "ConfigGen"));
                File.Copy(Path.Combine(location.FullName, ".editorconfig"), Path.Combine(root, ".editorconfig"));
                File.Copy(Path.Combine(location.FullName, "Directory.Build.props"), Path.Combine(root, "Directory.Build.props"));
                File.Copy(Path.Combine(location.FullName, "tools", "Directory.Build.props"), Path.Combine(tools.FullName, "Directory.Build.props"));

                var game = Directory.CreateDirectory(Path.Combine(root, "games", "Pilot"));
                Directory.CreateDirectory(Path.Combine(game.FullName, "src", "Pilot.Application"));
                Directory.CreateDirectory(Path.Combine(game.FullName, "configuration", "Extra", "Data"));
                File.WriteAllText(Path.Combine(game.FullName, "configuration", "Extra", "schema.json"),
                    "{\"namespace\":\"Pilot.Extra\",\"tables\":[{\"name\":\"Quest\",\"fields\":[{\"name\":\"Id\",\"type\":\"int\"},{\"name\":\"Title\",\"type\":\"string\"}]}]}");
                File.WriteAllText(Path.Combine(game.FullName, "configuration", "Extra", "Data", "Quest.json"),
                    "[{\"Id\":1,\"Title\":\"First\"}]");

                string manifestPath = Path.Combine(game.FullName, "game.json");
                File.WriteAllText(manifestPath,
                    "{\"schemaVersion\":1,\"name\":\"Pilot\",\"engine\":\"unity\"," +
                    "\"applicationProject\":\"src/Pilot.Application/Pilot.Application.csproj\"," +
                    "\"serverProject\":\"server/Pilot.Server/Pilot.Server.csproj\"," +
                    "\"configurations\":[{\"schema\":\"configuration/Extra/schema.json\",\"data\":\"configuration/Extra/Data\",\"output\":\"Runtime/Generated/Extra\"}]}");

                var generated = await Run(tools.FullName);
                Assert.That(generated.ExitCode, Is.Zero, generated.Output);
                Assert.That(File.Exists(Path.Combine(game.FullName, "src", "Pilot.Application", "Runtime", "Generated", "Extra", "Quest.cs")), Is.True);
                Assert.That(File.Exists(Path.Combine(game.FullName, "src", "Pilot.Application", "Runtime", "Generated", "Extra", "Quest.json")), Is.True);

                var verified = await Run(tools.FullName, "-Check");
                Assert.That(verified.ExitCode, Is.Zero, verified.Output);

                File.WriteAllText(manifestPath,
                    "{\"schemaVersion\":1,\"name\":\"Pilot\",\"engine\":\"unity\"," +
                    "\"applicationProject\":\"src/Pilot.Application/Pilot.Application.csproj\"," +
                    "\"serverProject\":\"server/Pilot.Server/Pilot.Server.csproj\"," +
                    "\"configurations\":[" +
                    "{\"schema\":\"configuration/Extra/schema.json\",\"data\":\"configuration/Extra/Data\",\"output\":\"Runtime/Generated/Extra\"}," +
                    "{\"schema\":\"configuration/Extra/schema.json\",\"data\":\"configuration/Extra/Data\",\"output\":\"Runtime/Generated/Extra\"}]}");

                var duplicate = await Run(tools.FullName, "-Check");
                Assert.That(duplicate.ExitCode, Is.Not.Zero, duplicate.Output);
                Assert.That(duplicate.Output, Does.Contain("Duplicate configuration output directory"));
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        private static void CopyDirectory(string source, string destination)
        {
            Directory.CreateDirectory(destination);
            foreach (string file in Directory.EnumerateFiles(source))
                File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
            foreach (string directory in Directory.EnumerateDirectories(source))
            {
                string name = Path.GetFileName(directory);
                if (string.Equals(name, "bin", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, "obj", StringComparison.OrdinalIgnoreCase)) continue;
                CopyDirectory(directory, Path.Combine(destination, name));
            }
        }

        private static async Task<(int ExitCode, string Output)> Run(string tools, params string[] options)
        {
            var start = new ProcessStartInfo(OperatingSystem.IsWindows() ? "powershell.exe" : "pwsh")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            foreach (string argument in new[] { "-NoProfile", "-File", Path.Combine(tools, "game.ps1"), "config", "-Name", "Pilot" })
                start.ArgumentList.Add(argument);
            foreach (string option in options) start.ArgumentList.Add(option);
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
