using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Core.Hosting;
using AwithGameFrame.Core.Resources;
using AwithGameFrame.Extensions.Presentation;
using AwithGameFrame.Extensions.Scenes;
using AwithGameFrame.Unity.Diagnostics;
using AwithGameFrame.Unity.Hosting;
using AwithGameFrame.Unity.Presentation;
using UnityEngine.InputSystem;
using Test.Application.Showcase;
using Test.Client.Combat;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Test.Client.Showcase
{
    public sealed class ShowcaseHub : GameHostBehaviour
    {
        public const string ScenePath = "Assets/Scenes/ShowcaseHub.unity";
        private const string CampScene = "Assets/Scenes/RainPassCamp.unity";
        private GameplaySceneSession sceneSession;
        private ShowcaseNavigation navigation;
        private ShowcaseHubView view;
        private UnityTransitionOverlay transitionOverlay;
        private SceneTransitionCoordinator transitions;
        private UnityPerformanceOverlay performanceOverlay;
        private Scene candidate => sceneSession.Scene;
        private RainPassCamp camp;
        private RainPassRaid raid;
        private CombatShowcase combat;
        private PvpClientShowcase pvp;
        private bool confirming;
        private bool stopped;
        private Exception displayedFailure;

        internal ShowcasePhase Phase => navigation.Phase;
        internal ShowcaseHubView View => view;
        internal PvpClientShowcase Pvp => pvp;
        internal RainPassRaid Raid => raid;
        internal int OwnedSceneCount => sceneSession.Scenes.Loaded.Count;
        internal Func<ShowcaseRoute, CancellationToken, Task> BeforeInitialize { get; set; }
        internal Func<ShowcaseRoute, Task> BeforeLeave { get; set; }

        protected override void ConfigureHost(GameHost host)
        {
            view = new ShowcaseHubView(transform, Enter, Cancel, RequestReturn, Retry, CancelReturn, ConfirmReturn);
            transitionOverlay = new UnityTransitionOverlay(transform, UiThemeTokens.CreateDefault(), sortingOrder: 120);
            transitions = new SceneTransitionCoordinator(transitionOverlay);
            performanceOverlay = new UnityPerformanceOverlay(transform, startVisible: false,
                extraMetrics: () => $"Route: {navigation?.Selected} ({Phase}) | Scenes: {OwnedSceneCount}");
            var resources = new ResourceStore(new UnityResourceLoader(), host.Dispatcher);
            sceneSession = new GameplaySceneSession(host.Context, resources, gameObject.scene, handOffInput: true, leaving: LeaveRouteAsync);
            navigation = new ShowcaseNavigation(host.Context, OpenAsync, CloseAsync);
            host.AddModule(new ResourceModule(resources));
            host.AddModule(new SceneModule(sceneSession.Scenes));
            host.AddModule(new HubLifetime(this));
        }

        protected override async Task OnStartedAsync()
        {
            await navigation.StartAsync();
            Refresh();
        }

        protected override void Update()
        {
            base.Update();
            if (IsReady && !stopped)
            {
                if (performanceOverlay != null)
                {
                    if (Keyboard.current?.f4Key.wasPressedThisFrame == true)
                        performanceOverlay.Visible = !performanceOverlay.Visible;
                    performanceOverlay.Sample(Time.unscaledDeltaTime);
                }
                Refresh();
                view.UpdateInput(Phase, navigation.Selected, confirming);
            }
        }

        private void Refresh()
        {
            if (navigation.Failure != displayedFailure)
            {
                displayedFailure = navigation.Failure;
                if (displayedFailure != null)
                    Debug.LogWarning($"Showcase {navigation.Selected} / {navigation.Phase}: {displayedFailure}", this);
            }
            bool allowBack = navigation.Selected switch
            {
                ShowcaseRoute.RainPass => camp != null && SceneManager.GetActiveScene() == candidate && camp.CanLeaveCamp,
                ShowcaseRoute.RainPassTrials => combat != null && combat.OnlineSelectionReady,
                ShowcaseRoute.OnlinePvp => pvp != null,
                _ => false
            };
            view.Show(navigation.Phase, navigation.Selected, allowBack, confirming);
        }

        private void Enter(ShowcaseRoute route) => _ = EnterAsync(route);

        private async Task EnterAsync(ShowcaseRoute route)
        {
            if (!IsReady || stopped || Phase is not (ShowcasePhase.Lobby or ShowcasePhase.LoadFailed)) return;
            Task entering = navigation.EnterAsync(route);
            Refresh();
            await entering;
            if (stopped) return;
            if (Phase == ShowcasePhase.Playing)
            {
                await RunTransitionAsync($"Entering {ShowcaseHubView.Title(route)}", (_, _) =>
                {
                    view.SuspendLobbyInput();
                    sceneSession.CommitInput();
                    if (route == ShowcaseRoute.RainPass) camp?.EnableSceneInput();
                    if (route is ShowcaseRoute.RainPassCoop or ShowcaseRoute.RainPassExpedition) raid?.CommitHubEntry();
                    Refresh();
                    return Task.CompletedTask;
                });
                return;
            }
            Refresh();
        }

        private void Cancel()
        {
            navigation.Cancel();
            Refresh();
        }

        private void Retry()
        {
            if (Phase == ShowcasePhase.ReturnFailed) _ = ReturnAsync();
            else _ = EnterAsync(navigation.Selected);
        }

        private void RequestReturn()
        {
            if (Phase != ShowcasePhase.Playing || confirming) return;
            if (pvp != null && pvp.ExitForfeits)
            {
                confirming = true;
                pvp.ShowHubExitPrompt(true);
                Refresh();
                return;
            }
            _ = ReturnAsync();
        }

        private void CancelReturn()
        {
            confirming = false;
            pvp?.ShowHubExitPrompt(false);
            Refresh();
        }

        private void ConfirmReturn()
        {
            if (!confirming) return;
            confirming = false;
            _ = ReturnAsync();
        }

        private async Task ReturnAsync()
        {
            await RunTransitionAsync("Returning to Showcase", async (_, _) =>
            {
                Task returning = navigation.ReturnAsync();
                Refresh();
                await returning;
                if (!stopped) Refresh();
            });
        }

        private Task RunTransitionAsync(string label, Func<IProgress<float>, CancellationToken, Task> work)
        {
            if (transitions == null || transitions.IsTransitioning || UnityEngine.Application.isBatchMode)
                return work(null, CancellationToken.None);
            return transitions.RunAsync(label, work, fadeOutSeconds: 0.1f, fadeInSeconds: 0.16f);
        }

        private async Task OpenAsync(ShowcaseRoute route, CancellationToken token)
        {
            if (OwnedSceneCount != 0) await CloseAsync();
            token.ThrowIfCancellationRequested();
            string loadingPath = route switch
            {
                ShowcaseRoute.RainPass => CampScene,
                ShowcaseRoute.OnlinePvp or ShowcaseRoute.RainPassAdventure or ShowcaseRoute.RainPassTrials => CombatShowcase.ScenePath,
                ShowcaseRoute.RainPassCoop => RainPassRaid.ScenePath,
                ShowcaseRoute.RainPassExpedition => RainPassRaid.ExpeditionScenePath,
                _ => throw new ArgumentOutOfRangeException(nameof(route))
            };
            try
            {
                await sceneSession.LoadAsync(loadingPath, token);
                camp = route == ShowcaseRoute.RainPass ? FindInScene<RainPassCamp>(candidate) : null;
                combat = loadingPath == CombatShowcase.ScenePath ? FindInScene<CombatShowcase>(candidate) : null;
                raid = route is ShowcaseRoute.RainPassCoop or ShowcaseRoute.RainPassExpedition ? FindInScene<RainPassRaid>(candidate) : null;
                if (BeforeInitialize != null) await BeforeInitialize(route, token);
                token.ThrowIfCancellationRequested();
                await InitializeRouteAsync(route, token);
            }
            catch (Exception error) when (!(error is OperationCanceledException))
            {
                throw new InvalidOperationException($"Could not prepare {route} in '{loadingPath}'.", error);
            }
        }

        private async Task InitializeRouteAsync(ShowcaseRoute route, CancellationToken token)
        {
            switch (route)
            {
                case ShowcaseRoute.RainPass:
                    Require(camp);
                    await GameplaySceneSession.WaitUntilReadyAsync(() => camp.CampInitialized, camp, token);
                    break;
                case ShowcaseRoute.RainPassAdventure:
                    Require(combat);
                    await GameplaySceneSession.WaitUntilReadyAsync(() => combat.AdventureReady || combat.AdventureLoadFailed, combat, token);
                    combat.AttachAdventureToHub(RequestReturn);
                    if (!combat.StartAdventure()) throw new InvalidOperationException("Could not start Rain Pass Adventure.");
                    break;
                case ShowcaseRoute.RainPassTrials:
                    Require(combat);
                    await GameplaySceneSession.WaitUntilReadyAsync(() => combat.OnlineSelectionReady, combat, token);
                    break;
                case ShowcaseRoute.OnlinePvp:
                    Require(combat);
                    await GameplaySceneSession.WaitUntilReadyAsync(() => combat.OnlineSelectionReady, combat, token);
                    if (!combat.OpenPvp(RequestReturn)) throw new InvalidOperationException("Could not open Online PvP.");
                    pvp = Require(combat.ActivePvp);
                    break;
                case ShowcaseRoute.RainPassCoop:
                case ShowcaseRoute.RainPassExpedition:
                    Require(raid);
                    await GameplaySceneSession.WaitUntilReadyAsync(() => raid.Initialized, raid, token);
                    raid.AttachToHub(RequestReturn);
                    break;
            }

            T Require<T>(T component) where T : Component => component != null ? component :
                throw new InvalidOperationException($"'{candidate.path}' needs {typeof(T).Name}.");
        }

        private async Task CloseAsync()
        {
            await sceneSession.CloseAsync();
            camp = null;
            raid = null;
            combat = null;
            pvp = null;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private async Task LeaveRouteAsync()
        {
            if (BeforeLeave != null) await BeforeLeave(navigation.Selected);
            if (pvp == null) return;
            pvp.ShowHubExitPrompt(true);
            await pvp.LeaveAsync();
        }

        internal static T FindInScene<T>(Scene scene) where T : Component =>
            GameplaySceneSession.FindInScene<T>(scene);

        protected override void OnDestroy()
        {
            performanceOverlay?.Dispose();
            transitionOverlay?.Dispose();
            base.OnDestroy();
        }

        private sealed class HubLifetime : GameModule
        {
            private readonly ShowcaseHub hub;
            public HubLifetime(ShowcaseHub hub) => this.hub = hub;
            public override string Id => "showcase-hub";
            public override IReadOnlyCollection<string> Dependencies { get; } = new[] { "scenes" };
            public override async Task StopAsync(GameContext context, CancellationToken token)
            {
                hub.stopped = true;
                try { await hub.navigation.StopAsync(); }
                finally
                {
                    try { await hub.CloseAsync(); }
                    finally
                    {
                        hub.performanceOverlay?.Dispose();
                        hub.transitionOverlay?.Dispose();
                    }
                }
            }
        }
    }
}
