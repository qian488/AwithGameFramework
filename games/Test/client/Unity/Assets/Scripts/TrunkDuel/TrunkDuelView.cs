using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Core.Hosting;
using AwithGameFrame.Core.Resources;
using AwithGameFrame.Unity.Audio;
using AwithGameFrame.Unity.Hosting;
using Test.Application.HeroCollection;
using Test.Application.TrunkDuel;
using Test.Client.Showcase;
using Test.Domain.TrunkDuel;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;

namespace Test.Client.TrunkDuel
{
    public sealed partial class TrunkDuelView : GameHostBehaviour
    {
        public const string ScenePath = "Assets/Scenes/TrunkDuel.unity";
        private const string ConfigurationKey = "AwithConfiguration/Test/TrunkDuel";
        private const string TrialConfigurationKey = "AwithConfiguration/Test/TrunkDuelTrial";
        private const string HeroCollectionKey = "AwithConfiguration/Test/HeroCollection";
        private const uint Seed = 20261201;
        private const double SecondsPerTick = 1d / DuelSession.TicksPerSecond;
        private const string SfxUiConfirm = "Audio/Generated/ui_confirm";
        private const string SfxUiCancel = "Audio/Generated/ui_cancel";
        private const string SfxShopBuy = "Audio/Generated/shop_buy";
        private const string SfxSynergyUnlock = "Audio/Generated/synergy_unlock";
        private const string SfxVictoryFanfare = "Audio/Generated/victory_fanfare";
        private DuelBoardUi board;
        private EventSystem input;
        private TrunkDuelActivitiesPanel activitiesPanel;
        private TrunkDuelJourneyPanel journeyPanel;
        private TrunkDuelReplayPanel replayPanel;
        private TrunkDuelCollectionPanel collectionPanel;
        private TrunkDuelCompetitivePanel competitivePanel;
        private TrunkDuelCampaignOverlay campaignOverlay;
        private UnityUiSoundPlayer uiSound;
        private readonly Dictionary<string, Sprite> sharedSpriteCache = new Dictionary<string, Sprite>(StringComparer.Ordinal);
        private Action returnToHub;
        private Action<string> rememberDuelProfile;
        private bool leavingStandalone;
        private double elapsed;
        private bool mounted;
        private int battleSpeedMultiplier = 1;
        private int dragSource = -1;
        private int dragTarget = -1;
        private int selectedCell = -1;
        private bool sellConfirmArmed;
        private int sellConfirmCell = -1;
        private int? pointer;
        private string feedback = "";

        internal bool Initialized { get; private set; }
        internal DuelSession Match { get; private set; }
        internal IReadOnlyList<int> PreviewedCells { get; private set; } = Array.Empty<int>();
        internal int BattleSpeedMultiplier => battleSpeedMultiplier;

        protected override void ConfigureHost(GameHost host)
        {
            var store = new ResourceStore(new UnityResourceLoader(), host.Dispatcher);
            host.AddModule(new ResourceModule(store));
            host.AddModule(new Lifetime(this));
        }

        protected override Task OnStartedAsync()
        {
            Initialized = true;
            if (SceneManager.sceneCount == 1 && SceneManager.GetActiveScene() == gameObject.scene)
                CommitHubEntry();
            return Task.CompletedTask;
        }

        internal void AttachToHub(Action back, Action<string> rememberProfile)
        {
            returnToHub = back;
            rememberDuelProfile = rememberProfile;
        }

        internal void CommitHubEntry()
        {
            mounted = true;
            input.enabled = true;
            board.Show(true);
            Render();
            input.SetSelectedGameObject(board.SummonButton.gameObject);
        }

        private async Task InitializeAsync(GameContext context, CancellationToken token)
        {
            await using var scope = new ResourceScope(context.Services.Get<ResourceStore>());
            var configuration = await scope.LoadAsync<TextAsset>(ConfigurationKey, token);
            var trialConfiguration = await scope.LoadAsync<TextAsset>(TrialConfigurationKey, token);
            var collection = await scope.LoadAsync<TextAsset>(HeroCollectionKey, token);
            trialConfigurationBytes = trialConfiguration.Value.bytes;
            var heroCollectionCatalog = HeroCollectionCatalog.Load(collection.Value.text);
            activitiesPanel = new TrunkDuelActivitiesPanel(this);
            journeyPanel = new TrunkDuelJourneyPanel(this);
            replayPanel = new TrunkDuelReplayPanel(this);
            collectionPanel = new TrunkDuelCollectionPanel(this);
            collectionPanel.SetCatalog(heroCollectionCatalog);
            competitivePanel = new TrunkDuelCompetitivePanel(this);
            var rules = await DuelCatalog.LoadAsync(configuration.Value.bytes, heroCollectionCatalog, token);
            token.ThrowIfCancellationRequested();
            Match = new DuelSession(rules, Seed);
            uiSound = new UnityUiSoundPlayer(transform);
            board = new DuelBoardUi(transform, rules, Summon, Ready, Restart, Leave,
                BeginDrag, Drag, EnterCell, EndDrag, SelectHero, SellSelectedHero, ChooseBlessing, ScoutEnemy,
                CycleBattleSpeed, uiSound, sharedSpriteCache, AutoArrangeCampaignFormation,
                AdvanceToNextCampaignStage, HoverEnemy, OpenCampaignRelicDraft, CheckOrApplyFormationMove, CompareCampaignRelics,
                ToggleCampaignSquadComparison, ApplyCampaignSquadOption);
            var inputHost = new GameObject("Trunk Duel Input");
            inputHost.SetActive(false);
            inputHost.transform.SetParent(transform, false);
            input = inputHost.AddComponent<EventSystem>();
            input.enabled = false;
            inputHost.AddComponent<InputSystemUIInputModule>().AssignDefaultActions();
            inputHost.SetActive(true);
            CreateOnlineControls(context.LifetimeToken);
            InstallSupplementalControls();
            InstallTutorialControls();
            campaignOverlay = new TrunkDuelCampaignOverlay(
                board.SupplementalRoot,
                () => !mounted || OnlineActive || ProgressionOpen || tutorial != null || realmRun != null ||
                    trialActive || campaignBattle != null,
                GetCampaignSaveDirectory, StartCampaignBattle, FocusControl, uiSound, sharedSpriteCache);
        }

        protected override void Update()
        {
            base.Update();
            PollMatchmaking();
            PollOnline();
            PollCoop();
            float dt = Time.unscaledDeltaTime;
            board?.Tick(dt);
            campaignOverlay?.Tick(dt);
            TickFormationAdvice();
            TickSquadComparison();
            if (mounted && (Keyboard.current?.escapeKey.wasPressedThisFrame == true ||
                Gamepad.current?.buttonEast.wasPressedThisFrame == true))
            {
                if (campaignOverlay != null && campaignOverlay.IsOpen)
                {
                    uiSound?.PlayOneShot(SfxUiCancel, 0.60f);
                    campaignOverlay.SetOpen(false);
                }
                else if (!ProgressionOpen) Leave();
                else if (realmRun != null) ShowRealmChapters();
                else if (MatchmakingActive) RequestCancelMatchmaking();
                else if (matchmakingCleanup.IsCompleted) CloseProgression();
            }
        }

        private void OnApplicationFocus(bool focused)
        {
            if (focused || !mounted || !pointer.HasValue) return;
            ResetDrag();
            Render();
        }

        private void Advance(double deltaSeconds)
        {
            if (AdvanceTutorial(deltaSeconds)) return;
            if (!mounted || OnlineActive || ProgressionOpen || (campaignOverlay != null && campaignOverlay.IsOpen) || Match.Phase == DuelPhase.Finished) return;
            if (campaignBattle != null && Match.Phase == DuelPhase.Preparing) return;
            double speedScale = Match.Phase == DuelPhase.Fighting ? battleSpeedMultiplier : 1d;
            elapsed += deltaSeconds * speedScale;
            if (elapsed < SecondsPerTick) return;
            DuelPhase previously = Match.Phase;
            int previousRound = Match.Round;
            while (elapsed >= SecondsPerTick && Match.Phase != DuelPhase.Finished)
            {
                elapsed -= SecondsPerTick;
                if (realmRun != null) realmRun.Step();
                else Match.Step();
            }
            bool matchJustFinished = Match.Phase != previously && Match.Phase == DuelPhase.Finished;
            if (Match.Phase != previously)
            {
                ResetDrag();
                ClearSellConfirm();
                feedback = "";
                if (matchJustFinished && campaignBattle == null)
                {
                    uiSound?.PlayOneShot(Match.Winner == 0 ? SfxVictoryFanfare : SfxUiCancel, Match.Winner == 0 ? 0.80f : 0.60f);
                    input.SetSelectedGameObject(board.RestartButton.gameObject);
                }
            }
            if (Match.Round != previousRound)
            {
                selectedCell = -1;
                ClearSellConfirm();
            }
            Render();
            if (matchJustFinished && campaignBattle != null)
            {
                if (Match.Winner == 0)
                {
                    input.SetSelectedGameObject(board.DraftRelicButton.isActiveAndEnabled
                        ? board.DraftRelicButton.gameObject
                        : board.NextStageButton.isActiveAndEnabled
                            ? board.NextStageButton.gameObject
                            : board.LeaveButton.gameObject);
                }
                else
                {
                    input.SetSelectedGameObject(board.RestartButton.gameObject);
                }
            }
        }

        private void CycleBattleSpeed()
        {
            if (!mounted || OnlineActive) return;
            battleSpeedMultiplier = battleSpeedMultiplier >= 3 ? 1 : battleSpeedMultiplier + 1;
            uiSound?.PlayOneShot(SfxUiConfirm, 0.55f);
            Render();
        }

        private void Summon()
        {
            if (!CanPrepare) return;
            int summonedSlot = FindFirstEmptyCell(PlayerCells);
            if (ApplyTutorial(new DuelCommand(DuelCommandKind.Summon)))
            {
                if (feedback.Length == 0 && summonedSlot >= 0) board.TriggerCellSummonFx(summonedSlot);
                uiSound?.PlayOneShot(feedback.Length == 0 ? SfxShopBuy : SfxUiCancel, 0.72f);
                return;
            }
            ResetDrag();
            ClearSellConfirm();
            feedback = "";
            if (OnlineActive)
            {
                uiSound?.PlayOneShot(SfxShopBuy, 0.72f);
                SubmitOnline("summon");
                return;
            }
            if (!(realmRun?.Apply(new DuelCommand(DuelCommandKind.Summon)) ?? Match.TrySummon()))
            {
                feedback = Match.Player.Food < Match.Rules.SummonCost ? "Not enough food." : "There is no room to summon.";
                uiSound?.PlayOneShot(SfxUiCancel, 0.55f);
            }
            else
            {
                if (summonedSlot >= 0) board.TriggerCellSummonFx(summonedSlot);
                uiSound?.PlayOneShot(SfxShopBuy, 0.72f);
            }
            Render();
        }

        private void Ready()
        {
            if (!CanPrepare) return;
            if (ApplyTutorial(new DuelCommand(DuelCommandKind.Ready)))
            {
                uiSound?.PlayOneShot(feedback.Length == 0 ? SfxUiConfirm : SfxUiCancel, 0.70f);
                return;
            }
            if (OnlineActive)
            {
                ResetDrag();
                uiSound?.PlayOneShot(SfxUiConfirm, 0.70f);
                SubmitOnline("ready");
                return;
            }
            if (!(realmRun?.Apply(new DuelCommand(DuelCommandKind.Ready)) ?? Match.Ready())) return;
            uiSound?.PlayOneShot(SfxUiConfirm, 0.70f);
            ResetDrag();
            feedback = "";
            Render();
            if (campaignBattle?.Result != null)
            {
                FocusControl(campaignBattle.Result.Victory
                    ? (board.DraftRelicButton.isActiveAndEnabled
                        ? board.DraftRelicButton.gameObject
                        : board.NextStageButton.isActiveAndEnabled
                            ? board.NextStageButton.gameObject
                            : board.LeaveButton.gameObject)
                    : board.RestartButton.gameObject);
            }
        }

        private void Restart()
        {
            if (!mounted || OnlineActive) return;
            uiSound?.PlayOneShot(SfxUiConfirm, 0.65f);
            if (campaignBattle != null)
            {
                if (campaignBattle.Result == null) StartCampaignBattle(campaignBattle.Stage.StageNumber);
                else EnterCampaignBattle(campaignBattle.Retry(), keepScout: true);
                return;
            }
            if (RestartTutorial()) return;
            if (RestartRealm()) return;
            bool handled = false;
            TryRestartSupplemental(ref handled);
            if (handled) return;
            Match = new DuelSession(Match.Rules, Seed, profile?.CreateFormationRoster(Match.Rules));
            elapsed = 0;
            ResetDrag();
            selectedCell = -1;
            feedback = "";
            input.SetSelectedGameObject(board.SummonButton.gameObject);
            Render();
        }

        private void BeginDrag(int source, PointerEventData data)
        {
            if (tutorial != null && !tutorial.CanApply(DuelCommandKind.Merge)) return;
            if (!CanPrepare || pointer.HasValue || PlayerCells[source] == null) return;
            selectedCell = -1;
            ClearSellConfirm();
            pointer = data.pointerId;
            dragSource = source;
            feedback = "";
            board.SetDragGhost(PlayerCells[source], data.position);
            Render();
        }

        private void Drag(PointerEventData data)
        {
            board.UpdateDragGhost(data.position);
            EnterCell(board.CellAt(data.position), data);
        }

        private void EnterCell(int target, PointerEventData data)
        {
            if (pointer != data.pointerId || !CanPrepare || target == dragTarget) return;
            dragTarget = target;
            PreviewedCells = target >= 0 ? DuelBoard.PreviewMerge(Match.Rules, PlayerCells, dragSource, target) : Array.Empty<int>();
            Render();
        }

        private void EndDrag(PointerEventData data)
        {
            if (pointer != data.pointerId) return;
            int target = board.CellAt(data.position);
            int source = dragSource;
            ResetDrag();
            if (CanPrepare && target >= 0 && target != source)
            {
                if (campaignBattle != null)
                {
                    ApplyCampaignPlacement(source, target);
                }
                else if (!DuelBoard.CanMerge(Match.Rules, PlayerCells, source, target))
                {
                    feedback = "Merge heroes of the same type and star level.";
                    uiSound?.PlayOneShot(SfxUiCancel, 0.55f);
                }
                else
                {
                    IReadOnlyList<int> buffedAllies = DuelBoard.PreviewMerge(Match.Rules, PlayerCells, source, target);
                    int nextStars = (PlayerCells[target]?.Stars ?? 1) + 1;
                    if (OnlineActive)
                    {
                        board.TriggerMergeFx(target, nextStars, buffedAllies);
                        uiSound?.PlayOneShot(SfxSynergyUnlock, 0.78f);
                        SubmitOnline("merge", source, target);
                    }
                    else if (ApplyTutorial(new DuelCommand(DuelCommandKind.Merge, source, target)))
                    {
                        if (feedback.Length == 0) board.TriggerMergeFx(target, nextStars, buffedAllies);
                        uiSound?.PlayOneShot(feedback.Length == 0 ? SfxSynergyUnlock : SfxUiCancel, 0.78f);
                    }
                    else
                    {
                        bool merged = realmRun != null
                            ? realmRun.Apply(new DuelCommand(DuelCommandKind.Merge, source, target))
                            : Match.TryMerge(source, target);
                        if (merged) board.TriggerMergeFx(target, nextStars, buffedAllies);
                        uiSound?.PlayOneShot(merged ? SfxSynergyUnlock : SfxUiCancel, 0.78f);
                    }
                }
            }
            Render();
        }

        private void ResetDrag()
        {
            pointer = null;
            dragSource = dragTarget = -1;
            PreviewedCells = Array.Empty<int>();
            board?.ClearDragGhost();
        }

        private void ClearSellConfirm()
        {
            sellConfirmArmed = false;
            sellConfirmCell = -1;
        }

        private static bool RequiresSellConfirmation(DuelPiece piece) =>
            piece != null && (piece.Stars >= 2 || piece.Level >= 2);

        private static int FindFirstEmptyCell(IReadOnlyList<DuelPiece> cells)
        {
            if (cells == null) return -1;
            for (int i = 0; i < cells.Count; i++)
                if (cells[i] == null) return i;
            return -1;
        }

        private void SelectHero(int cell)
        {
            if (!CanPrepare || ProgressionOpen || pointer.HasValue) return;
            if (campaignBattle != null && selectedCell >= 0 && selectedCell != cell)
            {
                ApplyCampaignPlacement(selectedCell, cell);
                selectedCell = -1;
                ClearSellConfirm();
                Render();
                return;
            }
            if (PlayerCells[cell] == null) return;
            if (tutorial != null && tutorial.CanApply(DuelCommandKind.Merge) && selectedCell >= 0 &&
                DuelBoard.CanMerge(Match.Rules, PlayerCells, selectedCell, cell))
            {
                int source = selectedCell;
                IReadOnlyList<int> buffedAllies = DuelBoard.PreviewMerge(Match.Rules, PlayerCells, source, cell);
                int nextStars = (PlayerCells[cell]?.Stars ?? 1) + 1;
                selectedCell = -1;
                ClearSellConfirm();
                ApplyTutorial(new DuelCommand(DuelCommandKind.Merge, source, cell));
                if (feedback.Length == 0) board.TriggerMergeFx(cell, nextStars, buffedAllies);
                uiSound?.PlayOneShot(feedback.Length == 0 ? SfxSynergyUnlock : SfxUiCancel, 0.78f);
                return;
            }
            selectedCell = selectedCell == cell ? -1 : cell;
            ClearSellConfirm();
            uiSound?.PlayOneShot(selectedCell >= 0 ? SfxUiConfirm : SfxUiCancel, 0.50f);
            feedback = "";
            Render();
        }

        private void SellSelectedHero()
        {
            if (!CanPrepare || ProgressionOpen || selectedCell < 0 || PlayerCells[selectedCell] == null) return;
            int slot = selectedCell;
            DuelPiece piece = PlayerCells[slot];
            if (RequiresSellConfirmation(piece) && (!sellConfirmArmed || sellConfirmCell != slot))
            {
                sellConfirmArmed = true;
                sellConfirmCell = slot;
                feedback = $"Click Sell again to confirm selling {piece.Stars}★ Lv {piece.Level} hero (+{DuelBoard.SellFood(piece)} food).";
                uiSound?.PlayOneShot(SfxUiConfirm, 0.50f);
                Render();
                return;
            }

            ClearSellConfirm();
            if (ApplyTutorial(new DuelCommand(DuelCommandKind.Sell, slot)))
            {
                uiSound?.PlayOneShot(feedback.Length == 0 ? SfxShopBuy : SfxUiCancel, 0.65f);
                return;
            }
            feedback = "";
            if (OnlineActive)
            {
                uiSound?.PlayOneShot(SfxShopBuy, 0.65f);
                SubmitOnline("sell", slot);
                return;
            }

            if (!(realmRun?.Apply(new DuelCommand(DuelCommandKind.Sell, slot)) ?? Match.TrySell(slot)))
            {
                feedback = "That hero is no longer available to sell.";
                uiSound?.PlayOneShot(SfxUiCancel, 0.55f);
            }
            else
            {
                uiSound?.PlayOneShot(SfxShopBuy, 0.65f);
            }
            Render();
        }

        private void ChooseBlessing(int option)
        {
            if (!CanPrepare || ProgressionOpen) return;
            var state = OnlineState;
            var seat = (state?.Match ?? Match.Capture()).Seats[state?.Seat ?? 0];
            if (option < 0 || option >= seat.BlessingOffers.Count) return;

            int id = seat.BlessingOffers[option].Id;
            if (ApplyTutorial(new DuelCommand(DuelCommandKind.ChooseBlessing, id)))
            {
                uiSound?.PlayOneShot(feedback.Length == 0 ? SfxSynergyUnlock : SfxUiCancel, 0.78f);
                return;
            }
            feedback = "";
            if (OnlineActive)
            {
                uiSound?.PlayOneShot(SfxSynergyUnlock, 0.78f);
                SubmitOnline("blessing", id);
                return;
            }

            if (realmRun?.Apply(new DuelCommand(DuelCommandKind.ChooseBlessing, id)) ?? Match.TryChooseBlessing(id))
            {
                uiSound?.PlayOneShot(SfxSynergyUnlock, 0.78f);
                input.SetSelectedGameObject(board.SummonButton.gameObject);
            }
            else
            {
                feedback = "That blessing is no longer available.";
                uiSound?.PlayOneShot(SfxUiCancel, 0.55f);
            }
            Render();
        }

        private void Render()
        {
            var state = OnlineState;
            var match = state?.Match ?? Match.Capture();
            int seatIndex = state?.Seat ?? 0;
            var seat = match.Seats[seatIndex];
            if (selectedCell >= 0 && (match.Phase != DuelPhase.Preparing || seat.Ready || seat.Cells[selectedCell] == null))
            {
                selectedCell = -1;
                ClearSellConfirm();
                if (match.Phase == DuelPhase.Preparing && !seat.Ready && input.currentSelectedGameObject == board.SellButton.gameObject)
                    input.SetSelectedGameObject(board.SummonButton.gameObject);
            }
            if (sellConfirmArmed && sellConfirmCell != selectedCell) ClearSellConfirm();
            board.SetSpeedMultiplier(battleSpeedMultiplier, visible: !OnlineActive);
            board.Render(match, seatIndex, dragSource, dragTarget, selectedCell, PreviewedCells,
                TutorialFeedback() ?? FeedbackText(), CanPrepare && !ProgressionOpen, !OnlineActive,
                showPreparation: !OnlineActive || state != null, allowReposition: campaignBattle != null,
                scoutedEnemySlot: ActiveScoutedEnemySlot, sellConfirmArmed: sellConfirmArmed);
            board.SetCompetitiveResult(
                TrunkDuelCompetitivePanel.FormatMatchResult(state, isQueuedRoom, OnlineConnectionInterrupted),
                TrunkDuelCompetitivePanel.FormatMatchProgress(state, isQueuedRoom));
            RenderOnlineControls();
            RenderTutorialControls();
            campaignOverlay?.SyncButtonVisibility(mounted && !OnlineActive && !ProgressionOpen && tutorial == null && realmRun == null);
            if (campaignBattle != null) RenderCampaignBattle();
            else
            {
                board.HideCampaignPanels();
                if (realmRun != null)
                {
                    board.RenderRealmControls();
                    UpdateRealmResult();
                }
                else if (!OnlineActive) OnOfflineMatchChanged();
            }
        }

        partial void InstallSupplementalControls();
        partial void StopSupplementalControls();
        partial void OnOfflineMatchChanged();
        partial void TryRestartSupplemental(ref bool handled);

        private void Leave()
        {
            if (!mounted) return;
            if (campaignBattle != null)
            {
                ReturnToCampaign();
                return;
            }
            if (realmRun != null)
            {
                ShowRealmChapters();
                return;
            }
            if (returnToHub != null)
            {
                uiSound?.ReleaseSources();
                returnToHub();
                return;
            }
            if (leavingStandalone) return;
            leavingStandalone = true;
            uiSound?.ReleaseSources();
            _ = ReturnFromStandaloneAsync();
        }

        private async Task ReturnFromStandaloneAsync()
        {
            try
            {
                await ShutdownAsync();
                SceneManager.LoadScene(ShowcaseHub.ScenePath);
            }
            catch (Exception error)
            {
                Debug.LogException(error, this);
            }
        }

        private void DisposeOverlayAndAudio()
        {
            campaignOverlay?.Dispose();
            campaignOverlay = null;
            uiSound?.Dispose();
            uiSound = null;
        }

        protected override void OnDestroy()
        {
            DisposeOverlayAndAudio();
            base.OnDestroy();
        }

        private sealed class Lifetime : GameModule
        {
            private readonly TrunkDuelView owner;
            internal Lifetime(TrunkDuelView owner) => this.owner = owner;
            public override IReadOnlyCollection<string> Dependencies { get; } = new[] { "resources" };
            public override Task StartAsync(GameContext context, CancellationToken token) => owner.InitializeAsync(context, token);
            public override void Tick(GameContext context, double deltaSeconds) => owner.Advance(deltaSeconds);
            public override Task PauseAsync(GameContext context, CancellationToken token)
            {
                owner.ResetDrag();
                owner.ClearSellConfirm();
                owner.uiSound?.ReleaseSources();
                return Task.CompletedTask;
            }
            public override async Task StopAsync(GameContext context, CancellationToken token)
            {
                owner.mounted = false;
                owner.Initialized = false;
                owner.ResetDrag();
                owner.ClearSellConfirm();
                owner.uiSound?.ReleaseSources();
                if (owner.input != null) owner.input.enabled = false;
                owner.board?.Show(false);
                await owner.StopTutorialAsync();
                await owner.ReleaseCoopSeatAsync(owner.coopState);
                owner.StopSupplementalControls();
                if (owner.campaignOverlay != null) await owner.campaignOverlay.FlushPersistenceAsync();
                owner.DisposeOverlayAndAudio();
                await owner.StopOnlineAsync();
                owner.Match = null;
            }
        }
    }
}
