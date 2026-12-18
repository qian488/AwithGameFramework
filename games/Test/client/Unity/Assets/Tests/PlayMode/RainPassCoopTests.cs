using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Networking.Content;
using NUnit.Framework;
using Test.Application.Combat;
using Test.Application.Expedition;
using Test.Application.Showcase;
using Test.Client.Combat;
using Test.Client.Showcase;
using Test.Domain.Expedition;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.Users;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Test.Client.Tests
{
    public sealed class RainPassCoopTests
    {
        private Gamepad first, second, secondReconnect;
        private string tempProfile;

        [UnityTest]
        public IEnumerator SecondSeatKeepsItsControlsOutOfTheSharedPauseMenu()
        {
            yield return SceneManager.LoadSceneAsync(ShowcaseHub.ScenePath);
            var startup = ShowcasePlayerSmoke.ReadyAsync();
            while (!startup.IsCompleted) yield return null;
            var hub = startup.GetAwaiter().GetResult();
            int usersBefore = InputUser.all.Count;
            ShowcasePlayerSmoke.Click(hub.View.Cards[(int)ShowcaseRoute.RainPassCoop]);
            var playing = ShowcasePlayerSmoke.Playing(hub);
            while (!playing.IsCompleted) yield return null;
            playing.GetAwaiter().GetResult();
            var raid = hub.Raid;
            first = InputSystem.AddDevice<Gamepad>();
            second = InputSystem.AddDevice<Gamepad>();
            yield return Press(first, GamepadButton.South);
            yield return Press(second, GamepadButton.South);
            yield return Press(first, GamepadButton.South);
            yield return Press(second, GamepadButton.South);
            Assert.That(raid.Session.Phase, Is.EqualTo(RaidPhase.Fighting));
            Assert.That(raid.Session.Device(0), Is.EqualTo(first.deviceId));
            Assert.That(raid.Session.Device(1), Is.EqualTo(second.deviceId));
            yield return Press(first, GamepadButton.Start);
            Assert.That(raid.Session.Phase, Is.EqualTo(RaidPhase.Paused));
            int tick = raid.Session.State.Tick;
            yield return Press(second, GamepadButton.South);
            Assert.That(raid.Session.Phase, Is.EqualTo(RaidPhase.Paused));
            Assert.That(raid.Session.State.Tick, Is.EqualTo(tick));
            ShowcasePlayerSmoke.Click(raid.View.Leave);
            var returned = ShowcasePlayerSmoke.Returned(hub, ShowcaseRoute.RainPassCoop);
            while (!returned.IsCompleted) yield return null;
            returned.GetAwaiter().GetResult();
            Assert.That(InputUser.all.Count, Is.EqualTo(usersBefore));
        }

        [UnityTest]
        public IEnumerator CoopExpeditionCrossSegmentRecoveryAndSeatReconnectFollowSceneLifecycle()
        {
            tempProfile = Path.Combine(Path.GetTempPath(), "rpce-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(tempProfile);
            RainPassRaid.ProfileDirectoryOverride = tempProfile;

            var seedTask = SeedRestCheckpointAsync(tempProfile);
            yield return Await(seedTask);
            string seededFingerprint = seedTask.Result;

            yield return SceneManager.LoadSceneAsync(ShowcaseHub.ScenePath);
            var startup = ShowcasePlayerSmoke.ReadyAsync();
            yield return Await(startup);
            var hub = startup.Result;
            int usersBefore = InputUser.all.Count;

            // 1. Cancel a started native load of RainPassExpedition cleanly.
            ShowcasePlayerSmoke.Click(hub.View.Cards[(int)ShowcaseRoute.RainPassExpedition]);
            ShowcasePlayerSmoke.Click(hub.View.Cancel);
            yield return Await(ShowcasePlayerSmoke.WaitAsync(() => hub.Phase == ShowcasePhase.Lobby && hub.OwnedSceneCount == 0,
                "Co-op expedition cancel cleanup"));
            Assert.That(InputUser.all.Count, Is.EqualTo(usersBefore));

            // 2. Initialization failure transitions to LoadFailed with zero leaked scenes, and Retry succeeds into Rest.
            hub.BeforeInitialize = (_, _) => throw new InvalidOperationException("Injected co-op expedition init failure.");
            LogAssert.Expect(LogType.Warning, new Regex("Showcase RainPassExpedition / LoadFailed"));
            ShowcasePlayerSmoke.Click(hub.View.Cards[(int)ShowcaseRoute.RainPassExpedition]);
            yield return Await(ShowcasePlayerSmoke.WaitAsync(() => hub.Phase == ShowcasePhase.LoadFailed,
                "Co-op expedition load failure"));
            Assert.That(hub.OwnedSceneCount, Is.Zero);

            hub.BeforeInitialize = null;
            ShowcasePlayerSmoke.Click(hub.View.Retry);
            yield return Await(ShowcasePlayerSmoke.Playing(hub));
            Assert.That(hub.OwnedSceneCount, Is.EqualTo(1));
            Assert.That(hub.Raid.Expedition.Phase, Is.EqualTo(CoopExpeditionPhase.Rest));
            Assert.That(hub.Raid.Expedition.Fingerprint, Is.EqualTo(seededFingerprint));
            Assert.That(hub.Raid.Expedition.Supply, Is.EqualTo(ExpeditionRules.PostureSupply));

            // 3. Close failure keeps the scene owned in ReturnFailed until Retry completes teardown.
            int leaveAttempts = 0;
            hub.BeforeLeave = _ => ++leaveAttempts == 1
                ? Task.FromException(new InvalidOperationException("Injected co-op expedition teardown failure."))
                : Task.CompletedTask;
            LogAssert.Expect(LogType.Warning, new Regex("Showcase RainPassExpedition / ReturnFailed"));
            ShowcasePlayerSmoke.Click(hub.Raid.View.Leave);
            yield return Await(ShowcasePlayerSmoke.WaitAsync(() => hub.Phase == ShowcasePhase.ReturnFailed,
                "Co-op expedition return failure"));
            Assert.That(hub.OwnedSceneCount, Is.EqualTo(1));

            ShowcasePlayerSmoke.Click(hub.View.Retry);
            yield return Await(ShowcasePlayerSmoke.Returned(hub, ShowcaseRoute.RainPassExpedition));
            Assert.That(leaveAttempts, Is.EqualTo(2));
            Assert.That(hub.OwnedSceneCount, Is.Zero);
            Assert.That(InputUser.all.Count, Is.EqualTo(usersBefore));
            hub.BeforeLeave = null;

            // 4. Re-enter Rest, resume FinalLeg with 2 local seats, disconnect P2 mid-battle, reconnect replacement P2, then leave.
            ShowcasePlayerSmoke.Click(hub.View.Cards[(int)ShowcaseRoute.RainPassExpedition]);
            yield return Await(ShowcasePlayerSmoke.Playing(hub));
            var raid = hub.Raid;
            Assert.That(raid.Expedition.Phase, Is.EqualTo(CoopExpeditionPhase.Rest));

            first = InputSystem.AddDevice<Gamepad>();
            second = InputSystem.AddDevice<Gamepad>();
            yield return Press(first, GamepadButton.South);
            yield return Press(second, GamepadButton.South);
            yield return Press(first, GamepadButton.South);
            yield return Press(second, GamepadButton.South);
            yield return Await(ShowcasePlayerSmoke.WaitAsync(
                () => raid.Expedition.Phase == CoopExpeditionPhase.FinalLeg &&
                      raid.Session.Phase == RaidPhase.Fighting &&
                      !raid.Session.AwaitingNeutral &&
                      raid.Session.State.Tick > 0,
                "Co-op expedition final leg active"));
            Assert.That(raid.Session.State.Sword.Vitality.Health, Is.EqualTo(82));
            Assert.That(raid.Session.State.Bow.Vitality.Health, Is.EqualTo(68));
            Assert.That(raid.Session.State.Sword.Vitality.Posture, Is.Zero);

            InputSystem.RemoveDevice(second);
            yield return Await(ShowcasePlayerSmoke.WaitAsync(() => raid.Session.Phase == RaidPhase.WaitingForDevices,
                "Second seat disconnect pauses final leg"));
            int frozenTick = raid.Session.State.Tick;
            yield return null;
            yield return null;
            Assert.That(raid.Session.State.Tick, Is.EqualTo(frozenTick));

            secondReconnect = InputSystem.AddDevice<Gamepad>();
            yield return Press(secondReconnect, GamepadButton.South);
            yield return Await(ShowcasePlayerSmoke.WaitAsync(
                () => raid.Session.Phase == RaidPhase.Fighting && raid.Session.State.Tick > frozenTick,
                "Replacement second seat resumes final leg"));
            Assert.That(raid.Session.Device(1), Is.EqualTo(secondReconnect.deviceId));

            // Pause and leave back to Hub; scene, InputUsers, and persisted Rest checkpoint remain clean.
            yield return Press(first, GamepadButton.Start);
            Assert.That(raid.Session.Phase, Is.EqualTo(RaidPhase.Paused));
            ShowcasePlayerSmoke.Click(raid.View.Leave);
            yield return Await(ShowcasePlayerSmoke.Returned(hub, ShowcaseRoute.RainPassExpedition));
            Assert.That(hub.OwnedSceneCount, Is.Zero);
            Assert.That(InputUser.all.Count, Is.EqualTo(usersBefore));

            var verifySaved = VerifyRestStillPersistedAsync(tempProfile, seededFingerprint);
            yield return Await(verifySaved);

            yield return Await(hub.ShutdownAsync());
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            RainPassRaid.ProfileDirectoryOverride = null;
            if (first?.added == true) InputSystem.RemoveDevice(first);
            if (second?.added == true) InputSystem.RemoveDevice(second);
            if (secondReconnect?.added == true) InputSystem.RemoveDevice(secondReconnect);
            yield return SceneManager.LoadSceneAsync("SampleScene");
            if (tempProfile != null && Directory.Exists(tempProfile))
                Directory.Delete(tempProfile, true);
        }

        private static async Task<string> SeedRestCheckpointAsync(string profileRoot)
        {
            var files = new Dictionary<string, byte[]>(StringComparer.Ordinal)
            {
                ["contract.json"] = Encoding.UTF8.GetBytes("{\"Id\":\"salt-causeway\",\"BossId\":101}"),
                ["BossStrike.json"] = ReadEmbedded("Test.RainPass.BossStrike.json"),
                ["BossChallenge.json"] = ReadEmbedded("Test.RainPass.BossChallenge.json")
            };
            var entries = new List<ContentFile>();
            foreach (var kv in files)
                entries.Add(new ContentFile(kv.Key, kv.Key, kv.Value.Length, Sha256Hex(kv.Value)));
            var manifest = new ContentManifest("v1", entries);
            files["content-manifest.json"] = manifest.ToJson();

            int port = ReservePort();
            string prefix = $"http://127.0.0.1:{port}/";
            using var listener = new HttpListener();
            listener.Prefixes.Add(prefix);
            listener.Start();
            using var serverCancel = new CancellationTokenSource();
            Task server = ServeFilesAsync(listener, "salt-causeway/v1/", files, serverCancel.Token);
            try
            {
                using var downloads = new DownloadableContracts(new Uri(prefix), Path.Combine(profileRoot, "ContractDownloads"));
                var installed = await downloads.InstallAsync(new DownloadableContractOffer
                {
                    Id = "salt-causeway",
                    Title = "Salt Causeway",
                    Version = "v1"
                }, CancellationToken.None);

                using var expedition = new CoopExpeditionSession(
                    Path.Combine(profileRoot, "RainPassCoopExpedition"),
                    Path.Combine(profileRoot, "RainPassCoopExpeditionReplays"));
                await expedition.OpenAsync();
                await expedition.StartAsync("salt-causeway", "v1", installed.Snapshot.Fingerprint);
                await expedition.SaveFirstLegAsync(120, 2, 20, new CoopLegReport
                {
                    SwordHealth = 82,
                    BowHealth = 68,
                    Arrows = 2,
                    SwordPosture = 30,
                    BowPosture = 25
                });
                await expedition.SelectSupplyAsync(ExpeditionRules.PostureSupply);
                return installed.Snapshot.Fingerprint;
            }
            finally
            {
                serverCancel.Cancel();
                listener.Stop();
                try { await server; } catch { }
            }
        }

        private static async Task VerifyRestStillPersistedAsync(string profileRoot, string expectedFingerprint)
        {
            using var expedition = new CoopExpeditionSession(
                Path.Combine(profileRoot, "RainPassCoopExpedition"),
                Path.Combine(profileRoot, "RainPassCoopExpeditionReplays"));
            await expedition.OpenAsync();
            Assert.That(expedition.Phase, Is.EqualTo(CoopExpeditionPhase.Rest));
            Assert.That(expedition.Fingerprint, Is.EqualTo(expectedFingerprint));
            Assert.That(expedition.Checkpoint.CoopFirstLeg.SwordHealth, Is.EqualTo(82));
        }

        private static async Task ServeFilesAsync(HttpListener listener, string routePrefix, Dictionary<string, byte[]> files, CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                HttpListenerContext ctx;
                try { ctx = await listener.GetContextAsync(); }
                catch { break; }
                string relative = ctx.Request.Url.AbsolutePath.TrimStart('/');
                if (relative.StartsWith(routePrefix, StringComparison.Ordinal) &&
                    files.TryGetValue(relative.Substring(routePrefix.Length), out byte[] payload))
                {
                    ctx.Response.StatusCode = 200;
                    ctx.Response.ContentLength64 = payload.Length;
                    await ctx.Response.OutputStream.WriteAsync(payload, 0, payload.Length);
                }
                else
                {
                    ctx.Response.StatusCode = 404;
                }
                ctx.Response.Close();
            }
        }

        private static int ReservePort()
        {
            var tcp = new TcpListener(IPAddress.Loopback, 0);
            tcp.Start();
            int port = ((IPEndPoint)tcp.LocalEndpoint).Port;
            tcp.Stop();
            return port;
        }

        private static byte[] ReadEmbedded(string resourceName)
        {
            using var stream = typeof(MapBossCatalog).Assembly.GetManifestResourceStream(resourceName)
                ?? throw new InvalidDataException("Missing embedded resource: " + resourceName);
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            return buffer.ToArray();
        }

        private static string Sha256Hex(byte[] data)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", string.Empty).ToLowerInvariant();
        }

        private static IEnumerator Await(Task task)
        {
            while (!task.IsCompleted) yield return null;
            task.GetAwaiter().GetResult();
        }

        private static IEnumerator Press(Gamepad device, GamepadButton key)
        {
            InputSystem.QueueStateEvent(device, new GamepadState().WithButton(key));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(device, new GamepadState());
            yield return null;
            yield return null;
        }
    }
}
