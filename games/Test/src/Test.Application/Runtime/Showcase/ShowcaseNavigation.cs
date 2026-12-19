using System;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Core.Flow;
using AwithGameFrame.Core.Hosting;
using AwithGameFrame.Extensions.Presentation;

namespace Test.Application.Showcase
{
    public enum ShowcaseRoute { Effects, RainPass, BBads, Tournament, RainPassCoop, RainPassExpedition, TrunkDuel, RainPassAdventure }
    public enum ShowcasePhase { Lobby, Loading, Playing, Returning, LoadFailed, ReturnFailed }

    /// <summary>Coordinates one lobby and the currently requested playable route on the host thread.</summary>
    public sealed class ShowcaseNavigation
    {
        private readonly NavigationStack navigation;
        private readonly GameFlow lobby = new GameFlowRoot();
        private readonly Func<ShowcaseRoute, CancellationToken, Task> open;
        private readonly Func<Task> close;
        private readonly SemaphoreSlim entry = new SemaphoreSlim(1, 1);
        private CancellationTokenSource loading;

        public ShowcaseNavigation(GameContext context, Func<ShowcaseRoute, CancellationToken, Task> open, Func<Task> close)
        {
            navigation = new NavigationStack(context);
            this.open = open;
            this.close = close;
        }

        public ShowcasePhase Phase { get; private set; }
        public ShowcaseRoute Selected { get; private set; } = ShowcaseRoute.RainPassAdventure;
        public Exception Failure { get; private set; }
        public Task StartAsync() => navigation.ReplaceAsync(lobby);
        public Task StopAsync() => navigation.StopAsync();

        public async Task EnterAsync(ShowcaseRoute route)
        {
            if (Phase != ShowcasePhase.Lobby && Phase != ShowcasePhase.LoadFailed) return;
            var request = new CancellationTokenSource();
            loading = request;
            Selected = route;
            Failure = null;
            Phase = ShowcasePhase.Loading;
            await entry.WaitAsync();
            try
            {
                request.Token.ThrowIfCancellationRequested();
                await navigation.NavigateAsync(new PlayFlow(route, open, close), request.Token);
                if (loading == request) Phase = ShowcasePhase.Playing;
                else if (!navigation.IsStopped) await navigation.BackAsync();
            }
            catch (OperationCanceledException) when (request.IsCancellationRequested) { }
            catch (Exception error)
            {
                if (loading == request || (loading == null && Phase == ShowcasePhase.Lobby))
                {
                    Failure = error;
                    Phase = ShowcasePhase.LoadFailed;
                }
            }
            finally
            {
                if (loading == request) loading = null;
                request.Dispose();
                entry.Release();
            }
        }

        public void Cancel()
        {
            if (Phase != ShowcasePhase.Loading) return;
            var request = loading;
            loading = null;
            Phase = ShowcasePhase.Lobby;
            request.Cancel();
        }

        public async Task ReturnAsync()
        {
            if (Phase != ShowcasePhase.Playing && Phase != ShowcasePhase.ReturnFailed) return;
            Failure = null;
            Phase = ShowcasePhase.Returning;
            try
            {
                await navigation.BackAsync();
                Phase = ShowcasePhase.Lobby;
            }
            catch (Exception error)
            {
                Failure = error;
                Phase = ShowcasePhase.ReturnFailed;
            }
        }

        private sealed class GameFlowRoot : GameFlow { }

        private sealed class PlayFlow : GameFlow
        {
            private readonly ShowcaseRoute route;
            private readonly Func<ShowcaseRoute, CancellationToken, Task> open;
            private readonly Func<Task> close;
            private bool exiting;

            public PlayFlow(ShowcaseRoute route, Func<ShowcaseRoute, CancellationToken, Task> open, Func<Task> close)
            { this.route = route; this.open = open; this.close = close; }

            public override string Id => route.ToString();

            public override Task EnterAsync(GameContext context, CancellationToken token) =>
                // On return failure the stack restores this flow. Its session remains quiesced for exit retry.
                exiting ? Task.CompletedTask : open(route, token);

            public override Task ExitAsync(GameContext context, CancellationToken token)
            {
                exiting = true;
                return close();
            }
        }
    }
}
