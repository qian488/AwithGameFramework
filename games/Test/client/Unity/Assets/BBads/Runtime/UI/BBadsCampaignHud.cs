using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Extensions.GameSave;
using AwithGameFrame.Extensions.Presentation;
using AwithGameFrame.Unity.Audio;
using AwithGameFrame.Unity.Presentation;
using BBads.Backpack;
using BBads.Combat;
using BBads.Data;
using BBads.Timeline;
using Test.Application.BBads;
using Test.Domain.BBads;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace BBads.UI
{
    [DefaultExecutionOrder(100)]
    [DisallowMultipleComponent]
    public sealed class BBadsCampaignHud : MonoBehaviour
    {
        public const string ToggleButtonName = "BBadsCampaignToggleButton";
        public const string OverlayPanelName = "BBadsCampaignOverlayPanel";
        public const string ChapterBannerResourceKey = "Art/Generated/bbads_chapter_banner";

        private const string ShopBuyAudioKey = "Audio/Generated/shop_buy";
        private const string ShopRerollAudioKey = "Audio/Generated/shop_reroll";
        private const string SynergyUnlockAudioKey = "Audio/Generated/synergy_unlock";
        private const string UiConfirmAudioKey = "Audio/Generated/ui_confirm";
        private const string UiCancelAudioKey = "Audio/Generated/ui_cancel";
        private const string VictoryFanfareAudioKey = "Audio/Generated/victory_fanfare";

        private sealed class OfferCardWidgets
        {
            public Image CardBackground;
            public Outline CardOutline;
            public Text TitleText;
            public Text StatsText;
            public Text MetaText;
            public Button BuyButton;
            public Text BuyLabel;
            public Button LockButton;
            public Text LockLabel;
        }

        private sealed class TalentButtonWidgets
        {
            public BBadsTalentKind Kind;
            public Button Button;
            public Text Label;
        }

        private static Sprite cachedChapterBannerSprite;
        private static bool chapterBannerLoadAttempted;

        private readonly List<OfferCardWidgets> offerCards = new List<OfferCardWidgets>(BBadsCampaignRules.ShopSlotCount);
        private readonly List<TalentButtonWidgets> talentButtons = new List<TalentButtonWidgets>(6);
        private readonly Dictionary<int, int> grantedInventoryVersions = new Dictionary<int, int>();
        private readonly StringBuilder uiTextBuilder = new StringBuilder(128);

        private Font uiFont;
        private GameObject canvasRoot;
        private GameObject overlayPanel;
        private RectTransform overlayWindowRect;
        private Image chapterBannerImage;
        private Button toggleButton;
        private Text toggleLabel;
        private RectTransform toggleRect;
        private Text headerSummaryText;
        private Text stageInfoText;
        private GameObject hazardBannerPanel;
        private RectTransform hazardBannerRect;
        private Image hazardBannerBackground;
        private Image hazardBannerAccent;
        private Text chargeHazardText;
        private GameObject synergyStripPanel;
        private RectTransform synergyStripRect;
        private Text synergyStripText;
        private GameObject postStageBanner;
        private RectTransform postStageBannerRect;
        private Image postStageBackground;
        private Text postStageTitleText;
        private Text postStageBodyText;
        private Button postStageActionButton;
        private Text postStageActionLabel;
        private Text campaignProgressText;
        private Text shopRecommendationText;
        private Text synergiesSummaryText;
        private Text statsSummaryText;
        private Button claimWelcomeCrateButton;
        private Button refreshShopButton;
        private Text refreshShopLabel;
        private Button expandBagButton;
        private Text expandBagLabel;
        private Button autoMergeButton;
        private Button autoPlaceReserveButton;
        private Text autoPlaceReserveLabel;
        private Button sellReserveButton;
        private Text sellReserveLabel;
        private Button deployStageButton;
        private Button arrangeStarterButton;
        private Button bossFocusButton;
        private Text bossFocusLabel;
        private CombatActor campaignBoss;
        private bool campaignBossDefeated;
        private bool focusBoss;
        private int displayedBossHealth = -1;
        private int displayedBossSeconds = -1;
        private RectTransform starterGuide;
        private Text starterGuideText;
        private Button startWavesButton;
        private Text startWavesLabel;
        private Button saveButton;
        private Text saveButtonLabel;
        private Button placementModeButton;
        private Text placementModeLabel;
        private GameObject toastBanner;
        private RectTransform toastBannerRect;
        private Image toastBackground;
        private Text toastText;

        private UnityUiSoundPlayer soundPlayer;
        private PlayerBase livePlayerBase;
        private BackpackController liveBackpack;
        private ScenarioRunner liveScenarioRunner;
        private CombatWorld liveCombatWorld;
        private CombatSpawner liveCombatSpawner;
        private bool isCampaignStageActive;
        private bool arrangingStarterPair;
        private bool allowToastWhileCollapsed;
        private bool queueShopItems;
        private bool clearFinishedBattle;
        private BBadsHazardKind displayedStageHazard;
        private int displayedHazardSeconds = -1;
        private float displayedChargeRate = 1f;
        private int displayedChargeRatePerMille = -1;
        private bool displayedHazardCleared;
        private bool displayedHazardBannerVisible;
        private string displayedChargeHazardText = string.Empty;
        private bool displayedSynergyStripVisible;
        private string displayedSynergyStripText = string.Empty;
        private bool displayedToastVisible;
        private string displayedToastText = string.Empty;
        private bool displayedToggleOverlayOpen;
        private bool displayedToggleActiveRun;
        private bool displayedToggleInIntermission;
        private bool displayedToggleWelcomeClaimed;
        private int displayedToggleGold = int.MinValue;
        private int displayedToggleShopRoll = int.MinValue;
        private int displayedTogglePurchasedMask = int.MinValue;
        private int displayedToggleInventoryCount = int.MinValue;
        private int displayedToggleUsedBagSlots = int.MinValue;
        private int displayedToggleBagCapacity = int.MinValue;
        private string displayedToggleLabel = string.Empty;
        private bool combatModifiersDirty = true;
        private bool lastModifiersStageActive;
        private int lastModifiersEffectCount = -1;
        private int lastModifiersInventoryCount = -1;
        private float lastPushedBackpackChargeRate = float.NaN;
        private string lastPushedBackpackHazardName;
        private float? overlayPausedPlaybackSpeed;
        private float pendingAutoOpenDelay = -1f;
        private int lastScreenWidth;
        private int lastScreenHeight;
        private bool initialized;
        private bool isDestroyed;
        private bool loadingProgress;
        private bool leavingBattle;
        private bool quitRequested;
        private bool resumeScenarioAfterLeave;
        private float? leavePlaybackSpeed;
        private string saveDirectory;
        private string progressMessage = string.Empty;
        private readonly CancellationTokenSource loadLifetime = new CancellationTokenSource();
        private Task pendingSave = Task.CompletedTask;
        private bool saveFailed;

        public BBadsCampaignSession Session { get; private set; }
        public UiThemeTokens Theme { get; private set; }
        public bool IsOverlayOpen { get; private set; }
        public int SelectedStageNumber { get; private set; } = 1;
        public PlayerBase BoundPlayerBase => livePlayerBase;
        public BackpackController BoundBackpack => liveBackpack;
        public ScenarioRunner BoundScenarioRunner => liveScenarioRunner;
        public CombatWorld BoundCombatWorld => liveCombatWorld;
        public Image ChapterBannerImage => chapterBannerImage;
        public bool IsCampaignStageActive => isCampaignStageActive;
        public bool IsProgressReady => !loadingProgress;
        private bool CanChangeCampaign => !loadingProgress && !leavingBattle &&
            (string.IsNullOrEmpty(saveDirectory) || Session.CanPersist);
        public int LiveGrantedItemCount { get; private set; }

        public event Action<BBadsStageDefinition> StageDeployed;

        public void Configure(BBadsCampaignSession existingSession = null, bool startOpen = false)
        {
            EnsureInitialized(existingSession);
            SetOverlayOpen(startOpen);
            RefreshView();
        }

        internal void ConfigureLocalProgress(string directory)
        {
            saveDirectory = directory;
            loadingProgress = !string.IsNullOrEmpty(directory);
            if (loadingProgress)
                _ = LoadProgressAsync();
            else
                Configure();
        }

        private async Task LoadProgressAsync()
        {
            loadingProgress = true;
            progressMessage = "Loading campaign checkpoint…";
            if (initialized) RefreshView();
            try
            {
                BBadsCampaignSession loaded = await BBadsCampaignSession.LoadAsync(saveDirectory, loadLifetime.Token);
                if (isDestroyed)
                    return;

                EnsureInitialized(loaded);
                if (!loaded.HasActiveRun)
                    loaded.StartRun(loaded.HighestUnlockedStage, loaded.RunSeed);
                SelectedStageNumber = loaded.CurrentStageNumber;
                progressMessage = loaded.HasActiveRun ? $"Checkpoint · Stage {loaded.CurrentStageNumber}" : string.Empty;
            }
            catch (OperationCanceledException) when (isDestroyed) { }
            catch (Exception error)
            {
                if (!isDestroyed)
                {
                    progressMessage = "Checkpoint unavailable · Retry load";
                    Debug.LogWarning($"BBads could not load its campaign checkpoint. {error.Message}", this);
                }
            }
            finally
            {
                loadingProgress = false;
                if (!isDestroyed) RefreshView();
            }
        }

        public void BindLiveBattle(
            PlayerBase playerBase,
            BackpackController backpack,
            ScenarioRunner scenarioRunner,
            CombatWorld combatWorld,
            CombatSpawner combatSpawner = null)
        {
            UnbindLiveBattleEvents();

            liveCombatWorld = combatWorld;
            livePlayerBase = playerBase != null ? playerBase : (combatWorld != null ? combatWorld.PlayerBase : null);
            liveBackpack = backpack;
            liveScenarioRunner = scenarioRunner;
            liveCombatSpawner = combatSpawner;
            grantedInventoryVersions.Clear();
            LiveGrantedItemCount = 0;
            isCampaignStageActive = false;
            clearFinishedBattle = false;
            combatModifiersDirty = true;
            lastPushedBackpackChargeRate = float.NaN;
            lastPushedBackpackHazardName = null;

            if (liveScenarioRunner != null)
            {
                liveScenarioRunner.Completed += OnLiveScenarioCompleted;
            }
            if (livePlayerBase != null)
            {
                livePlayerBase.Destroyed += OnLivePlayerBaseDestroyed;
            }
            if (liveBackpack != null)
                liveBackpack.PlacementCompleted += OnStarterPlacementCompleted;
            if (liveCombatSpawner != null)
                liveCombatSpawner.ActorSpawned += OnLiveActorSpawned;

            if (initialized)
            {
                RefreshView();
            }
        }

        public void SetOverlayOpen(bool open)
        {
            if (open && arrangingStarterPair)
                return;

            EnsureInitialized(Session);
            IsOverlayOpen = open;
            if (open)
            {
                pendingAutoOpenDelay = -1f;
                HidePostStageBanner();
                PauseClockForOverlay();
            }
            else
            {
                ResumeClockFromOverlay();
            }

            if (overlayPanel != null)
            {
                overlayPanel.SetActive(open);
            }
            UpdateToggleButtonBadge();
            UpdateBossFocus();
            if (open)
            {
                RefreshView();
            }
            else
            {
                allowToastWhileCollapsed = false;
                if (toastBanner != null && (displayedToastVisible || toastBanner.activeSelf))
                {
                    displayedToastVisible = false;
                    toastBanner.SetActive(false);
                }
                UpdateLiveSynergyStrip();
            }
        }

        private void PauseClockForOverlay()
        {
            if (leavingBattle || liveBackpack == null || liveBackpack.Clock == null)
                return;
            if (!overlayPausedPlaybackSpeed.HasValue && !liveBackpack.Clock.IsPaused)
            {
                overlayPausedPlaybackSpeed = liveBackpack.Clock.PlaybackSpeed;
                liveBackpack.Clock.SetPlaybackSpeed(0f);
            }
        }

        private void ResumeClockFromOverlay()
        {
            if (leavingBattle || !overlayPausedPlaybackSpeed.HasValue)
                return;
            float savedSpeed = overlayPausedPlaybackSpeed.Value;
            overlayPausedPlaybackSpeed = null;
            if (liveBackpack == null || liveBackpack.Clock == null)
                return;
            bool battleAlreadyLost = livePlayerBase != null && !livePlayerBase.IsAlive && !isCampaignStageActive;
            if (!battleAlreadyLost)
            {
                liveBackpack.Clock.SetPlaybackSpeed(savedSpeed);
            }
        }

        public void ToggleOverlay()
        {
            SetOverlayOpen(!IsOverlayOpen);
        }

        public void SelectStage(int stageNumber)
        {
            if (!CanChangeCampaign)
                return;
            EnsureInitialized(Session);
            int clamped = Math.Clamp(stageNumber, 1, Math.Max(1, Session.HighestUnlockedStage));
            SelectedStageNumber = clamped;
            RefreshView();
        }

        public Task SaveProgressAsync()
        {
            if (Session != null && Session.CanPersist)
                pendingSave = ReportSaveAsync(Session.SaveAfterAsync(pendingSave), Session.CurrentStageNumber);
            return pendingSave;
        }

        internal async Task PrepareToLeaveAsync()
        {
            leavingBattle = true;
            pendingAutoOpenDelay = -1f;
            HidePostStageBanner();
            soundPlayer?.ReleaseSources();
            if (overlayPausedPlaybackSpeed.HasValue)
            {
                leavePlaybackSpeed = overlayPausedPlaybackSpeed.Value;
                overlayPausedPlaybackSpeed = null;
            }
            else if (liveBackpack != null && liveBackpack.Clock != null && !liveBackpack.Clock.IsPaused)
            {
                leavePlaybackSpeed = liveBackpack.Clock.PlaybackSpeed;
                liveBackpack.Clock.SetPlaybackSpeed(0f);
            }
            if (liveScenarioRunner != null && liveScenarioRunner.IsPlaying)
            {
                resumeScenarioAfterLeave = true;
                liveScenarioRunner.Pause();
            }
            if (initialized) RefreshView();
            await pendingSave;
        }

        internal void ResumeAfterLeaveAttempt()
        {
            if (resumeScenarioAfterLeave)
                liveScenarioRunner?.Play();
            if (leavePlaybackSpeed.HasValue && liveBackpack != null && liveBackpack.Clock != null)
                liveBackpack.Clock.SetPlaybackSpeed(leavePlaybackSpeed.Value);
            leavePlaybackSpeed = null;
            resumeScenarioAfterLeave = false;
            leavingBattle = false;
            if (initialized) RefreshView();
        }

        private async Task ReportSaveAsync(Task<SaveMetadata> save, int stage)
        {
            try
            {
                await save;
                saveFailed = false;
                progressMessage = $"Saved · Stage {stage}";
            }
            catch (Exception error)
            {
                saveFailed = true;
                progressMessage = "Save failed · Retry save";
                if (!isDestroyed)
                    Debug.LogWarning($"BBads could not save its campaign checkpoint. {error.Message}", this);
            }
            if (!isDestroyed) UpdateProgressLabel();
        }

        public void RefreshView()
        {
            if (!initialized || Session == null)
            {
                return;
            }

            combatModifiersDirty = true;
            SelectedStageNumber = Math.Clamp(SelectedStageNumber, 1, Math.Max(1, Session.HighestUnlockedStage));
            UpdateToggleButtonBadge();
            UpdateLiveSynergyStrip();
            UpdateToastBanner(Session.Notifications.Active);

            if (!IsOverlayOpen)
            {
                return;
            }

            UpdateHeader();
            UpdateStageSection();
            UpdateShopSection();
            UpdateSynergiesAndStats();
            UpdateTalentSection();
        }

        private void Awake()
        {
            EnsureInitialized(Session);
        }

        private void OnEnable() => UnityEngine.Application.wantsToQuit += WaitForCampaignSaveOnQuit;

        private void OnDisable()
        {
            UnityEngine.Application.wantsToQuit -= WaitForCampaignSaveOnQuit;
            soundPlayer?.ReleaseSources();
        }

        private bool WaitForCampaignSaveOnQuit()
        {
            if (pendingSave.IsCompleted)
                return true;
            if (!quitRequested)
            {
                quitRequested = true;
                _ = QuitAfterSaveAsync();
            }
            return false;
        }

        private async Task QuitAfterSaveAsync()
        {
            if (leavingBattle)
                await pendingSave;
            else
                await PrepareToLeaveAsync();
            UnityEngine.Application.Quit();
        }

        private void Update()
        {
            if (clearFinishedBattle)
            {
                clearFinishedBattle = false;
                liveCombatSpawner?.ResetBattle();
            }

            if (initialized && (Screen.width != lastScreenWidth || Screen.height != lastScreenHeight))
            {
                ApplyResponsiveLayout();
            }

            if (Session == null)
            {
                return;
            }

            float notificationDelta = Time.unscaledDeltaTime;
            if (pendingAutoOpenDelay > 0f)
            {
                pendingAutoOpenDelay -= notificationDelta;
                if (pendingAutoOpenDelay <= 0f)
                {
                    pendingAutoOpenDelay = -1f;
                    if (!IsOverlayOpen && !isCampaignStageActive && !leavingBattle && !isDestroyed)
                    {
                        SetOverlayOpen(true);
                    }
                }
            }

            float effectDelta = isCampaignStageActive && liveBackpack != null && liveBackpack.Clock != null
                ? liveBackpack.Clock.Delta
                : notificationDelta;
            Session.Tick(effectDelta, notificationDelta);
            UpdateChargeHazard();
            UpdateToggleButtonBadge();
            UpdateBossFocus();
        }

        private void OnDestroy()
        {
            isDestroyed = true;
            loadLifetime.Cancel();
            loadLifetime.Dispose();
            UnbindLiveBattleEvents();
            if (Session != null)
            {
                Session.Notifications.Changed -= OnNotificationChanged;
            }

            if (soundPlayer != null)
            {
                soundPlayer.Dispose();
                soundPlayer = null;
            }
        }

        private void EnsureInitialized(BBadsCampaignSession existingSession)
        {
            if (existingSession != null && !ReferenceEquals(Session, existingSession))
            {
                if (Session != null)
                {
                    Session.Notifications.Changed -= OnNotificationChanged;
                }

                Session = existingSession;
                Session.Notifications.Changed += OnNotificationChanged;
            }
            else if (Session == null)
            {
                Session = BBadsCampaignSession.CreateInMemory();
                Session.Notifications.Changed += OnNotificationChanged;
            }

            if (!Session.HasActiveRun && !initialized)
            {
                Session.StartRun(Session.HighestUnlockedStage, Session.RunSeed);
            }

            if (initialized)
            {
                return;
            }

            Theme = UiThemeTokens.CreateDefault();
            uiFont = ResolveUiFont();
            SelectedStageNumber = Session.CurrentStageNumber;
            BuildHierarchy();
            initialized = true;
            RefreshView();
        }

        private void OnNotificationChanged(NotificationMessage message)
        {
            UpdateToastBanner(message);
        }

        private void BuildHierarchy()
        {
            canvasRoot = new GameObject(
                "BBadsCampaignCanvas",
                typeof(RectTransform),
                typeof(Canvas),
                typeof(CanvasScaler),
                typeof(GraphicRaycaster));
            canvasRoot.transform.SetParent(transform, false);

            Canvas canvas = canvasRoot.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;

            CanvasScaler scaler = canvasRoot.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.matchWidthOrHeight = 0.5f;

            GameObject safeRoot = new GameObject("SafeAreaRoot", typeof(RectTransform), typeof(UnitySafeAreaFitter));
            RectTransform safeRect = (RectTransform)safeRoot.transform;
            safeRect.SetParent(canvasRoot.transform, false);
            StretchFull(safeRect);

            // Corner Toggle Button (top-left, unobtrusive during automated Battle tests)
            toggleButton = CreateButton(safeRect, ToggleButtonName, "Shop", OnToggleClicked, out toggleLabel);
            toggleLabel.fontSize = Math.Max(12, Theme.CaptionFontSize - 2);
            toggleLabel.resizeTextForBestFit = true;
            toggleLabel.resizeTextMinSize = 10;
            toggleLabel.resizeTextMaxSize = Math.Max(12, Theme.CaptionFontSize - 1);
            toggleRect = (RectTransform)toggleButton.transform;
            toggleRect.anchorMin = new Vector2(0f, 1f);
            toggleRect.anchorMax = new Vector2(0f, 1f);
            toggleRect.pivot = new Vector2(0f, 1f);
            toggleRect.sizeDelta = new Vector2(198f, 34f);
            toggleRect.anchoredPosition = new Vector2(12f, -10f);

            // Compact Live HUD Synergy Strip (non-overlapping top-left strip)
            BuildLiveSynergyStrip(safeRect);

            // Framed Stage Hazard Banner (top-right, showing all 5 hazards + countdown)
            BuildHazardBanner(safeRect);
            BuildBossFocusButton(safeRect);

            // Toast Notification Banner (below BattleHUD, hidden when idle)
            BuildToastBanner(safeRect);

            // Post-Stage Result / Intermission Banner
            BuildPostStageBanner(safeRect);
            BuildStarterGuide(safeRect);

            // Collapsible Main Overlay Panel (collapsed by default)
            BuildOverlayPanel(safeRect);
            overlayPanel.SetActive(false);
            IsOverlayOpen = false;
            ApplyResponsiveLayout();
        }

        private void BuildLiveSynergyStrip(RectTransform parent)
        {
            synergyStripPanel = new GameObject("LiveSynergyStrip", typeof(RectTransform), typeof(Image));
            synergyStripRect = (RectTransform)synergyStripPanel.transform;
            synergyStripRect.SetParent(parent, false);
            synergyStripRect.anchorMin = new Vector2(0f, 1f);
            synergyStripRect.anchorMax = new Vector2(0f, 1f);
            synergyStripRect.pivot = new Vector2(0f, 1f);
            synergyStripRect.sizeDelta = new Vector2(340f, 32f);
            synergyStripRect.anchoredPosition = new Vector2(184f, -10f);

            Image bg = synergyStripPanel.GetComponent<Image>();
            bg.color = new Color(0.08f, 0.11f, 0.17f, 0.84f);
            bg.raycastTarget = false;

            synergyStripText = CreateText(synergyStripRect, "LiveSynergyText", string.Empty,
                Math.Max(11, Theme.CaptionFontSize - 2), TextAnchor.MiddleLeft, Theme.TextPrimary.ToColor());
            StretchFull(synergyStripText.rectTransform, 10f, 3f);
            synergyStripText.supportRichText = true;
            synergyStripText.raycastTarget = false;
            synergyStripPanel.SetActive(false);
        }

        private void BuildHazardBanner(RectTransform parent)
        {
            hazardBannerPanel = new GameObject("StageHazardBanner", typeof(RectTransform), typeof(Image));
            hazardBannerRect = (RectTransform)hazardBannerPanel.transform;
            hazardBannerRect.SetParent(parent, false);
            hazardBannerRect.anchorMin = new Vector2(1f, 1f);
            hazardBannerRect.anchorMax = new Vector2(1f, 1f);
            hazardBannerRect.pivot = new Vector2(1f, 1f);
            hazardBannerRect.sizeDelta = new Vector2(316f, 34f);
            hazardBannerRect.anchoredPosition = new Vector2(-12f, -10f);

            hazardBannerBackground = hazardBannerPanel.GetComponent<Image>();
            hazardBannerBackground.color = new Color(0.10f, 0.14f, 0.22f, 0.88f);
            hazardBannerBackground.raycastTarget = false;

            GameObject accentObj = new GameObject("HazardAccent", typeof(RectTransform), typeof(Image));
            RectTransform accentRect = (RectTransform)accentObj.transform;
            accentRect.SetParent(hazardBannerRect, false);
            accentRect.anchorMin = new Vector2(0f, 0f);
            accentRect.anchorMax = new Vector2(0f, 1f);
            accentRect.pivot = new Vector2(0f, 0.5f);
            accentRect.sizeDelta = new Vector2(5f, 0f);
            accentRect.anchoredPosition = Vector2.zero;
            hazardBannerAccent = accentObj.GetComponent<Image>();
            hazardBannerAccent.color = Theme.Accent.ToColor();
            hazardBannerAccent.raycastTarget = false;

            chargeHazardText = CreateText(hazardBannerRect, "ChargeHazardText", string.Empty,
                Math.Max(12, Theme.CaptionFontSize - 1), TextAnchor.MiddleLeft, Theme.Accent.ToColor());
            chargeHazardText.rectTransform.anchorMin = Vector2.zero;
            chargeHazardText.rectTransform.anchorMax = Vector2.one;
            chargeHazardText.rectTransform.offsetMin = new Vector2(12f, 3f);
            chargeHazardText.rectTransform.offsetMax = new Vector2(-10f, -3f);
            chargeHazardText.raycastTarget = false;
            hazardBannerPanel.SetActive(false);
        }

        private void BuildToastBanner(RectTransform parent)
        {
            toastBanner = new GameObject("ToastBanner", typeof(RectTransform), typeof(Image));
            toastBannerRect = (RectTransform)toastBanner.transform;
            toastBannerRect.SetParent(parent, false);
            toastBannerRect.anchorMin = new Vector2(0.5f, 1f);
            toastBannerRect.anchorMax = new Vector2(0.5f, 1f);
            toastBannerRect.pivot = new Vector2(0.5f, 1f);
            toastBannerRect.sizeDelta = new Vector2(440f, 38f);
            toastBannerRect.anchoredPosition = new Vector2(0f, -122f);

            toastBackground = toastBanner.GetComponent<Image>();
            toastBackground.color = Theme.PanelElevated.ToColor();
            toastBackground.raycastTarget = false;

            toastText = CreateText(toastBannerRect, "ToastText", string.Empty, Theme.CaptionFontSize, TextAnchor.MiddleCenter, Theme.TextPrimary.ToColor());
            StretchFull(toastText.rectTransform, 10f, 4f);
            toastText.raycastTarget = false;
            toastBanner.SetActive(false);
        }

        private void BuildPostStageBanner(RectTransform parent)
        {
            postStageBanner = new GameObject("PostStageBanner", typeof(RectTransform), typeof(Image));
            postStageBannerRect = (RectTransform)postStageBanner.transform;
            postStageBannerRect.SetParent(parent, false);
            postStageBannerRect.anchorMin = new Vector2(0.5f, 1f);
            postStageBannerRect.anchorMax = new Vector2(0.5f, 1f);
            postStageBannerRect.pivot = new Vector2(0.5f, 1f);
            postStageBannerRect.sizeDelta = new Vector2(500f, 124f);
            postStageBannerRect.anchoredPosition = new Vector2(0f, -168f);

            postStageBackground = postStageBanner.GetComponent<Image>();
            postStageBackground.color = new Color(0.08f, 0.12f, 0.20f, 0.94f);
            postStageBackground.raycastTarget = false;

            VerticalLayoutGroup layout = postStageBanner.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(14, 14, 8, 8);
            layout.spacing = 4f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            postStageTitleText = CreateText(postStageBannerRect, "PostStageTitle", string.Empty,
                Theme.BodyFontSize, TextAnchor.MiddleCenter, Theme.Accent.ToColor());
            postStageTitleText.raycastTarget = false;
            AddLayoutElement(postStageTitleText.gameObject, preferredHeight: 24f);

            postStageBodyText = CreateText(postStageBannerRect, "PostStageBody", string.Empty,
                Math.Max(11, Theme.CaptionFontSize - 2), TextAnchor.MiddleCenter, Theme.TextPrimary.ToColor());
            postStageBodyText.supportRichText = true;
            postStageBodyText.raycastTarget = false;
            AddLayoutElement(postStageBodyText.gameObject, preferredHeight: 42f);

            postStageActionButton = CreateButton(postStageBannerRect, "PostStageActionBtn", "Open Shop / Next",
                OnPostStageActionClicked, out postStageActionLabel);
            AddLayoutElement(postStageActionButton.gameObject, preferredHeight: 28f);

            postStageBanner.SetActive(false);
        }

        private void BuildStarterGuide(RectTransform parent)
        {
            starterGuide = CreatePanelSection(parent, "StarterGuide", 56f);
            starterGuide.anchorMin = new Vector2(0.5f, 1f);
            starterGuide.anchorMax = new Vector2(0.5f, 1f);
            starterGuide.pivot = new Vector2(0.5f, 1f);
            var layout = starterGuide.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(12, 12, 6, 6);
            layout.spacing = 10f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandHeight = true;
            layout.childForceExpandWidth = false;

            starterGuideText = CreateText(starterGuide, "StarterGuideText", string.Empty, Theme.CaptionFontSize,
                TextAnchor.MiddleLeft, Theme.TextPrimary.ToColor());
            starterGuideText.raycastTarget = false;
            AddLayoutElement(starterGuideText.gameObject, flexibleWidth: 1f);
            startWavesButton = CreateButton(starterGuide, "StartStarterWavesBtn", "Skip Layout",
                OnStartStarterWavesClicked, out startWavesLabel);
            AddLayoutElement(startWavesButton.gameObject, preferredWidth: 120f);
            starterGuide.gameObject.SetActive(false);
        }

        private void BuildBossFocusButton(RectTransform parent)
        {
            bossFocusButton = CreateButton(parent, "BossFocusBtn", "Focus Boss", OnBossFocusClicked, out bossFocusLabel);
            var rect = (RectTransform)bossFocusButton.transform;
            rect.anchorMin = new Vector2(0.5f, 1f);
            rect.anchorMax = rect.anchorMin;
            rect.pivot = new Vector2(0.5f, 1f);
            rect.sizeDelta = new Vector2(230f, 34f);
            bossFocusButton.gameObject.SetActive(false);
        }

        private void ApplyResponsiveLayout()
        {
            lastScreenWidth = Screen.width;
            lastScreenHeight = Screen.height;
            bool portrait = Screen.height > Screen.width;

            if (toggleRect != null)
            {
                toggleRect.sizeDelta = new Vector2(198f, 34f);
                toggleRect.anchoredPosition = new Vector2(12f, -10f);
            }

            if (hazardBannerRect != null)
            {
                hazardBannerRect.sizeDelta = new Vector2(portrait ? 284f : 320f, 34f);
                hazardBannerRect.anchoredPosition = new Vector2(-12f, -10f);
            }

            if (synergyStripRect != null)
            {
                if (portrait)
                {
                    synergyStripRect.sizeDelta = new Vector2(380f, 28f);
                    synergyStripRect.anchoredPosition = new Vector2(12f, -50f);
                }
                else
                {
                    synergyStripRect.sizeDelta = new Vector2(320f, 34f);
                    synergyStripRect.anchoredPosition = new Vector2(218f, -10f);
                }
            }

            if (toastBannerRect != null)
            {
                toastBannerRect.sizeDelta = new Vector2(portrait ? 410f : 440f, 38f);
                toastBannerRect.anchoredPosition = new Vector2(0f, portrait ? -214f : -122f);
            }

            if (postStageBannerRect != null)
            {
                postStageBannerRect.sizeDelta = new Vector2(portrait ? 420f : 500f, 124f);
                postStageBannerRect.anchoredPosition = new Vector2(0f, portrait ? -262f : -168f);
            }

            if (starterGuide != null)
            {
                starterGuide.sizeDelta = new Vector2(portrait ? 420f : 526f, 56f);
                starterGuide.anchoredPosition = new Vector2(0f, portrait ? -84f : -52f);
            }

            if (bossFocusButton != null)
                ((RectTransform)bossFocusButton.transform).anchoredPosition = new Vector2(0f, portrait ? -84f : -52f);

            if (overlayWindowRect != null)
            {
                overlayWindowRect.anchorMin = portrait ? new Vector2(0.025f, 0.035f) : new Vector2(0.045f, 0.04f);
                overlayWindowRect.anchorMax = portrait ? new Vector2(0.975f, 0.965f) : new Vector2(0.955f, 0.96f);
            }
        }

        private void ShowPostStageBanner(bool victory, string title, string body, string buttonCaption)
        {
            if (postStageBanner == null)
                return;
            postStageTitleText.text = title;
            postStageTitleText.color = victory ? new Color(1f, 0.88f, 0.35f, 1f) : Theme.Danger.ToColor();
            postStageBodyText.text = body;
            postStageActionLabel.text = buttonCaption;
            postStageBackground.color = victory
                ? new Color(0.09f, 0.17f, 0.16f, 0.94f)
                : new Color(0.22f, 0.09f, 0.10f, 0.94f);
            postStageBanner.SetActive(true);
        }

        private void HidePostStageBanner()
        {
            if (postStageBanner != null)
                postStageBanner.SetActive(false);
        }

        private void OnPostStageActionClicked()
        {
            pendingAutoOpenDelay = -1f;
            HidePostStageBanner();
            SetOverlayOpen(true);
            PlaySound(UiConfirmAudioKey);
        }

        private void BuildOverlayPanel(RectTransform parent)
        {
            overlayPanel = new GameObject(OverlayPanelName, typeof(RectTransform), typeof(Image));
            RectTransform scrimRect = (RectTransform)overlayPanel.transform;
            scrimRect.SetParent(parent, false);
            StretchFull(scrimRect);
            overlayPanel.GetComponent<Image>().color = Theme.ScrimOverlay.ToColor();

            GameObject window = new GameObject("Window", typeof(RectTransform), typeof(Image));
            overlayWindowRect = (RectTransform)window.transform;
            overlayWindowRect.SetParent(scrimRect, false);
            overlayWindowRect.anchorMin = new Vector2(0.045f, 0.04f);
            overlayWindowRect.anchorMax = new Vector2(0.955f, 0.96f);
            overlayWindowRect.offsetMin = Vector2.zero;
            overlayWindowRect.offsetMax = Vector2.zero;
            window.GetComponent<Image>().color = Theme.PanelElevated.ToColor();

            VerticalLayoutGroup rootLayout = window.AddComponent<VerticalLayoutGroup>();
            int pad = Mathf.RoundToInt(Theme.PanelPadding * 0.70f);
            rootLayout.padding = new RectOffset(pad, pad, pad, pad);
            rootLayout.spacing = Theme.ControlSpacing * 0.65f;
            rootLayout.childControlWidth = true;
            rootLayout.childControlHeight = true;
            rootLayout.childForceExpandWidth = true;
            rootLayout.childForceExpandHeight = false;

            BuildHeaderRow(overlayWindowRect);
            BuildStageRow(overlayWindowRect);
            BuildShopSection(overlayWindowRect);
            BuildStatsAndSynergiesRow(overlayWindowRect);
            BuildTalentRow(overlayWindowRect);
        }

        private static Sprite ResolveChapterBannerSprite()
        {
            if (cachedChapterBannerSprite != null)
            {
                return cachedChapterBannerSprite;
            }

            if (!chapterBannerLoadAttempted)
            {
                cachedChapterBannerSprite = Resources.Load<Sprite>(ChapterBannerResourceKey);
                chapterBannerLoadAttempted = true;
            }

            return cachedChapterBannerSprite;
        }

        private void BuildHeaderRow(RectTransform parent)
        {
            RectTransform headerBox = CreatePanelSection(parent, "HeaderBannerPanel", 54f);

            Sprite bannerSprite = ResolveChapterBannerSprite();
            if (bannerSprite != null)
            {
                GameObject bannerObj = new GameObject("ChapterBannerArt", typeof(RectTransform), typeof(Image));
                RectTransform bannerRect = (RectTransform)bannerObj.transform;
                bannerRect.SetParent(headerBox, false);
                StretchFull(bannerRect);

                chapterBannerImage = bannerObj.GetComponent<Image>();
                chapterBannerImage.sprite = bannerSprite;
                chapterBannerImage.preserveAspect = false;
                chapterBannerImage.color = new Color(1f, 1f, 1f, 0.34f);
                chapterBannerImage.raycastTarget = false;
            }

            GameObject rowObj = new GameObject("HeaderRow", typeof(RectTransform));
            RectTransform row = (RectTransform)rowObj.transform;
            row.SetParent(headerBox, false);
            StretchFull(row, 10f, 6f);

            HorizontalLayoutGroup layout = rowObj.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 8f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = true;

            headerSummaryText = CreateText(row, "HeaderSummary", string.Empty, Theme.BodyFontSize, TextAnchor.MiddleLeft, Theme.Accent.ToColor());
            headerSummaryText.resizeTextForBestFit = true;
            headerSummaryText.resizeTextMinSize = 11;
            headerSummaryText.resizeTextMaxSize = Math.Max(13, Theme.BodyFontSize - 1);
            AddLayoutElement(headerSummaryText.gameObject, flexibleWidth: 1f, preferredHeight: 44f);

            campaignProgressText = CreateText(row, "CampaignProgressText", string.Empty, Theme.CaptionFontSize,
                TextAnchor.MiddleCenter, Theme.TextPrimary.ToColor());
            AddLayoutElement(campaignProgressText.gameObject, preferredWidth: 150f, preferredHeight: 44f);

            placementModeButton = CreateButton(row, "PlacementModeButton", string.Empty, OnPlacementModeClicked,
                out placementModeLabel);
            AddLayoutElement(placementModeButton.gameObject, preferredWidth: 174f, preferredHeight: 36f);

            saveButton = CreateButton(row, "SaveButton", "Save", OnSaveClicked, out saveButtonLabel);
            AddLayoutElement(saveButton.gameObject, preferredWidth: 92f, preferredHeight: 36f);

            Button closeButton = CreateButton(row, "CloseButton", "Close", OnCloseClicked, out _);
            AddLayoutElement(closeButton.gameObject, preferredWidth: 92f, preferredHeight: 36f);
        }

        private void BuildStageRow(RectTransform parent)
        {
            RectTransform box = CreatePanelSection(parent, "StageSection", 118f);
            VerticalLayoutGroup layout = box.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(10, 10, 8, 8);
            layout.spacing = 6f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            RectTransform navRow = CreateHorizontalRow(box, "StageNavRow", 36f, 6f);
            AddSmallButton(navRow, "Ch1Btn", "Ch.1 (1-5)", 96f, () => OnSelectStageClicked(1));
            AddSmallButton(navRow, "Ch2Btn", "Ch.2 (6-10)", 102f, () => OnSelectStageClicked(6));
            AddSmallButton(navRow, "Ch3Btn", "Ch.3 (11-15)", 112f, () => OnSelectStageClicked(11));
            AddSmallButton(navRow, "EndlessBtn", "Endless (16+)", 118f, () => OnSelectStageClicked(BBadsCampaignRules.EndlessStartStage));
            AddSmallButton(navRow, "PrevStageBtn", "< Prev", 74f, () => OnSelectStageClicked(SelectedStageNumber - 1));
            AddSmallButton(navRow, "NextStageBtn", "Next >", 74f, () => OnSelectStageClicked(SelectedStageNumber + 1));

            deployStageButton = CreateButton(navRow, "DeployStageBtn", "Deploy Stage", OnDeployStageClicked, out _);
            AddLayoutElement(deployStageButton.gameObject, preferredWidth: 132f, preferredHeight: 34f);

            arrangeStarterButton = CreateButton(navRow, "ArrangeStarterPairBtn", "Arrange Pair",
                OnArrangeStarterPairClicked, out _);
            AddLayoutElement(arrangeStarterButton.gameObject, preferredWidth: 152f, preferredHeight: 34f);

            stageInfoText = CreateText(box, "StageInfoText", string.Empty,
                Math.Max(12, Theme.CaptionFontSize - 3), TextAnchor.MiddleLeft, Theme.TextPrimary.ToColor());
            stageInfoText.supportRichText = true;
            stageInfoText.lineSpacing = 0.95f;
            AddLayoutElement(stageInfoText.gameObject, preferredHeight: 58f);
        }

        private void BuildShopSection(RectTransform parent)
        {
            RectTransform box = CreatePanelSection(parent, "ShopSection", 208f);
            VerticalLayoutGroup layout = box.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(10, 10, 6, 6);
            layout.spacing = 4f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            RectTransform cardsRow = CreateHorizontalRow(box, "OfferCardsRow", 134f, 8f);
            offerCards.Clear();
            for (int i = 0; i < BBadsCampaignRules.ShopSlotCount; i++)
            {
                int slotIndex = i;
                RectTransform card = CreatePanelSection(cardsRow, "OfferCard_" + i, 132f);
                AddLayoutElement(card.gameObject, flexibleWidth: 1f, preferredHeight: 132f);

                Outline outline = card.gameObject.AddComponent<Outline>();
                outline.effectColor = new Color(1f, 0.84f, 0.25f, 0.92f);
                outline.effectDistance = new Vector2(2f, -2f);
                outline.enabled = false;

                VerticalLayoutGroup cardLayout = card.gameObject.AddComponent<VerticalLayoutGroup>();
                cardLayout.padding = new RectOffset(8, 8, 5, 5);
                cardLayout.spacing = 2f;
                cardLayout.childControlWidth = true;
                cardLayout.childControlHeight = true;
                cardLayout.childForceExpandWidth = true;
                cardLayout.childForceExpandHeight = false;

                Text title = CreateText(card, "Title", string.Empty, Math.Max(12, Theme.CaptionFontSize - 2), TextAnchor.MiddleLeft, Theme.TextPrimary.ToColor());
                title.supportRichText = true;
                AddLayoutElement(title.gameObject, preferredHeight: 21f);

                Text stats = CreateText(card, "Stats", string.Empty, Math.Max(11, Theme.CaptionFontSize - 3), TextAnchor.MiddleLeft, Theme.Accent.ToColor());
                stats.supportRichText = true;
                AddLayoutElement(stats.gameObject, preferredHeight: 18f);

                Text meta = CreateText(card, "Meta", string.Empty, Math.Max(11, Theme.CaptionFontSize - 3), TextAnchor.UpperLeft, Theme.TextMuted.ToColor());
                meta.supportRichText = true;
                AddLayoutElement(meta.gameObject, preferredHeight: 38f);

                RectTransform btnRow = CreateHorizontalRow(card, "Actions", 30f, 6f);
                Button buyBtn = CreateButton(btnRow, "BuyBtn_" + i, "Buy", () => OnBuyOfferClicked(slotIndex), out Text buyLabel);
                AddLayoutElement(buyBtn.gameObject, flexibleWidth: 1f, preferredHeight: 28f);

                Button lockBtn = CreateButton(btnRow, "LockBtn_" + i, "Lock", () => OnToggleLockClicked(slotIndex), out Text lockLabel);
                AddLayoutElement(lockBtn.gameObject, preferredWidth: 70f, preferredHeight: 28f);

                offerCards.Add(new OfferCardWidgets
                {
                    CardBackground = card.GetComponent<Image>(),
                    CardOutline = outline,
                    TitleText = title,
                    StatsText = stats,
                    MetaText = meta,
                    BuyButton = buyBtn,
                    BuyLabel = buyLabel,
                    LockButton = lockBtn,
                    LockLabel = lockLabel
                });
            }

            shopRecommendationText = CreateText(box, "ShopRecommendationText", string.Empty,
                Math.Max(12, Theme.CaptionFontSize - 3), TextAnchor.MiddleLeft, Theme.Accent.ToColor());
            shopRecommendationText.supportRichText = true;
            shopRecommendationText.resizeTextForBestFit = true;
            shopRecommendationText.resizeTextMinSize = 9;
            shopRecommendationText.resizeTextMaxSize = Math.Max(12, Theme.CaptionFontSize - 3);
            AddLayoutElement(shopRecommendationText.gameObject, preferredHeight: 20f);

            RectTransform actionsRow = CreateHorizontalRow(box, "ShopActionsRow", 32f, 6f);
            int actionFontSize = Math.Max(11, Theme.CaptionFontSize - 2);

            claimWelcomeCrateButton = CreateButton(actionsRow, "ClaimWelcomeCrateBtn", "Claim Free Starter", OnClaimWelcomeCrateClicked, out Text claimLabel);
            ConfigureActionButtonLabel(claimLabel, actionFontSize);
            claimLabel.color = new Color(1f, 0.97f, 0.85f, 1f);
            ColorBlock claimColors = claimWelcomeCrateButton.colors;
            claimColors.normalColor = new Color(0.76f, 0.56f, 0.14f, 1f);
            claimColors.highlightedColor = new Color(0.88f, 0.68f, 0.22f, 1f);
            claimColors.pressedColor = new Color(0.62f, 0.44f, 0.10f, 1f);
            claimColors.selectedColor = new Color(0.82f, 0.62f, 0.18f, 1f);
            claimWelcomeCrateButton.colors = claimColors;
            AddLayoutElement(claimWelcomeCrateButton.gameObject, flexibleWidth: 1.05f, preferredHeight: 30f);

            refreshShopButton = CreateButton(actionsRow, "RefreshShopBtn", "Refresh", OnRefreshShopClicked, out refreshShopLabel);
            ConfigureActionButtonLabel(refreshShopLabel, actionFontSize);
            AddLayoutElement(refreshShopButton.gameObject, flexibleWidth: 1f, preferredHeight: 30f);

            expandBagButton = CreateButton(actionsRow, "ExpandBagBtn", "Expand Bag", OnExpandBagClicked, out expandBagLabel);
            ConfigureActionButtonLabel(expandBagLabel, actionFontSize);
            AddLayoutElement(expandBagButton.gameObject, flexibleWidth: 1f, preferredHeight: 30f);

            autoMergeButton = CreateButton(actionsRow, "AutoMergeBtn", "Auto-Merge Items", OnAutoMergeClicked, out Text autoMergeLabel);
            ConfigureActionButtonLabel(autoMergeLabel, actionFontSize);
            AddLayoutElement(autoMergeButton.gameObject, flexibleWidth: 0.95f, preferredHeight: 30f);

            autoPlaceReserveButton = CreateButton(actionsRow, "AutoPlaceReserveBtn", "Auto Place", OnAutoPlaceReserveClicked, out autoPlaceReserveLabel);
            ConfigureActionButtonLabel(autoPlaceReserveLabel, actionFontSize);
            AddLayoutElement(autoPlaceReserveButton.gameObject, flexibleWidth: 0.9f, preferredHeight: 30f);

            sellReserveButton = CreateButton(actionsRow, "SellReserveBtn", "Sell Reserve", OnSellReserveClicked, out sellReserveLabel);
            ConfigureActionButtonLabel(sellReserveLabel, actionFontSize);
            AddLayoutElement(sellReserveButton.gameObject, flexibleWidth: 0.9f, preferredHeight: 30f);
        }

        private static void ConfigureActionButtonLabel(Text label, int maxFontSize)
        {
            label.fontSize = maxFontSize;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 9;
            label.resizeTextMaxSize = maxFontSize;
        }

        private void BuildStatsAndSynergiesRow(RectTransform parent)
        {
            RectTransform row = CreateHorizontalRow(parent, "SynergiesAndStatsRow", 110f, 8f);

            RectTransform synBox = CreatePanelSection(row, "SynergiesBox", 108f);
            AddLayoutElement(synBox.gameObject, flexibleWidth: 1.35f, preferredHeight: 108f);
            synergiesSummaryText = CreateText(synBox, "SynergiesText", string.Empty, 11, TextAnchor.UpperLeft, Theme.TextPrimary.ToColor());
            synergiesSummaryText.supportRichText = true;
            synergiesSummaryText.lineSpacing = 0.95f;
            StretchFull(synergiesSummaryText.rectTransform, 10f, 6f);

            RectTransform statsBox = CreatePanelSection(row, "StatsBox", 108f);
            AddLayoutElement(statsBox.gameObject, flexibleWidth: 1f, preferredHeight: 108f);
            statsSummaryText = CreateText(statsBox, "StatsText", string.Empty, Math.Max(12, Theme.CaptionFontSize - 1), TextAnchor.UpperLeft, Theme.Accent.ToColor());
            StretchFull(statsBox.Find("StatsText") as RectTransform ?? statsSummaryText.rectTransform, 10f, 6f);
        }

        private void BuildTalentRow(RectTransform parent)
        {
            RectTransform box = CreatePanelSection(parent, "TalentSection", 86f);
            VerticalLayoutGroup layout = box.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(10, 10, 6, 6);
            layout.spacing = 4f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            Text heading = CreateText(box, "TalentsHeading", "Meta Progression Talents (Spend Campaign Stars / Endless Emblems)", Math.Max(12, Theme.CaptionFontSize - 1), TextAnchor.MiddleLeft, Theme.TextMuted.ToColor());
            AddLayoutElement(heading.gameObject, preferredHeight: 20f);

            RectTransform btnRow = CreateHorizontalRow(box, "TalentButtonsRow", 48f, 6f);
            talentButtons.Clear();
            IReadOnlyList<BBadsTalentDefinition> talents = BBadsCampaignRules.GetAllTalents();
            for (int i = 0; i < talents.Count; i++)
            {
                BBadsTalentKind kind = talents[i].Kind;
                Button btn = CreateButton(btnRow, "TalentBtn_" + kind, talents[i].DisplayName, () => OnUpgradeTalentClicked(kind), out Text label);
                AddLayoutElement(btn.gameObject, flexibleWidth: 1f, preferredHeight: 46f);
                label.fontSize = Math.Max(11, Theme.CaptionFontSize - 3);
                talentButtons.Add(new TalentButtonWidgets { Kind = kind, Button = btn, Label = label });
            }
        }

        private void UpdateToggleButtonBadge()
        {
            if (toggleLabel == null || Session == null)
            {
                return;
            }

            bool overlayOpen = IsOverlayOpen;
            bool hasActiveRun = Session.HasActiveRun;
            bool inIntermission = Session.InIntermission;
            bool welcomeClaimed = Session.HasClaimedWelcomeCrate;
            int gold = Session.Gold;
            BBadsShopState shop = Session.Shop;
            int shopRoll = shop != null ? shop.RollCounter : -1;
            int purchasedMask = 0;
            if (shop != null && shop.Offers != null)
            {
                for (int i = 0; i < shop.Offers.Count && i < 30; i++)
                {
                    if (shop.Offers[i].IsPurchased)
                    {
                        purchasedMask |= 1 << i;
                    }
                }
            }

            int inventoryCount = Session.Inventory.Count;
            int usedBagSlots = Session.UsedBagSlots;
            int bagCapacity = Session.BagCapacity;

            if (displayedToggleOverlayOpen == overlayOpen &&
                displayedToggleActiveRun == hasActiveRun &&
                displayedToggleInIntermission == inIntermission &&
                displayedToggleWelcomeClaimed == welcomeClaimed &&
                displayedToggleGold == gold &&
                displayedToggleShopRoll == shopRoll &&
                displayedTogglePurchasedMask == purchasedMask &&
                displayedToggleInventoryCount == inventoryCount &&
                displayedToggleUsedBagSlots == usedBagSlots &&
                displayedToggleBagCapacity == bagCapacity)
            {
                return;
            }

            displayedToggleOverlayOpen = overlayOpen;
            displayedToggleActiveRun = hasActiveRun;
            displayedToggleInIntermission = inIntermission;
            displayedToggleWelcomeClaimed = welcomeClaimed;
            displayedToggleGold = gold;
            displayedToggleShopRoll = shopRoll;
            displayedTogglePurchasedMask = purchasedMask;
            displayedToggleInventoryCount = inventoryCount;
            displayedToggleUsedBagSlots = usedBagSlots;
            displayedToggleBagCapacity = bagCapacity;

            string nextLabel = Session.FormatCampaignToggleLabel(overlayOpen);
            if (!string.Equals(displayedToggleLabel, nextLabel, StringComparison.Ordinal))
            {
                displayedToggleLabel = nextLabel;
                toggleLabel.text = nextLabel;
            }
        }

        private void UpdateHeader()
        {
            if (headerSummaryText == null)
            {
                return;
            }

            uiTextBuilder.Clear();
            uiTextBuilder.AppendFormat(
                CultureInfo.InvariantCulture,
                "BBADS CAMPAIGN | Gold: {0}g | Stars: {1} ({2} total) | Bag: {3}/{4} (Res {5}/{6})",
                Session.Gold,
                Session.AvailableStars,
                Session.TotalEarnedStars,
                Session.UsedBagSlots,
                Session.BagCapacity,
                Session.UsedReserveSlots,
                BBadsCampaignRules.ReserveCapacity);

            if (Session.IsEndlessUnlocked || Session.BestEndlessWave > 0)
            {
                uiTextBuilder.AppendFormat(
                    CultureInfo.InvariantCulture,
                    " | Endless: W{0}",
                    Session.BestEndlessWave);
            }

            headerSummaryText.text = uiTextBuilder.ToString();

            UpdateProgressLabel();

            placementModeButton.interactable = liveBackpack != null && CanChangeCampaign;
            placementModeLabel.text = queueShopItems ? "Shop Items: Tray" : "Shop Items: Auto";
        }

        private void UpdateProgressLabel()
        {
            campaignProgressText.text = progressMessage;
            bool canReload = !string.IsNullOrEmpty(saveDirectory) && !Session.CanPersist;
            saveButton.interactable = !loadingProgress && !leavingBattle && (Session.CanPersist || canReload);
            saveButtonLabel.text = canReload ? "Retry load" : (saveFailed ? "Retry save" : "Save");
        }

        private void UpdateStageSection()
        {
            if (stageInfoText == null)
            {
                return;
            }

            deployStageButton.interactable = CanChangeCampaign && !isCampaignStageActive && !arrangingStarterPair;
            arrangeStarterButton.gameObject.SetActive(CanArrangeStarterPair());

            BBadsStageDefinition stage = BBadsCampaignRules.GetStage(SelectedStageNumber);
            int stars = Session.GetStageStars(stage.StageNumber);
            string bossTag = stage.IsBossStage ? " [BOSS: " + stage.BossUnitId + "]" : string.Empty;
            string modeTag = stage.IsEndless ? "ENDLESS" : ("CH." + stage.Chapter);
            string liveTag = isCampaignStageActive && livePlayerBase != null
                ? string.Format(CultureInfo.InvariantCulture, " | LIVE Hull: {0:F0}/{1:F0}", livePlayerBase.CurrentHealth, livePlayerBase.MaxHealth)
                : string.Empty;

            string hazardName = BBadsCampaignRules.GetHazardDisplayName(stage.Hazard);
            float chargeAdjustment = BBadsCampaignSession.GetChargeRateHazardAdjustment(stage);
            string hazardDetail = chargeAdjustment != 0f
                ? FormattableString.Invariant(
                    $"Hazard: {hazardName} (First {BBadsCampaignSession.StageHazardDurationSeconds:0}s: Fish charge {chargeAdjustment:+0.0%;-0.0%})")
                : string.Format(CultureInfo.InvariantCulture, "Hazard: {0}", hazardName);
            if (stage.Hazard == BBadsHazardKind.VenomSpore)
            {
                var (attack, health) = BBadsCampaignSession.GetVenomSporeAdjustments(stage);
                hazardDetail = FormattableString.Invariant(
                    $"Hazard: {hazardName} (First {BBadsCampaignSession.StageHazardDurationSeconds:0}s: ATK {attack:+0.0%;-0.0%}, HP {health:+0.0%;-0.0%})");
            }
            string counterHint = BBadsCampaignRules.GetStageCounterHint(stage);

            stageInfoText.text = string.Format(
                CultureInfo.InvariantCulture,
                "[{0}] {1} ({2}){3} | Waves: {4} | Budget: {5} | Reward: {6}g | Best: {7}/{8}★{9}\n{10}\n<color=#FFE066>Counter:</color> {11}",
                modeTag,
                stage.StageTitle,
                stage.ChapterName,
                bossTag,
                stage.WaveCount,
                stage.EnemyWaveBudget,
                stage.GoldReward + stage.BossBonusGold,
                stars,
                stage.MaxStars,
                liveTag,
                hazardDetail,
                counterHint);
        }

        private void UpdateChargeHazard()
        {
            float rate = isCampaignStageActive && Session != null ? Session.ChargeRate : 1f;
            BBadsHazardKind activeHazard = BBadsHazardKind.None;
            int remainingSecs = 0;
            if (isCampaignStageActive && Session != null &&
                Session.TryGetActiveStageHazard(out BBadsHazardKind detected, out double remaining))
            {
                activeHazard = detected;
                remainingSecs = Math.Max(1, (int)Math.Ceiling(remaining));
            }

            bool stageHasHazard = isCampaignStageActive && Session != null &&
                                  Session.CurrentStage.Hazard != BBadsHazardKind.None;
            bool expired = stageHasHazard && activeHazard == BBadsHazardKind.None;

            int effectCount = Session != null ? Session.StatusEffects.Count : 0;
            int inventoryCount = Session != null ? Session.Inventory.Count : 0;
            bool modifiersChanged = combatModifiersDirty ||
                lastModifiersStageActive != isCampaignStageActive ||
                lastModifiersEffectCount != effectCount ||
                lastModifiersInventoryCount != inventoryCount ||
                displayedStageHazard != activeHazard ||
                displayedHazardCleared != expired ||
                Math.Abs(rate - displayedChargeRate) > 0.0001f;

            if (modifiersChanged)
            {
                combatModifiersDirty = false;
                lastModifiersStageActive = isCampaignStageActive;
                lastModifiersEffectCount = effectCount;
                lastModifiersInventoryCount = inventoryCount;

                if (isCampaignStageActive && Session != null)
                {
                    BBadsUnitCombatModifiers modifiers = Session.GetPlayerUnitCombatModifiers();
                    liveCombatSpawner?.SetPlayerCampaignModifiers(
                        modifiers.HealthMultiplier,
                        modifiers.AttackMultiplier,
                        modifiers.Armor);
                }
                else
                {
                    liveCombatSpawner?.ClearPlayerCampaignModifiers();
                }
            }

            if (liveBackpack != null)
            {
                if (lastPushedBackpackChargeRate != rate)
                {
                    lastPushedBackpackChargeRate = rate;
                    liveBackpack.ChargeRate = rate;
                }

                string nextHazardName = activeHazard != BBadsHazardKind.None
                    ? BBadsCampaignRules.GetHazardDisplayName(activeHazard)
                    : (rate > 1.001f ? "Synergy Boost" : string.Empty);
                if (!string.Equals(lastPushedBackpackHazardName, nextHazardName, StringComparison.Ordinal))
                {
                    lastPushedBackpackHazardName = nextHazardName;
                    liveBackpack.ActiveChargeHazardName = nextHazardName;
                }
            }

            int ratePerMille = (int)Math.Round(rate * 1000f);
            bool showBanner = isCampaignStageActive && (activeHazard != BBadsHazardKind.None || ratePerMille != 1000 || expired);

            if (displayedChargeRatePerMille == ratePerMille &&
                displayedStageHazard == activeHazard &&
                displayedHazardSeconds == remainingSecs &&
                displayedHazardCleared == expired &&
                displayedHazardBannerVisible == showBanner)
                return;

            displayedChargeRate = rate;
            displayedChargeRatePerMille = ratePerMille;
            displayedStageHazard = activeHazard;
            displayedHazardSeconds = remainingSecs;
            displayedHazardCleared = expired;
            displayedHazardBannerVisible = showBanner;

            if (hazardBannerPanel != null && hazardBannerPanel.activeSelf != showBanner)
                hazardBannerPanel.SetActive(showBanner);
            if (!showBanner || chargeHazardText == null)
                return;

            string nextText;
            Color accent;
            if (activeHazard != BBadsHazardKind.None)
            {
                string hazardName = BBadsCampaignRules.GetHazardDisplayName(activeHazard);
                accent = GetHazardAccentColor(activeHazard);
                nextText = FormatActiveHazardBannerText(activeHazard, hazardName, remainingSecs, rate);
            }
            else if (expired)
            {
                string clearedName = BBadsCampaignRules.GetHazardDisplayName(Session.CurrentStage.Hazard);
                accent = new Color(0.55f, 0.95f, 0.68f, 1f);
                nextText = Session.CurrentStage.Hazard == BBadsHazardKind.VenomSpore
                    ? clearedName + " cleared · New cats recover"
                    : FormattableString.Invariant($"{clearedName} cleared · {rate:P1} cycle speed");
            }
            else
            {
                accent = Theme.Accent.ToColor();
                nextText = FormattableString.Invariant($"Fish charge · {rate:P1} cycle speed");
            }

            if (hazardBannerAccent != null && hazardBannerAccent.color != accent)
                hazardBannerAccent.color = accent;
            if (chargeHazardText.color != accent)
                chargeHazardText.color = accent;
            if (!string.Equals(displayedChargeHazardText, nextText, StringComparison.Ordinal))
            {
                displayedChargeHazardText = nextText;
                chargeHazardText.text = nextText;
            }
        }

        private static string FormatActiveHazardBannerText(
            BBadsHazardKind hazard, string hazardName, int remainingSecs, float rate)
        {
            switch (hazard)
            {
                case BBadsHazardKind.FrostMist:
                case BBadsHazardKind.ThunderStorm:
                    return FormattableString.Invariant($"{hazardName} ({remainingSecs}s) · {rate:P1} cycle speed");
                case BBadsHazardKind.IronFortification:
                    return FormattableString.Invariant($"{hazardName} ({remainingSecs}s) · ATK dampened");
                case BBadsHazardKind.FrenzySwarm:
                    return FormattableString.Invariant($"{hazardName} ({remainingSecs}s) · Armor shred");
                case BBadsHazardKind.VenomSpore:
                    return FormattableString.Invariant($"{hazardName} ({remainingSecs}s) · ATK & HP sapped");
                default:
                    return FormattableString.Invariant($"{hazardName} ({remainingSecs}s)");
            }
        }

        private static Color GetHazardAccentColor(BBadsHazardKind hazard)
        {
            switch (hazard)
            {
                case BBadsHazardKind.FrostMist:
                    return new Color(0.45f, 0.86f, 1.0f, 1f);
                case BBadsHazardKind.IronFortification:
                    return new Color(0.92f, 0.72f, 0.42f, 1f);
                case BBadsHazardKind.FrenzySwarm:
                    return new Color(1.0f, 0.48f, 0.44f, 1f);
                case BBadsHazardKind.VenomSpore:
                    return new Color(0.56f, 0.94f, 0.44f, 1f);
                case BBadsHazardKind.ThunderStorm:
                    return new Color(1.0f, 0.90f, 0.36f, 1f);
                default:
                    return Color.white;
            }
        }

        private void UpdateLiveSynergyStrip()
        {
            if (synergyStripPanel == null || synergyStripText == null || Session == null)
                return;

            if (IsOverlayOpen || !Session.HasActiveRun)
            {
                if (displayedSynergyStripVisible || synergyStripPanel.activeSelf)
                {
                    displayedSynergyStripVisible = false;
                    synergyStripPanel.SetActive(false);
                }
                return;
            }

            IReadOnlyList<BBadsSynergyBonus> synergies = Session.ActiveSynergies;
            uiTextBuilder.Clear();
            int shown = 0;
            for (int i = 0; i < synergies.Count; i++)
            {
                BBadsSynergyBonus syn = synergies[i];
                if (syn.ActiveCount <= 0)
                    continue;
                if (shown > 0)
                    uiTextBuilder.Append("  ");
                if (syn.IsActive)
                {
                    uiTextBuilder.AppendFormat(CultureInfo.InvariantCulture,
                        "<color={0}>[{1} {2}pc]</color>",
                        GetSynergyColorHex(syn.Synergy),
                        GetSynergyPillCode(syn.Synergy),
                        syn.ActiveTier);
                }
                else
                {
                    uiTextBuilder.AppendFormat(CultureInfo.InvariantCulture,
                        "<color=#9AA8B8>{0} {1}/2</color>",
                        GetShortSynergyName(syn.Synergy),
                        syn.ActiveCount);
                }
                shown++;
            }

            bool visible = shown > 0;
            if (displayedSynergyStripVisible != visible || synergyStripPanel.activeSelf != visible)
            {
                displayedSynergyStripVisible = visible;
                synergyStripPanel.SetActive(visible);
            }
            if (visible)
            {
                string nextText = uiTextBuilder.ToString();
                if (!string.Equals(displayedSynergyStripText, nextText, StringComparison.Ordinal))
                {
                    displayedSynergyStripText = nextText;
                    synergyStripText.text = nextText;
                }
            }
        }

        private static string GetShortSynergyName(BBadsSynergyTag tag)
        {
            switch (tag)
            {
                case BBadsSynergyTag.TideCharge: return "Tide";
                case BBadsSynergyTag.FelineSwarm: return "Feline";
                case BBadsSynergyTag.IronBastion: return "Bastion";
                case BBadsSynergyTag.StormVolley: return "Storm";
                case BBadsSynergyTag.AlchemistVenom: return "Venom";
                default: return tag.ToString();
            }
        }

        private static string GetSynergyPillCode(BBadsSynergyTag tag)
        {
            switch (tag)
            {
                case BBadsSynergyTag.TideCharge: return "TIDE";
                case BBadsSynergyTag.FelineSwarm: return "FELINE";
                case BBadsSynergyTag.IronBastion: return "BASTION";
                case BBadsSynergyTag.StormVolley: return "STORM";
                case BBadsSynergyTag.AlchemistVenom: return "VENOM";
                default: return tag.ToString().ToUpperInvariant();
            }
        }

        private static string GetSynergyColorHex(BBadsSynergyTag tag)
        {
            switch (tag)
            {
                case BBadsSynergyTag.TideCharge: return "#5CE1FF";
                case BBadsSynergyTag.FelineSwarm: return "#FFAA5C";
                case BBadsSynergyTag.IronBastion: return "#B8C8DC";
                case BBadsSynergyTag.StormVolley: return "#FFE066";
                case BBadsSynergyTag.AlchemistVenom: return "#7DFF8A";
                default: return "#FFE066";
            }
        }

        private void UpdateShopSection()
        {
            BBadsShopState shop = Session.Shop;
            bool inShop = CanChangeCampaign && Session.HasActiveRun && Session.InIntermission && shop != null;
            int recommendedOfferSlot = -1;
            string recommendation = inShop
                ? Session.EvaluateShopRecommendation(out recommendedOfferSlot)
                : "Clear current wave to reopen shop.";
            bool venomShop = inShop && SelectedStageNumber == Session.CurrentStageNumber &&
                Session.CurrentStage.Hazard == BBadsHazardKind.VenomSpore;
            if (venomShop)
                recommendedOfferSlot = -1;

            if (shopRecommendationText != null)
            {
                string nextSynergyGoal = inShop ? Session.FormatNextSynergyGoal() : string.Empty;
                shopRecommendationText.text = venomShop
                    ? "<color=#7DFF9B>Vs. Venom:</color> [VENOM] offers show opening cat ATK, HP and armor. Refresh for more choices."
                    : string.IsNullOrEmpty(nextSynergyGoal)
                    ? string.Format(
                        CultureInfo.InvariantCulture,
                        "<color=#FFE066>Advisor:</color> {0}",
                        recommendation)
                    : string.Format(
                        CultureInfo.InvariantCulture,
                        "<color=#FFE066>Advisor:</color> {0}  <color=#8CE8FF>|  {1}</color>",
                        recommendation,
                        nextSynergyGoal);
            }

            for (int i = 0; i < offerCards.Count; i++)
            {
                OfferCardWidgets card = offerCards[i];
                if (!inShop || i >= shop.Offers.Count)
                {
                    if (card.CardBackground != null) card.CardBackground.color = Theme.PanelSurface.ToColor();
                    if (card.CardOutline != null) card.CardOutline.enabled = false;
                    card.TitleText.text = "Shop Closed";
                    if (card.StatsText != null) card.StatsText.text = string.Empty;
                    card.MetaText.text = "Clear wave for intermission";
                    card.BuyButton.interactable = false;
                    card.LockButton.interactable = false;
                    continue;
                }

                BBadsShopOffer offer = shop.Offers[i];
                BBadsShopItemDefinition def = BBadsCampaignRules.GetShopItem(offer.ItemId);
                bool isRecommended = i == recommendedOfferSlot && !offer.IsPurchased;
                bool isSynergyBreakpoint = !isRecommended && Session.OfferAdvancesSynergyBreakpoint(i);
                var venomPreview = venomShop ? Session.PreviewVenomSporePurchase(i) : null;
                if (card.CardBackground != null)
                {
                    Color baseColor = GetOfferCardSurfaceColor(def.Rarity, offer.IsPurchased);
                    card.CardBackground.color = isRecommended
                        ? Color.Lerp(baseColor, new Color(0.75f, 0.60f, 0.16f, 1f), 0.18f)
                        : baseColor;
                }
                if (card.CardOutline != null)
                {
                    card.CardOutline.enabled = isRecommended || venomPreview.HasValue;
                }
                string rarityHex = GetRarityColorHex(def.Rarity);
                string rarityTag = GetRarityLabel(def.Rarity);
                string badgeTag = venomPreview.HasValue
                    ? " <color=#7DFF9B>[VENOM]</color>"
                    : isRecommended
                    ? " <color=#FFE066>[REC]</color>"
                    : (isSynergyBreakpoint ? " <color=#7DFF9B>[SYN]</color>" : string.Empty);
                card.TitleText.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "<color={0}>{1}</color> [{2}]{3}",
                    rarityHex,
                    def.DisplayName,
                    rarityTag,
                    badgeTag);

                if (card.StatsText != null)
                    card.StatsText.text = venomPreview.HasValue
                        ? FormattableString.Invariant(
                            $"ATK x{venomPreview.Value.AttackMultiplier:0.00}  HP x{venomPreview.Value.HealthMultiplier:0.00}  ARM {venomPreview.Value.Armor:0.#}")
                        : FormatShopItemStats(def);

                string mergeHint = BuildOfferMergeHint(def.Id);
                string synergyPreview = BuildOfferSynergyPreview(def);
                card.MetaText.text = string.IsNullOrEmpty(mergeHint)
                    ? string.Format(CultureInfo.InvariantCulture, "{0}\n{1} slot(s)", synergyPreview, def.SlotSize)
                    : string.Format(CultureInfo.InvariantCulture, "{0}\n{1} · {2} slot(s)", synergyPreview, mergeHint, def.SlotSize);

                if (offer.IsPurchased)
                {
                    card.BuyLabel.text = "SOLD";
                    card.BuyButton.interactable = false;
                    card.LockLabel.text = "Lock";
                    card.LockButton.interactable = false;
                }
                else
                {
                    card.BuyLabel.text = string.Format(CultureInfo.InvariantCulture, "Buy {0}g", offer.Cost);
                    card.BuyButton.interactable = Session.Gold >= offer.Cost && (Session.UsedBagSlots + def.SlotSize <= Session.BagCapacity);
                    card.LockLabel.text = offer.IsLocked ? "Unlock" : "Lock";
                    card.LockButton.interactable = true;
                }
            }

            if (claimWelcomeCrateButton != null)
            {
                bool showWelcomeCrate = inShop && !Session.HasClaimedWelcomeCrate;
                if (claimWelcomeCrateButton.gameObject.activeSelf != showWelcomeCrate)
                {
                    claimWelcomeCrateButton.gameObject.SetActive(showWelcomeCrate);
                }
                claimWelcomeCrateButton.interactable = showWelcomeCrate;
            }

            if (refreshShopButton != null && refreshShopLabel != null)
            {
                int refreshCost = Session.GetCurrentRefreshCost();
                refreshShopLabel.text = string.Format(CultureInfo.InvariantCulture, "Refresh Shop ({0}g)", refreshCost);
                refreshShopButton.interactable = inShop && Session.Gold >= refreshCost;
            }

            if (expandBagButton != null && expandBagLabel != null)
            {
                int expandCost = Session.GetCurrentExpandBagCost();
                if (expandCost < 0)
                {
                    expandBagLabel.text = "Bag Maxed";
                    expandBagButton.interactable = false;
                }
                else
                {
                    expandBagLabel.text = string.Format(
                        CultureInfo.InvariantCulture,
                        "Expand Bag +{0} ({1}g)",
                        BBadsCampaignRules.ExpandBagSlotGain,
                        expandCost);
                    expandBagButton.interactable = inShop && Session.Gold >= expandCost;
                }
            }

            if (autoMergeButton != null)
            {
                autoMergeButton.interactable = inShop && Session.Inventory.Count >= 2;
            }

            if (autoPlaceReserveButton != null && autoPlaceReserveLabel != null)
            {
                int reserveCount = Session.ReserveItems.Count;
                autoPlaceReserveLabel.text = reserveCount > 0
                    ? string.Format(CultureInfo.InvariantCulture, "Auto Place ({0})", reserveCount)
                    : "Auto Place";
                autoPlaceReserveButton.interactable = inShop && reserveCount > 0;
            }

            if (sellReserveButton != null && sellReserveLabel != null)
            {
                int reserveCount = Session.ReserveItems.Count;
                int sellValue = reserveCount > 0 ? Session.ComputeReserveSellValue() : 0;
                sellReserveLabel.text = reserveCount > 0
                    ? string.Format(CultureInfo.InvariantCulture, "Sell Res (+{0}g)", sellValue)
                    : "Sell Reserve";
                sellReserveButton.interactable = inShop && reserveCount > 0;
            }
        }

        private static string GetRarityColorHex(int rarity) => rarity switch
        {
            1 => "#DCE6F2",
            2 => "#66D9FF",
            3 => "#D496FF",
            _ => "#FFD45A"
        };

        private Color GetOfferCardSurfaceColor(int rarity, bool purchased)
        {
            Color surface = Theme.PanelSurface.ToColor();
            if (purchased)
                return new Color(surface.r * 0.72f, surface.g * 0.72f, surface.b * 0.72f, surface.a);
            Color accent = rarity switch
            {
                2 => new Color(0.18f, 0.45f, 0.65f, 1f),
                3 => new Color(0.46f, 0.24f, 0.62f, 1f),
                4 => new Color(0.62f, 0.46f, 0.14f, 1f),
                _ => surface
            };
            return Color.Lerp(surface, accent, rarity >= 2 ? 0.22f : 0f);
        }

        private static string GetRarityLabel(int rarity) => rarity switch
        {
            1 => "R1",
            2 => "R2",
            3 => "R3",
            _ => "R4"
        };

        private string FormatShopItemStats(BBadsShopItemDefinition def)
        {
            uiTextBuilder.Clear();
            if (def.BaseAttackBonus > 0f)
                uiTextBuilder.AppendFormat(CultureInfo.InvariantCulture, "+{0:0} ATK ", def.BaseAttackBonus);
            if (def.BaseHealthBonus > 0f)
                uiTextBuilder.AppendFormat(CultureInfo.InvariantCulture, "+{0:0} HP ", def.BaseHealthBonus);
            if (def.BaseChargeBonus > 0f)
                uiTextBuilder.AppendFormat(CultureInfo.InvariantCulture, "+{0:0}% Chg ", def.BaseChargeBonus * 100f);
            if (def.BaseArmorBonus > 0f)
                uiTextBuilder.AppendFormat(CultureInfo.InvariantCulture, "+{0:0} ARM", def.BaseArmorBonus);
            return uiTextBuilder.ToString().Trim();
        }

        private string BuildOfferMergeHint(string itemId)
        {
            int tier1Count = 0;
            int totalOwned = 0;
            IReadOnlyList<BBadsOwnedItem> items = Session.Inventory;
            for (int i = 0; i < items.Count; i++)
            {
                if (string.Equals(items[i].ItemId, itemId, StringComparison.OrdinalIgnoreCase))
                {
                    totalOwned++;
                    if (items[i].EvolutionTier == 1)
                        tier1Count++;
                }
            }
            if (tier1Count >= 1)
                return "<color=#FFE066>1/2 to Tier 2!</color>";
            if (totalOwned > 0)
                return string.Format(CultureInfo.InvariantCulture, "Owned x{0}", totalOwned);
            return string.Empty;
        }

        private string BuildOfferSynergyPreview(BBadsShopItemDefinition def)
        {
            string first = FormatSingleSynergyPreview(def.PrimarySynergy);
            if (!def.SecondarySynergy.HasValue)
                return first;
            return first + " / " + FormatSingleSynergyPreview(def.SecondarySynergy.Value);
        }

        private string FormatSingleSynergyPreview(BBadsSynergyTag tag)
        {
            int current = 0;
            IReadOnlyList<BBadsSynergyBonus> synergies = Session.ActiveSynergies;
            for (int i = 0; i < synergies.Count; i++)
            {
                if (synergies[i].Synergy == tag)
                {
                    current = synergies[i].ActiveCount;
                    break;
                }
            }

            int next = current + 1;
            string name = GetShortSynergyName(tag);
            if (next == 2 || next == 4 || next == 6)
            {
                return string.Format(CultureInfo.InvariantCulture,
                    "<color=#7DFF9B>{0} ({1}→{2}pc!)</color>", name, current, next);
            }
            int goal = next < 2 ? 2 : (next < 4 ? 4 : 6);
            return string.Format(CultureInfo.InvariantCulture, "{0} ({1}/{2})", name, next, goal);
        }

        private void UpdateSynergiesAndStats()
        {
            if (synergiesSummaryText != null)
            {
                uiTextBuilder.Clear();
                uiTextBuilder.AppendLine("Active Synergies (2 / 4 / 6-Piece):");
                IReadOnlyList<BBadsSynergyBonus> synergies = Session.ActiveSynergies;
                for (int i = 0; i < synergies.Count; i++)
                {
                    BBadsSynergyBonus syn = synergies[i];
                    string summary = BBadsCampaignRules.FormatSynergyBonusSummary(syn);
                    if (syn.IsActive)
                    {
                        string colorHex = GetSynergyColorHex(syn.Synergy);
                        uiTextBuilder.AppendFormat(
                            CultureInfo.InvariantCulture,
                            "- <color={0}>{1}</color>: {2} <color={0}>[{3}pc]</color> ({4})\n",
                            colorHex,
                            BBadsCampaignRules.GetSynergyDisplayName(syn.Synergy),
                            syn.ActiveCount,
                            syn.ActiveTier,
                            summary);
                    }
                    else
                    {
                        uiTextBuilder.AppendFormat(
                            CultureInfo.InvariantCulture,
                            "- {0}: {1} [0pc] <color=#95A5B8>({2})</color>\n",
                            BBadsCampaignRules.GetSynergyDisplayName(syn.Synergy),
                            syn.ActiveCount,
                            summary);
                    }
                }
                synergiesSummaryText.text = uiTextBuilder.ToString().TrimEnd();
            }

            if (statsSummaryText != null)
            {
                BBadsCombatStatsSnapshot snap = Session.GetEffectiveCombatSnapshot();
                statsSummaryText.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "Campaign Stats\nATK: {0:F1}   |   HP: {1:F0}\nFish Charge: {2:P0}   |   Armor: {3:F1}\nBase Hull: {4:F0}/{5:F0}   |   Gold Mult: {6:P0}\nActive Synergies: {7}   |   Status Effects: {8}",
                    snap.AttackPower,
                    snap.MaxHealth,
                    snap.ChargeRate,
                    snap.Armor,
                    Session.HullCurrent,
                    snap.BaseHullMax,
                    snap.GoldGainMultiplier,
                    snap.ActiveSynergyCount,
                    snap.ActiveEffectCount);
            }
        }

        private void UpdateTalentSection()
        {
            for (int i = 0; i < talentButtons.Count; i++)
            {
                TalentButtonWidgets widget = talentButtons[i];
                BBadsTalentDefinition def = BBadsCampaignRules.GetTalentDefinition(widget.Kind);
                int rank = Session.GetTalentRank(widget.Kind);
                int cost = BBadsCampaignRules.GetNextTalentCost(widget.Kind, rank);

                if (cost < 0)
                {
                    widget.Label.text = string.Format(CultureInfo.InvariantCulture, "{0}\nMAX ({1}/{2})", def.DisplayName, rank, def.MaxRank);
                    widget.Button.interactable = false;
                }
                else
                {
                    widget.Label.text = string.Format(CultureInfo.InvariantCulture, "{0}\nLv.{1}/{2} ({3}★)", def.DisplayName, rank, def.MaxRank, cost);
                    widget.Button.interactable = CanChangeCampaign && Session.AvailableStars >= cost;
                }
            }
        }

        private void UpdateToastBanner(NotificationMessage active)
        {
            if (toastBanner == null || toastText == null || toastBackground == null)
            {
                return;
            }

            if (active == null)
            {
                allowToastWhileCollapsed = false;
                if (displayedToastVisible || toastBanner.activeSelf)
                {
                    displayedToastVisible = false;
                    toastBanner.SetActive(false);
                }
                return;
            }

            if (!IsOverlayOpen && !allowToastWhileCollapsed)
            {
                if (displayedToastVisible || toastBanner.activeSelf)
                {
                    displayedToastVisible = false;
                    toastBanner.SetActive(false);
                }
                return;
            }

            if (!displayedToastVisible || !toastBanner.activeSelf)
            {
                displayedToastVisible = true;
                toastBanner.SetActive(true);
            }

            string nextText = string.IsNullOrEmpty(active.Body)
                ? active.Title
                : active.Title + " — " + active.Body;
            if (!string.Equals(displayedToastText, nextText, StringComparison.Ordinal))
            {
                displayedToastText = nextText;
                toastText.text = nextText;
            }

            switch (active.Severity)
            {
                case NotificationSeverity.Success:
                    toastBackground.color = Theme.AccentSelected.ToColor();
                    toastText.color = Theme.Accent.ToColor();
                    break;
                case NotificationSeverity.Warning:
                case NotificationSeverity.Error:
                    toastBackground.color = Theme.PanelElevated.ToColor();
                    toastText.color = Theme.Danger.ToColor();
                    break;
                default:
                    toastBackground.color = Theme.PanelElevated.ToColor();
                    toastText.color = Theme.TextPrimary.ToColor();
                    break;
            }
        }

        public bool DeploySelectedStage() => PrepareSelectedStage(arrangeOpeningPair: false);

        private bool CanArrangeStarterPair() =>
            CanChangeCampaign && !isCampaignStageActive && !arrangingStarterPair &&
            liveBackpack != null && liveScenarioRunner != null &&
            SelectedStageNumber == 1 && Session.HasClaimedWelcomeCrate && Session.GetStageStars(1) == 0;

        private void OnArrangeStarterPairClicked()
        {
            if (CanArrangeStarterPair())
                PrepareSelectedStage(arrangeOpeningPair: true);
        }

        private bool PrepareSelectedStage(bool arrangeOpeningPair)
        {
            if (!CanChangeCampaign || isCampaignStageActive || arrangingStarterPair)
                return false;

            EnsureInitialized(Session);

            if (!Session.HasActiveRun)
            {
                if (!Session.TryStartRun(SelectedStageNumber, Session.RunSeed, out _))
                {
                    PlaySound(UiCancelAudioKey);
                    RefreshView();
                    return false;
                }
            }
            else if (Session.InIntermission && Session.CurrentStageNumber != SelectedStageNumber)
            {
                if (!Session.TrySelectStage(SelectedStageNumber, out _))
                {
                    PlaySound(UiCancelAudioKey);
                    RefreshView();
                    return false;
                }
            }

            ItemSpawnEvent openingFish = null;
            ItemSpawnEvent openingCat = null;
            if (liveScenarioRunner != null && !liveScenarioRunner.PrepareCampaignStage(Session.CurrentStage,
                    arrangeOpeningPair, out openingFish, out openingCat))
            {
                PlaySound(UiCancelAudioKey);
                return false;
            }

            pendingAutoOpenDelay = -1f;
            HidePostStageBanner();
            ApplyLiveBattleDeployment(arrangeOpeningPair);
            SetOverlayOpen(false);
            if (arrangeOpeningPair)
            {
                arrangingStarterPair = true;
                liveBackpack.QueueScheduledItem(openingFish);
                liveBackpack.QueueScheduledItem(openingCat);
                toggleButton.interactable = false;
                starterGuide.gameObject.SetActive(true);
                RefreshStarterGuide();
                PlaySound(UiConfirmAudioKey);
                return true;
            }

            StartPreparedStage();
            return true;
        }

        private void OnStarterPlacementCompleted(BackpackPlacementResult _)
        {
            if (arrangingStarterPair)
                RefreshStarterGuide();
        }

        private void RefreshStarterGuide()
        {
            bool connected = liveBackpack.HasConnectedCat();
            starterGuideText.text = connected
                ? "Fish and cat connected. Fish feed the cat as soon as waves start."
                : "Place a fish beside a cat. Skip uses normal deployment.";
            startWavesLabel.text = connected ? "Start Waves" : "Skip Layout";
        }

        private void OnStartStarterWavesClicked()
        {
            if (!arrangingStarterPair || leavingBattle)
                return;
            arrangingStarterPair = false;
            starterGuide.gameObject.SetActive(false);
            toggleButton.interactable = true;
            if (liveBackpack.HasConnectedCat())
                StartPreparedStage();
            else if (!DeploySelectedStage())
                SetOverlayOpen(true);
        }

        private void StartPreparedStage()
        {
            Session.BeginStageCombat();
            isCampaignStageActive = true;
            UpdateChargeHazard();
            liveScenarioRunner?.Play();
            TriggerAutoSave();
            PlaySound(UiConfirmAudioKey);
            StageDeployed?.Invoke(Session.CurrentStage);
            allowToastWhileCollapsed = true;
            RefreshView();
        }

        private void OnToggleClicked()
        {
            bool nextOpen = !IsOverlayOpen;
            SetOverlayOpen(nextOpen);
            PlaySound(nextOpen ? UiConfirmAudioKey : UiCancelAudioKey);
        }

        private void OnCloseClicked()
        {
            SetOverlayOpen(false);
            PlaySound(UiCancelAudioKey);
        }

        private void OnSelectStageClicked(int stageNumber)
        {
            int maxUnlocked = Math.Max(1, Session.HighestUnlockedStage);
            int clamped = Math.Clamp(stageNumber, 1, maxUnlocked);
            bool requestedUnlocked = stageNumber >= 1 && stageNumber <= maxUnlocked;
            SelectStage(clamped);
            PlaySound(requestedUnlocked ? UiConfirmAudioKey : UiCancelAudioKey);
        }

        private void OnPlacementModeClicked()
        {
            if (liveBackpack == null || !CanChangeCampaign)
                return;

            queueShopItems = !queueShopItems;
            PlaySound(UiConfirmAudioKey);
            UpdateHeader();
        }

        private void OnBuyOfferClicked(int slotIndex)
        {
            if (!CanChangeCampaign)
                return;

            int previousSynergyTierSum = SumActiveSynergyTiers();
            bool bought = Session.TryBuyOffer(slotIndex, toReserve: false, out _, out _);
            if (bought)
            {
                TriggerAutoSave();
                PlaySound(ShopBuyAudioKey);
                if (SumActiveSynergyTiers() > previousSynergyTierSum)
                {
                    PlaySound(SynergyUnlockAudioKey);
                }
            }
            else
            {
                PlaySound(UiCancelAudioKey);
            }

            RefreshView();
        }

        private void OnToggleLockClicked(int slotIndex)
        {
            if (!CanChangeCampaign)
                return;
            bool toggled = Session.TryToggleShopLock(slotIndex);
            if (toggled) TriggerAutoSave();
            PlaySound(toggled ? UiConfirmAudioKey : UiCancelAudioKey);
            RefreshView();
        }

        private void OnClaimWelcomeCrateClicked()
        {
            if (!CanChangeCampaign)
                return;

            int previousSynergyTierSum = SumActiveSynergyTiers();
            bool claimed = Session.TryClaimWelcomeCrate(out _, out _);
            if (claimed)
            {
                TriggerAutoSave();
                PlaySound(UiConfirmAudioKey);
                if (SumActiveSynergyTiers() > previousSynergyTierSum)
                {
                    PlaySound(SynergyUnlockAudioKey);
                }
            }
            else
            {
                PlaySound(UiCancelAudioKey);
            }

            RefreshView();
        }

        private void OnRefreshShopClicked()
        {
            if (!CanChangeCampaign)
                return;
            bool refreshed = Session.TryRefreshShop(out _);
            if (refreshed) TriggerAutoSave();
            PlaySound(refreshed ? ShopRerollAudioKey : UiCancelAudioKey);
            RefreshView();
        }

        private void OnExpandBagClicked()
        {
            if (!CanChangeCampaign)
                return;
            bool expanded = Session.TryExpandBag(out _);
            if (expanded) TriggerAutoSave();
            PlaySound(expanded ? UiConfirmAudioKey : UiCancelAudioKey);
            RefreshView();
        }

        private void OnAutoMergeClicked()
        {
            if (!CanChangeCampaign)
                return;
            int merges = Session.AutoMergeAll();
            if (merges > 0) TriggerAutoSave();
            PlaySound(merges > 0 ? SynergyUnlockAudioKey : UiCancelAudioKey);
            RefreshView();
        }

        private void OnAutoPlaceReserveClicked()
        {
            if (!CanChangeCampaign)
                return;

            int previousSynergyTierSum = SumActiveSynergyTiers();
            int placed = Session.AutoPlaceReserveToBag();
            if (placed > 0)
            {
                GrantPurchasedItemsToLiveBackpack(forcePlaceOnGrid: true);
                TriggerAutoSave();
                PlaySound(UiConfirmAudioKey);
                if (SumActiveSynergyTiers() > previousSynergyTierSum)
                {
                    PlaySound(SynergyUnlockAudioKey);
                }
            }
            else
            {
                PlaySound(UiCancelAudioKey);
            }

            RefreshView();
        }

        private void OnSellReserveClicked()
        {
            if (!CanChangeCampaign)
                return;

            bool sold = Session.TrySellAllReserve(out _, out _);
            if (sold)
            {
                TriggerAutoSave();
                PlaySound(ShopBuyAudioKey);
            }
            else
            {
                PlaySound(UiCancelAudioKey);
            }

            RefreshView();
        }

        private void OnDeployStageClicked()
        {
            DeploySelectedStage();
        }

        private void OnUpgradeTalentClicked(BBadsTalentKind kind)
        {
            if (!CanChangeCampaign)
                return;
            bool upgraded = Session.TryUpgradeTalent(kind, out _);
            if (upgraded) TriggerAutoSave();
            PlaySound(upgraded ? SynergyUnlockAudioKey : UiCancelAudioKey);
            RefreshView();
        }

        private void OnSaveClicked()
        {
            if (loadingProgress || leavingBattle)
                return;

            PlaySound(UiConfirmAudioKey);
            if (Session.CanPersist)
                TriggerAutoSave();
            else if (!string.IsNullOrEmpty(saveDirectory))
                _ = LoadProgressAsync();
        }

        private void TriggerAutoSave() => _ = SaveProgressAsync();

        private void ApplyLiveBattleDeployment(bool arrangeOpeningPair)
        {
            ResetBossFocus();
            clearFinishedBattle = false;
            liveCombatSpawner?.ResetBattle();
            BBadsCombatStatsSnapshot snapshot = Session.GetEffectiveCombatSnapshot();

            if (livePlayerBase != null)
            {
                livePlayerBase.ApplyCampaignHullBonus(
                    snapshot.BaseHullMax,
                    BBadsCampaignRules.BaseHullPoints,
                    refillHealth: true);
            }

            liveBackpack?.ResetRuntime();
            grantedInventoryVersions.Clear();

            GrantPurchasedItemsToLiveBackpack(queueForPreparation: arrangeOpeningPair);
        }

        private int GrantPurchasedItemsToLiveBackpack(bool forcePlaceOnGrid = false, bool queueForPreparation = false)
        {
            if (liveBackpack == null || Session == null)
            {
                return 0;
            }

            int grantedNow = 0;
            IReadOnlyList<BBadsOwnedItem> items = Session.Inventory;
            for (int i = 0; i < items.Count; i++)
            {
                BBadsOwnedItem owned = items[i];
                if (owned == null || owned.InReserve)
                {
                    continue;
                }

                if (grantedInventoryVersions.TryGetValue(owned.InstanceId, out int grantedTier) &&
                    grantedTier >= owned.EvolutionTier)
                {
                    continue;
                }

                string liveItemId = ResolveLiveBackpackItemId(owned.ItemId, owned.EvolutionTier);
                bool placed = !queueForPreparation && (forcePlaceOnGrid || !queueShopItems) &&
                    liveBackpack.TryGrantBonusItem(liveItemId, out _);
                if (placed || liveBackpack.TryQueueBonusItem(liveItemId))
                {
                    grantedInventoryVersions[owned.InstanceId] = owned.EvolutionTier;
                    grantedNow++;
                    LiveGrantedItemCount++;
                }
            }

            return grantedNow;
        }

        private static string ResolveLiveBackpackItemId(string shopItemId, int evolutionTier)
        {
            if (string.IsNullOrWhiteSpace(shopItemId))
            {
                return string.Empty;
            }

            int baseLevel = Math.Clamp(evolutionTier, 1, 4);
            int boostedLevel = Math.Clamp(evolutionTier + 1, 1, 4);

            switch (shopItemId.Trim().ToLowerInvariant())
            {
                case "fish_tide":
                    return "Fish" + baseLevel;
                case "fish_koi":
                case "abyss_leviathan":
                    return "Fish" + boostedLevel;
                case "cat_stray":
                    return "CatStray" + baseLevel;
                case "cat_gangster":
                    return "CatGangster" + baseLevel;
                case "alchemist_sovereign":
                    return "CatGangster" + boostedLevel;
                case "cat_baseball":
                case "iron_crate":
                    return "CatBaseball" + baseLevel;
                case "aegis_bell":
                case "citadel_bulkhead":
                    return "CatBaseball" + boostedLevel;
                case "cat_grenade":
                case "venom_flask":
                    return "CatGrenade" + baseLevel;
                case "plague_vial":
                    return "CatGrenade" + boostedLevel;
                case "cat_rocket":
                    return "CatRocket" + baseLevel;
                case "tempest_admiral":
                    return "CatRocket" + boostedLevel;
                default:
                    return shopItemId;
            }
        }

        private void OnLiveScenarioCompleted()
        {
            if (!isCampaignStageActive || Session == null || !Session.HasActiveRun)
            {
                return;
            }
            if (livePlayerBase != null && !livePlayerBase.IsAlive)
            {
                return;
            }
            if (Session.CurrentStage.IsBossStage && !campaignBossDefeated)
            {
                FinishStageDefeat(bossEscaped: true);
                return;
            }

            isCampaignStageActive = false;
            clearFinishedBattle = true;
            ResetBossFocus();
            BBadsStageDefinition clearedStage = Session.CurrentStage;
            float remainingHullRatio = livePlayerBase != null ? livePlayerBase.HealthRatio : 1f;
            int stars = BBadsCampaignRules.ComputeClearStars(clearedStage.StageNumber, remainingHullRatio);
            int goldEarned = Session.CompleteStageVictory(remainingHullRatio);
            UpdateChargeHazard();
            SelectedStageNumber = Session.CurrentStageNumber;
            allowToastWhileCollapsed = true;
            PlaySound(VictoryFanfareAudioKey);
            BBadsStageDefinition nextStage = BBadsCampaignRules.GetStage(Session.CurrentStageNumber);
            string postStageBody = string.IsNullOrEmpty(Session.LastEndlessMilestoneSummary)
                ? string.Format(CultureInfo.InvariantCulture, "Next: {0}", nextStage.StageTitle)
                : string.Format(
                    CultureInfo.InvariantCulture,
                    "<color=#FFE066>{0}</color>\nNext: {1}",
                    Session.LastEndlessMilestoneSummary,
                    nextStage.StageTitle);
            ShowPostStageBanner(
                victory: true,
                title: string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} Cleared! {1} · +{2}g",
                    FormatStageLabel(clearedStage),
                    FormatStarsBadge(stars, clearedStage.MaxStars),
                    goldEarned),
                body: postStageBody,
                buttonCaption: "Open Shop / Next");
            pendingAutoOpenDelay = 1.35f;
            RefreshView();
            TriggerAutoSave();
        }

        private void OnLivePlayerBaseDestroyed()
        {
            if (!isCampaignStageActive || Session == null || !Session.HasActiveRun)
            {
                return;
            }
            FinishStageDefeat(bossEscaped: false);
        }

        private void FinishStageDefeat(bool bossEscaped)
        {
            isCampaignStageActive = false;
            clearFinishedBattle = true;
            ResetBossFocus();
            BBadsStageDefinition failedStage = Session.CurrentStage;
            Session.CompleteStageDefeat();
            UpdateChargeHazard();
            allowToastWhileCollapsed = true;
            PlaySound(UiCancelAudioKey);
            ShowPostStageBanner(
                victory: false,
                title: bossEscaped ? "Boss Escaped" :
                    string.Format(CultureInfo.InvariantCulture, "Base Fallen at {0}", FormatStageLabel(failedStage)),
                body: bossEscaped ? "Focus cats in range to bring down the boss before time runs out." :
                    string.Format(CultureInfo.InvariantCulture, "Tip: {0}", BBadsCampaignRules.GetStageCounterHint(failedStage)),
                buttonCaption: "Open Shop / Next");
            pendingAutoOpenDelay = 1.35f;
            RefreshView();
            TriggerAutoSave();
        }

        private void OnLiveActorSpawned(CombatActor actor)
        {
            if (!isCampaignStageActive || !Session.CurrentStage.IsBossStage || campaignBoss != null ||
                actor.Camp != UnitCamp.Enemy ||
                !string.Equals(actor.Definition.id, Session.CurrentStage.BossUnitId, StringComparison.OrdinalIgnoreCase))
                return;

            campaignBoss = actor;
            campaignBoss.HealthChanged += OnCampaignBossHealthChanged;
        }

        private void OnCampaignBossHealthChanged(float health, float _)
        {
            if (health > 0f)
                return;
            campaignBossDefeated = true;
            campaignBoss.HealthChanged -= OnCampaignBossHealthChanged;
            campaignBoss = null;
            if (liveCombatWorld != null)
                liveCombatWorld.FocusedBoss = null;
        }

        private void OnBossFocusClicked()
        {
            if (campaignBoss == null || !campaignBoss.IsAlive || liveCombatWorld == null || IsOverlayOpen || leavingBattle)
                return;
            focusBoss = !focusBoss;
            liveCombatWorld.FocusedBoss = focusBoss ? campaignBoss : null;
            displayedBossHealth = -1;
            UpdateBossFocus();
        }

        private void UpdateBossFocus()
        {
            if (!isCampaignStageActive || !Session.CurrentStage.IsBossStage || liveScenarioRunner == null)
                return;

            ScenarioDefinition scenario = liveScenarioRunner.Scenario;
            float elapsed = liveScenarioRunner.Elapsed;
            bool overtime = elapsed >= scenario.CampaignWaveDuration;
            if (overtime && campaignBossDefeated)
            {
                liveScenarioRunner.Pause();
                OnLiveScenarioCompleted();
                return;
            }

            bool visible = campaignBoss != null && campaignBoss.IsAlive && !IsOverlayOpen;
            if (bossFocusButton.gameObject.activeSelf != visible)
                bossFocusButton.gameObject.SetActive(visible);
            if (!visible)
                return;

            int health = Mathf.CeilToInt(campaignBoss.CurrentHealth);
            int seconds = overtime ? Mathf.CeilToInt(scenario.Duration - elapsed) : -1;
            if (health == displayedBossHealth && seconds == displayedBossSeconds)
                return;

            displayedBossHealth = health;
            displayedBossSeconds = seconds;
            string command = focusBoss ? "Boss Focus On" : "Focus Boss";
            bossFocusLabel.text = overtime ? $"{command} · {health} HP · {seconds}s" : $"{command} · {health} HP";
        }

        private void ResetBossFocus()
        {
            if (campaignBoss != null)
                campaignBoss.HealthChanged -= OnCampaignBossHealthChanged;
            campaignBoss = null;
            campaignBossDefeated = false;
            focusBoss = false;
            displayedBossHealth = -1;
            displayedBossSeconds = -1;
            if (liveCombatWorld != null)
                liveCombatWorld.FocusedBoss = null;
            if (bossFocusButton != null)
                bossFocusButton.gameObject.SetActive(false);
        }

        private static string FormatStageLabel(BBadsStageDefinition stage)
        {
            if (stage == null)
            {
                return "Stage 1-1";
            }

            if (stage.IsEndless)
            {
                int endlessWave = Math.Max(1, stage.StageNumber - BBadsCampaignRules.CampaignStageCount);
                return string.Format(CultureInfo.InvariantCulture, "Endless {0}", endlessWave);
            }

            int stageInChapter = ((stage.StageNumber - 1) % BBadsCampaignRules.StagesPerChapter) + 1;
            return string.Format(CultureInfo.InvariantCulture, "Stage {0}-{1}", stage.Chapter, stageInChapter);
        }

        private static string FormatStarsBadge(int stars, int maxStars)
        {
            int clampedMax = Math.Max(1, maxStars);
            int clampedStars = Math.Clamp(stars, 0, clampedMax);
            return new string('★', clampedStars) + new string('☆', clampedMax - clampedStars);
        }

        private void UnbindLiveBattleEvents()
        {
            ResetBossFocus();
            if (liveCombatSpawner != null)
                liveCombatSpawner.ActorSpawned -= OnLiveActorSpawned;
            if (liveBackpack != null)
                liveBackpack.PlacementCompleted -= OnStarterPlacementCompleted;
            if (liveScenarioRunner != null)
            {
                liveScenarioRunner.Completed -= OnLiveScenarioCompleted;
            }
            if (livePlayerBase != null)
            {
                livePlayerBase.Destroyed -= OnLivePlayerBaseDestroyed;
            }
        }

        private int SumActiveSynergyTiers()
        {
            if (Session == null || Session.ActiveSynergies == null)
            {
                return 0;
            }

            int total = 0;
            IReadOnlyList<BBadsSynergyBonus> synergies = Session.ActiveSynergies;
            for (int i = 0; i < synergies.Count; i++)
            {
                if (synergies[i].IsActive)
                {
                    total += synergies[i].ActiveTier;
                }
            }
            return total;
        }

        private void PlaySound(string resourceKey)
        {
            if (isDestroyed || string.IsNullOrWhiteSpace(resourceKey))
            {
                return;
            }

            if (soundPlayer == null)
            {
                soundPlayer = new UnityUiSoundPlayer(transform);
            }

            soundPlayer.PlayOneShot(resourceKey);
        }

        private void AddSmallButton(RectTransform parent, string name, string caption, float width, UnityAction click)
        {
            Button button = CreateButton(parent, name, caption, click, out Text label);
            label.fontSize = Math.Max(12, Theme.CaptionFontSize - 2);
            AddLayoutElement(button.gameObject, preferredWidth: width, preferredHeight: 34f);
        }

        private Button CreateButton(RectTransform parent, string name, string caption, UnityAction onClick, out Text label)
        {
            GameObject obj = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            RectTransform rect = (RectTransform)obj.transform;
            rect.SetParent(parent, false);

            Image image = obj.GetComponent<Image>();
            image.color = Color.white;

            Button button = obj.GetComponent<Button>();
            button.targetGraphic = image;
            button.colors = Theme.ToButtonColorBlock();
            if (onClick != null)
            {
                button.onClick.AddListener(onClick);
            }

            label = CreateText(rect, "Label", caption, Theme.CaptionFontSize, TextAnchor.MiddleCenter, Theme.TextPrimary.ToColor());
            StretchFull(label.rectTransform, 4f, 2f);
            label.raycastTarget = false;
            return button;
        }

        private Text CreateText(RectTransform parent, string name, string content, int fontSize, TextAnchor alignment, Color color)
        {
            GameObject obj = new GameObject(name, typeof(RectTransform), typeof(Text));
            RectTransform rect = (RectTransform)obj.transform;
            rect.SetParent(parent, false);

            Text text = obj.GetComponent<Text>();
            text.font = uiFont;
            text.fontSize = fontSize;
            text.alignment = alignment;
            text.color = color;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.text = content;
            return text;
        }

        private RectTransform CreateHorizontalRow(RectTransform parent, string name, float height, float spacing)
        {
            GameObject obj = new GameObject(name, typeof(RectTransform));
            RectTransform rect = (RectTransform)obj.transform;
            rect.SetParent(parent, false);

            HorizontalLayoutGroup layout = obj.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = spacing;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = true;

            AddLayoutElement(obj, preferredHeight: height);
            return rect;
        }

        private RectTransform CreatePanelSection(RectTransform parent, string name, float preferredHeight)
        {
            GameObject obj = new GameObject(name, typeof(RectTransform), typeof(Image));
            RectTransform rect = (RectTransform)obj.transform;
            rect.SetParent(parent, false);
            obj.GetComponent<Image>().color = Theme.PanelSurface.ToColor();
            AddLayoutElement(obj, preferredHeight: preferredHeight);
            return rect;
        }

        private static void AddLayoutElement(GameObject obj, float preferredWidth = -1f, float preferredHeight = -1f, float flexibleWidth = -1f)
        {
            LayoutElement element = obj.AddComponent<LayoutElement>();
            if (preferredWidth >= 0f)
            {
                element.preferredWidth = preferredWidth;
            }
            if (preferredHeight >= 0f)
            {
                element.preferredHeight = preferredHeight;
            }
            if (flexibleWidth >= 0f)
            {
                element.flexibleWidth = flexibleWidth;
            }
        }

        private static void StretchFull(RectTransform rect, float padX = 0f, float padY = 0f)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(padX, padY);
            rect.offsetMax = new Vector2(-padX, -padY);
        }

        private static Font ResolveUiFont()
        {
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null)
            {
                font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            }
            return font;
        }
    }
}
