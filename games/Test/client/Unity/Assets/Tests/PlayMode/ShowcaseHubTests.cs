using System;
using System.Collections;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using AwithGameFrame.Core.Hosting;
using AwithGameFrame.Core.Resources;
using AwithGameFrame.Unity.Hosting;
using NUnit.Framework;
using Test.Application.Combat;
using Test.Application.Showcase;
using Test.Client.Combat;
using Test.Client.Showcase;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Test.Client.Tests
{
    public sealed class ShowcaseHubTests
    {
        [UnityTest]
        public IEnumerator CancellingAStartedNativeLoadMakesRoomForTheNextRoute()
        {
            yield return SceneManager.LoadSceneAsync(ShowcaseHub.ScenePath);
            var startup = ShowcasePlayerSmoke.ReadyAsync();
            yield return Await(startup);
            var hub = startup.Result;
            int initialized = 0;
            hub.BeforeInitialize = (route, _) =>
            {
                Assert.That(route, Is.EqualTo(ShowcaseRoute.BBads));
                initialized++;
                return Task.CompletedTask;
            };

            ShowcasePlayerSmoke.Click(hub.View.Cards[(int)ShowcaseRoute.Effects]);
            ShowcasePlayerSmoke.Click(hub.View.Cancel);
            ShowcasePlayerSmoke.Click(hub.View.Cards[(int)ShowcaseRoute.BBads]);
            yield return Await(ShowcasePlayerSmoke.Playing(hub));
            Assert.That(hub.OwnedSceneCount, Is.EqualTo(1));
            Assert.That(initialized, Is.EqualTo(1));
            Assert.That(SceneManager.GetSceneByName("EffectShowcase").isLoaded, Is.False);
            Assert.That(Test.Client.BBads.BBadsSceneActions.TryExit(), Is.True);
            yield return Await(ShowcasePlayerSmoke.Returned(hub, ShowcaseRoute.BBads));
            yield return Await(hub.ShutdownAsync());
            yield return SceneManager.LoadSceneAsync("SampleScene");
        }

        [UnityTest]
        public IEnumerator CampWaitsForInputHandoffAndThenAcceptsAContractWithGamepad()
        {
            yield return SceneManager.LoadSceneAsync(ShowcaseHub.ScenePath);
            var startup = ShowcasePlayerSmoke.ReadyAsync();
            yield return Await(startup);
            var hub = startup.Result;
            var background = InputSystem.settings.backgroundBehavior;
            var gamepad = InputSystem.AddDevice<Gamepad>();
            var lobbyEvents = EventSystem.current;
            var mayEnter = new TaskCompletionSource<bool>();
            RainPassCamp camp = null;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            try
            {
                hub.BeforeInitialize = (_, _) =>
                {
                    camp = ShowcaseHub.FindInScene<RainPassCamp>(SceneManager.GetActiveScene());
                    return mayEnter.Task;
                };
                ShowcasePlayerSmoke.Click(hub.View.Cards[(int)ShowcaseRoute.RainPass]);
                yield return Await(ShowcasePlayerSmoke.WaitAsync(() => camp != null && camp.CampInitialized, "Camp awaiting input handoff"));
                Assert.That(hub.Phase, Is.EqualTo(ShowcasePhase.Loading));
                Assert.That(EventSystem.current, Is.SameAs(lobbyEvents));
                Assert.That(lobbyEvents.currentSelectedGameObject, Is.SameAs(hub.View.Cancel.gameObject));

                // Isolate the candidate's direct gamepad listener from the lobby's native cancel button.
                lobbyEvents.sendNavigationEvents = false;
                yield return PressSouth(gamepad);
                Assert.That(camp.Phase, Is.EqualTo(ContractPhase.Camp));
                Assert.That(lobbyEvents.currentSelectedGameObject, Is.SameAs(hub.View.Cancel.gameObject));

                mayEnter.TrySetResult(true);
                yield return Await(ShowcasePlayerSmoke.Playing(hub));
                yield return Await(ShowcasePlayerSmoke.WaitAsync(() => EventSystem.current?.currentSelectedGameObject?.name == "Accept contract",
                    "Camp focus after input handoff"));
                Assert.That(EventSystem.current.gameObject.scene, Is.EqualTo(camp.gameObject.scene));
                yield return PressSouth(gamepad);
                yield return Await(ShowcasePlayerSmoke.WaitAsync(() => camp.Phase == ContractPhase.Battle,
                    "Accept the contract using the camp's gamepad input"));
                yield return Await(hub.ShutdownAsync());
            }
            finally
            {
                mayEnter.TrySetResult(true);
                if (lobbyEvents != null) lobbyEvents.sendNavigationEvents = true;
                InputSystem.settings.backgroundBehavior = background;
                InputSystem.RemoveDevice(gamepad);
            }
            yield return SceneManager.LoadSceneAsync("SampleScene");
        }

        private static IEnumerator PressSouth(Gamepad gamepad)
        {
            gamepad.MakeCurrent();
            InputSystem.QueueStateEvent(gamepad, new GamepadState().WithButton(GamepadButton.South));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(gamepad, new GamepadState());
            yield return null;
        }

        [UnityTest]
        public IEnumerator ShuttingDownDuringNativeLoadStopsTheLateCampBeforeUnloading()
        {
            yield return SceneManager.LoadSceneAsync(ShowcaseHub.ScenePath);
            var startup = ShowcasePlayerSmoke.ReadyAsync();
            yield return Await(startup);
            var hub = startup.Result;
            GameHost campHost = null;
            Task shutdown = null;
            GameHostState? stateAtUnload = null;
            void StopHub(Scene scene, LoadSceneMode mode)
            {
                if (scene.path != RainPassCamp.ScenePath || mode != LoadSceneMode.Additive) return;
                campHost = GameplaySceneSession.FindInScene<RainPassCamp>(scene).Host;
                shutdown = hub.ShutdownAsync();
            }
            void RecordState(Scene scene)
            {
                if (scene.path == RainPassCamp.ScenePath) stateAtUnload = campHost.State;
            }

            SceneManager.sceneLoaded += StopHub;
            SceneManager.sceneUnloaded += RecordState;
            try
            {
                ShowcasePlayerSmoke.Click(hub.View.Cards[(int)ShowcaseRoute.RainPass]);
                yield return Await(ShowcasePlayerSmoke.WaitAsync(() => shutdown != null, "Late camp scene load"));
                yield return Await(shutdown);
                Assert.That(stateAtUnload, Is.EqualTo(GameHostState.Stopped));
                Assert.That(hub.OwnedSceneCount, Is.Zero);
                Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(ShowcaseHub.ScenePath));
            }
            finally
            {
                SceneManager.sceneLoaded -= StopHub;
                SceneManager.sceneUnloaded -= RecordState;
            }
            yield return SceneManager.LoadSceneAsync("SampleScene");
        }

        [UnityTest]
        public IEnumerator InitializationFailureCanRetryAndRepeatedBattleReturnsClearTheSession()
        {
            yield return SceneManager.LoadSceneAsync(ShowcaseHub.ScenePath);
            var startup = ShowcasePlayerSmoke.ReadyAsync();
            yield return Await(startup);
            var hub = startup.Result;
            hub.BeforeInitialize = (_, _) => throw new InvalidOperationException("Injected initialization failure.");
            LogAssert.Expect(LogType.Warning, new Regex("Showcase BBads / LoadFailed"));
            ShowcasePlayerSmoke.Click(hub.View.Cards[(int)ShowcaseRoute.BBads]);
            yield return Await(ShowcasePlayerSmoke.WaitAsync(() => hub.Phase == ShowcasePhase.LoadFailed, "Battle load failure"));
            Assert.That(hub.OwnedSceneCount, Is.Zero);

            hub.BeforeInitialize = null;
            for (int round = 0; round < 3; round++)
            {
                ShowcasePlayerSmoke.Click(round == 0 ? hub.View.Retry : hub.View.Cards[(int)ShowcaseRoute.BBads]);
                yield return Await(ShowcasePlayerSmoke.Playing(hub));
                Assert.That(hub.OwnedSceneCount, Is.EqualTo(1));
                Assert.That(Test.Client.BBads.BBadsSceneActions.TryExit(), Is.True);
                yield return Await(ShowcasePlayerSmoke.Returned(hub, ShowcaseRoute.BBads));
            }
            yield return Await(hub.ShutdownAsync());
            yield return SceneManager.LoadSceneAsync("SampleScene");
        }

        [UnityTest]
        public IEnumerator FailedTeardownKeepsTheSceneOwnedForRetry()
        {
            yield return SceneManager.LoadSceneAsync("SampleScene");
            var origin = SceneManager.GetActiveScene();
            var host = new GameHost();
            var resources = new ResourceStore(new UnityResourceLoader(), host.Dispatcher);
            int attempts = 0;
            var session = new GameplaySceneSession(host.Context, resources, origin, leaving: () =>
                ++attempts == 1 ? Task.FromException(new InvalidOperationException("Injected teardown failure.")) : Task.CompletedTask);

            yield return Await(session.LoadAsync(RainPassCamp.ScenePath));
            var camp = GameplaySceneSession.FindInScene<RainPassCamp>(session.Scene);
            var close = session.CloseAsync();
            yield return Await(ShowcasePlayerSmoke.WaitAsync(() => close.IsCompleted, "Failed scene teardown"));
            Assert.That(close.Exception?.InnerException?.Message, Is.EqualTo("Injected teardown failure."));
            Assert.That(session.Scenes.Loaded.Count, Is.EqualTo(1));
            Assert.That(session.Scene.isLoaded, Is.True);

            yield return Await(session.CloseAsync());
            Assert.That(attempts, Is.EqualTo(2));
            Assert.That(camp == null, Is.True);
            Assert.That(session.Scenes.Loaded.Count, Is.Zero);
            Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(origin));
            yield return Await(session.Scenes.StopAsync());
            yield return Await(resources.DisposeAsync().AsTask());
            yield return Await(host.StopAsync());
        }

        private static IEnumerator Await(Task task)
        {
            while (!task.IsCompleted) yield return null;
            task.GetAwaiter().GetResult();
        }
    }
}
