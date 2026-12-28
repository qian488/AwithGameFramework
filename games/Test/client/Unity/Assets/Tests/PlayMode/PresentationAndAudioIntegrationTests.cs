using System;
using System.Collections;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Core.Hosting;
using AwithGameFrame.Core.Resources;
using AwithGameFrame.Extensions.Presentation;
using AwithGameFrame.Gameplay.Audio;
using AwithGameFrame.Gameplay.Diagnostics;
using AwithGameFrame.Unity.Audio;
using AwithGameFrame.Unity.Diagnostics;
using AwithGameFrame.Unity.Hosting;
using AwithGameFrame.Unity.Pooling;
using AwithGameFrame.Unity.Presentation;
using NUnit.Framework;
using Test.Domain.TrunkDuel;
using UnityEngine;
using UnityEngine.TestTools;

namespace Test.Client.Tests
{
    public sealed class PresentationAndAudioIntegrationTests
    {
        private sealed class SyntheticClipLoader : IResourceLoader
        {
            public int Releases;

            public Task<LoadedResource> LoadAsync(string key, Type resourceType, CancellationToken cancellationToken)
            {
                if (resourceType != typeof(AudioClip))
                    throw new NotSupportedException("Only AudioClip is supported by SyntheticClipLoader.");
                var clip = AudioClip.Create(key, 4410, 1, 44100, false);
                return Task.FromResult(new LoadedResource(clip, () =>
                {
                    Releases++;
                    UnityEngine.Object.Destroy(clip);
                    return Task.CompletedTask;
                }));
            }
        }

        private sealed class TrackingPooledViewBehaviour : UnityViewBehaviour
        {
            public int ShowCount;
            public int HideCount;
            public int PoolResetCount;

            public override Task ShowAsync(CancellationToken cancellationToken)
            {
                ShowCount++;
                return Task.CompletedTask;
            }

            public override Task HideAsync(CancellationToken cancellationToken)
            {
                HideCount++;
                return Task.CompletedTask;
            }

            public override void OnResetForPool()
            {
                PoolResetCount++;
            }
        }

        private sealed class SyntheticViewPrefabLoader : IResourceLoader
        {
            public int Loads;
            public int Releases;

            public Task<LoadedResource> LoadAsync(string key, Type resourceType, CancellationToken cancellationToken)
            {
                if (resourceType != typeof(GameObject))
                    throw new NotSupportedException("Only GameObject prefabs are supported.");
                Loads++;
                var prefab = new GameObject(key + "_Prefab", typeof(RectTransform));
                prefab.SetActive(false);
                prefab.AddComponent<TrackingPooledViewBehaviour>();
                return Task.FromResult(new LoadedResource(prefab, () =>
                {
                    Releases++;
                    UnityEngine.Object.Destroy(prefab);
                    return Task.CompletedTask;
                }));
            }
        }

        [UnityTest]
        public IEnumerator UnityTransitionOverlayFadesCleanlyAndRecoversFromLoadFailure()
        {
            var host = new GameObject("Transition test root");
            using var overlay = new UnityTransitionOverlay(host.transform, UiThemeTokens.CreateDefault(), sortingOrder: 300);
            var coordinator = new SceneTransitionCoordinator(overlay);
            try
            {
                float observedAlphaDuringWork = 0f;
                var run = coordinator.RunAsync("Loading Cedar Grove", async (progress, token) =>
                {
                    observedAlphaDuringWork = overlay.Alpha;
                    progress.Report(0.5f);
                    await Task.Yield();
                }, fadeOutSeconds: 0.04f, fadeInSeconds: 0.04f);

                while (!run.IsCompleted) yield return null;
                run.GetAwaiter().GetResult();

                Assert.That(observedAlphaDuringWork, Is.EqualTo(1f).Within(0.01f));
                Assert.That(overlay.Alpha, Is.EqualTo(0f).Within(0.01f));
                Assert.That(coordinator.Current.Phase, Is.EqualTo(TransitionPhase.Idle));

                var failing = coordinator.RunAsync("Broken Route", (_, _) =>
                    Task.FromException(new InvalidOperationException("Simulated route load failure.")),
                    fadeOutSeconds: 0.03f, fadeInSeconds: 0.03f);
                while (!failing.IsCompleted) yield return null;
                Assert.That(() => failing.GetAwaiter().GetResult(), Throws.InvalidOperationException);
                Assert.That(overlay.Alpha, Is.EqualTo(0f).Within(0.01f));
                Assert.That(coordinator.IsTransitioning, Is.False);
            }
            finally
            {
                UnityEngine.Object.Destroy(host);
            }
        }

        [UnityTest]
        public IEnumerator UnityAudioBackendSupports3DSpatialSourcesAndMusicCrossfadeCleanup()
        {
            var run = VerifyUnityAudioBackendAsync();
            while (!run.IsCompleted) yield return null;
            run.GetAwaiter().GetResult();
        }

        private static async Task VerifyUnityAudioBackendAsync()
        {
            var root = new GameObject("Audio integration root");
            var loader = new SyntheticClipLoader();
            var resources = new ResourceStore(loader);
            var backend = new UnityAudioBackend(root.transform);
            var audio = new AudioService(resources, backend, maxConcurrent: 8);
            try
            {
                var spatialSettings = new SpatialAudioSettings(new AudioPosition(4f, 1.5f, -3f), spatialBlend: 0.9f, minDistance: 2f, maxDistance: 24f);
                var sfx = await audio.PlayAsync(new AudioRequest("deflect", "sfx", 0.8f, loop: true).WithSpatial(spatialSettings));

                var sources = root.GetComponentsInChildren<AudioSource>();
                Assert.That(sources.Length, Is.EqualTo(1));
                Assert.That(sources[0].spatialBlend, Is.EqualTo(0.9f).Within(0.001f));
                Assert.That(sources[0].transform.position, Is.EqualTo(new Vector3(4f, 1.5f, -3f)));
                Assert.That(sources[0].minDistance, Is.EqualTo(2f).Within(0.001f));
                Assert.That(sources[0].maxDistance, Is.EqualTo(24f).Within(0.001f));

                sfx.SetSpatial(new SpatialAudioSettings(new AudioPosition(-2f, 2f, 5f), spatialBlend: 1f, minDistance: 1.5f, maxDistance: 20f));
                Assert.That(sources[0].transform.position, Is.EqualTo(new Vector3(-2f, 2f, 5f)));
                Assert.That(sources[0].spatialBlend, Is.EqualTo(1f).Within(0.001f));

                await sfx.StopAsync();
                await Task.Yield();

                var camp = await audio.PlayAsync(new AudioRequest("camp-bgm", "music", 0.8f, loop: true));
                var battle = await audio.CrossfadeAsync(camp, new AudioRequest("battle-bgm", "music", 0.6f, loop: true), fadeDurationSeconds: 0.4f);
                Assert.That(audio.ActiveCount, Is.EqualTo(2));

                audio.Tick(0.2);
                Assert.That(camp.State, Is.EqualTo(AudioPlaybackState.Playing));
                audio.Tick(0.25);
                await Task.Yield();
                Assert.That(camp.State, Is.EqualTo(AudioPlaybackState.Stopped));
                Assert.That(battle.State, Is.EqualTo(AudioPlaybackState.Playing));
                Assert.That(audio.ActiveCount, Is.EqualTo(1));

                await audio.DisposeAsync();
                await Task.Yield();
                Assert.That(root.GetComponentsInChildren<AudioSource>().Length, Is.Zero);
                Assert.That(loader.Releases, Is.EqualTo(3));
            }
            finally
            {
                await audio.DisposeAsync();
                await resources.DisposeAsync();
                UnityEngine.Object.Destroy(root);
            }
        }

        [UnityTest]
        public IEnumerator UnityPrefabPoolFeedbackRigSafeAreaAndPerformanceOverlayOperateCleanly()
        {
            var root = new GameObject("Runtime adapters root");
            var template = new GameObject("Pooled projectile");
            template.SetActive(false);
            template.transform.SetParent(root.transform, false);
            var poolRoot = new GameObject("Pool root");
            poolRoot.transform.SetParent(root.transform, false);

            var pool = new UnityPrefabPool(template, poolRoot.transform, maxIdle: 2);
            var perf = new UnityPerformanceOverlay(root.transform, startVisible: true, extraMetrics: () => "Pool: ok");
            try
            {
                pool.Prewarm(2);
                Assert.That(pool.IdleCount, Is.EqualTo(2));
                Assert.That(pool.ActiveCount, Is.Zero);

                var first = pool.Rent(new Vector3(1f, 2f, 3f), Quaternion.identity, root.transform);
                var second = pool.Rent(root.transform);
                var third = pool.Rent(root.transform);
                Assert.That(pool.ActiveCount, Is.EqualTo(3));
                Assert.That(first.activeSelf, Is.True);
                Assert.That(first.transform.position, Is.EqualTo(new Vector3(1f, 2f, 3f)));

                pool.Return(first);
                Assert.That(() => pool.Return(first), Throws.InvalidOperationException);
                pool.Return(second);
                pool.Return(third); // exceeds maxIdle=2 -> destroyed cleanly
                Assert.That(pool.ActiveCount, Is.Zero);
                Assert.That(pool.IdleCount, Is.EqualTo(2));

                var rig = new UnityFeedbackRig();
                rig.TriggerImpact(shake: 0.6f, hitStopSeconds: 0.05f, fovPunchDegrees: 4f);
                rig.TriggerDirectionalPunch(new Vector3(0.2f, 0f, -0.1f), rollDegrees: 2.5f);
                Assert.That(rig.RollKick, Is.EqualTo(2.5f).Within(0.001f));
                Assert.That(rig.Step(0.02f), Is.True);
                Assert.That(rig.EvaluateFov(58f), Is.LessThan(58f));
                Assert.That(rig.EvaluateCameraOffset(Quaternion.identity).sqrMagnitude, Is.GreaterThan(0f));
                Assert.That(rig.RollKick, Is.LessThan(2.5f));
                Assert.That(rig.Step(0.05f), Is.True);
                Assert.That(rig.Step(0.02f), Is.False);
                rig.Reset();
                Assert.That(rig.RollKick, Is.Zero);
                Assert.That(rig.EvaluateCameraOffset(Quaternion.identity), Is.EqualTo(Vector3.zero));

                using (var uiSound = new UnityUiSoundPlayer(root.transform))
                {
                    Assert.That(uiSound.PlayOneShotThrottled("Audio/Generated/ui_confirm", 0.6f, 0.2f, pitch: 1.15f, throttleKey: "hit"), Is.True);
                    Assert.That(uiSound.PlayOneShotThrottled("Audio/Generated/ui_confirm", 0.6f, 0.2f, pitch: 1.15f, throttleKey: "hit"), Is.False);
                    Assert.That(uiSound.PlayOneShotThrottled("Audio/Generated/ui_confirm", 0.6f, 0.2f, pitch: 0.9f, throttleKey: "crit"), Is.True);
                    uiSound.SetMix(effectsGain: 0.5f, ambientGain: 0.25f, muted: true);
                    Assert.That(uiSound.Muted, Is.True);
                    Assert.That(uiSound.PlayOneShotThrottled("Audio/Generated/ui_confirm", 0.6f, 0f, throttleKey: "muted"), Is.False);
                    uiSound.ReleaseSources();
                    Assert.That(uiSound.HasActiveSources, Is.False);
                }

                var uiObject = new GameObject("Safe area panel", typeof(RectTransform));
                uiObject.transform.SetParent(root.transform, false);
                var fitter = uiObject.AddComponent<UnitySafeAreaFitter>();
                fitter.Apply(2000, 1000, new Rect(100, 50, 1800, 900));
                var rect = (RectTransform)uiObject.transform;
                Assert.That(rect.anchorMin, Is.EqualTo(new Vector2(0.05f, 0.05f)));
                Assert.That(rect.anchorMax, Is.EqualTo(new Vector2(0.95f, 0.95f)));

                perf.Sample(0.014f);
                perf.Sample(0.016f);
                perf.RefreshText();
                Assert.That(perf.CurrentSnapshot.SampleCount, Is.EqualTo(2));
                Assert.That(perf.ReadoutText, Does.Contain("FPS"));
                Assert.That(perf.ReadoutText, Does.Contain("Pool: ok"));
                yield return null;
            }
            finally
            {
                perf.Dispose();
                pool.Dispose();
                UnityEngine.Object.Destroy(root);
            }
        }

        [UnityTest]
        public IEnumerator GeneratedAiSpritesAndStandardizedWavAudioLoadAndPlayCleanly()
        {
            var run = VerifyGeneratedArtAndAudioAsync();
            while (!run.IsCompleted) yield return null;
            run.GetAwaiter().GetResult();
        }

        private static async Task VerifyGeneratedArtAndAudioAsync()
        {
            // Verify all 16 M001 AI-generated hero portraits load as real Unity Sprites.
            Assert.That(TrunkDuelExtendedCatalog.Heroes.Count, Is.EqualTo(16));
            foreach (var hero in TrunkDuelExtendedCatalog.Heroes)
            {
                var sprite = Resources.Load<Sprite>(hero.PortraitResourceKey);
                Assert.That(sprite, Is.Not.Null, "Missing hero sprite at Resources/" + hero.PortraitResourceKey);
            }

            // Verify Rain Pass charm sprites & BBads chapter banner load cleanly.
            foreach (var key in new[]
            {
                "Art/Generated/Charms/iron_deflect_seal",
                "Art/Generated/Charms/stormdraw_quiver",
                "Art/Generated/Charms/posture_breaker_crest",
                "Art/Generated/Charms/hearthstone_ward",
                "Art/Generated/bbads_chapter_banner"
            })
            {
                Assert.That(Resources.Load<Sprite>(key), Is.Not.Null, "Missing art sprite at Resources/" + key);
            }

            // Verify all 8 standardized .wav audio files load and play through AudioService + UnityAudioBackend with zero leaks.
            var root = new GameObject("Generated audio test root");
            var resources = new ResourceStore(new UnityResourceLoader());
            var backend = new UnityAudioBackend(root.transform);
            var audio = new AudioService(resources, backend, maxConcurrent: 12);
            var monitor = new FrameBudgetMonitor(windowSize: 60, budgetMs: 16.67);
            try
            {
                string[] wavKeys =
                {
                    "Audio/Generated/ui_confirm",
                    "Audio/Generated/ui_cancel",
                    "Audio/Generated/shop_buy",
                    "Audio/Generated/shop_reroll",
                    "Audio/Generated/synergy_unlock",
                    "Audio/Generated/deflect_clang",
                    "Audio/Generated/victory_fanfare",
                    "Audio/Generated/ambient_slate_loop"
                };

                foreach (var wav in wavKeys)
                {
                    var clip = Resources.Load<AudioClip>(wav);
                    Assert.That(clip, Is.Not.Null, "Missing AudioClip at Resources/" + wav);
                    Assert.That(clip.length, Is.GreaterThan(0.05f));
                }

                var spatial = new SpatialAudioSettings(new AudioPosition(3f, 1f, 2f), 0.85f, 2f, 25f);
                var sfx = await audio.PlayAsync(new AudioRequest("Audio/Generated/deflect_clang", "sfx", 0.7f).WithSpatial(spatial));
                var bgm = await audio.PlayAsync(new AudioRequest("Audio/Generated/ambient_slate_loop", "music", 0.5f, loop: true));
                Assert.That(root.GetComponentsInChildren<AudioSource>().Length, Is.EqualTo(2));

                for (int i = 0; i < 10; i++)
                {
                    monitor.Record(0.012);
                    audio.Tick(0.016);
                }
                Assert.That(monitor.GetSnapshot().IsOverBudget, Is.False);

                await sfx.StopAsync();
                await bgm.StopAsync();
                await audio.DisposeAsync();
                await Task.Yield();
                Assert.That(root.GetComponentsInChildren<AudioSource>().Length, Is.Zero);
            }
            finally
            {
                await audio.DisposeAsync();
                await resources.DisposeAsync();
                UnityEngine.Object.Destroy(root);
            }
        }

        [UnityTest]
        public IEnumerator UnityViewFactoryPoolingReusesViewsResetsHooksAndReleasesLeasesOnDispose()
        {
            var run = VerifyUnityViewFactoryPoolingAsync();
            while (!run.IsCompleted) yield return null;
            run.GetAwaiter().GetResult();
        }

        private static async Task VerifyUnityViewFactoryPoolingAsync()
        {
            var canvasObj = new GameObject("PooledViewCanvas", typeof(RectTransform), typeof(Canvas));
            var poolRootObj = new GameObject("PooledViewIdleRoot", typeof(RectTransform));
            poolRootObj.transform.SetParent(canvasObj.transform, false);

            var host = new GameHost();
            var loader = new SyntheticViewPrefabLoader();
            var viewStore = new ResourceStore(loader);
            var poolStore = new ResourceStore(loader);
            var createdContents = new System.Collections.Generic.List<GameObject>();
            var poolOptions = new UnityViewPoolOptions(
                poolStore,
                maxIdlePerKey: 2,
                poolRoot: poolRootObj.transform,
                shouldPool: request => !string.Equals(request.Key, "unpooled_popup", StringComparison.Ordinal));
            var factory = new UnityViewFactory(
                (RectTransform)canvasObj.transform,
                initialize: (_, content) => createdContents.Add(content),
                eventSystem: () => null,
                poolOptions: poolOptions);
            var viewService = new ViewService(host.Context, factory, viewStore);

            try
            {
                // 1) Open and close a pooled view -> recycled into poolRoot with OnResetForPool invoked.
                ViewHandle first = await viewService.OpenAsync(new ViewRequest("pooled_hud"));
                Assert.That(createdContents.Count, Is.EqualTo(1));
                GameObject firstContent = createdContents[0];
                var firstHooks = firstContent.GetComponent<TrackingPooledViewBehaviour>();
                Assert.That(firstHooks.ShowCount, Is.EqualTo(1));
                Assert.That(firstHooks.PoolResetCount, Is.EqualTo(0));
                Assert.That(factory.IdlePooledCount, Is.EqualTo(0));

                await first.CloseAsync();
                Assert.That(firstHooks.HideCount, Is.EqualTo(1));
                Assert.That(firstHooks.PoolResetCount, Is.EqualTo(1));
                Assert.That(factory.IdlePooledCount, Is.EqualTo(1));
                Assert.That(firstContent.transform.parent.parent, Is.EqualTo(poolRootObj.transform));
                Assert.That(firstContent.activeInHierarchy, Is.False);

                // 2) Re-open the same key -> exact same GameObject is reused without reloading prefab.
                int loadsBeforeReuse = loader.Loads;
                ViewHandle second = await viewService.OpenAsync(new ViewRequest("pooled_hud"));
                Assert.That(loader.Loads, Is.EqualTo(loadsBeforeReuse), "Pool hit must not trigger a second prefab load.");
                Assert.That(createdContents.Count, Is.EqualTo(2));
                Assert.That(object.ReferenceEquals(createdContents[1], firstContent), Is.True, "Pooled content instance must be reused.");
                Assert.That(firstHooks.ShowCount, Is.EqualTo(2));
                Assert.That(factory.IdlePooledCount, Is.EqualTo(0));
                await second.CloseAsync();
                Assert.That(factory.IdlePooledCount, Is.EqualTo(1));

                // 3) Burst 3 concurrent instances via factory then dispose all -> capped at maxIdlePerKey = 2.
                await using (var burstScope = new ResourceScope(viewStore))
                {
                    IView burstA = await factory.CreateAsync(new ViewRequest("pooled_hud"), burstScope, CancellationToken.None);
                    IView burstB = await factory.CreateAsync(new ViewRequest("pooled_hud"), burstScope, CancellationToken.None);
                    IView burstC = await factory.CreateAsync(new ViewRequest("pooled_hud"), burstScope, CancellationToken.None);
                    await burstA.DisposeAsync();
                    await burstB.DisposeAsync();
                    await burstC.DisposeAsync();
                }
                Assert.That(factory.IdlePooledCount, Is.EqualTo(2), "Idle pool must respect maxIdlePerKey=2.");

                // 4) Non-pooled key bypasses the pool and releases its lease immediately on close.
                ViewHandle unpooled = await viewService.OpenAsync(new ViewRequest("unpooled_popup"));
                await unpooled.CloseAsync();
                Assert.That(factory.IdlePooledCount, Is.EqualTo(2));

                // 5) ClearIdlePoolAsync & DisposeAsync destroy all idle views and release all resource leases.
                await factory.ClearIdlePoolAsync();
                Assert.That(factory.IdlePooledCount, Is.EqualTo(0));
                await viewService.StopAsync();
                await factory.DisposeAsync();
                await poolStore.DisposeAsync();
                await viewStore.DisposeAsync();
                Assert.That(loader.Releases, Is.EqualTo(loader.Loads), "Every loaded prefab lease must be released cleanly.");
            }
            finally
            {
                await viewService.StopAsync();
                await factory.DisposeAsync();
                await poolStore.DisposeAsync();
                await viewStore.DisposeAsync();
                UnityEngine.Object.Destroy(canvasObj);
            }
        }
    }
}
