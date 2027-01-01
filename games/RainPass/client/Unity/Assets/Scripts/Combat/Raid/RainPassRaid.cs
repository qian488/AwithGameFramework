using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Core.Hosting;
using AwithGameFrame.Unity.Hosting;
using Test.Application.Combat;
using Test.Application.Expedition;
using Test.Domain.Combat;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Test.Client.Combat
{
    public sealed partial class RainPassRaid : GameHostBehaviour
    {
        public const string ScenePath = "Assets/Scenes/RainPassRaid.unity";
        public const string ExpeditionScenePath = "Assets/Scenes/RainPassCoopExpedition.unity";
        [SerializeField] private Shader surfaceShader;
        [SerializeField] private Shader effectsShader;
        private RaidContent content;
        private RaidSession session;
        private RaidDevices devices;
        private RaidArena arena;
        private RaidView view;
        private Action returnToHub;
        private Task saving = Task.CompletedTask;
        private string saveIssue;
        private bool mounted, closing;
        private bool expeditionMode;
        private CoopExpeditionSession expedition;

        internal static string ProfileDirectoryOverride { get; set; }
        internal bool Initialized { get; private set; }
        internal RaidSession Session => session;
        internal RaidArena Arena => arena;
        internal RaidView View => view;

        protected override void ConfigureHost(GameHost host) => host.AddModule(new Lifetime(this));

        protected override void OnClosing()
        {
            closing = true;
            CancelExpeditionOperations();
        }

        protected override async Task OnStartedAsync()
        {
            expeditionMode = gameObject.scene.path == ExpeditionScenePath;
            var loaded = await RaidContent.LoadAsync();
            if (closing || ShutdownToken.IsCancellationRequested || this == null) return;
            content = loaded;
            string profile = ProfileDirectoryOverride ?? RainPassCamp.Argument("-contract-data") ?? UnityEngine.Application.persistentDataPath;
            session = new RaidSession(content.Balance, Path.Combine(profile, "RainPassCoop"), Host.Events);
            if (expeditionMode) await OpenExpeditionAsync(profile);
            else
            {
                try { await session.OpenAsync(); }
                catch (Exception error) { Debug.LogWarning($"Rain Pass co-op could not read its best time: {error}", this); }
            }
            if (closing || ShutdownToken.IsCancellationRequested || this == null) return;
            arena = new RaidArena(transform, content, surfaceShader, effectsShader);
            devices = new RaidDevices(session);
            session.Stepped += arena.PlayCues;
            view = new RaidView(transform, ConfirmMenu, Leave, ChangeExpeditionOption);
            arena.Present(session);
            Initialized = true;
            mounted = SceneManager.GetActiveScene() == gameObject.scene && SceneManager.sceneCount == 1;
        }

        internal void AttachToHub(Action back) => returnToHub = back;

        internal void CommitHubEntry() => mounted = true;

        protected override void Update()
        {
            base.Update();
            if (!IsReady || !Initialized || !mounted || closing) return;
            bool focused = UnityEngine.Application.isFocused || UnityEngine.Application.isBatchMode;
            session.SetFocus(focused);
            if (expeditionMode && UpdateExpeditionMenu(focused)) return;
            var original = session.Phase;
            bool claimedFirst = focused && devices.Poll();
            var first = devices.PlayerOne;
            if (focused && RaidDevices.Pause(first))
            {
                if (session.Phase == RaidPhase.Fighting || session.Phase == RaidPhase.Paused)
                    session.TogglePause();
                else if (session.Phase == RaidPhase.Lobby || session.Phase == RaidPhase.WaitingForDevices)
                {
                    Leave();
                    return;
                }
            }
            if (focused && original == session.Phase && original is RaidPhase.Paused or RaidPhase.Result or RaidPhase.WaitingForDevices or RaidPhase.Lobby)
            {
                bool submit = !claimedFirst && (original == RaidPhase.Paused || original == RaidPhase.Result) && RaidDevices.Confirm(first);
                view.Navigate(RaidDevices.MenuMove(first), submit);
            }
            var sword = devices.Read(0);
            var bow = devices.Read(1);
            session.Advance(Time.unscaledDeltaTime, sword, bow, RaidDevices.Neutral(sword) && RaidDevices.Neutral(bow));
            if (original != RaidPhase.Result && session.Phase == RaidPhase.Result && session.State.Outcome == RaidOutcome.Victory)
            {
                saving = expeditionMode ? RunExpeditionActionAsync(FinishExpeditionLegAsync) : SaveAsync();
            }
            arena.Present(session);
            view.Show(session, content, devices, mounted, !saving.IsCompleted, saveIssue);
        }

        private void ConfirmMenu()
        {
            if (!saving.IsCompleted || closing) return;
            if (expeditionMode && HandleExpeditionConfirm()) return;
            if (session.Phase == RaidPhase.Paused) session.TogglePause();
            else if (session.Phase == RaidPhase.Result)
            {
                if (saveIssue != null) saving = SaveAsync();
                else if (session.Retry() && expeditionMode) StartRecording();
            }
        }

        private async Task SaveAsync()
        {
            saveIssue = null;
            try { await session.SaveVictoryAsync(); }
            catch (Exception error)
            {
                saveIssue = "Could not save the best time.";
                Debug.LogWarning($"Rain Pass co-op best time failed to save: {error}", this);
            }
        }

        private void Leave()
        {
            if (closing || !saving.IsCompleted) return;
            if (returnToHub != null) returnToHub();
            else _ = ReturnFromStandaloneAsync();
        }

        private async Task ReturnFromStandaloneAsync()
        {
            try
            {
                await ShutdownAsync();
                SceneManager.LoadScene(Showcase.ShowcaseHub.ScenePath);
            }
            catch (Exception error) { Debug.LogException(error, this); }
        }

        private sealed class Lifetime : GameModule
        {
            private readonly RainPassRaid raid;
            internal Lifetime(RainPassRaid raid) => this.raid = raid;

            public override async Task StopAsync(GameContext context, CancellationToken token)
            {
                raid.closing = true;
                raid.view?.Dispose();
                raid.CancelExpeditionOperations();
                await raid.saving;
                raid.devices?.Dispose();
                if (raid.session != null)
                {
                    if (raid.arena != null) raid.session.Stepped -= raid.arena.PlayCues;
                    raid.session.Dispose();
                }
                raid.arena?.Dispose();
                await raid.DisposeExpeditionAsync();
            }
        }
    }
}
