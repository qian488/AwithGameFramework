using System;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Core.Resources;
using AwithGameFrame.Extensions.Scenes;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;

namespace AwithGameFrame.Unity.Scenes
{
    /// <summary>Always loads additively, keeping bootstrap/other-host scenes outside SceneService ownership.</summary>
    public sealed class UnitySceneBackend : ISceneBackend
    {
        private static readonly SemaphoreSlim NativeLoads = new SemaphoreSlim(1, 1);
        private readonly int thread = Environment.CurrentManagedThreadId;
        private readonly Action<Scene> onLoaded;
        private readonly Func<Scene, Task> beforeUnload;

        public UnitySceneBackend() { }

        /// <summary>Observe the native scene as it loads and await teardown before any native unload, including rollback.</summary>
        public UnitySceneBackend(Action<Scene> onLoaded, Func<Scene, Task> beforeUnload)
        {
            this.onLoaded = onLoaded;
            this.beforeUnload = beforeUnload;
        }

        public async Task<ISceneInstance> LoadAsync(string key, ResourceScope resources, CancellationToken cancellationToken)
        {
            Verify();
            await NativeLoads.WaitAsync(cancellationToken);
            Scene loaded = default;
            Exception setupError = null;
            string path = key.Replace('\\', '/');
            bool isPath = path.IndexOf('/') >= 0;
            if (isPath && !path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase)) path += ".unity";
            string assetPath = isPath && !path.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase) ? "Assets/" + path : path;
            UnityAction<Scene, LoadSceneMode> listener = (scene, mode) =>
            {
                if (mode != LoadSceneMode.Additive || loaded.IsValid()) return;
                bool matches = isPath
                    ? string.Equals(scene.path, path, StringComparison.OrdinalIgnoreCase) ||
                      string.Equals(scene.path, assetPath, StringComparison.OrdinalIgnoreCase)
                    : string.Equals(scene.name, path, StringComparison.OrdinalIgnoreCase) ||
                      string.Equals(scene.name + ".unity", path, StringComparison.OrdinalIgnoreCase);
                if (!matches) return;
                loaded = scene;
                // Return the instance even on setup failure so SceneService can still own cleanup.
                try { onLoaded?.Invoke(scene); }
                catch (Exception error) { setupError = error; }
            };
            try
            {
                Verify(); cancellationToken.ThrowIfCancellationRequested();
                SceneManager.sceneLoaded += listener;
                var operation = SceneManager.LoadSceneAsync(key, LoadSceneMode.Additive);
                if (operation == null) throw new InvalidOperationException("Unity refused scene load: " + key);
                // Native AsyncOperation cannot be aborted. Return its eventual ownership even after cancellation.
                await CompleteAsync(operation);
                Verify();
                if (!loaded.IsValid() || !loaded.isLoaded) throw new InvalidOperationException("Unity scene finished without a loaded scene handle: " + key);
                return new Instance(loaded, thread, setupError, beforeUnload);
            }
            finally { SceneManager.sceneLoaded -= listener; NativeLoads.Release(); }
        }

        private void Verify() { if (Environment.CurrentManagedThreadId != thread) throw new InvalidOperationException("Unity scenes require the creating thread."); }
        private static Task CompleteAsync(AsyncOperation operation)
        {
            if (operation.isDone) return Task.CompletedTask;
            var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            operation.completed += _ => completion.TrySetResult(true);
            return completion.Task;
        }

        private sealed class Instance : ISceneInstance
        {
            private readonly Scene scene;
            private readonly int thread;
            private readonly Exception setupError;
            private readonly Func<Scene, Task> beforeUnload;
            private Task unloading;
            private bool preparedToUnload;
            public Instance(Scene scene, int thread, Exception setupError, Func<Scene, Task> beforeUnload)
            {
                this.scene = scene;
                this.thread = thread;
                this.setupError = setupError;
                this.beforeUnload = beforeUnload;
            }
            private void Verify() { if (Environment.CurrentManagedThreadId != thread) throw new InvalidOperationException("Unity scene lifecycle requires the creating thread."); }
            public Task ActivateAsync(CancellationToken token)
            {
                Verify(); token.ThrowIfCancellationRequested();
                if (setupError != null) throw new InvalidOperationException("Could not prepare Unity scene: " + scene.path, setupError);
                if (!scene.IsValid() || !scene.isLoaded ||
                    (SceneManager.GetActiveScene() != scene && !SceneManager.SetActiveScene(scene)))
                    throw new InvalidOperationException("Cannot activate Unity scene: " + scene.path);
                return Task.CompletedTask;
            }
            public ValueTask DisposeAsync()
            {
                Verify();
                if (!scene.IsValid() || !scene.isLoaded) return default;
                if (unloading == null || unloading.IsFaulted || unloading.IsCanceled) unloading = UnloadAsync();
                return new ValueTask(unloading);
            }
            private async Task UnloadAsync()
            {
                if (!preparedToUnload && beforeUnload != null)
                {
                    await beforeUnload(scene);
                    Verify();
                    preparedToUnload = true;
                }
                var operation = SceneManager.UnloadSceneAsync(scene);
                if (operation == null) throw new InvalidOperationException("Unity refused scene unload: " + scene.path);
                await CompleteAsync(operation);
            }
        }
    }
}
