using System;
using System.IO;
using System.Threading.Tasks;
using Test.Application.Combat;
using Test.Application.Expedition;
using Test.Application.Showcase;
using Test.Client.Showcase;
using Test.Domain.Combat;
using Test.Domain.Expedition;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using static Test.Client.Showcase.ShowcasePlayerSmoke;
using PlaneVector = System.Numerics.Vector2;

namespace Test.Client.Combat
{
    internal static class CoopExpeditionPlayerSmoke
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Start()
        {
            string output = RainPassCamp.Argument("-coop-expedition-smoke");
            if (!UnityEngine.Application.isEditor && !string.IsNullOrEmpty(output)) _ = RunAsync(output);
        }

        private static async Task RunAsync(string output)
        {
            var report = new Report { unity = UnityEngine.Application.unityVersion };
            Gamepad first = null, second = null;
            try
            {
                UnityEngine.Application.runInBackground = true;
                var hub = await ReadyAsync();
                Click(hub.View.Cards[(int)ShowcaseRoute.RainPassExpedition]);
                await Playing(hub);
                var raid = hub.Raid;
                string stage = RainPassCamp.Argument("-coop-expedition-stage");
                bool usePostureSupply = RainPassCamp.Argument("-coop-expedition-route") == "salt-causeway";
                if (stage == "upgrade")
                {
                    var checkpoint = raid.Expedition.Checkpoint;
                    using var updater = new DownloadableContracts(new Uri(RainPassCamp.Argument("-contract-feed")),
                        Path.Combine(RainPassCamp.Argument("-contract-data"), "ContractDownloads"));
                    var installed = await updater.InstallAsync(new DownloadableContractOffer
                        { Id = checkpoint.Route, Version = "v2" }, default);
                    report.version = installed.Snapshot.Manifest.Version;
                    report.fingerprint = installed.Snapshot.Fingerprint;
                    Need(report.version == "v2" && report.fingerprint != checkpoint.Fingerprint, "v2 installed beside the retained checkpoint");
                    report.passed = true;
                    return;
                }
                if (stage == "sync")
                {
                    await WaitAsync(() => raid.Expedition.Latest?.Pending == false, "offline score confirmed");
                    report.completed = report.passed = true;
                    return;
                }
                if (stage == "score-restart")
                {
                    await VerifyScoreAfterRestartAsync(raid.Expedition.Latest);
                    report.completed = report.passed = true;
                    return;
                }
                first = InputSystem.AddDevice<Gamepad>();
                second = InputSystem.AddDevice<Gamepad>();
                if (stage == "rest" && RainPassCamp.Argument("-coop-expedition-route") == "ember-foundry")
                    Click(raid.View.Option);
                await Press(first, GamepadButton.South);
                await Press(second, GamepadButton.South);
                await Press(first, GamepadButton.South);
                Need(raid.Session.Phase == RaidPhase.Lobby, "P1 alone cannot start");
                await Press(second, GamepadButton.South);
                await WaitAsync(() => raid.Session.Phase == RaidPhase.Fighting && !raid.Session.AwaitingNeutral,
                    "expedition leg start");
                if (stage == "rest")
                {
                    await VerifyReconnectionAsync(raid, first, second);
                    report.reconnected = true;
                    await RetryAfterDefeatAsync(raid);
                    report.retried = true;
                    await RaidPlayerSmoke.WinAsync(raid.Session, first, second);
                    await WaitAsync(() => raid.Expedition.Phase == CoopExpeditionPhase.Rest && raid.View.Option.interactable, "rest point saved");
                    if (usePostureSupply) Click(raid.View.Option);
                    var supply = usePostureSupply ? ExpeditionRules.PostureSupply : ExpeditionRules.ArrowsSupply;
                    await WaitAsync(() => raid.Expedition.Supply == supply && raid.View.Leave.interactable, "saved supply choice");
                    report.firstLegTicks = raid.Expedition.Checkpoint.FirstTicks;
                    report.version = raid.Expedition.Version;
                    report.fingerprint = raid.Expedition.Fingerprint;
                    RaidPlayerSmoke.Capture(raid, output, "rest");
                }
                else
                {
                    var checkpoint = raid.Expedition.Checkpoint;
                    var carry = checkpoint.CoopFirstLeg;
                    var supply = usePostureSupply ? ExpeditionRules.PostureSupply : ExpeditionRules.ArrowsSupply;
                    Need(raid.Expedition.Phase == CoopExpeditionPhase.FinalLeg && checkpoint.Supply == supply,
                        "resume saved checkpoint after restart");
                    report.restored = true;
                    report.version = raid.Expedition.Version;
                    report.fingerprint = raid.Expedition.Fingerprint;
                    int arrows = raid.Session.State.ArrowsRemaining ?? -1;
                    int firstHealth = raid.Session.State.Sword.Vitality.Health;
                    Need(arrows == ExpeditionRules.RestockArrows(carry.Arrows, checkpoint.Capacity, supply) &&
                        firstHealth == carry.SwordHealth && firstHealth > 0 &&
                        raid.Session.State.Bow.Vitality.Health == carry.BowHealth &&
                        raid.Session.State.Sword.Vitality.Posture == (usePostureSupply ? 0 : carry.SwordPosture) &&
                        raid.Session.State.Bow.Vitality.Posture == (usePostureSupply ? 0 : carry.BowPosture),
                        "both seats carried their health and the selected supply affected only arrows or posture");
                    await RetryAfterDefeatAsync(raid);
                    Need(raid.Session.State.ArrowsRemaining == arrows && raid.Session.State.Sword.Vitality.Health == firstHealth,
                        "final leg retry restored carried state");
                    report.retried = true;
                    await RaidPlayerSmoke.WinAsync(raid.Session, first, second);
                    await WaitAsync(() => raid.Expedition.Phase == CoopExpeditionPhase.Result && raid.View.Leave.interactable, "final result saved");
                    Need(raid.Expedition.Latest.Pending, "offline result queued");
                    report.completed = true;
                    RaidPlayerSmoke.Capture(raid, output, "result");
                    Click(raid.View.Primary);
                    await WaitAsync(() => raid.ExpeditionReplayOpen && raid.View.Primary.interactable, "first leg replay");
                    Click(raid.View.Primary);
                    await WaitAsync(() => !raid.ExpeditionReplayOpen, "close first replay");
                    Click(raid.View.Option);
                    await WaitAsync(() => raid.ExpeditionReplayOpen && raid.View.Primary.interactable, "final leg replay");
                    Click(raid.View.Primary);
                    report.replays = true;
                }
                Click(raid.View.Leave);
                await Returned(hub, ShowcaseRoute.RainPassExpedition);
                report.returned = true;
                report.passed = true;
            }
            catch (Exception error)
            {
                report.error = error.ToString();
                Debug.LogError(report.error);
            }
            finally
            {
                if (first?.added == true) InputSystem.RemoveDevice(first);
                if (second?.added == true) InputSystem.RemoveDevice(second);
                File.WriteAllText(output, JsonUtility.ToJson(report, true));
                UnityEngine.Application.Quit(report.passed ? 0 : 1);
            }
        }

        private static async Task VerifyScoreAfterRestartAsync(ExpeditionResult result)
        {
            Need(result != null && !result.Pending, "client retained score acknowledgment");
            string profile = RainPassCamp.Argument("-contract-data");
            string player = ContractSession.LoadOrCreatePlayerId(Path.Combine(profile, "RainPassProfile"));
            using var scores = new ExpeditionOnline(new Uri(RainPassCamp.Argument("-contract-scores")));
            var checkpoint = result.Checkpoint;
            long total = (long)checkpoint.FirstTicks + result.SecondTicks;
            var before = await scores.ReadAsync(player, checkpoint, result.CoopFinalLeg);
            Need(before.OwnBestTicks == total && before.OwnRank == 1 && before.Entries.Length == 1,
                "co-op score survived the server restart");
            await scores.SubmitAsync(player, result);
            var after = await scores.ReadAsync(player, checkpoint, result.CoopFinalLeg);
            Need(after.OwnBestTicks == total && after.OwnRank == 1 && after.Entries.Length == 1,
                "co-op score resubmission kept the same rank and time");
            var solo = await scores.ReadAsync(player, checkpoint);
            Need(solo.OwnRank == 0 && solo.Entries.Length == 0, "co-op score is excluded from the solo group");
        }

        private static async Task RetryAfterDefeatAsync(RainPassRaid raid)
        {
            var phase = raid.Expedition.Phase;
            await WaitAsync(() => raid.Session.State.Outcome == RaidOutcome.Defeat && raid.View.Primary.interactable &&
                raid.View.Primary.isActiveAndEnabled, "defeat and retry menu");
            Click(raid.View.Primary);
            Need(raid.Expedition.Phase == phase && raid.Session.State.Tick == 0, "retry only restarts the current leg");
            await WaitAsync(() => !raid.Session.AwaitingNeutral, "retry resumes after neutral input");
        }

        private static async Task VerifyReconnectionAsync(RainPassRaid raid, Gamepad first, Gamepad second)
        {
            Queue(first, PlaneVector.UnitY);
            await Frames();
            InputSystem.RemoveDevice(first);
            InputSystem.RemoveDevice(second);
            await WaitAsync(() => raid.Session.Phase == RaidPhase.WaitingForDevices, "both devices disconnected");
            int tick = raid.Session.State.Tick;
            await Frames();
            Need(raid.Session.State.Tick == tick, "disconnect froze the battle step");
            InputSystem.AddDevice(first);
            InputSystem.AddDevice(second);
            Queue(first, default);
            Queue(second, default);
            await Frames();
            await Press(first, GamepadButton.South);
            Need(raid.Session.Phase == RaidPhase.WaitingForDevices, "one seat cannot resume");
            await Press(second, GamepadButton.South);
            await WaitAsync(() => raid.Session.Phase == RaidPhase.Fighting && raid.Session.State.Tick > tick,
                "both seats reclaimed");
        }

        private static void Queue(Gamepad device, PlaneVector move, GamepadButton? button = null)
        {
            var state = new GamepadState { leftStick = new Vector2(move.X, move.Y) };
            if (button.HasValue) state = state.WithButton(button.Value);
            InputSystem.QueueStateEvent(device, state);
        }

        private static async Task Press(Gamepad device, GamepadButton button)
        {
            Queue(device, default, button);
            await Frames();
            Queue(device, default);
            await Frames();
        }

        private static async Task Frames(int count = 3)
        {
            int end = Time.frameCount + count;
            while (Time.frameCount < end) await Task.Yield();
        }

        [Serializable]
        private sealed class Report
        {
            public string unity, error, version, fingerprint;
            public bool passed, restored, completed, returned, replays, reconnected, retried;
            public int firstLegTicks;
        }
    }
}
