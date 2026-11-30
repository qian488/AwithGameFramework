using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Core.Hosting;
using AwithGameFrame.Core.Resources;
using AwithGameFrame.Extensions.Scenes;
using AwithGameFrame.Unity.Hosting;
using AwithGameFrame.Unity.Scenes;
using BBads.Data;
using Test.Application.Showcase;
using Test.Client.BBads;
using Test.Client.Combat;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

namespace Test.Client.Showcase
{
    public sealed class ShowcaseHub : GameHostBehaviour
    {
        public const string ScenePath = "Assets/Scenes/ShowcaseHub.unity";
        private const string EffectsScene = "Assets/Scenes/EffectShowcase.unity";
        private const string CampScene = "Assets/Scenes/RainPassCamp.unity";
        private readonly List<EventSystem> suspendedEvents = new List<EventSystem>();
        private SceneService scenes;
        private ShowcaseNavigation navigation;
        private ShowcaseHubView view;
        private Scene lobby, candidate;
        private string loadingPath;
        private RainPassCamp camp;
        private RainPassRaid raid;
        private CombatShowcase combat;
        private PvpClientShowcase pvp;
        private bool confirming;
        private bool stopped;
        private Exception displayedFailure;

        internal ShowcasePhase Phase => navigation.Phase;
        internal ShowcaseHubView View => view;
        internal PvpClientShowcase Tournament => pvp;
        internal RainPassRaid Raid => raid;
        internal int OwnedSceneCount => scenes.Loaded.Count;
        internal Func<ShowcaseRoute, CancellationToken, Task> BeforeInitialize { get; set; }

        protected override void ConfigureHost(GameHost host)
        {
            lobby = gameObject.scene;
            view = new ShowcaseHubView(transform, Enter, Cancel, RequestReturn, Retry, CancelReturn, ConfirmReturn);
            var resources = new ResourceStore(new UnityResourceLoader(), host.Dispatcher);
            scenes = new SceneService(host.Context, new UnitySceneBackend(), resources);
            navigation = new ShowcaseNavigation(host.Context, OpenAsync, CloseAsync);
            host.AddModule(new ResourceModule(resources));
            host.AddModule(new SceneModule(scenes));
            host.AddModule(new HubLifetime(this));
            SceneManager.sceneLoaded += SuspendCandidateEvents;
            BBadsSceneActions.HostedBattleAction += HandleBattleAction;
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
            bool allowBack = navigation.Selected == ShowcaseRoute.Effects ||
                (navigation.Selected == ShowcaseRoute.RainPass && camp != null &&
                 SceneManager.GetActiveScene() == candidate && camp.CanLeaveCamp) ||
                (navigation.Selected == ShowcaseRoute.Tournament && pvp != null && pvp.TournamentLobby?.IsOpen != true);
            view.Show(navigation.Phase, navigation.Selected, allowBack, confirming);
        }

        private void Enter(ShowcaseRoute route) => _ = EnterAsync(route);
        private async Task EnterAsync(ShowcaseRoute route)
        {
            if (!IsReady || stopped) return;
            Task entering = navigation.EnterAsync(route);
            Refresh();
            await entering;
            if (stopped) return;
            if (Phase == ShowcasePhase.Playing)
            {
                view.SuspendLobbyInput();
                foreach (var events in suspendedEvents)
                    if (events != null) events.enabled = true;
                suspendedEvents.Clear();
                if (route is ShowcaseRoute.RainPassCoop or ShowcaseRoute.RainPassExpedition) raid?.CommitHubEntry();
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
            else Enter(navigation.Selected);
        }

        private void RequestReturn()
        {
            if (Phase != ShowcasePhase.Playing || confirming) return;
            if (pvp != null && pvp.TournamentExitForfeits)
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
            Task returning = navigation.ReturnAsync();
            Refresh();
            await returning;
            if (!stopped) Refresh();
        }

        private bool HandleBattleAction(Scene scene, bool restart)
        {
            if (scene != candidate) return false;
            if (Phase == ShowcasePhase.Playing)
            {
                if (restart) _ = RestartBattleAsync();
                else RequestReturn();
            }
            return true;
        }

        private async Task RestartBattleAsync()
        {
            await ReturnAsync();
            if (Phase == ShowcasePhase.Lobby) await EnterAsync(ShowcaseRoute.BBads);
        }

        private async Task OpenAsync(ShowcaseRoute route, CancellationToken token)
        {
            if (scenes.Loaded.Count != 0) await CloseAsync();
            token.ThrowIfCancellationRequested();
            loadingPath = route switch
            {
                ShowcaseRoute.Effects => EffectsScene,
                ShowcaseRoute.RainPass => CampScene,
                ShowcaseRoute.BBads => BBadsSceneActions.BattleScene,
                ShowcaseRoute.Tournament => CombatShowcase.ScenePath,
                ShowcaseRoute.RainPassCoop => RainPassRaid.ScenePath,
                ShowcaseRoute.RainPassExpedition => RainPassRaid.ExpeditionScenePath,
                _ => throw new ArgumentOutOfRangeException(nameof(route))
            };
            try
            {
                // Keep ownership of late native loads so their gameplay hosts can stop before unload.
                await scenes.LoadAsync(loadingPath, SceneLoadMode.Additive);
                candidate = SceneManager.GetActiveScene();
                if (candidate.path != loadingPath) throw new InvalidOperationException($"Unity did not activate {loadingPath}.");
                // Retain the native host immediately so cancellation can stop an in-progress startup.
                camp = route == ShowcaseRoute.RainPass ? FindInScene<RainPassCamp>(candidate) : null;
                combat = route == ShowcaseRoute.Tournament ? FindInScene<CombatShowcase>(candidate) : null;
                raid = route is ShowcaseRoute.RainPassCoop or ShowcaseRoute.RainPassExpedition ? FindInScene<RainPassRaid>(candidate) : null;
                if (BeforeInitialize != null) await BeforeInitialize(route, token);
                token.ThrowIfCancellationRequested();
                await InitializeRouteAsync(route, token);
            }
            catch (Exception error) when (!(error is OperationCanceledException))
            {
                throw new InvalidOperationException($"Could not prepare {route} in '{loadingPath}'.", error);
            }
            finally { loadingPath = null; }
        }

        private async Task InitializeRouteAsync(ShowcaseRoute route, CancellationToken token)
        {
            switch (route)
            {
                case ShowcaseRoute.Effects:
                    var effects = Require(FindInScene<EffectShowcase>(candidate));
                    await WaitForAsync(() => effects.Current != null, null, token);
                    break;
                case ShowcaseRoute.RainPass:
                    Require(camp);
                    await WaitForAsync(() => camp.CampInitialized, camp, token);
                    break;
                case ShowcaseRoute.BBads:
                    var data = Require(FindInScene<CsvRuntimeData>(candidate));
                    await WaitForAsync(() => data.Units != null, null, token);
                    break;
                case ShowcaseRoute.Tournament:
                    Require(combat);
                    await WaitForAsync(() => combat.OnlineSelectionReady, combat, token);
                    if (!combat.OpenPvp(RequestReturn)) throw new InvalidOperationException("Could not open Online PvP.");
                    pvp = Require(combat.ActivePvp);
                    pvp.OpenTournamentLobby();
                    break;
                case ShowcaseRoute.RainPassCoop:
                case ShowcaseRoute.RainPassExpedition:
                    Require(raid);
                    await WaitForAsync(() => raid.Initialized, raid, token);
                    raid.AttachToHub(RequestReturn);
                    break;
            }

            T Require<T>(T component) where T : Component => component != null ? component :
                throw new InvalidOperationException($"'{candidate.path}' needs {typeof(T).Name}.");
        }

        private async Task CloseAsync()
        {
            foreach (var events in suspendedEvents) if (events != null) events.enabled = false;
            suspendedEvents.Clear();
            if (candidate.IsValid() && candidate.isLoaded) SuspendEvents(candidate);
            if (pvp != null)
            {
                pvp.ShowHubExitPrompt(true);
                await pvp.LeaveAsync();
            }
            if (combat != null) await combat.ShutdownAsync();
            if (camp != null) await camp.ShutdownAsync();
            if (raid != null) await raid.ShutdownAsync();
            if (lobby.IsValid() && lobby.isLoaded) SceneManager.SetActiveScene(lobby);
            foreach (var scene in scenes.Loaded) await scene.UnloadAsync();
            candidate = default;
            suspendedEvents.Clear();
            camp = null;
            raid = null;
            combat = null;
            pvp = null;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void SuspendCandidateEvents(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Additive || scene.path != loadingPath) return;
            candidate = scene;
            // A native load may complete after cancellation and still create a host in Awake.
            camp = scene.path == CampScene ? FindInScene<RainPassCamp>(scene) : null;
            combat = scene.path == CombatShowcase.ScenePath ? FindInScene<CombatShowcase>(scene) : null;
            raid = scene.path is RainPassRaid.ScenePath or RainPassRaid.ExpeditionScenePath ? FindInScene<RainPassRaid>(scene) : null;
            SuspendEvents(scene);
        }

        private void SuspendEvents(Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            foreach (EventSystem events in root.GetComponentsInChildren<EventSystem>())
            {
                if (!events.enabled) continue;
                suspendedEvents.Add(events);
                events.enabled = false;
            }
        }

        internal static T FindInScene<T>(Scene scene) where T : Component =>
            scene.GetRootGameObjects().Select(root => root.GetComponentInChildren<T>(true)).FirstOrDefault(item => item != null);

        private static async Task WaitForAsync(Func<bool> ready, GameHostBehaviour host, CancellationToken token)
        {
            float deadline = Time.realtimeSinceStartup + 20;
            while (!ready())
            {
                token.ThrowIfCancellationRequested();
                if (host != null && host.Failure != null) throw new InvalidOperationException("The gameplay host failed.", host.Failure);
                if (Time.realtimeSinceStartup >= deadline) throw new TimeoutException("The gameplay host did not initialize.");
                await Task.Yield();
            }
            token.ThrowIfCancellationRequested();
        }

        protected override void OnDestroy()
        {
            BBadsSceneActions.HostedBattleAction -= HandleBattleAction;
            SceneManager.sceneLoaded -= SuspendCandidateEvents;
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
                finally { await hub.CloseAsync(); }
            }
        }
    }
}
