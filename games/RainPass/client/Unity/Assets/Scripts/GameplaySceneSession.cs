using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Core.Hosting;
using AwithGameFrame.Core.Resources;
using AwithGameFrame.Extensions.Scenes;
using AwithGameFrame.Unity.Hosting;
using AwithGameFrame.Unity.Scenes;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

namespace Test.Client
{
    internal sealed class GameplaySceneSession
    {
        private readonly Scene origin;
        private readonly bool handOffInput;
        private readonly Func<Task> leaving;
        private readonly List<EventSystem> suspendedInput = new List<EventSystem>();

        internal GameplaySceneSession(GameContext context, ResourceStore resources, Scene origin,
            bool handOffInput = false, Func<Task> leaving = null, bool bundled = false)
        {
            this.origin = origin;
            this.handOffInput = handOffInput;
            this.leaving = leaving;
            var native = new UnitySceneBackend(Capture, PrepareUnloadAsync);
            ISceneBackend backend = bundled ? new UnityBundleSceneBackend(native) : native;
            Scenes = new SceneService(context, backend, resources);
        }

        internal SceneService Scenes { get; }
        internal Scene Scene { get; private set; }

        internal async Task LoadAsync(string key, CancellationToken token = default)
        {
            try { await Scenes.LoadAsync(key, SceneLoadMode.Additive, token); }
            finally
            {
                if (Scenes.Loaded.Count == 0) ClearScene();
            }
        }

        private void Capture(Scene scene)
        {
            Scene = scene;
            if (handOffInput) SuspendInput(scene);
        }

        internal void CommitInput()
        {
            foreach (var input in suspendedInput)
                if (input != null) input.enabled = true;
            suspendedInput.Clear();
        }

        internal async Task CloseAsync()
        {
            try
            {
                foreach (var scene in Scenes.Loaded) await scene.UnloadAsync();
            }
            finally
            {
                if (Scenes.Loaded.Count == 0) ClearScene();
            }
        }

        private async Task PrepareUnloadAsync(Scene scene)
        {
            if (handOffInput) SuspendInput(scene);
            if (leaving != null) await leaving();
            foreach (GameObject root in scene.GetRootGameObjects())
            foreach (var host in root.GetComponentsInChildren<GameHostBehaviour>(true))
                await host.ShutdownAsync();
            if (origin.IsValid() && origin.isLoaded && SceneManager.GetActiveScene() == scene)
                SceneManager.SetActiveScene(origin);
        }

        private void SuspendInput(Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            foreach (EventSystem input in root.GetComponentsInChildren<EventSystem>(true))
            {
                if (!input.enabled) continue;
                suspendedInput.Add(input);
                input.enabled = false;
            }
        }

        private void ClearScene()
        {
            Scene = default;
            suspendedInput.Clear();
        }

        internal static T FindInScene<T>(Scene scene) where T : Component
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                var component = root.GetComponentInChildren<T>(true);
                if (component != null) return component;
            }
            return null;
        }

        internal static async Task WaitUntilReadyAsync(Func<bool> ready, GameHostBehaviour host, CancellationToken token)
        {
            float deadline = Time.realtimeSinceStartup + 20;
            while (true)
            {
                token.ThrowIfCancellationRequested();
                if (host != null && host.Failure != null) throw new InvalidOperationException("The gameplay host failed.", host.Failure);
                if (ready()) return;
                if (Time.realtimeSinceStartup >= deadline) throw new TimeoutException("The gameplay host did not initialize.");
                await Task.Yield();
            }
        }
    }
}
