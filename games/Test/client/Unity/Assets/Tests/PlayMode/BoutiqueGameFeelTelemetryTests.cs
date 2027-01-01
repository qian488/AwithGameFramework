using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using AwithGameFrame.Gameplay.Diagnostics;
using AwithGameFrame.Unity.Diagnostics;
using BBads.Combat;
using NUnit.Framework;
using Test.Application.Combat;
using Test.Client.Combat;
using Test.Client.Showcase;
using Test.Client.TrunkDuel;
using Test.Domain.Combat;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Test.Client.Tests
{
    /// <summary>
    /// L2/L3 automated real-engine game-feel telemetry suite verifying camera occlusion/smoothness,
    /// attack telegraph readability windows, input response headroom, and audio polyphony ceilings
    /// across Rain Pass, BBads, and M001 TrunkDuel without requiring manual human playtesting.
    /// </summary>
    public sealed class BoutiqueGameFeelTelemetryTests
    {
        private static readonly List<(string Label, GameFeelReport Report)> Collected =
            new List<(string Label, GameFeelReport Report)>();

        [OneTimeSetUp]
        public void ClearCollected() => Collected.Clear();

        [OneTimeTearDown]
        public void ExportDigestIfRequested()
        {
            string digestDir = Environment.GetEnvironmentVariable("AWITH_PLAYTEST_DIGEST_DIR");
            if (string.IsNullOrWhiteSpace(digestDir) || Collected.Count == 0)
                return;

            Directory.CreateDirectory(digestDir);
            var sb = new StringBuilder();
            sb.AppendLine("| Route | Input P95 (N) | Telegraph Window (N) | Cam Occlusion / Max Snap (N) | Frame P95 | Peak Audio | Status |");
            sb.AppendLine("| --- | ---: | ---: | ---: | ---: | ---: | --- |");
            for (int i = 0; i < Collected.Count; i++)
                sb.AppendLine(Collected[i].Report.ToMarkdownRow(Collected[i].Label));

            File.WriteAllText(Path.Combine(digestDir, "l2-gamefeel-summary.md"), sb.ToString(), Encoding.UTF8);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return SceneManager.LoadSceneAsync("SampleScene");
            yield return null;
        }

        [UnityTest]
        public IEnumerator RainPassCameraTelegraphAndAudioStayWithinGameFeelThresholds()
        {
            string directory = Path.Combine(Path.GetTempPath(), "RainPassGameFeel-" + Guid.NewGuid().ToString("N"));
            var saved = new RainPassAdventureSession(directory);
            saved.CompleteDefensePractice();
            var saveTask = saved.SaveAsync();
            yield return new WaitUntil(() => saveTask.IsCompleted);
            saveTask.GetAwaiter().GetResult();

            TestVerificationHooks.AdventureSaveDirectory = directory;
            var pad = InputSystem.AddDevice<Gamepad>();
            pad.MakeCurrent();
            try
            {
                yield return SceneManager.LoadSceneAsync("CombatShowcase");
                var showcase = UnityEngine.Object.FindObjectOfType<CombatShowcase>();
                Assert.That(showcase, Is.Not.Null);
                yield return WaitUntil(() => showcase.AdventureReady, "Rain Pass Adventure ready");
                Assert.That(showcase.StartAdventure(), Is.True);

                CombatRun run = showcase.Run;
                Assert.That(run.Encounter, Is.EqualTo(Encounter.Courtyard));
                Camera lens = Camera.main ?? UnityEngine.Object.FindObjectOfType<Camera>();
                Assert.That(lens, Is.Not.Null);

                var probe = new UnityGameFeelProbe(frameWindowSize: 240, frameBudgetMs: 33.33);
                float windupStartTime = -1f;
                int windupActor = -1;

                // Prime initial camera orientation toward the actual player fighter root as an intentional cut.
                yield return null;
                Transform playerTransform = GameObject.Find("Wayfarer")?.transform;
                Vector3 GetPlayerChest() => playerTransform != null
                    ? playerTransform.position + Vector3.up * 1.25f
                    : lens.transform.position + lens.transform.forward * 3.0f;
                probe.SampleCamera(lens, GetPlayerChest(), occlusionLayerMask: Physics.DefaultRaycastLayers, isCut: true);

                // Drive lock-on + forward movement toward courtyard patrol and measure REAL input-to-state latency.
                float lockStart = Time.realtimeSinceStartup;
                bool lockChanged = run.CycleLockedTarget(1);
                yield return null;
                if (lockChanged)
                    probe.Monitor.RecordInputResponse((Time.realtimeSinceStartup - lockStart) * 1000.0);

                float attackStart = Time.realtimeSinceStartup;
                InputSystem.QueueStateEvent(pad, new GamepadState { leftStick = Vector2.up });
                run.Queue(CombatButtons.Attack);
                yield return null;
                probe.Monitor.RecordInputResponse((Time.realtimeSinceStartup - attackStart) * 1000.0);

                float deadline = Time.realtimeSinceStartup + 10f;
                int frames = 0;
                while ((frames < 60 || probe.Monitor.Evaluate().TelegraphSampleCount < 3) && Time.realtimeSinceStartup < deadline)
                {
                    if (frames == 15)
                    {
                        float t0 = Time.realtimeSinceStartup;
                        run.CycleLockedTarget(1);
                        yield return null;
                        probe.Monitor.RecordInputResponse((Time.realtimeSinceStartup - t0) * 1000.0);
                    }
                    else if (frames == 30)
                    {
                        float t0 = Time.realtimeSinceStartup;
                        run.Queue(CombatButtons.Guard);
                        yield return null;
                        probe.Monitor.RecordInputResponse((Time.realtimeSinceStartup - t0) * 1000.0);
                    }
                    else if (frames % 40 == 0 && frames > 30)
                    {
                        run.Queue(CombatButtons.Guard);
                    }

                    // Observe real enemy attack windup lead times from live Unity simulation.
                    for (int actor = 1; actor < run.Count; actor++)
                    {
                        FighterView view = run.View(actor);
                        if (view.Phase == AttackPhase.Windup && windupActor < 0)
                        {
                            windupActor = actor;
                            windupStartTime = Time.unscaledTime;
                        }
                        else if (windupActor == actor && view.Phase != AttackPhase.Windup && windupStartTime >= 0f)
                        {
                            if (view.Phase == AttackPhase.Active)
                            {
                                double leadMs = (Time.unscaledTime - windupStartTime) * 1000.0;
                                if (leadMs >= 50.0)
                                    probe.Monitor.RecordTelegraphLead(leadMs);
                            }
                            windupActor = -1;
                            windupStartTime = -1f;
                        }
                    }

                    // Measure real camera occlusion against actual scene colliders (excluding FighterLayer=2) and unclamped frame time.
                    int worldMask = Physics.DefaultRaycastLayers & ~(1 << 2);
                    probe.SampleCamera(lens, GetPlayerChest(), occlusionLayerMask: worldMask, isCut: false);
                    probe.SampleFrame(Time.unscaledDeltaTime);
                    frames++;
                    yield return null;
                }
                InputSystem.QueueStateEvent(pad, new GamepadState());

                // Also verify baseline sword deflect window duration (CombatRules.DeflectTicks) meets minimum readability floor.
                double deflectWindowMs = CombatRules.DeflectTicks * (1000.0 / CombatRun.StepsPerSecond);
                Assert.That(deflectWindowMs, Is.GreaterThanOrEqualTo(120.0), "Deflect window must stay >= 120ms for human reaction.");

                var thresholds = new GameFeelThresholds(
                    maxP95InputLatencyMs: 50.0,
                    minTelegraphLeadMs: 180.0,
                    maxTelegraphLeadMs: 1600.0,
                    maxCameraOcclusionRatio: 0.05,
                    maxCameraAngularJumpDegrees: 45.0,
                    maxP95FrameMs: 50.0,
                    maxConcurrentAudioVoices: 32);

                GameFeelReport report = probe.Evaluate(thresholds);
                Collected.Add(("Rain Pass 3D", report));
                Assert.That(report.Passed, Is.True, "Rain Pass game-feel violations: " + string.Join("; ", report.Violations));
                Assert.That(report.TelegraphSampleCount, Is.GreaterThanOrEqualTo(3), "Expected at least three real enemy windup telegraph samples.");
                Assert.That(report.CameraSampleCount, Is.GreaterThanOrEqualTo(50));
            }
            finally
            {
                InputSystem.RemoveDevice(pad);
                TestVerificationHooks.AdventureSaveDirectory = null;
                if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
            }
        }

        [UnityTest]
        public IEnumerator BBadsBattleAndCampaignAudioStayWithinTelemetryBudgets()
        {
            yield return SceneManager.LoadSceneAsync("BBadsBattle");
            yield return null;
            var bootstrap = UnityEngine.Object.FindObjectOfType<BattleDemoBootstrap>();
            Assert.That(bootstrap, Is.Not.Null);
            Assert.That(bootstrap.CampaignHud, Is.Not.Null);

            var probe = new UnityGameFeelProbe(frameWindowSize: 120, frameBudgetMs: 33.33);

            float openStart = Time.realtimeSinceStartup;
            bootstrap.CampaignHud.SetOverlayOpen(true);
            yield return null;
            probe.Monitor.RecordInputResponse((Time.realtimeSinceStartup - openStart) * 1000.0);

            bootstrap.CampaignHud.Session.TryBuyOffer(0, false, out _, out _);
            bootstrap.CampaignHud.SelectStage(1);
            float deployStart = Time.realtimeSinceStartup;
            Assert.That(bootstrap.CampaignHud.DeploySelectedStage(), Is.True);
            yield return null;
            probe.Monitor.RecordInputResponse((Time.realtimeSinceStartup - deployStart) * 1000.0);

            for (int frame = 0; frame < 60; frame++)
            {
                yield return null;
                probe.SampleFrame(Time.unscaledDeltaTime);
            }

            var thresholds = new GameFeelThresholds(
                maxP95InputLatencyMs: 50.0,
                maxP95FrameMs: 50.0,
                maxConcurrentAudioVoices: 16);

            GameFeelReport report = probe.Evaluate(thresholds);
            Collected.Add(("BBads 2D TD", report));
            Assert.That(report.Passed, Is.True, "BBads game-feel violations: " + string.Join("; ", report.Violations));

            yield return SceneManager.LoadSceneAsync("SampleScene");
            yield return null;
            Assert.That(UnityEngine.Object.FindObjectsOfType<AudioSource>().Length, Is.Zero,
                "BBads leaked AudioSource instances after scene teardown.");
        }

        [UnityTest]
        public IEnumerator M001BoardAndAcceleratedCombatStayWithinTelemetryBudgets()
        {
            yield return SceneManager.LoadSceneAsync(TrunkDuelView.ScenePath);
            var duelView = UnityEngine.Object.FindObjectOfType<TrunkDuelView>();
            Assert.That(duelView, Is.Not.Null);
            yield return WaitUntil(() => duelView.Initialized, "TrunkDuel initialized");

            var probe = new UnityGameFeelProbe(frameWindowSize: 120, frameBudgetMs: 33.33);
            var summon = UnityEngine.Object.FindObjectsOfType<Button>().FirstOrDefault(b => b.name == "Summon");
            var speed = UnityEngine.Object.FindObjectsOfType<Button>().FirstOrDefault(b => b.name == "Battle Speed");
            var ready = UnityEngine.Object.FindObjectsOfType<Button>().FirstOrDefault(b => b.name == "Ready");

            if (summon != null && summon.interactable)
            {
                float t0 = Time.realtimeSinceStartup;
                summon.onClick.Invoke();
                yield return null;
                probe.Monitor.RecordInputResponse((Time.realtimeSinceStartup - t0) * 1000.0);
            }
            if (speed != null && speed.interactable)
            {
                float t0 = Time.realtimeSinceStartup;
                speed.onClick.Invoke(); // 1x -> 2x
                speed.onClick.Invoke(); // 2x -> 3x
                yield return null;
                probe.Monitor.RecordInputResponse((Time.realtimeSinceStartup - t0) * 1000.0);
            }
            if (ready != null && ready.interactable)
            {
                float t0 = Time.realtimeSinceStartup;
                ready.onClick.Invoke();
                yield return null;
                probe.Monitor.RecordInputResponse((Time.realtimeSinceStartup - t0) * 1000.0);
            }

            for (int frame = 0; frame < 35; frame++)
            {
                probe.SampleFrame(Time.unscaledDeltaTime);
                yield return null;
            }

            var thresholds = new GameFeelThresholds(
                maxP95InputLatencyMs: 50.0,
                maxP95FrameMs: 50.0,
                maxConcurrentAudioVoices: 16);

            GameFeelReport report = probe.Evaluate(thresholds);
            Collected.Add(("M001 TrunkDuel", report));
            Assert.That(report.Passed, Is.True, "M001 game-feel violations: " + string.Join("; ", report.Violations));

            yield return SceneManager.LoadSceneAsync("SampleScene");
            yield return null;
            Assert.That(UnityEngine.Object.FindObjectsOfType<AudioSource>().Length, Is.Zero,
                "M001 leaked AudioSource instances after scene teardown.");
        }

        private static IEnumerator WaitUntil(Func<bool> predicate, string label, float timeoutSeconds = 10f)
        {
            float deadline = Time.realtimeSinceStartup + timeoutSeconds;
            while (!predicate() && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(predicate(), Is.True, "Timed out waiting for: " + label);
        }
    }
}
