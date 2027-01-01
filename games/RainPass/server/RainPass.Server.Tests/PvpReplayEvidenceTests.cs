using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Test.Application.Combat.Pvp;
using Test.Domain.Combat.Pvp;

namespace Test.Server.Tests
{
    public sealed partial class PvpServerIntegrationTests
    {
        [TestCase(false)]
        [TestCase(true)]
        public async Task ReplaysAuthoritativeInputsAfterTheServerStops(bool interrupted)
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(25));
            using var directory = new ReplayTestDirectory();
            await using var server = await ServerProcess.StartAsync(deadline.Token, replayDirectory: directory.Path);
            await using var first = new PvpClientSession(server.Session);
            await using var second = new PvpClientSession(server.Session);
            var view = new View(first);
            var secondView = new View(second);

            var accepted = await first.JoinAsync("replay", "alpha", cancellationToken: deadline.Token);
            var secondJoin = await second.JoinAsync("replay", "bravo", cancellationToken: deadline.Token);
            Assert.That(accepted.Accepted && secondJoin.Accepted, Is.True);
            await Until(() => view.Current?.PeerConnected == true && secondView.Current?.PeerConnected == true, deadline.Token);
            long inputTick = await SendAndConfirm(first, view, PvpButtons.Attack, 0, deadline.Token);
            await Until(() => view.Current.ServerTick >= inputTick + 2, deadline.Token);

            if (!interrupted)
            {
                await second.LeaveAsync();
                await Until(() => view.Result != null, deadline.Token);
            }
            await server.StopAsync();

            string path = Path.Combine(directory.Path, accepted.MatchId + ".jsonl");
            var verification = await VerifyReplay(path, deadline.Token);
            Assert.That(verification.ExitCode, Is.Zero);
            Assert.That(verification.Event, Is.EqualTo(interrupted ? "pvp_replay_prefix_verified" : "pvp_replay_verified"));
            Assert.That(verification.Data.GetProperty("MatchId").GetString(), Is.EqualTo(accepted.MatchId));
            Assert.That(verification.Data.GetProperty("VerifiedThroughTick").GetInt64(), Is.GreaterThanOrEqualTo(inputTick + 2));
            if (!interrupted)
            {
                Assert.That(verification.Data.GetProperty("EndReason").GetString(), Is.EqualTo("PlayerLeft"));
                Assert.That(verification.Data.GetProperty("VerifiedThroughTick").GetInt64(), Is.EqualTo(view.Result.Tick));
            }

            var lines = await File.ReadAllLinesAsync(path, deadline.Token);
            var frame = JsonNode.Parse(lines[(int)inputTick]);
            var firstControls = frame["input"]["controls"][0];
            Assert.That(firstControls["buttons"].GetValue<int>(), Is.EqualTo((int)PvpButtons.Attack));
            if (interrupted)
            {
                await File.AppendAllTextAsync(path, "{\"kind\":", deadline.Token);
                var prefix = await VerifyReplay(path, deadline.Token);
                Assert.That(prefix.ExitCode, Is.Zero);
                Assert.That(prefix.Event, Is.EqualTo("pvp_replay_prefix_verified"));
                Assert.That(prefix.Data.GetProperty("HasPartialLine").GetBoolean(), Is.True);
                Assert.That(prefix.Data.GetProperty("VerifiedThroughTick").GetInt64(),
                    Is.EqualTo(verification.Data.GetProperty("VerifiedThroughTick").GetInt64()));
                return;
            }

            string hash = frame["input"]["stateHash"].GetValue<string>();
            firstControls["buttons"] = 0;
            lines[(int)inputTick] = frame.ToJsonString();
            await File.WriteAllLinesAsync(path, lines, deadline.Token);
            var divergence = await VerifyReplay(path, deadline.Token);
            var difference = divergence.Data.GetProperty("Difference");
            Assert.That(divergence.ExitCode, Is.EqualTo(1));
            Assert.That(divergence.Event, Is.EqualTo("pvp_replay_diverged"));
            Assert.That(difference.GetProperty("Reason").GetString(), Is.EqualTo("StateMismatch"));
            Assert.That(difference.GetProperty("Tick").GetInt64(), Is.EqualTo(inputTick));
            Assert.That(difference.GetProperty("ExpectedHash").GetString(), Is.EqualTo(hash));
            Assert.That(difference.GetProperty("ActualHash").GetString(), Is.Not.EqualTo(hash));
            Assert.That(difference.GetProperty("Controls").GetArrayLength(), Is.EqualTo(2));

            frame["input"]["tick"] = inputTick + 1;
            lines[(int)inputTick] = frame.ToJsonString();
            await File.WriteAllLinesAsync(path, lines, deadline.Token);
            var gap = await VerifyReplay(path, deadline.Token);
            Assert.That(gap.ExitCode, Is.EqualTo(1));
            Assert.That(gap.Event, Is.EqualTo("pvp_replay_diverged"));
            Assert.That(gap.Data.GetProperty("Difference").GetProperty("Reason").GetString(), Is.EqualTo("NonContinuousTick"));

            var header = JsonNode.Parse(lines[0]);
            header["schemaVersion"] = 2;
            lines[0] = header.ToJsonString();
            await File.WriteAllLinesAsync(path, lines, deadline.Token);
            var incompatible = await VerifyReplay(path, deadline.Token);
            Assert.That(incompatible.ExitCode, Is.EqualTo(1));
            Assert.That(incompatible.Event, Is.EqualTo("pvp_replay_incompatible"));
        }

        private static async Task<(int ExitCode, string Event, JsonElement Data)> VerifyReplay(string path, CancellationToken token)
        {
            var start = new ProcessStartInfo("dotnet")
            {
                RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true
            };
            start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "RainPass.Server.dll"));
            start.ArgumentList.Add("--verify-pvp-replay");
            start.ArgumentList.Add(path);
            using var process = Process.Start(start);
            var output = process.StandardOutput.ReadToEndAsync(token);
            var error = process.StandardError.ReadToEndAsync(token);
            try { await process.WaitForExitAsync(token); }
            finally { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            using var report = JsonDocument.Parse(process.ExitCode == 0 ? await output : await error);
            var root = report.RootElement;
            return (process.ExitCode, root.GetProperty("Event").GetString(), root.GetProperty("Data").Clone());
        }
        private sealed class ReplayTestDirectory : IDisposable
        {
            internal readonly string Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(),
                "RainPassReplay-" + Guid.NewGuid().ToString("N"));

            public void Dispose()
            {
                if (Directory.Exists(Path)) Directory.Delete(Path, recursive: true);
            }
        }
    }
}
