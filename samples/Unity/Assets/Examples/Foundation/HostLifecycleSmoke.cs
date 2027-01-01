using System;
using System.Threading.Tasks;
using AwithGameFrame.Core.Hosting;
using AwithGameFrame.Unity.Hosting;
using UnityEngine;

namespace AwithGameFrame.Samples
{
    public sealed class HostLifecycleSmoke : GameHostBehaviour
    {
        private readonly TaskCompletionSource<bool> continueStartup = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource<bool> selfShutdownComplete = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource<bool> finishStartup = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        private Action<HostLifecycleSmoke> onStartupEntered;
        private bool closeFromStartup;
        private bool startupCleaned;
        private int closingCalls;

        public static async Task RunAsync()
        {
            await VerifyCloseFromStartupAsync();
            await VerifyExternalCloseAsync();
            Debug.Log("UNITY_HOST_LIFECYCLE_PASSED");
        }

        private static async Task VerifyCloseFromStartupAsync()
        {
            var probe = CreateProbe(closeFromStartup: true);
            try
            {
                await VerifyAsyncDispatchAsync(probe.Host.Dispatcher);
                Task externalClose = probe.ShutdownAsync();
                Require(!externalClose.IsCompleted, "External shutdown waits while startup is suspended");

                probe.continueStartup.SetResult(true);
                await CompleteWithinTimeoutAsync(probe.selfShutdownComplete.Task);
                Require(probe.Host.State == GameHostState.Stopped, "Startup can stop its host after an asynchronous wait");
                Require(!externalClose.IsCompleted, "External shutdown still waits for the callback to return");

                probe.finishStartup.SetResult(true);
                await CompleteWithinTimeoutAsync(externalClose);
                Require(probe.startupCleaned && probe.closingCalls == 1 && probe.Failure == null,
                    "Both shutdown callers finish, with one closing notification");
            }
            finally { probe.ReleaseAndDestroy(); }
        }

        private static async Task VerifyAsyncDispatchAsync(MainThreadDispatcher dispatcher)
        {
            bool rejected = false;
            try { _ = dispatcher.InvokeAsync(async () => await Task.Yield()); }
            catch (ArgumentException error) { rejected = error.Message.Contains("InvokeTaskAsync"); }
            Require(rejected, "Async void dispatch reports the Task-based entry point");

            var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            Task dispatched = dispatcher.InvokeTaskAsync(async () =>
            {
                started.SetResult(dispatcher.CheckAccess);
                await release.Task;
            });
            try
            {
                await CompleteWithinTimeoutAsync(started.Task);
                Require(await started.Task && !dispatched.IsCompleted, "The dispatcher starts on the Unity thread and awaits the operation");
            }
            finally { release.TrySetResult(true); }
            await CompleteWithinTimeoutAsync(dispatched);
            Debug.Log("UNITY_ASYNC_DISPATCH_PASSED");
        }

        private static async Task VerifyExternalCloseAsync()
        {
            Task externalClose = null;
            var probe = CreateProbe(closeFromStartup: false, onStartupEntered: host => externalClose = host.ShutdownAsync());
            try
            {
                Require(externalClose != null && !externalClose.IsCompleted && probe.Host.State == GameHostState.Running,
                    "An external close requested synchronously from a startup handler waits for the callback");
                Require(probe.ShutdownToken.IsCancellationRequested && !probe.Host.Context.LifetimeToken.IsCancellationRequested,
                    "The startup token is cancelled while the host remains available for cleanup");

                probe.continueStartup.SetResult(true);
                await CompleteWithinTimeoutAsync(externalClose);
                Require(probe.startupCleaned && probe.closingCalls == 1 && probe.Failure == null &&
                    probe.Host.State == GameHostState.Stopped && probe.Host.Context.LifetimeToken.IsCancellationRequested,
                    "External shutdown stops the host after startup cleanup");
            }
            finally { probe.ReleaseAndDestroy(); }
        }

        private static HostLifecycleSmoke CreateProbe(bool closeFromStartup, Action<HostLifecycleSmoke> onStartupEntered = null)
        {
            var owner = new GameObject("Host lifecycle smoke");
            owner.SetActive(false);
            var probe = owner.AddComponent<HostLifecycleSmoke>();
            probe.closeFromStartup = closeFromStartup;
            probe.onStartupEntered = onStartupEntered;
            owner.SetActive(true);
            return probe;
        }

        protected override async Task OnStartedAsync()
        {
            onStartupEntered?.Invoke(this);
            await continueStartup.Task;
            if (closeFromStartup)
            {
                await ShutdownFromStartupAsync();
                selfShutdownComplete.SetResult(true);
                await finishStartup.Task;
            }
            else
            {
                Require(Host.State == GameHostState.Running, "Startup cleanup runs before the host stops");
            }
            startupCleaned = true;
        }

        protected override void OnClosing() => closingCalls++;

        private void ReleaseAndDestroy()
        {
            continueStartup.TrySetResult(true);
            finishStartup.TrySetResult(true);
            Destroy(gameObject);
        }

        private static async Task CompleteWithinTimeoutAsync(Task task)
        {
            if (await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(10))) != task)
                throw new TimeoutException("Unity host lifecycle smoke timed out.");
            await task;
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Unity host lifecycle smoke: " + message);
        }
    }
}
