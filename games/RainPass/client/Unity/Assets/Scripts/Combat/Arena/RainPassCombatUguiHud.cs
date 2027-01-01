using System;
using System.Collections.Generic;
using System.Text;
using AwithGameFrame.Extensions.Presentation;
using AwithGameFrame.Gameplay.Effects;
using AwithGameFrame.Unity.Audio;
using AwithGameFrame.Unity.Presentation;
using Test.Application.Combat;
using Test.Domain.Combat;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Test.Client.Combat
{
    internal sealed class RainPassCombatUguiHud : IDisposable
    {
        private const int MaxStatusBadges = 4;
        private const int MaxSecondaryEnemyBars = 3;

        internal const string SoundConfirm = "Audio/Generated/ui_confirm";
        internal const string SoundCancel = "Audio/Generated/ui_cancel";
        internal const string SoundSynergyUnlock = "Audio/Generated/synergy_unlock";
        internal const string SoundVictoryFanfare = "Audio/Generated/victory_fanfare";
        internal const string SoundDeflectClang = "Audio/Generated/deflect_clang";

        private static readonly UiThemeTokens Theme = UiThemeTokens.CreateDefault();
        private static readonly Color SurfaceColor = new Color(0.05f, 0.07f, 0.10f, 0.78f);
        private static readonly Color ElevatedColor = new Color(0.09f, 0.11f, 0.15f, 0.88f);
        private static readonly Color ScrimColor = new Color(0.03f, 0.04f, 0.07f, 0.72f);
        private static readonly Color InkColor = new Color(0.95f, 0.92f, 0.86f, 1f);
        private static readonly Color MutedColor = new Color(0.70f, 0.74f, 0.78f, 1f);
        private static readonly Color AccentColor = new Color(0.92f, 0.74f, 0.38f, 1f);
        private static readonly Color DangerColor = new Color(0.88f, 0.28f, 0.22f, 1f);
        private static readonly Color AmberColor = new Color(0.96f, 0.76f, 0.36f, 1f);
        private static readonly Color BarTrackColor = new Color(0.05f, 0.06f, 0.09f, 0.92f);
        private static readonly Color HealthFillColor = new Color(0.78f, 0.24f, 0.20f, 1f);
        private static readonly Color BossHealthColor = new Color(0.88f, 0.24f, 0.20f, 1f);

        private readonly RainPassAdventureSession adventure;
        private readonly Action<AdventureRegionId> onRegionSelected;
        private readonly Action onLoadoutChanged;
        private readonly Action onEncounterPrimary;
        private readonly Action onLeaveAdventure;
        private readonly Action onSkipDefensePractice;
        private readonly Func<bool> canShortcutToBoss;
        private readonly Action onShortcutToBoss;
        private readonly Font font;
        private readonly UnityUiSoundPlayer uiSound;
        private readonly Dictionary<string, Sprite> charmIconCache = new Dictionary<string, Sprite>(StringComparer.Ordinal);
        private readonly StringBuilder challengeBadgeBuilder = new StringBuilder(64);

        private GameObject canvasRoot;
        private GameObject ownedEventSystem;
        private RectTransform safeAreaRoot;

        // Top-Left Region Header
        private RectTransform regionHeaderPanel;
        private Text regionTitleText;
        private Text regionSubtitleText;
        private Text objectiveText;
        private Text progressMetaText;
        private GameObject challengeBadgeRoot;
        private Image challengeBadgeBg;
        private Text challengeBadgeText;

        // Top-Center Boss / Target Multi-Phase Bar
        private GameObject bossPanel;
        private Text bossNameText;
        private Text bossPhaseText;
        private GameObject bossPhasePipsRoot;
        private readonly Image[] bossPhasePipBgs = new Image[3];
        private readonly Text[] bossPhasePipLabels = new Text[3];
        private RectTransform bossHealthFill;
        private RectTransform bossPostureFill;
        private Image bossPostureImage;
        private RectTransform bossPhase2Tick;
        private RectTransform bossPhase3Tick;

        // Top-Right Notification Toast
        private GameObject toastPanel;
        private Image toastAccentBar;
        private Text toastTitleText;
        private Text toastBodyText;

        // Bottom-Left Player Bars, Weapon & Status
        private RectTransform playerHealthFill;
        private Text playerHealthText;
        private RectTransform playerPostureFill;
        private Image playerPostureImage;
        private Text playerPostureStateText;
        private Text weaponBadgeText;
        private Text cooldownStripText;
        private readonly GameObject[] statusBadgeRoots = new GameObject[MaxStatusBadges];
        private readonly Text[] statusBadgeLabels = new Text[MaxStatusBadges];
        private readonly Image[] statusBadgeAccents = new Image[MaxStatusBadges];
        private GameObject deflectStreakRoot;
        private Image deflectStreakBg;
        private Image deflectStreakAccent;
        private Text deflectStreakText;
        private GameObject shadowStepRoot;
        private Text shadowStepText;
        private GameObject lowHpTonicRoot;
        private CanvasGroup lowHpTonicGroup;
        private Image lowHpTonicBg;
        private Text lowHpTonicText;
        private GameObject postureCriticalRoot;
        private CanvasGroup postureCriticalGroup;
        private Image postureCriticalBg;

        // Center Impact Banner, Title Banner, Finish Hold & Reticles
        private GameObject impactBannerRoot;
        private Text impactBannerText;
        private GameObject titleBannerRoot;
        private CanvasGroup titleBannerGroup;
        private Image titleBannerAccent;
        private Text titleBannerHeading;
        private Text titleBannerSubtitle;
        private float titleBannerElapsed;
        private float titleBannerDuration;
        private GameObject finishPromptRoot;
        private RectTransform finishHoldFill;
        private GameObject lockReticleRoot;
        private RectTransform lockReticleRect;
        private readonly List<Image> lockReticleImages = new List<Image>(6);
        private GameObject bowCrosshairRoot;
        private GameObject windupRoot;
        private Text windupLabel;
        private RectTransform windupFill;
        private Image windupFillImage;
        private Image windupSweetSpotImage;
        private Image windupSweetSpotStart;
        private Image windupSweetSpotEnd;

        // Damage Vignette & Hit Confirm Pulse
        private CanvasGroup damageVignetteGroup;
        private float damageVignetteAlpha;
        private CanvasGroup hitConfirmGroup;
        private readonly List<Image> hitConfirmImages = new List<Image>(4);
        private float hitConfirmRemaining;
        private float hitConfirmDuration = .18f;
        private int lastPlayerHealth = -1;

        // World-Projected Secondary Enemy Bars (Unlocked Courtyard Foes)
        private readonly SecondaryEnemyBar[] secondaryEnemyBars = new SecondaryEnemyBar[MaxSecondaryEnemyBars];

        // Dynamic Controls Prompt
        private Text controlLine1Text;
        private Text controlLine2Text;
        private Text controlLine3Text;
        private bool? lastHasPad;

        private GameObject encounterMenuRoot;
        private Text encounterTitle;
        private Text encounterDetail;
        private GameObject encounterPerformanceRoot;
        private Text encounterPerformanceText;
        private Text encounterSaveStatus;
        private Button encounterPrimary;
        private Text encounterPrimaryLabel;
        private Button victoryAscendNgPlusButton;
        private Text victoryAscendNgPlusLabel;
        private Button encounterBack;
        private Text encounterBackLabel;
        private Button skipDefensePractice;

        // Drawer Toggle & Campfire/Charms Drawer
        private Text drawerToggleLabel;
        private Button drawerToggle;
        private Button closeDrawerButton;
        private Button shortcutButton;
        private Text shortcutButtonLabel;
        private GameObject drawerOverlayRoot;
        private Text drawerHeaderMetaText;
        private Text drawerStatsSummaryText;
        private Button upgradeCampfireButton;
        private Text upgradeCampfireLabel;
        private Button ascendNgPlusButton;
        private Text ascendNgPlusLabel;
        private readonly List<DrawerItemBinding> regionButtons = new List<DrawerItemBinding>();
        private readonly List<DrawerItemBinding> charmButtons = new List<DrawerItemBinding>();
        private readonly List<DrawerItemBinding> techniqueButtons = new List<DrawerItemBinding>();
        private readonly List<DrawerItemBinding> affixButtons = new List<DrawerItemBinding>();
        private readonly List<DrawerItemBinding> presetButtons = new List<DrawerItemBinding>(3);
        private RainPassBuildPresetId? activePreset;

        private bool disposed;
        private bool visible;
        private bool drawerOpen;

        internal RainPassCombatUguiHud(
            Transform owner,
            RainPassAdventureSession adventureSession,
            Action<AdventureRegionId> regionSelectedCallback,
            Action loadoutChangedCallback,
            Action encounterPrimaryCallback,
            Action leaveAdventureCallback,
            Action skipDefensePracticeCallback,
            Func<bool> canShortcutToBossCallback,
            Action shortcutToBossCallback)
        {
            adventure = adventureSession ?? throw new ArgumentNullException(nameof(adventureSession));
            onRegionSelected = regionSelectedCallback;
            onLoadoutChanged = loadoutChangedCallback;
            onEncounterPrimary = encounterPrimaryCallback;
            onLeaveAdventure = leaveAdventureCallback;
            onSkipDefensePractice = skipDefensePracticeCallback;
            canShortcutToBoss = canShortcutToBossCallback;
            onShortcutToBoss = shortcutToBossCallback;
            font = ResolveFont();
            uiSound = new UnityUiSoundPlayer(owner);

            BuildCanvas(owner);
            BuildDamageVignetteAndHitConfirm();
            BuildTopLeftRegionHeader();
            BuildTopCenterBossBar();
            BuildTopRightToast();
            BuildBottomLeftPlayerHud();
            BuildCenterIndicators();
            BuildSecondaryEnemyBars();
            BuildBottomRightControls();
            BuildCampfireDrawer();
            BuildEncounterMenu();

            SetVisible(false);
        }

        internal bool IsVisible => visible && !disposed;
        internal bool IsDrawerOpen => drawerOpen && visible && !disposed;

        internal void SetVisible(bool show)
        {
            if (disposed || canvasRoot == null) return;
            visible = show;
            if (!show)
            {
                drawerOpen = false;
                damageVignetteAlpha = 0f;
                hitConfirmRemaining = 0f;
                titleBannerDuration = 0f;
                lastPlayerHealth = -1;
                if (damageVignetteGroup != null) damageVignetteGroup.alpha = 0f;
                if (hitConfirmGroup != null) hitConfirmGroup.alpha = 0f;
                if (titleBannerRoot != null) titleBannerRoot.SetActive(false);
                if (deflectStreakRoot != null) deflectStreakRoot.SetActive(false);
                if (shadowStepRoot != null) shadowStepRoot.SetActive(false);
                if (lowHpTonicRoot != null) lowHpTonicRoot.SetActive(false);
                if (postureCriticalRoot != null) postureCriticalRoot.SetActive(false);
                if (encounterMenuRoot != null) encounterMenuRoot.SetActive(false);
                if (ownedEventSystem != null) ownedEventSystem.SetActive(false);
            }
            else if (ownedEventSystem != null && EventSystem.current == null)
            {
                ownedEventSystem.SetActive(true);
            }
            canvasRoot.SetActive(show);
            if (drawerOverlayRoot != null) drawerOverlayRoot.SetActive(show && drawerOpen);
        }

        internal void ShowTitleBanner(string heading, string subtitle, Color accent, float duration = 2.8f)
        {
            if (disposed || titleBannerRoot == null) return;
            SetText(titleBannerHeading, heading ?? "");
            SetText(titleBannerSubtitle, subtitle ?? "");
            if (titleBannerAccent != null) titleBannerAccent.color = accent;
            titleBannerElapsed = 0f;
            titleBannerDuration = Mathf.Max(.6f, duration);
            titleBannerRoot.SetActive(true);
            if (titleBannerGroup != null) titleBannerGroup.alpha = 0f;
        }

        internal void TriggerDamageVignette(float intensity = 0.72f)
        {
            if (disposed) return;
            damageVignetteAlpha = Mathf.Clamp01(Mathf.Max(damageVignetteAlpha, intensity));
        }

        internal void TriggerHitConfirm(Color color, float duration = 0.18f)
        {
            if (disposed) return;
            hitConfirmDuration = Mathf.Max(.08f, duration);
            hitConfirmRemaining = hitConfirmDuration;
            for (int i = 0; i < hitConfirmImages.Count; i++)
                hitConfirmImages[i].color = color;
        }

        internal void SetDrawerOpen(bool open, bool playSound = false)
        {
            if (disposed || !visible) return;
            bool changed = drawerOpen != open;
            drawerOpen = open;
            if (drawerOverlayRoot != null) drawerOverlayRoot.SetActive(drawerOpen);
            if (drawerOpen)
            {
                RefreshDrawer();
                if (changed) SetMenuFocus(closeDrawerButton);
            }
            if (drawerToggleLabel != null)
                drawerToggleLabel.text = drawerOpen ? "CLOSE CAMPFIRE  [TAB]" : "CAMPFIRE & CHARMS  [TAB]";
            if (playSound && changed)
                PlaySound(open ? SoundConfirm : SoundCancel, open ? 0.65f : 0.55f);
        }

        internal void ToggleDrawer() => SetDrawerOpen(!drawerOpen, playSound: true);

        internal void PlaySound(string resourceKey, float volume = 0.72f)
        {
            if (disposed) return;
            uiSound?.PlayOneShot(resourceKey, volume);
        }

        internal void SetAudioMix(float effectsGain, float ambientGain, bool muted = false)
        {
            if (disposed) return;
            uiSound?.SetMix(effectsGain, ambientGain, muted);
        }

        internal void ReleaseAudio()
        {
            uiSound?.ReleaseSources();
        }

        internal void Refresh(CombatRun run, PassSpace space, Camera lens, string impactCue, Color impactColor, float delta)
        {
            if (disposed || !visible || run == null) return;

            AdventureRegionSpec region = RainPassAdventureRules.GetRegion(adventure.CurrentRegion);
            AdventureCombatBalance balance = adventure.ComputeCombatBalance();

            RefreshHeader(run, region);
            RefreshPlayerBars(run, balance);
            RefreshBossBar(run, region);
            RefreshStatusBadges();
            RefreshToast();
            RefreshCenterIndicators(run, space, lens, impactCue, impactColor);
            RefreshSecondaryEnemyBars(run, space, lens);
            RefreshOverlays(delta);
            RefreshControlPrompts();
            drawerToggle.gameObject.SetActive(run.PracticeStage == AdventurePracticeStage.None);

            if (drawerOpen) RefreshDrawer();
        }

        internal void RefreshEncounterMenu(CombatRun run, AdventureClearSummary clear,
            bool saving, bool saveFailed, bool hosted, string retryTip)
        {
            if (run == null) return;
            RunStatus status = run.Status;
            AdventurePracticeStage practice = run.PracticeStage;
            bool practiceComplete = practice == AdventurePracticeStage.Complete;
            bool show = practiceComplete || status is RunStatus.Paused or RunStatus.Defeated or RunStatus.Victory;
            if (!show)
            {
                encounterMenuRoot.SetActive(false);
                if (drawerOpen && EventSystem.current?.currentSelectedGameObject == null) SetMenuFocus(closeDrawerButton);
                return;
            }

            bool opening = !encounterMenuRoot.activeSelf;
            encounterMenuRoot.SetActive(true);
            encounterBackLabel.text = saveFailed
                ? "Leave without saving"
                : hosted ? "Back to Showcase" : "Route selection";
            encounterBack.interactable = !saving;
            skipDefensePractice.gameObject.SetActive(status == RunStatus.Paused &&
                practice is AdventurePracticeStage.Guard or AdventurePracticeStage.Dodge);
            encounterSaveStatus.text = saving ? "Saving adventure progress…" : saveFailed ? "Adventure progress could not be saved." : "";

            bool showPerformance = !practiceComplete && status is RunStatus.Defeated or RunStatus.Victory;
            encounterPerformanceRoot.SetActive(showPerformance);
            if (showPerformance)
            {
                string rank = RainPassAdventureSession.EvaluateCombatRank(
                    run.RunDeflectCount, run.RunFinishCount, run.RunBowInterruptCount, run.RunDamageTaken,
                    run.RunPerfectDodgeCount);
                SetText(encounterPerformanceText,
                    $"Rank {rank}  |  Deflects: {run.RunDeflectCount}  |  Perfect Dodges: {run.RunPerfectDodgeCount}  |  Finishes: {run.RunFinishCount}  |  Bow Interrupts: {run.RunBowInterruptCount}  |  Dmg Taken: {run.RunDamageTaken}");
                encounterPerformanceText.color = rank == "S" ? AmberColor
                    : rank == "A" ? AccentColor
                    : rank == "B" ? InkColor
                    : new Color(0.95f, 0.56f, 0.43f, 1f);
            }

            encounterPrimary.gameObject.SetActive(true);
            victoryAscendNgPlusButton.gameObject.SetActive(false);

            switch (status)
            {
                case RunStatus.Fighting when practiceComplete:
                    encounterTitle.text = "Defense practice complete";
                    encounterDetail.text = "You defended against a strike and dodged another. Face the scouts in the courtyard.";
                    encounterPrimaryLabel.text = saveFailed ? "Retry save" : "Enter courtyard";
                    encounterPrimary.interactable = !saving;
                    break;
                case RunStatus.Paused:
                    encounterTitle.text = "Adventure paused";
                    encounterDetail.text = skipDefensePractice.gameObject.activeSelf
                        ? "Resume defense practice or proceed to live combat." : "Resume from your current position.";
                    encounterPrimaryLabel.text = "Resume";
                    encounterPrimary.interactable = true;
                    break;
                case RunStatus.Defeated:
                    encounterTitle.text = "Defeated";
                    SetText(encounterDetail, retryTip ?? "Retry this checkpoint with restored tonics and cooled-down techniques.");
                    encounterPrimaryLabel.text = "Retry checkpoint";
                    encounterPrimary.interactable = true;
                    break;
                case RunStatus.Victory:
                    if (clear == null) return;
                    UpdateVictoryMenu(clear, saving, saveFailed);
                    break;
            }

            Button activePrimary = victoryAscendNgPlusButton.gameObject.activeSelf
                ? victoryAscendNgPlusButton
                : encounterPrimary;
            var selected = EventSystem.current?.currentSelectedGameObject;
            if (opening || selected == null || !selected.transform.IsChildOf(encounterMenuRoot.transform) ||
                !selected.activeInHierarchy ||
                selected.TryGetComponent<Button>(out var button) && !button.interactable)
            {
                SetMenuFocus(activePrimary.interactable ? activePrimary : encounterBack);
            }
        }

        private void UpdateVictoryMenu(AdventureClearSummary clear, bool saving, bool saveFailed)
        {
            AdventureRegionSpec region = RainPassAdventureRules.GetRegion(clear.RegionId);
            encounterTitle.text = region.Name + " cleared";
            string detail = $"+{clear.SealsAwarded} Seals";
            if (clear.UnlockedCharmId != null) detail += $"   ·   {RainPassAdventureRules.FindCharm(clear.UnlockedCharmId).Name}";
            if (clear.UnlockedTechniqueId != null) detail += $"   ·   {RainPassAdventureRules.FindTechnique(clear.UnlockedTechniqueId).Name}";
            if (clear.UnlockedNextRegion.HasValue)
                detail += $"\n{RainPassAdventureRules.GetRegion(clear.UnlockedNextRegion.Value).Name} unlocked";
            bool hasNext = RainPassAdventureRules.TryGetNextRegion(clear.RegionId, out AdventureRegionId next);
            bool showNgPlusButton = !hasNext && !saveFailed && adventure.CanAscendNgPlus;
            if (!hasNext && adventure.CanAscendNgPlus)
            {
                int nextTier = adventure.NgPlusTier + 1;
                detail += $"\nNG+{nextTier} Unlocked · +{nextTier * 55}% Seals · +{nextTier * 45}% Enemy HP · +{nextTier * 28}% Enemy DMG";
            }
            encounterDetail.text = detail;

            encounterPrimary.gameObject.SetActive(!showNgPlusButton);
            victoryAscendNgPlusButton.gameObject.SetActive(showNgPlusButton);
            if (showNgPlusButton)
            {
                SetText(victoryAscendNgPlusLabel, FormatNgPlusButtonLabel());
                victoryAscendNgPlusButton.interactable = !saving;
            }
            else
            {
                encounterPrimaryLabel.text = saveFailed ? "Retry save" : hasNext
                    ? $"Continue to {RainPassAdventureRules.GetRegion(next).Name}" : $"Begin NG+{adventure.NgPlusTier + 1}";
                encounterPrimary.interactable = !saving && (saveFailed || hasNext || clear.CanAscendNgPlus);
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            visible = false;
            drawerOpen = false;

            uiSound?.Dispose();
            charmIconCache.Clear();

            if (canvasRoot != null)
            {
                canvasRoot.SetActive(false);
                DestroyObject(canvasRoot);
                canvasRoot = null;
            }

            if (ownedEventSystem != null)
            {
                ownedEventSystem.SetActive(false);
                DestroyObject(ownedEventSystem);
                ownedEventSystem = null;
            }
        }

        private void BuildCanvas(Transform owner)
        {
            canvasRoot = new GameObject(
                "RainPass Combat uGUI HUD",
                typeof(RectTransform),
                typeof(Canvas),
                typeof(CanvasScaler),
                typeof(GraphicRaycaster));
            canvasRoot.transform.SetParent(owner, false);

            var canvas = canvasRoot.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 40;

            var scaler = canvasRoot.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

            var safeNode = new GameObject("SafeArea", typeof(RectTransform), typeof(UnitySafeAreaFitter));
            safeNode.transform.SetParent(canvasRoot.transform, false);
            safeAreaRoot = (RectTransform)safeNode.transform;
            StretchFill(safeAreaRoot);

        }

        private void SetMenuFocus(Button button)
        {
            if (EventSystem.current == null && ownedEventSystem == null)
            {
                ownedEventSystem = new GameObject("RainPass HUD EventSystem");
                ownedEventSystem.transform.SetParent(canvasRoot.transform, false);
                ownedEventSystem.AddComponent<EventSystem>();
                var uiModule = ownedEventSystem.AddComponent<InputSystemUIInputModule>();
                uiModule.AssignDefaultActions();
            }
            if (EventSystem.current == null && ownedEventSystem != null) ownedEventSystem.SetActive(true);
            if (button.interactable) EventSystem.current?.SetSelectedGameObject(button.gameObject);
        }

        private void BuildDamageVignetteAndHitConfirm()
        {
            var vignetteGo = new GameObject("Damage Vignette", typeof(RectTransform), typeof(CanvasGroup));
            vignetteGo.transform.SetParent(canvasRoot.transform, false);
            var vignetteRect = (RectTransform)vignetteGo.transform;
            StretchFill(vignetteRect);
            damageVignetteGroup = vignetteGo.GetComponent<CanvasGroup>();
            damageVignetteGroup.alpha = 0f;
            damageVignetteGroup.blocksRaycasts = false;
            damageVignetteGroup.interactable = false;

            Color edgeColor = new Color(0.86f, 0.14f, 0.14f, 0.42f);
            AddVignetteEdge(vignetteRect, "TopEdge", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, 44f), edgeColor);
            AddVignetteEdge(vignetteRect, "BottomEdge", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 44f), edgeColor);
            AddVignetteEdge(vignetteRect, "LeftEdge", new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(44f, 0f), edgeColor);
            AddVignetteEdge(vignetteRect, "RightEdge", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f), new Vector2(44f, 0f), edgeColor);

            var hitGo = new GameObject("Hit Confirm", typeof(RectTransform), typeof(CanvasGroup));
            hitGo.transform.SetParent(safeAreaRoot, false);
            var hitRect = (RectTransform)hitGo.transform;
            hitRect.anchorMin = new Vector2(0.5f, 0.5f);
            hitRect.anchorMax = new Vector2(0.5f, 0.5f);
            hitRect.pivot = new Vector2(0.5f, 0.5f);
            hitRect.sizeDelta = new Vector2(44f, 44f);
            hitConfirmGroup = hitGo.GetComponent<CanvasGroup>();
            hitConfirmGroup.alpha = 0f;
            hitConfirmGroup.blocksRaycasts = false;
            hitConfirmGroup.interactable = false;

            float[] angles = { 45f, -45f, 135f, -135f };
            Vector2[] offsets = { new Vector2(11f, 11f), new Vector2(-11f, 11f), new Vector2(-11f, -11f), new Vector2(11f, -11f) };
            for (int i = 0; i < 4; i++)
            {
                RectTransform tick = CreatePanel(hitRect, "Tick" + i, AmberColor,
                    new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    offsets[i], new Vector2(12f, 2.5f));
                tick.localRotation = Quaternion.Euler(0f, 0f, angles[i]);
                Image img = tick.GetComponent<Image>();
                img.raycastTarget = false;
                hitConfirmImages.Add(img);
            }
        }

        private static void AddVignetteEdge(RectTransform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 sizeDelta, Color color)
        {
            RectTransform edge = CreatePanel(parent, name, color, anchorMin, anchorMax, pivot, Vector2.zero, sizeDelta);
            edge.GetComponent<Image>().raycastTarget = false;
        }

        private void BuildTopLeftRegionHeader()
        {
            RectTransform panel = CreatePanel(safeAreaRoot, "Region Header", ElevatedColor,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(18f, -18f), new Vector2(332f, 108f));
            regionHeaderPanel = panel;

            RectTransform accent = CreatePanel(panel, "Accent", AmberColor,
                new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                Vector2.zero, new Vector2(4f, 0f));
            accent.offsetMin = Vector2.zero;
            accent.offsetMax = new Vector2(4f, 0f);

            regionTitleText = CreateText(panel, "Title", "CEDAR OUTSKIRTS", 20, FontStyle.Bold, InkColor,
                TextAnchor.MiddleLeft, new Vector2(14f, -8f), new Vector2(306f, 26f), new Vector2(0f, 1f));
            regionSubtitleText = CreateText(panel, "Subtitle", "CH.1 · GROVE OUTRIDER", 12, FontStyle.Bold, AmberColor,
                TextAnchor.MiddleLeft, new Vector2(14f, -36f), new Vector2(306f, 19f), new Vector2(0f, 1f));
            objectiveText = CreateText(panel, "Objective", "Deflect the quick cuts.", 12, FontStyle.Normal, MutedColor,
                TextAnchor.MiddleLeft, new Vector2(14f, -57f), new Vector2(306f, 22f), new Vector2(0f, 1f));
            progressMetaText = CreateText(panel, "Meta", "CAMPFIRE RK.0  ·  0 SEALS  ·  NG+0", 11, FontStyle.Bold, AccentColor,
                TextAnchor.MiddleLeft, new Vector2(14f, -83f), new Vector2(306f, 18f), new Vector2(0f, 1f));

            RectTransform challengeBadge = CreatePanel(panel, "Challenge Badge", new Color(0.28f, 0.14f, 0.07f, 0.94f),
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(14f, -106f), new Vector2(306f, 20f));
            challengeBadgeBg = challengeBadge.GetComponent<Image>();
            challengeBadgeBg.raycastTarget = false;
            challengeBadgeRoot = challengeBadge.gameObject;
            challengeBadgeText = CreateText(challengeBadge, "Challenge Badge Text", "", 10, FontStyle.Bold, AmberColor,
                TextAnchor.MiddleLeft, new Vector2(6f, 0f), new Vector2(294f, 20f), new Vector2(0f, 0.5f));
            challengeBadgeText.resizeTextForBestFit = true;
            challengeBadgeText.resizeTextMinSize = 8;
            challengeBadgeText.resizeTextMaxSize = 10;
            challengeBadgeRoot.SetActive(false);
        }

        private void BuildTopCenterBossBar()
        {
            RectTransform panel = CreatePanel(safeAreaRoot, "Boss Bar Panel", ElevatedColor,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -18f), new Vector2(460f, 76f));
            bossPanel = panel.gameObject;

            bossNameText = CreateText(panel, "Boss Name", "GROVE OUTRIDER", 16, FontStyle.Bold, InkColor,
                TextAnchor.MiddleLeft, new Vector2(14f, -8f), new Vector2(184f, 22f), new Vector2(0f, 1f));
            bossNameText.resizeTextForBestFit = true;
            bossNameText.resizeTextMinSize = 12;
            bossNameText.resizeTextMaxSize = 16;

            RectTransform pipsContainer = CreatePanel(panel, "Boss Phase Pips", new Color(0.06f, 0.09f, 0.13f, 0.85f),
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-158f, -10f), new Vector2(94f, 18f));
            pipsContainer.GetComponent<Image>().raycastTarget = false;
            bossPhasePipsRoot = pipsContainer.gameObject;
            for (int i = 0; i < 3; i++)
            {
                RectTransform pip = CreatePanel(pipsContainer, "Boss Phase Pip " + (i + 1), BarTrackColor,
                    new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                    new Vector2(2f + i * 31f, 0f), new Vector2(28f, 16f));
                Image pipBg = pip.GetComponent<Image>();
                pipBg.raycastTarget = false;
                Text pipLabel = CreateText(pip, "Label", "P" + (i + 1), 10, FontStyle.Bold, InkColor,
                    TextAnchor.MiddleCenter, Vector2.zero, new Vector2(28f, 16f), new Vector2(0.5f, 0.5f));
                bossPhasePipBgs[i] = pipBg;
                bossPhasePipLabels[i] = pipLabel;
            }
            bossPhasePipsRoot.SetActive(false);

            bossPhaseText = CreateText(panel, "Boss Phase", "PHASE I", 11, FontStyle.Bold, AmberColor,
                TextAnchor.MiddleRight, new Vector2(-14f, -8f), new Vector2(138f, 22f), new Vector2(1f, 1f));
            bossPhaseText.resizeTextForBestFit = true;
            bossPhaseText.resizeTextMinSize = 8;
            bossPhaseText.resizeTextMaxSize = 11;

            RectTransform hpTrack = CreatePanel(panel, "Boss HP Track", BarTrackColor,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -35f), new Vector2(-28f, 15f));
            bossHealthFill = CreateBarFill(hpTrack, "Boss HP Fill", BossHealthColor, out _);
            bossPhase2Tick = CreateThresholdTick(hpTrack, "Phase2 Tick", 0.65f);
            bossPhase3Tick = CreateThresholdTick(hpTrack, "Phase3 Tick", 0.30f);

            RectTransform postureTrack = CreatePanel(panel, "Boss Posture Track", BarTrackColor,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -55f), new Vector2(-28f, 10f));
            bossPostureFill = CreateBarFill(postureTrack, "Boss Posture Fill", AmberColor, out bossPostureImage);

            bossPanel.SetActive(false);
        }

        private void BuildTopRightToast()
        {
            RectTransform panel = CreatePanel(safeAreaRoot, "Notification Toast", ElevatedColor,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-18f, -18f), new Vector2(316f, 74f));
            toastPanel = panel.gameObject;

            RectTransform bar = CreatePanel(panel, "Toast Accent", AccentColor,
                new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                Vector2.zero, new Vector2(4f, 0f));
            bar.offsetMin = Vector2.zero;
            bar.offsetMax = new Vector2(4f, 0f);
            toastAccentBar = bar.GetComponent<Image>();

            toastTitleText = CreateText(panel, "Toast Title", "", 14, FontStyle.Bold, InkColor,
                TextAnchor.MiddleLeft, new Vector2(14f, -8f), new Vector2(290f, 22f), new Vector2(0f, 1f));
            toastBodyText = CreateText(panel, "Toast Body", "", 12, FontStyle.Normal, MutedColor,
                TextAnchor.UpperLeft, new Vector2(14f, -32f), new Vector2(290f, 36f), new Vector2(0f, 1f));
            toastBodyText.horizontalOverflow = HorizontalWrapMode.Wrap;

            toastPanel.SetActive(false);
        }

        private void BuildBottomLeftPlayerHud()
        {
            RectTransform panel = CreatePanel(safeAreaRoot, "Player Vitality Panel", ElevatedColor,
                new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(24f, 22f), new Vector2(368f, 126f));

            CreateText(panel, "HP Label", "VITALITY", 12, FontStyle.Bold, MutedColor,
                TextAnchor.MiddleLeft, new Vector2(14f, -10f), new Vector2(74f, 18f), new Vector2(0f, 1f));
            RectTransform hpTrack = CreatePanel(panel, "Player HP Track", BarTrackColor,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(92f, -12f), new Vector2(196f, 14f));
            playerHealthFill = CreateBarFill(hpTrack, "Player HP Fill", HealthFillColor, out _);
            playerHealthText = CreateText(panel, "HP Value", "100/100", 12, FontStyle.Bold, InkColor,
                TextAnchor.MiddleRight, new Vector2(-12f, -10f), new Vector2(68f, 18f), new Vector2(1f, 1f));

            CreateText(panel, "Posture Label", "POSTURE", 12, FontStyle.Bold, MutedColor,
                TextAnchor.MiddleLeft, new Vector2(14f, -34f), new Vector2(74f, 18f), new Vector2(0f, 1f));
            RectTransform postureTrack = CreatePanel(panel, "Player Posture Track", BarTrackColor,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(92f, -37f), new Vector2(196f, 12f));
            playerPostureFill = CreateBarFill(postureTrack, "Player Posture Fill", AmberColor, out playerPostureImage);
            playerPostureStateText = CreateText(panel, "Posture State", "READY", 11, FontStyle.Bold, MutedColor,
                TextAnchor.MiddleRight, new Vector2(-12f, -34f), new Vector2(68f, 18f), new Vector2(1f, 1f));

            weaponBadgeText = CreateText(panel, "Weapon Badge", "SWORD  ·  CRESCENT DRAW [E]", 13, FontStyle.Bold, InkColor,
                TextAnchor.MiddleLeft, new Vector2(14f, -64f), new Vector2(340f, 22f), new Vector2(0f, 1f));
            cooldownStripText = CreateText(panel, "Cooldown Strip", "TECH READY   ·   TONIC 3/3 [Q] READY", 12, FontStyle.Normal, AccentColor,
                TextAnchor.MiddleLeft, new Vector2(14f, -92f), new Vector2(340f, 20f), new Vector2(0f, 1f));

            for (int i = 0; i < MaxStatusBadges; i++)
            {
                RectTransform pill = CreatePanel(safeAreaRoot, "Status Badge " + i, SurfaceColor,
                    new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f),
                    new Vector2(24f + i * 144f, 156f), new Vector2(138f, 26f));
                RectTransform strip = CreatePanel(pill, "Accent", AccentColor,
                    new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                    Vector2.zero, new Vector2(3f, 0f));
                strip.offsetMin = Vector2.zero;
                strip.offsetMax = new Vector2(3f, 0f);
                Text label = CreateText(pill, "Label", "", 11, FontStyle.Bold, InkColor,
                    TextAnchor.MiddleLeft, new Vector2(8f, 0f), new Vector2(126f, 26f), new Vector2(0f, 0.5f));
                statusBadgeRoots[i] = pill.gameObject;
                statusBadgeAccents[i] = strip.GetComponent<Image>();
                statusBadgeLabels[i] = label;
                pill.gameObject.SetActive(false);
            }

            RectTransform streakPill = CreatePanel(safeAreaRoot, "Deflect Streak Pill", new Color(0.14f, 0.11f, 0.06f, 0.92f),
                new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(24f, 190f), new Vector2(262f, 28f));
            deflectStreakBg = streakPill.GetComponent<Image>();
            deflectStreakBg.raycastTarget = false;
            RectTransform streakAccent = CreatePanel(streakPill, "Streak Accent", AmberColor,
                new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                Vector2.zero, new Vector2(4f, 0f));
            streakAccent.offsetMin = Vector2.zero;
            streakAccent.offsetMax = new Vector2(4f, 0f);
            deflectStreakAccent = streakAccent.GetComponent<Image>();
            deflectStreakAccent.raycastTarget = false;
            deflectStreakText = CreateText(streakPill, "Deflect Streak Text", "", 11, FontStyle.Bold, AmberColor,
                TextAnchor.MiddleLeft, new Vector2(12f, 0f), new Vector2(242f, 28f), new Vector2(0f, 0.5f));
            deflectStreakText.resizeTextForBestFit = true;
            deflectStreakText.resizeTextMinSize = 9;
            deflectStreakText.resizeTextMaxSize = 11;
            deflectStreakRoot = streakPill.gameObject;
            deflectStreakRoot.SetActive(false);

            RectTransform shadowPill = CreatePanel(safeAreaRoot, "Shadow Step Pill", new Color(0.24f, 0.16f, 0.05f, 0.94f),
                new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(24f, 224f), new Vector2(286f, 28f));
            shadowPill.GetComponent<Image>().raycastTarget = false;
            RectTransform shadowAccent = CreatePanel(shadowPill, "Shadow Step Accent", new Color(1f, 0.88f, 0.40f, 1f),
                new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                Vector2.zero, new Vector2(4f, 0f));
            shadowAccent.offsetMin = Vector2.zero;
            shadowAccent.offsetMax = new Vector2(4f, 0f);
            shadowAccent.GetComponent<Image>().raycastTarget = false;
            shadowStepText = CreateText(shadowPill, "Shadow Step Text", "", 11, FontStyle.Bold, new Color(1f, 0.90f, 0.46f, 1f),
                TextAnchor.MiddleLeft, new Vector2(12f, 0f), new Vector2(266f, 28f), new Vector2(0f, 0.5f));
            shadowStepText.resizeTextForBestFit = true;
            shadowStepText.resizeTextMinSize = 8;
            shadowStepText.resizeTextMaxSize = 11;
            shadowStepRoot = shadowPill.gameObject;
            shadowStepRoot.SetActive(false);

            RectTransform lowHpPanel = CreatePanel(safeAreaRoot, "Low HP Tonic Prompt", new Color(0.36f, 0.09f, 0.09f, 0.95f),
                new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(404f, 112f), new Vector2(224f, 36f));
            lowHpTonicBg = lowHpPanel.GetComponent<Image>();
            lowHpTonicBg.raycastTarget = false;
            lowHpTonicGroup = lowHpPanel.gameObject.AddComponent<CanvasGroup>();
            lowHpTonicGroup.alpha = 1f;
            lowHpTonicGroup.blocksRaycasts = false;
            lowHpTonicGroup.interactable = false;
            RectTransform lowHpAccent = CreatePanel(lowHpPanel, "Low HP Accent", DangerColor,
                new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                Vector2.zero, new Vector2(4f, 0f));
            lowHpAccent.offsetMin = Vector2.zero;
            lowHpAccent.offsetMax = new Vector2(4f, 0f);
            lowHpAccent.GetComponent<Image>().raycastTarget = false;
            lowHpTonicText = CreateText(lowHpPanel, "Low HP Tonic Text", "LOW HP · [Q] TONIC", 13, FontStyle.Bold, new Color(1f, 0.88f, 0.78f, 1f),
                TextAnchor.MiddleCenter, new Vector2(4f, 0f), new Vector2(212f, 32f), new Vector2(0.5f, 0.5f));
            lowHpTonicText.resizeTextForBestFit = true;
            lowHpTonicText.resizeTextMinSize = 10;
            lowHpTonicText.resizeTextMaxSize = 13;
            lowHpTonicRoot = lowHpPanel.gameObject;
            lowHpTonicRoot.SetActive(false);

            RectTransform postureCriticalPanel = CreatePanel(safeAreaRoot, "Player Posture Critical Badge",
                new Color(0.34f, 0.18f, 0.05f, 0.95f),
                new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f),
                new Vector2(404f, 66f), new Vector2(244f, 36f));
            postureCriticalBg = postureCriticalPanel.GetComponent<Image>();
            postureCriticalBg.raycastTarget = false;
            postureCriticalGroup = postureCriticalPanel.gameObject.AddComponent<CanvasGroup>();
            postureCriticalGroup.alpha = 1f;
            postureCriticalGroup.blocksRaycasts = false;
            postureCriticalGroup.interactable = false;
            RectTransform postureCriticalAccent = CreatePanel(postureCriticalPanel, "Posture Critical Accent", AmberColor,
                new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                Vector2.zero, new Vector2(4f, 0f));
            postureCriticalAccent.offsetMin = Vector2.zero;
            postureCriticalAccent.offsetMax = new Vector2(4f, 0f);
            postureCriticalAccent.GetComponent<Image>().raycastTarget = false;
            Text postureCriticalText = CreateText(postureCriticalPanel, "Player Posture Critical Text",
                "POSTURE CRITICAL · DODGE", 12, FontStyle.Bold, new Color(1f, 0.90f, 0.62f, 1f),
                TextAnchor.MiddleCenter, new Vector2(4f, 0f), new Vector2(232f, 32f), new Vector2(0.5f, 0.5f));
            postureCriticalText.resizeTextForBestFit = true;
            postureCriticalText.resizeTextMinSize = 9;
            postureCriticalText.resizeTextMaxSize = 12;
            postureCriticalRoot = postureCriticalPanel.gameObject;
            postureCriticalRoot.SetActive(false);
        }

        private void BuildCenterIndicators()
        {
            RectTransform impact = CreatePanel(safeAreaRoot, "Impact Banner", new Color(0.05f, 0.08f, 0.12f, 0.80f),
                new Vector2(0.5f, 0.68f), new Vector2(0.5f, 0.68f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(390f, 44f));
            impact.GetComponent<Image>().raycastTarget = false;
            impactBannerRoot = impact.gameObject;
            impactBannerText = CreateText(impact, "Impact Text", "", 22, FontStyle.Bold, AmberColor,
                TextAnchor.MiddleCenter, Vector2.zero, new Vector2(374f, 40f), new Vector2(0.5f, 0.5f));
            impactBannerText.resizeTextForBestFit = true;
            impactBannerText.resizeTextMinSize = 14;
            impactBannerText.resizeTextMaxSize = 22;
            impactBannerRoot.SetActive(false);

            RectTransform titleBanner = CreatePanel(safeAreaRoot, "Zone Title Banner", new Color(0.04f, 0.06f, 0.10f, 0.84f),
                new Vector2(0.5f, 0.77f), new Vector2(0.5f, 0.77f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(540f, 76f));
            titleBanner.GetComponent<Image>().raycastTarget = false;
            titleBannerGroup = titleBanner.gameObject.AddComponent<CanvasGroup>();
            titleBannerGroup.alpha = 0f;
            titleBannerGroup.blocksRaycasts = false;
            titleBannerGroup.interactable = false;
            RectTransform titleAccent = CreatePanel(titleBanner, "Banner Accent", AmberColor,
                new Vector2(0.15f, 1f), new Vector2(0.85f, 1f), new Vector2(0.5f, 1f),
                Vector2.zero, new Vector2(0f, 2f));
            titleAccent.GetComponent<Image>().raycastTarget = false;
            titleBannerAccent = titleAccent.GetComponent<Image>();
            titleBannerHeading = CreateText(titleBanner, "Banner Heading", "", 24, FontStyle.Bold, InkColor,
                TextAnchor.MiddleCenter, new Vector2(0f, -8f), new Vector2(512f, 34f), new Vector2(0.5f, 1f));
            titleBannerSubtitle = CreateText(titleBanner, "Banner Subtitle", "", 13, FontStyle.Normal, AmberColor,
                TextAnchor.MiddleCenter, new Vector2(0f, -44f), new Vector2(512f, 24f), new Vector2(0.5f, 1f));
            titleBannerRoot = titleBanner.gameObject;
            titleBannerRoot.SetActive(false);

            RectTransform windup = CreatePanel(safeAreaRoot, "Enemy Windup", ElevatedColor,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -104f), new Vector2(236f, 40f));
            windup.GetComponent<Image>().raycastTarget = false;
            windupRoot = windup.gameObject;
            windupLabel = CreateText(windup, "Timing Label", "INCOMING STRIKE", 13, FontStyle.Bold, InkColor,
                TextAnchor.MiddleCenter, new Vector2(0f, -3f), new Vector2(222f, 21f), new Vector2(0.5f, 1f));
            RectTransform windupTrack = CreatePanel(windup, "Timing Track", BarTrackColor,
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 7f), new Vector2(204f, 7f));
            windupTrack.GetComponent<Image>().raycastTarget = false;

            // Deflect sweet-spot band (~75% - 94% windup)
            var sweetGo = new GameObject("Deflect Sweet Spot", typeof(RectTransform), typeof(Image));
            sweetGo.transform.SetParent(windupTrack, false);
            var sweetRect = (RectTransform)sweetGo.transform;
            sweetRect.anchorMin = new Vector2(0.75f, 0f);
            sweetRect.anchorMax = new Vector2(0.94f, 1f);
            sweetRect.offsetMin = Vector2.zero;
            sweetRect.offsetMax = Vector2.zero;
            windupSweetSpotImage = sweetGo.GetComponent<Image>();
            windupSweetSpotImage.color = new Color(1f, 0.88f, 0.42f, 0.46f);
            windupSweetSpotImage.raycastTarget = false;

            windupFill = CreateBarFill(windupTrack, "Windup Fill", AmberColor, out windupFillImage);
            windupFillImage.raycastTarget = false;
            windupSweetSpotStart = CreateThresholdTick(windupTrack, "SweetSpot Start", 0.75f).GetComponent<Image>();
            windupSweetSpotEnd = CreateThresholdTick(windupTrack, "SweetSpot End", 0.94f).GetComponent<Image>();
            windupSweetSpotStart.raycastTarget = false;
            windupSweetSpotEnd.raycastTarget = false;
            windupRoot.SetActive(false);

            RectTransform finish = CreatePanel(safeAreaRoot, "Finish Prompt", ElevatedColor,
                new Vector2(0.5f, 0.28f), new Vector2(0.5f, 0.28f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(240f, 48f));
            finish.GetComponent<Image>().raycastTarget = false;
            finishPromptRoot = finish.gameObject;
            CreateText(finish, "Finish Label", "HOLD LMB  ·  FINISH", 15, FontStyle.Bold, AmberColor,
                TextAnchor.MiddleCenter, new Vector2(0f, -6f), new Vector2(228f, 22f), new Vector2(0.5f, 1f));
            RectTransform finishTrack = CreatePanel(finish, "Finish Track", BarTrackColor,
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 8f), new Vector2(204f, 8f));
            finishHoldFill = CreateBarFill(finishTrack, "Finish Fill", AmberColor, out _);
            finishPromptRoot.SetActive(false);

            // Styled Diamond + Bracket Lock Reticle
            var lockNode = new GameObject("Lock Reticle", typeof(RectTransform));
            lockNode.transform.SetParent(safeAreaRoot, false);
            lockReticleRect = (RectTransform)lockNode.transform;
            lockReticleRect.anchorMin = new Vector2(0.5f, 0.5f);
            lockReticleRect.anchorMax = new Vector2(0.5f, 0.5f);
            lockReticleRect.pivot = new Vector2(0.5f, 0.5f);
            lockReticleRect.sizeDelta = new Vector2(34f, 34f);

            RectTransform diamond = CreatePanel(lockReticleRect, "Center Diamond", AmberColor,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(7f, 7f));
            diamond.localRotation = Quaternion.Euler(0f, 0f, 45f);
            Image diamondImg = diamond.GetComponent<Image>();
            diamondImg.raycastTarget = false;
            lockReticleImages.Add(diamondImg);

            Vector2[] bracketPos =
            {
                new Vector2(-13f, 0f), new Vector2(13f, 0f),
                new Vector2(0f, 13f), new Vector2(0f, -13f)
            };
            Vector2[] bracketSizes =
            {
                new Vector2(3f, 14f), new Vector2(3f, 14f),
                new Vector2(14f, 3f), new Vector2(14f, 3f)
            };
            for (int i = 0; i < 4; i++)
            {
                RectTransform arm = CreatePanel(lockReticleRect, "Bracket" + i, AmberColor,
                    new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    bracketPos[i], bracketSizes[i]);
                Image armImg = arm.GetComponent<Image>();
                armImg.raycastTarget = false;
                lockReticleImages.Add(armImg);
            }
            lockReticleRoot = lockNode;
            lockReticleRoot.SetActive(false);

            var crossNode = new GameObject("Bow Crosshair", typeof(RectTransform));
            crossNode.transform.SetParent(safeAreaRoot, false);
            var crossRect = (RectTransform)crossNode.transform;
            crossRect.anchorMin = new Vector2(0.5f, 0.5f);
            crossRect.anchorMax = new Vector2(0.5f, 0.5f);
            crossRect.pivot = new Vector2(0.5f, 0.5f);
            crossRect.sizeDelta = new Vector2(18f, 18f);
            CreatePanel(crossRect, "H", AmberColor, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(14f, 2f)).GetComponent<Image>().raycastTarget = false;
            CreatePanel(crossRect, "V", AmberColor, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(2f, 14f)).GetComponent<Image>().raycastTarget = false;
            bowCrosshairRoot = crossNode;
            bowCrosshairRoot.SetActive(false);
        }

        private void BuildSecondaryEnemyBars()
        {
            for (int i = 0; i < MaxSecondaryEnemyBars; i++)
            {
                RectTransform root = CreatePanel(safeAreaRoot, "Enemy Mini Bar " + i, new Color(0.05f, 0.08f, 0.12f, 0.72f),
                    new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                    Vector2.zero, new Vector2(76f, 15f));
                root.GetComponent<Image>().raycastTarget = false;

                RectTransform hpTrack = CreatePanel(root, "HP Track", BarTrackColor,
                    new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                    new Vector2(0f, -2f), new Vector2(-4f, 5f));
                hpTrack.GetComponent<Image>().raycastTarget = false;
                RectTransform hpFill = CreateBarFill(hpTrack, "HP Fill", BossHealthColor, out Image hpImg);
                hpImg.raycastTarget = false;

                RectTransform postTrack = CreatePanel(root, "Posture Track", BarTrackColor,
                    new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
                    new Vector2(0f, 2f), new Vector2(-4f, 4f));
                postTrack.GetComponent<Image>().raycastTarget = false;
                RectTransform postFill = CreateBarFill(postTrack, "Posture Fill", AmberColor, out Image postImg);
                postImg.raycastTarget = false;

                root.gameObject.SetActive(false);
                secondaryEnemyBars[i] = new SecondaryEnemyBar(root, hpFill, postFill, postImg);
            }
        }

        private void BuildBottomRightControls()
        {
            RectTransform panel = CreatePanel(safeAreaRoot, "Controls Hint Panel", ElevatedColor,
                new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-20f, 20f), new Vector2(326f, 114f));

            controlLine1Text = CreateText(panel, "Line1", "LMB Strike   RMB Deflect   SPACE Dodge", 12, FontStyle.Bold, InkColor,
                TextAnchor.MiddleLeft, new Vector2(14f, -10f), new Vector2(298f, 18f), new Vector2(0f, 1f));
            controlLine2Text = CreateText(panel, "Line2", "1 Sword   2 Bow   E Technique   Q Tonic", 12, FontStyle.Normal, MutedColor,
                TextAnchor.MiddleLeft, new Vector2(14f, -32f), new Vector2(298f, 18f), new Vector2(0f, 1f));
            controlLine3Text = CreateText(panel, "Line3", "MMB Lock   T/Scroll Cycle   ESC Pause", 11, FontStyle.Normal, MutedColor,
                TextAnchor.MiddleLeft, new Vector2(14f, -52f), new Vector2(298f, 16f), new Vector2(0f, 1f));

            drawerToggle = CreateButton(panel, "Campfire Drawer Toggle", "CAMPFIRE & CHARMS  [TAB]",
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 10f), new Vector2(298f, 32f), 13, ToggleDrawer, out drawerToggleLabel);
            RefreshControlPrompts();
        }

        private void BuildCampfireDrawer()
        {
            RectTransform scrim = CreatePanel(safeAreaRoot, "Campfire Drawer Overlay", ScrimColor,
                Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            scrim.offsetMin = Vector2.zero;
            scrim.offsetMax = Vector2.zero;
            drawerOverlayRoot = scrim.gameObject;

            RectTransform modal = CreatePanel(scrim, "Campfire Modal", ElevatedColor,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(1040f, 640f));

            RectTransform topBar = CreatePanel(modal, "Top Accent", AmberColor,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                Vector2.zero, new Vector2(0f, 3f));
            topBar.offsetMin = new Vector2(0f, -3f);
            topBar.offsetMax = Vector2.zero;

            CreateText(modal, "Drawer Title", "CAMPFIRE & CHARMS", 21, FontStyle.Bold, InkColor,
                TextAnchor.MiddleLeft, new Vector2(22f, -12f), new Vector2(228f, 30f), new Vector2(0f, 1f));

            shortcutButton = CreateButton(modal, "Rain Pass Shortcut Button", "SHORTCUT TO BOSS",
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(258f, -14f), new Vector2(180f, 34f), 11, HandleShortcutToBoss, out shortcutButtonLabel);
            shortcutButtonLabel.color = AmberColor;
            shortcutButton.gameObject.SetActive(false);

            upgradeCampfireButton = CreateButton(modal, "Upgrade Campfire", "KINDLE (+1 RANK)",
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-426f, -14f), new Vector2(168f, 34f), 11, HandleUpgradeCampfire, out upgradeCampfireLabel);
            ascendNgPlusButton = CreateButton(modal, "Rain Pass NG Plus Button", "ASCEND TO NG+1",
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-170f, -14f), new Vector2(246f, 34f), 10, HandleAscendNgPlus, out ascendNgPlusLabel);
            ascendNgPlusLabel.color = AmberColor;
            ascendNgPlusLabel.resizeTextForBestFit = true;
            ascendNgPlusLabel.resizeTextMinSize = 8;
            ascendNgPlusLabel.resizeTextMaxSize = 11;
            ascendNgPlusButton.gameObject.SetActive(false);
            closeDrawerButton = CreateButton(modal, "Close Drawer", "RESUME [TAB]",
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-22f, -14f), new Vector2(138f, 34f), 12, () => SetDrawerOpen(false, playSound: true), out _);

            drawerHeaderMetaText = CreateText(modal, "Drawer Meta", "", 13, FontStyle.Bold, AmberColor,
                TextAnchor.MiddleLeft, new Vector2(22f, -52f), new Vector2(996f, 22f), new Vector2(0f, 1f));

            // Section 1: 6 Regions / Chapters
            CreateText(modal, "Regions Heading", "CHAPTERS & SHORTCUTS", 12, FontStyle.Bold, AccentColor,
                TextAnchor.MiddleLeft, new Vector2(22f, -80f), new Vector2(300f, 18f), new Vector2(0f, 1f));
            for (int i = 0; i < RainPassAdventureRules.Regions.Count; i++)
            {
                AdventureRegionSpec region = RainPassAdventureRules.Regions[i];
                AdventureRegionId capturedId = region.Id;
                float x = 22f + i * 166f;
                Button btn = CreateButton(modal, "Region_" + region.Id, region.Name,
                    new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(x, -100f), new Vector2(158f, 52f), 11,
                    () => HandleSelectRegion(capturedId), out Text label);
                regionButtons.Add(new DrawerItemBinding(region.Id.ToString(), btn, label));
            }

            // Section 2: 12 Charms / Relics (3 columns x 4 rows)
            CreateText(modal, "Charms Heading", "CHARMS & RELICS (EQUIP OR UNLOCK WITH SEALS)", 12, FontStyle.Bold, AccentColor,
                TextAnchor.MiddleLeft, new Vector2(22f, -162f), new Vector2(460f, 18f), new Vector2(0f, 1f));
            for (int i = 0; i < RainPassAdventureRules.Charms.Count; i++)
            {
                CharmSpec charm = RainPassAdventureRules.Charms[i];
                string capturedId = charm.Id;
                int col = i % 3;
                int row = i / 3;
                float x = 22f + col * 334f;
                float y = -184f - row * 52f;
                Button btn = CreateButton(modal, "Charm_" + charm.Id, charm.Name,
                    new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(x, y), new Vector2(324f, 46f), 11,
                    () => HandleCharmClick(capturedId), out Text label);
                Image iconImage = AttachCharmIcon(btn.transform, LoadCharmIcon(charm), label);
                charmButtons.Add(new DrawerItemBinding(charm.Id, btn, label, iconImage));
            }

            // Section 3: 6 Weapon Techniques
            CreateText(modal, "Tech Heading", "WEAPON TECHNIQUES (3 SWORD · 3 BOW)", 12, FontStyle.Bold, AccentColor,
                TextAnchor.MiddleLeft, new Vector2(22f, -398f), new Vector2(400f, 18f), new Vector2(0f, 1f));
            for (int i = 0; i < RainPassAdventureRules.Techniques.Count; i++)
            {
                WeaponTechniqueSpec tech = RainPassAdventureRules.Techniques[i];
                string capturedId = tech.Id;
                float x = 22f + i * 166f;
                Button btn = CreateButton(modal, "Tech_" + tech.Id, tech.Name,
                    new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(x, -420f), new Vector2(158f, 44f), 11,
                    () => HandleTechniqueClick(capturedId), out Text label);
                techniqueButtons.Add(new DrawerItemBinding(tech.Id, btn, label));
            }

            // Section 4: 4 NG+ Challenge Affixes
            CreateText(modal, "Affix Heading", "CHALLENGE AFFIXES (MULTIPLY SEAL REWARDS)", 12, FontStyle.Bold, AmberColor,
                TextAnchor.MiddleLeft, new Vector2(22f, -474f), new Vector2(420f, 18f), new Vector2(0f, 1f));
            for (int i = 0; i < RainPassAdventureRules.Affixes.Count; i++)
            {
                ChallengeAffixSpec affix = RainPassAdventureRules.Affixes[i];
                ChallengeAffixId capturedId = affix.Id;
                float x = 22f + i * 250f;
                Button btn = CreateButton(modal, "Affix_" + affix.Id, affix.Name,
                    new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(x, -496f), new Vector2(242f, 38f), 11,
                    () => HandleAffixClick(capturedId), out Text label);
                affixButtons.Add(new DrawerItemBinding(affix.Id.ToString(), btn, label));
            }

            // Section 5: One-Click Build Presets
            CreateText(modal, "Presets Heading", "BUILD PRESETS", 12, FontStyle.Bold, AccentColor,
                TextAnchor.MiddleLeft, new Vector2(22f, -546f), new Vector2(146f, 34f), new Vector2(0f, 1f));
            AddPresetButton(modal, RainPassBuildPresetId.ParryDuelist, "Rain Pass Preset Duelist",
                "PARRY DUELIST · DEFLECT & BREAK", 176f, 272f);
            AddPresetButton(modal, RainPassBuildPresetId.ShadowSkirmisher, "Rain Pass Preset Skirmisher",
                "SHADOW SKIRMISHER · DODGE & BOW", 458f, 272f);
            AddPresetButton(modal, RainPassBuildPresetId.IronWarden, "Rain Pass Preset Warden",
                "IRON WARDEN · HP & POSTURE", 740f, 278f);

            // Footer: Live Stat Summary
            drawerStatsSummaryText = CreateText(modal, "Stats Summary", "", 13, FontStyle.Bold, InkColor,
                TextAnchor.MiddleLeft, new Vector2(22f, 14f), new Vector2(996f, 26f), new Vector2(0f, 0f));

            drawerOverlayRoot.SetActive(false);
        }

        private void BuildEncounterMenu()
        {
            RectTransform scrim = CreatePanel(safeAreaRoot, "Adventure Encounter Menu", ScrimColor,
                Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            StretchFill(scrim);
            encounterMenuRoot = scrim.gameObject;
            var center = new Vector2(0.5f, 0.5f);
            var top = new Vector2(0.5f, 1f);
            RectTransform panel = CreatePanel(scrim, "Encounter Panel", ElevatedColor, center, center, center,
                Vector2.zero, new Vector2(620f, 312f));
            CreatePanel(panel, "Accent", AmberColor, Vector2.up, Vector2.one, top, Vector2.zero, new Vector2(0f, 3f));
            encounterTitle = CreateText(panel, "Encounter Heading", "", 27, FontStyle.Bold, InkColor,
                TextAnchor.MiddleCenter, new Vector2(0f, -18f), new Vector2(576f, 38f), top);
            encounterDetail = CreateText(panel, "Encounter Summary", "", 16, FontStyle.Normal, MutedColor,
                TextAnchor.MiddleCenter, new Vector2(0f, -60f), new Vector2(576f, 48f), top);
            encounterDetail.horizontalOverflow = HorizontalWrapMode.Wrap;
            encounterDetail.resizeTextForBestFit = true;
            encounterDetail.resizeTextMinSize = 11;
            encounterDetail.resizeTextMaxSize = 16;

            RectTransform perfStrip = CreatePanel(panel, "Encounter Performance", SurfaceColor,
                top, top, top, new Vector2(0f, -114f), new Vector2(576f, 32f));
            perfStrip.GetComponent<Image>().raycastTarget = false;
            encounterPerformanceRoot = perfStrip.gameObject;
            encounterPerformanceText = CreateText(perfStrip, "Encounter Performance Text", "", 12, FontStyle.Bold, AmberColor,
                TextAnchor.MiddleCenter, Vector2.zero, new Vector2(556f, 26f), center);
            encounterPerformanceText.resizeTextForBestFit = true;
            encounterPerformanceText.resizeTextMinSize = 9;
            encounterPerformanceText.resizeTextMaxSize = 13;
            encounterPerformanceRoot.SetActive(false);

            encounterSaveStatus = CreateText(panel, "Adventure Save Status", "", 13, FontStyle.Bold, AmberColor,
                TextAnchor.MiddleCenter, new Vector2(0f, -154f), new Vector2(576f, 22f), top);
            encounterPrimary = CreateButton(panel, "Rain Pass Adventure Primary", "", top, top, top,
                new Vector2(-145f, -186f), new Vector2(270f, 42f), 14, onEncounterPrimary, out encounterPrimaryLabel);
            victoryAscendNgPlusButton = CreateButton(panel, "Rain Pass NG Plus Button", "ASCEND TO NG+1", top, top, top,
                new Vector2(-145f, -186f), new Vector2(270f, 42f), 12, HandleAscendNgPlus, out victoryAscendNgPlusLabel);
            victoryAscendNgPlusLabel.color = AmberColor;
            victoryAscendNgPlusLabel.resizeTextForBestFit = true;
            victoryAscendNgPlusLabel.resizeTextMinSize = 9;
            victoryAscendNgPlusLabel.resizeTextMaxSize = 12;
            victoryAscendNgPlusButton.gameObject.SetActive(false);
            encounterBack = CreateButton(panel, "Rain Pass Adventure Back", "", top, top, top,
                new Vector2(145f, -186f), new Vector2(270f, 42f), 14, onLeaveAdventure, out encounterBackLabel);
            skipDefensePractice = CreateButton(panel, "Rain Pass Skip Defense Practice", "Skip defense practice", top, top, top,
                new Vector2(0f, -240f), new Vector2(270f, 36f), 14, onSkipDefensePractice, out _);
            encounterMenuRoot.SetActive(false);
        }

        private void RefreshHeader(CombatRun run, AdventureRegionSpec region)
        {
            SetText(regionTitleText, region.Name.ToUpperInvariant());

            if (run.PracticeStage != AdventurePracticeStage.None)
            {
                SetText(regionSubtitleText, "DEFENSE PRACTICE");
                SetText(objectiveText, run.PracticeStage == AdventurePracticeStage.Guard
                    ? "Hold RMB / LB to block an incoming strike." : "Press Space / X near the end of the windup.");
                SetText(progressMetaText, run.PracticeStage == AdventurePracticeStage.Guard
                    ? "1 / 2   ·   BLOCK  ·  NO DAMAGE" : "2 / 2   ·   DODGE  ·  NO DAMAGE");
                challengeBadgeRoot.SetActive(false);
                regionHeaderPanel.sizeDelta = new Vector2(332f, 108f);
                return;
            }

            string area = run.TrialOpponent != null
                ? run.TrialOpponent.Name
                : run.Map != null
                    ? (run.Encounter == Encounter.Courtyard ? run.Map.Patrol.Name : run.Map.Boss.Name)
                    : $"CH.{region.ChapterNumber} · {(run.Encounter == Encounter.Gate ? region.BossName : region.Name)}";
            SetText(regionSubtitleText, $"CH.{region.ChapterNumber} · {area.ToUpperInvariant()}");

            if (run.Status == RunStatus.Proceed)
                SetText(objectiveText, "Gate open. Advance toward the boss arena.");
            else if (run.Map != null)
                SetText(objectiveText, run.Encounter == Encounter.Courtyard ? run.Map.Advice : run.Map.BossAdvice);
            else
                SetText(objectiveText, region.Subtitle);

            SetText(progressMetaText, $"CAMPFIRE RK.{adventure.CampfireRank}  ·  {adventure.Seals} SEALS  ·  CHARMS {adventure.UsedCharmSlots}/{adventure.CharmSlotBudget}  ·  NG+{adventure.NgPlusTier}");

            bool showChallenge = adventure.NgPlusTier > 0 || adventure.ActiveAffixes.Count > 0;
            challengeBadgeRoot.SetActive(showChallenge);
            regionHeaderPanel.sizeDelta = new Vector2(332f, showChallenge ? 134f : 108f);
            if (showChallenge)
            {
                challengeBadgeBuilder.Clear();
                if (adventure.NgPlusTier > 0)
                {
                    challengeBadgeBuilder.Append("NG+");
                    challengeBadgeBuilder.Append(adventure.NgPlusTier);
                }
                IReadOnlyList<ChallengeAffixId> affixes = adventure.ActiveAffixes;
                for (int i = 0; i < affixes.Count; i++)
                {
                    if (challengeBadgeBuilder.Length > 0) challengeBadgeBuilder.Append(" · ");
                    challengeBadgeBuilder.Append(RainPassAdventureRules.GetAffix(affixes[i]).Name.ToUpperInvariant());
                }
                SetText(challengeBadgeText, challengeBadgeBuilder.ToString());
                bool crimson = adventure.NgPlusTier > 0 || adventure.IsAffixActive(ChallengeAffixId.IronmanVow) || affixes.Count >= 2;
                challengeBadgeBg.color = crimson
                    ? new Color(0.32f, 0.10f, 0.09f, 0.94f)
                    : new Color(0.26f, 0.16f, 0.06f, 0.94f);
                challengeBadgeText.color = crimson
                    ? new Color(1f, 0.62f, 0.42f, 1f)
                    : AmberColor;
            }
        }

        private void RefreshPlayerBars(CombatRun run, AdventureCombatBalance balance)
        {
            FighterView player = run.View(0);
            if (lastPlayerHealth >= 0 && player.Vitality.Health < lastPlayerHealth)
                TriggerDamageVignette(player.Vitality.Health <= 0 ? 0.95f : 0.72f);
            lastPlayerHealth = player.Vitality.Health;

            float hpRatio = player.HealthLimit > 0 ? Mathf.Clamp01((float)player.Vitality.Health / player.HealthLimit) : 0f;
            float postureRatio = player.PostureLimit > 0 ? Mathf.Clamp01((float)player.Vitality.Posture / player.PostureLimit) : 0f;

            SetBarRatio(playerHealthFill, hpRatio);
            SetText(playerHealthText, $"{player.Vitality.Health}/{player.HealthLimit}");

            SetBarRatio(playerPostureFill, postureRatio);
            playerPostureImage.color = player.Broken ? DangerColor : AmberColor;
            SetText(playerPostureStateText, player.Broken ? "BROKEN" : run.DeflectRemaining > 0 ? "DEFLECT" : "READY");
            playerPostureStateText.color = player.Broken ? DangerColor : run.DeflectRemaining > 0 ? AccentColor : MutedColor;

            WeaponTechniqueSpec tech = adventure.GetEquippedTechnique(run.Weapon);
            string techName = tech != null ? tech.Name.ToUpperInvariant() : "NONE";
            if (run.Weapon == PlayerWeapon.Bow)
            {
                SetText(weaponBadgeText, run.ArrowsRemaining > 0
                    ? $"BOW  ·  {run.ArrowsRemaining}/{run.QuiverCapacity} ARROWS  ·  {techName}"
                    : "QUIVER EMPTY  ·  PRESS [1] SWORD");
                weaponBadgeText.color = run.ArrowsRemaining > 0 ? InkColor : AmberColor;
            }
            else
            {
                SetText(weaponBadgeText, $"SWORD  ·  {techName}  (DMG {balance.PlayerSwordDamage})");
                weaponBadgeText.color = InkColor;
            }

            string techCd = "READY";
            if (tech != null)
            {
                double rem = adventure.Cooldowns.Remaining(RainPassAdventureSession.GetTechniqueCooldownKey(tech.Id));
                if (rem > 0) techCd = $"{rem:0.0}s";
            }
            double tonicRem = adventure.Cooldowns.Remaining(RainPassAdventureSession.TonicCooldownKey);
            string tonicCd = adventure.HealingCharges <= 0 ? "EMPTY" : tonicRem > 0 ? $"{tonicRem:0.0}s" : "READY";
            SetText(cooldownStripText, $"[E] TECH {techCd}   ·   [Q] TONIC {adventure.HealingCharges}/{adventure.MaxHealingCharges} ({tonicCd})");

            bool showStreak = !drawerOpen && run.PracticeStage == AdventurePracticeStage.None && run.RunDeflectStreak >= 2;
            deflectStreakRoot.SetActive(showStreak);
            if (showStreak)
            {
                bool momentum = run.HasDeflectMomentum;
                SetText(deflectStreakText, momentum
                    ? $"DEFLECT STREAK x{run.RunDeflectStreak} · +20% POSTURE"
                    : $"DEFLECT STREAK x{run.RunDeflectStreak}");
                deflectStreakBg.color = momentum
                    ? new Color(0.24f, 0.16f, 0.05f, 0.95f)
                    : new Color(0.14f, 0.11f, 0.06f, 0.92f);
                Color highlight = momentum ? new Color(1f, 0.88f, 0.40f, 1f) : AmberColor;
                deflectStreakAccent.color = highlight;
                deflectStreakText.color = highlight;
            }

            bool showShadowStep = !drawerOpen && run.PracticeStage == AdventurePracticeStage.None && run.HasPerfectDodgeCounter;
            shadowStepRoot.SetActive(showShadowStep);
            if (showShadowStep)
            {
                float remainingSeconds = run.PerfectDodgeCounterRemaining / (float)CombatRun.StepsPerSecond;
                SetText(shadowStepText, $"SHADOW STEP · +20% DMG / +25% POSTURE ({remainingSeconds:0.0}s)");
            }

            bool showLowHpTonic = !drawerOpen
                && run.PracticeStage == AdventurePracticeStage.None
                && (run.Status == RunStatus.Fighting || run.Status == RunStatus.Proceed)
                && player.Vitality.Alive
                && player.HealthLimit > 0
                && player.Vitality.Health * 5 <= player.HealthLimit * 2
                && adventure.HealingCharges > 0;
            lowHpTonicRoot.SetActive(showLowHpTonic);
            if (showLowHpTonic)
            {
                SetText(lowHpTonicText, tonicRem > 0
                    ? $"LOW HP · [Q] TONIC ({tonicRem:0.0}s)"
                    : "LOW HP · [Q] TONIC");
            }

            bool showPostureCritical = !drawerOpen
                && run.PracticeStage == AdventurePracticeStage.None
                && (run.Status == RunStatus.Fighting || run.Status == RunStatus.Proceed)
                && player.Vitality.Alive
                && player.PostureLimit > 0
                && player.Vitality.Posture * 4 >= player.PostureLimit * 3;
            postureCriticalRoot.SetActive(showPostureCritical);
        }

        private void RefreshBossBar(CombatRun run, AdventureRegionSpec region)
        {
            int targetActor = ResolvePrimaryEnemy(run);
            if (targetActor <= 0 || run.PracticeStage != AdventurePracticeStage.None)
            {
                bossPanel.SetActive(false);
                return;
            }

            FighterView enemy = run.View(targetActor);
            if (!enemy.Vitality.Alive)
            {
                bossPanel.SetActive(false);
                return;
            }

            bossPanel.SetActive(true);
            float hpRatio = enemy.HealthLimit > 0 ? Mathf.Clamp01((float)enemy.Vitality.Health / enemy.HealthLimit) : 0f;
            float postureRatio = enemy.PostureLimit > 0 ? Mathf.Clamp01((float)enemy.Vitality.Posture / enemy.PostureLimit) : 0f;

            SetBarRatio(bossHealthFill, hpRatio);
            SetBarRatio(bossPostureFill, postureRatio);
            bossPostureImage.color = enemy.Broken ? DangerColor : AmberColor;

            bool isBoss = enemy.IsBoss;
            bossPhase2Tick.gameObject.SetActive(isBoss);
            bossPhase3Tick.gameObject.SetActive(isBoss);
            if (bossPhasePipsRoot != null) bossPhasePipsRoot.SetActive(isBoss);

            string enemyName = run.TrialOpponent != null
                ? run.TrialOpponent.Name
                : run.Map != null
                    ? (isBoss ? run.Map.Boss.Name : run.Map.Patrol.Name)
                    : (isBoss ? region.BossName : "Pass Sentinel");
            SetText(bossNameText, enemyName.ToUpperInvariant());

            if (!isBoss)
            {
                SetText(bossPhaseText, run.Locked == targetActor ? "LOCKED FOE" : "PATROL GUARD");
                bossPhaseText.color = MutedColor;
                return;
            }

            SetThresholdTick(bossPhase2Tick, region.Phase2HealthThreshold);
            SetThresholdTick(bossPhase3Tick, region.Phase3HealthThreshold);

            BossPhase phase = adventure.UpdateBossHealth(enemy.Vitality.Health, enemy.HealthLimit);
            RefreshBossPhasePips(phase);
            if (phase == BossPhase.Phase3Desperation)
            {
                SetText(bossPhaseText, "PHASE III · DESPERATION");
                bossPhaseText.color = DangerColor;
            }
            else if (phase == BossPhase.Phase2Enrage)
            {
                SetText(bossPhaseText, "PHASE II · ENRAGE");
                bossPhaseText.color = AmberColor;
            }
            else
            {
                SetText(bossPhaseText, "PHASE I · OPENING");
                bossPhaseText.color = AccentColor;
            }
        }

        private void RefreshBossPhasePips(BossPhase activePhase)
        {
            if (bossPhasePipsRoot == null) return;
            int activeIndex = (int)activePhase;
            Color activeColor = activePhase == BossPhase.Phase3Desperation ? DangerColor
                : activePhase == BossPhase.Phase2Enrage ? AmberColor
                : AccentColor;
            Color activeInk = new Color(0.06f, 0.09f, 0.13f, 1f);
            Color passedBg = new Color(0.14f, 0.17f, 0.21f, 0.72f);
            Color passedInk = new Color(0.45f, 0.50f, 0.58f, 0.78f);
            Color upcomingBg = new Color(0.20f, 0.24f, 0.30f, 0.94f);

            for (int i = 0; i < 3; i++)
            {
                int pipPhase = i + 1;
                if (pipPhase == activeIndex)
                {
                    bossPhasePipBgs[i].color = activeColor;
                    bossPhasePipLabels[i].color = activeInk;
                }
                else if (pipPhase < activeIndex)
                {
                    bossPhasePipBgs[i].color = passedBg;
                    bossPhasePipLabels[i].color = passedInk;
                }
                else
                {
                    bossPhasePipBgs[i].color = upcomingBg;
                    bossPhasePipLabels[i].color = InkColor;
                }
            }
        }

        private void RefreshStatusBadges()
        {
            IReadOnlyList<ActiveStatusEffect> active = adventure.StatusEffects.GetAll();
            for (int i = 0; i < MaxStatusBadges; i++)
            {
                if (i >= active.Count)
                {
                    statusBadgeRoots[i].SetActive(false);
                    continue;
                }

                ActiveStatusEffect effect = active[i];
                statusBadgeRoots[i].SetActive(true);
                bool isDebuff = HasTag(effect.Spec, "debuff");
                statusBadgeAccents[i].color = isDebuff ? DangerColor : AccentColor;
                string label = FormatStatusLabel(effect.Spec.Id);
                string stacks = effect.Stacks > 1 ? $" x{effect.Stacks}" : "";
                string time = effect.Spec.IsPermanent ? "" : $" {effect.RemainingSeconds:0.0}s";
                SetText(statusBadgeLabels[i], label + stacks + time);
            }
        }

        private void RefreshToast()
        {
            NotificationMessage message = adventure.Notifications.Active;
            if (message == null)
            {
                toastPanel.SetActive(false);
                return;
            }

            toastPanel.SetActive(true);
            SetText(toastTitleText, message.Title.ToUpperInvariant());
            SetText(toastBodyText, message.Body);
            toastAccentBar.color = message.Severity == NotificationSeverity.Error ? DangerColor
                : message.Severity == NotificationSeverity.Warning ? AmberColor
                : message.Severity == NotificationSeverity.Success ? AccentColor : InkColor;
        }

        private void RefreshCenterIndicators(CombatRun run, PassSpace space, Camera lens, string impactCue, Color impactColor)
        {
            bool canShowAttackTiming = run.Status == RunStatus.Fighting && !drawerOpen && run.AttackOwner > 0;
            bool showWindup = false;
            bool showRecovery = false;
            bool showDeflectTiming = false;
            if (canShowAttackTiming)
            {
                FighterView attacker = run.View(run.AttackOwner);
                showWindup = attacker.Phase == AttackPhase.Windup;
                if (showWindup)
                {
                    SetBarRatio(windupFill, attacker.PhaseProgress);
                    bool sweetSpot = attacker.PhaseProgress >= 0.75f && attacker.PhaseProgress <= 0.94f;
                    string tag;
                    Color tierColor;
                    if (attacker.StrikeKind == StrikeKind.Heavy)
                    {
                        tag = "HEAVY STRIKE";
                        tierColor = DangerColor;
                    }
                    else if (attacker.StrikeKind == StrikeKind.Combo)
                    {
                        int total = Math.Max(2, attacker.ComboLength);
                        int step = Math.Max(1, attacker.ComboStep);
                        tag = $"COMBO x{total}  ({step}/{total})";
                        tierColor = AmberColor;
                    }
                    else
                    {
                        tag = "INCOMING STRIKE";
                        tierColor = new Color(0.96f, 0.84f, 0.42f, 1f);
                    }
                    bool foundryBow = attacker.IsBoss && run.Weapon == PlayerWeapon.Bow &&
                        adventure.IsFirstClearPending(AdventureRegionId.EmberFoundry);
                    if (foundryBow && run.CanStartBowShotDuringEnemyWindup())
                    {
                        tag = "SHOOT · POSTURE BONUS";
                        tierColor = AccentColor;
                    }
                    showDeflectTiming = !foundryBow;
                    bool deflectNow = showDeflectTiming && sweetSpot;
                    SetText(windupLabel, deflectNow ? tag + "  ·  DEFLECT!" : tag);
                    windupLabel.color = deflectNow ? Color.white : tierColor;
                    windupFillImage.color = deflectNow ? new Color(1f, 0.96f, 0.68f, 1f) : tierColor;
                    if (windupSweetSpotImage != null)
                        windupSweetSpotImage.color = sweetSpot
                            ? new Color(1f, 0.94f, 0.56f, 0.85f)
                            : new Color(1f, 0.86f, 0.38f, 0.38f);
                }
                else if (attacker.IsBoss && attacker.Phase == AttackPhase.Recovery &&
                    adventure.IsFirstClearPending(AdventureRegionId.SaltCauseway))
                {
                    showRecovery = true;
                    bool moreStrikes = attacker.ComboStep < attacker.ComboLength;
                    bool canCounter = !moreStrikes && run.CanStartSwordCounter(run.AttackOwner);
                    SetText(windupLabel, moreStrikes ? "COMBO CONTINUES" :
                        canCounter ? "COUNTER  ·  LMB / RB" : "MARSHAL RECOVERING");
                    Color tint = moreStrikes ? AmberColor : AccentColor;
                    windupLabel.color = tint;
                    windupFillImage.color = tint;
                    SetBarRatio(windupFill, 1f - attacker.PhaseProgress);
                }
            }
            windupSweetSpotImage.enabled = windupSweetSpotStart.enabled = windupSweetSpotEnd.enabled = showDeflectTiming;
            windupRoot.SetActive(showWindup || showRecovery);

            bool showImpact = !string.IsNullOrEmpty(impactCue) && !drawerOpen;
            impactBannerRoot.SetActive(showImpact);
            if (showImpact)
            {
                SetText(impactBannerText, impactCue);
                impactBannerText.color = impactColor;
            }

            bool showFinish = run.CanFinish && !drawerOpen;
            finishPromptRoot.SetActive(showFinish);
            if (showFinish) SetBarRatio(finishHoldFill, Mathf.Clamp01(run.FinishHoldProgress));

            bool showCrosshair = !drawerOpen && run.Weapon == PlayerWeapon.Bow && run.Locked == 0 &&
                (run.Status == RunStatus.Fighting || run.Status == RunStatus.Proceed);
            bowCrosshairRoot.SetActive(showCrosshair);

            bool showLock = false;
            if (!drawerOpen && run.Locked > 0 && run.Locked < run.Count && space != null && lens != null)
            {
                FighterView lockedView = run.View(run.Locked);
                if (lockedView.Vitality.Alive)
                {
                    Vector3 worldPos = space.Fighter(run.Locked).Root.position + Vector3.up * 1.48f;
                    Vector3 screenPos = lens.WorldToScreenPoint(worldPos);
                    if (screenPos.z > 0f && RectTransformUtility.ScreenPointToLocalPointInRectangle(
                        safeAreaRoot, new Vector2(screenPos.x, screenPos.y), null, out Vector2 local))
                    {
                        lockReticleRect.anchoredPosition = local;
                        bool windup = lockedView.Phase == AttackPhase.Windup;
                        bool sweet = windup && lockedView.PhaseProgress >= 0.75f && lockedView.PhaseProgress <= 0.94f;
                        Color reticleColor = lockedView.Broken
                            ? AmberColor
                            : sweet
                                ? new Color(1f, 0.95f, 0.65f, 1f)
                                : windup
                                    ? DangerColor
                                    : InkColor;
                        float scale = lockedView.Broken
                            ? 1.15f + 0.08f * Mathf.Sin(Time.unscaledTime * 10f)
                            : sweet
                                ? 0.86f
                                : windup
                                    ? 0.94f
                                    : 1.0f;
                        lockReticleRect.localScale = Vector3.one * scale;
                        for (int i = 0; i < lockReticleImages.Count; i++)
                            lockReticleImages[i].color = reticleColor;
                        showLock = true;
                    }
                }
            }
            lockReticleRoot.SetActive(showLock);
        }

        private void RefreshSecondaryEnemyBars(CombatRun run, PassSpace space, Camera lens)
        {
            int slot = 0;
            bool allow = !drawerOpen && run.Encounter == Encounter.Courtyard && run.PracticeStage == AdventurePracticeStage.None &&
                space != null && lens != null;
            if (allow)
            {
                Vector3 playerPos = space.Fighter(0).Root.position;
                for (int actor = 1; actor < run.Count && slot < MaxSecondaryEnemyBars; actor++)
                {
                    if (actor == run.Locked) continue;
                    FighterView enemy = run.View(actor);
                    if (!enemy.Vitality.Alive) continue;
                    Vector3 enemyPos = space.Fighter(actor).Root.position;
                    if (Vector3.Distance(playerPos, enemyPos) > 14f) continue;
                    Vector3 screenPos = lens.WorldToScreenPoint(enemyPos + Vector3.up * 2.48f);
                    if (screenPos.z <= 0f) continue;
                    if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                        safeAreaRoot, new Vector2(screenPos.x, screenPos.y), null, out Vector2 local))
                        continue;

                    SecondaryEnemyBar bar = secondaryEnemyBars[slot++];
                    bar.Root.gameObject.SetActive(true);
                    bar.Root.anchoredPosition = local;
                    SetBarRatio(bar.HealthFill, enemy.HealthLimit > 0 ? Mathf.Clamp01((float)enemy.Vitality.Health / enemy.HealthLimit) : 0f);
                    SetBarRatio(bar.PostureFill, enemy.PostureLimit > 0 ? Mathf.Clamp01((float)enemy.Vitality.Posture / enemy.PostureLimit) : 0f);
                    bar.PostureImage.color = enemy.Broken ? DangerColor : AmberColor;
                }
            }

            for (int i = slot; i < MaxSecondaryEnemyBars; i++)
                secondaryEnemyBars[i].Root.gameObject.SetActive(false);
        }

        private void RefreshOverlays(float delta)
        {
            if (delta < 0f) delta = 0f;
            if (damageVignetteGroup != null)
            {
                if (damageVignetteAlpha > 0f)
                    damageVignetteAlpha = Mathf.MoveTowards(damageVignetteAlpha, 0f, delta * 2.2f);
                damageVignetteGroup.alpha = damageVignetteAlpha;
            }

            if (hitConfirmGroup != null)
            {
                if (hitConfirmRemaining > 0f)
                {
                    hitConfirmRemaining = Mathf.Max(0f, hitConfirmRemaining - delta);
                    float t = Mathf.Clamp01(hitConfirmRemaining / hitConfirmDuration);
                    hitConfirmGroup.alpha = t;
                    hitConfirmGroup.transform.localScale = Vector3.one * Mathf.Lerp(1.25f, 0.92f, t);
                }
                else if (hitConfirmGroup.alpha > 0f)
                {
                    hitConfirmGroup.alpha = 0f;
                }
            }

            if (lowHpTonicGroup != null && lowHpTonicRoot != null && lowHpTonicRoot.activeSelf)
            {
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 7.5f);
                lowHpTonicGroup.alpha = Mathf.Lerp(0.74f, 1.0f, pulse);
                if (lowHpTonicBg != null)
                {
                    lowHpTonicBg.color = Color.Lerp(
                        new Color(0.32f, 0.08f, 0.08f, 0.94f),
                        new Color(0.50f, 0.12f, 0.10f, 0.98f),
                        pulse);
                }
            }

            if (postureCriticalGroup != null && postureCriticalRoot != null && postureCriticalRoot.activeSelf)
            {
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 8.5f);
                postureCriticalGroup.alpha = Mathf.Lerp(0.76f, 1.0f, pulse);
                if (postureCriticalBg != null)
                {
                    postureCriticalBg.color = Color.Lerp(
                        new Color(0.32f, 0.17f, 0.05f, 0.94f),
                        new Color(0.48f, 0.24f, 0.06f, 0.98f),
                        pulse);
                }
            }

            if (titleBannerRoot != null && titleBannerRoot.activeSelf)
            {
                if (drawerOpen)
                {
                    titleBannerGroup.alpha = 0f;
                    return;
                }
                titleBannerElapsed += delta;
                if (titleBannerElapsed >= titleBannerDuration)
                {
                    titleBannerRoot.SetActive(false);
                    titleBannerGroup.alpha = 0f;
                }
                else
                {
                    float fadeIn = Mathf.Clamp01(titleBannerElapsed / 0.35f);
                    float fadeOut = Mathf.Clamp01((titleBannerDuration - titleBannerElapsed) / 0.55f);
                    titleBannerGroup.alpha = Mathf.Min(fadeIn, fadeOut);
                }
            }
        }

        private void RefreshControlPrompts()
        {
            bool hasPad = RainPassGamepad.HasPad;
            if (lastHasPad.HasValue && lastHasPad.Value == hasPad) return;
            lastHasPad = hasPad;
            if (hasPad)
            {
                SetText(controlLine1Text, "RB Strike   LB Deflect   X Dodge");
                SetText(controlLine2Text, "← Sword   → Bow   Y Technique   ↑ Tonic");
                SetText(controlLine3Text, "RS Lock / Flick Cycle   View Campfire   Start Pause");
            }
            else
            {
                SetText(controlLine1Text, "LMB Strike   RMB Deflect   SPACE Dodge");
                SetText(controlLine2Text, "1 Sword   2 Bow   E Technique   Q Tonic");
                SetText(controlLine3Text, "MMB Lock   T / Scroll Cycle   ESC Pause");
            }
        }

        private void RefreshDrawer()
        {
            SetText(drawerHeaderMetaText,
                $"CAMPFIRE RANK {adventure.CampfireRank}/{RainPassAdventureRules.MaxCampfireRank}  ·  " +
                $"SEALS: {adventure.Seals}  ·  SLOTS: {adventure.UsedCharmSlots}/{adventure.CharmSlotBudget}  ·  NG+{adventure.NgPlusTier}");

            bool canShortcut = canShortcutToBoss != null && canShortcutToBoss();
            shortcutButton.gameObject.SetActive(canShortcut);
            shortcutButton.interactable = canShortcut;
            if (canShortcut) SetText(shortcutButtonLabel, "SHORTCUT TO BOSS");

            bool canUpgrade = adventure.CampfireRank < RainPassAdventureRules.MaxCampfireRank;
            if (canUpgrade)
            {
                int cost = RainPassAdventureRules.GetCampfireUpgradeCost(adventure.CampfireRank);
                SetText(upgradeCampfireLabel, $"KINDLE RK.{adventure.CampfireRank + 1} ({cost} S)");
                upgradeCampfireButton.interactable = adventure.Seals >= cost;
            }
            else
            {
                SetText(upgradeCampfireLabel, "CAMPFIRE MAXED");
                upgradeCampfireButton.interactable = false;
            }

            bool canAscend = adventure.CanAscendNgPlus;
            ascendNgPlusButton.gameObject.SetActive(canAscend);
            ascendNgPlusButton.interactable = canAscend;
            if (canAscend) SetText(ascendNgPlusLabel, FormatNgPlusButtonLabel());

            for (int i = 0; i < RainPassAdventureRules.Regions.Count; i++)
            {
                AdventureRegionSpec region = RainPassAdventureRules.Regions[i];
                DrawerItemBinding binding = regionButtons[i];
                bool unlocked = adventure.IsRegionUnlocked(region.Id);
                bool current = adventure.CurrentRegion == region.Id;
                bool shortcut = adventure.HasShortcut(region.Id);
                string tag = current ? "[ACTIVE]" : shortcut ? "[SHORTCUT]" : unlocked ? "[OPEN]" : "[LOCKED]";
                SetText(binding.Label, $"CH.{region.ChapterNumber} {region.Name}\n{tag} · {region.BossName}");
                binding.Button.interactable = unlocked;
                binding.Label.color = current ? AccentColor : unlocked ? InkColor : MutedColor;
            }

            for (int i = 0; i < RainPassAdventureRules.Charms.Count; i++)
            {
                CharmSpec charm = RainPassAdventureRules.Charms[i];
                DrawerItemBinding binding = charmButtons[i];
                bool unlocked = adventure.IsCharmUnlocked(charm.Id);
                bool equipped = adventure.IsCharmEquipped(charm.Id);
                string state = equipped ? "[EQUIPPED]"
                    : unlocked ? "[EQUIP]"
                    : charm.IsPurchasable ? $"[BUY {charm.SealCost} S]"
                    : $"[CH.{(int)charm.UnlockRegion.Value + 1}]";
                SetText(binding.Label, $"{charm.Name} ({charm.SlotCost}S)  {state}\n{charm.Category}");
                binding.Button.interactable = unlocked || (charm.IsPurchasable && adventure.Seals >= charm.SealCost);
                binding.Label.color = equipped ? AccentColor : unlocked ? InkColor : AmberColor;
                if (binding.Icon != null)
                {
                    binding.Icon.color = equipped
                        ? Color.white
                        : unlocked
                            ? new Color(0.86f, 0.88f, 0.92f, 0.95f)
                            : new Color(0.55f, 0.55f, 0.58f, 0.72f);
                }
            }

            for (int i = 0; i < RainPassAdventureRules.Techniques.Count; i++)
            {
                WeaponTechniqueSpec tech = RainPassAdventureRules.Techniques[i];
                DrawerItemBinding binding = techniqueButtons[i];
                bool unlocked = adventure.IsTechniqueUnlocked(tech.Id);
                bool equipped = string.Equals(adventure.EquippedSwordTechnique, tech.Id, StringComparison.Ordinal) ||
                                string.Equals(adventure.EquippedBowTechnique, tech.Id, StringComparison.Ordinal);
                string state = equipped ? "[BOUND]" : unlocked ? "[BIND]" : "[LOCKED]";
                SetText(binding.Label, $"{tech.Name}\n{tech.WeaponKind} · {tech.CooldownSeconds:0.#}s {state}");
                binding.Button.interactable = unlocked;
                binding.Label.color = equipped ? AccentColor : unlocked ? InkColor : MutedColor;
            }

            for (int i = 0; i < RainPassAdventureRules.Affixes.Count; i++)
            {
                ChallengeAffixSpec affix = RainPassAdventureRules.Affixes[i];
                DrawerItemBinding binding = affixButtons[i];
                bool active = adventure.IsAffixActive(affix.Id);
                int pct = (int)Math.Round(affix.SealMultiplierBonus * 100f);
                SetText(binding.Label, $"{affix.Name} (+{pct}% S)  {(active ? "[ON]" : "[OFF]")}");
                binding.Label.color = active ? AmberColor : InkColor;
            }

            for (int i = 0; i < presetButtons.Count; i++)
            {
                DrawerItemBinding binding = presetButtons[i];
                bool isActive = activePreset.HasValue &&
                    string.Equals(binding.Id, activePreset.Value.ToString(), StringComparison.Ordinal);
                binding.Label.color = isActive ? AccentColor : InkColor;
            }

            AdventureCombatBalance bal = adventure.ComputeCombatBalance();
            SetText(drawerStatsSummaryText,
                $"LIVE STATS  |  HP {bal.PlayerMaxHealth}  ·  POSTURE {bal.PlayerMaxPosture}  ·  " +
                $"SWORD {bal.PlayerSwordDamage}  ·  BOW {bal.PlayerBowDamage}  ·  QUIVER {bal.PlayerQuiverCapacity}  ·  " +
                $"DEFLECT {bal.PlayerDeflectTicks}t  ·  SEALS x{bal.SealRewardMultiplier:0.00}");
        }

        private void HandleUpgradeCampfire()
        {
            if (adventure.TryUpgradeCampfire())
            {
                PlaySound(SoundSynergyUnlock, 0.80f);
                onLoadoutChanged?.Invoke();
                RefreshDrawer();
            }
            else
            {
                PlaySound(SoundCancel, 0.60f);
            }
        }

        private void HandleShortcutToBoss()
        {
            onShortcutToBoss?.Invoke();
        }

        private string FormatNgPlusButtonLabel()
        {
            int nextTier = adventure.NgPlusTier + 1;
            int sealBonusPct = nextTier * 55;
            int enemyHpPct = nextTier * 45;
            int enemyDmgPct = nextTier * 28;
            return $"ASCEND TO NG+{nextTier}\n+{sealBonusPct}% SEALS · +{enemyHpPct}% HP · +{enemyDmgPct}% DMG";
        }

        private void HandleAscendNgPlus()
        {
            if (adventure.TryAscendNgPlus())
            {
                PlaySound(SoundVictoryFanfare, 0.82f);
                SetDrawerOpen(false);
                if (encounterMenuRoot != null) encounterMenuRoot.SetActive(false);
                onRegionSelected?.Invoke(adventure.CurrentRegion);
                RefreshDrawer();
            }
            else
            {
                PlaySound(SoundCancel, 0.60f);
            }
        }

        private void HandleSelectRegion(AdventureRegionId regionId)
        {
            if (!adventure.IsRegionUnlocked(regionId)) return;
            PlaySound(SoundConfirm, 0.74f);
            onRegionSelected(regionId);
        }

        private void HandleCharmClick(string charmId)
        {
            bool wasUnlocked = adventure.IsCharmUnlocked(charmId);
            bool changed = wasUnlocked
                ? adventure.TryToggleCharm(charmId)
                : adventure.TryUnlockCharm(charmId);
            if (changed)
            {
                activePreset = null;
                PlaySound(wasUnlocked ? SoundConfirm : SoundSynergyUnlock, wasUnlocked ? 0.72f : 0.78f);
                onLoadoutChanged?.Invoke();
                RefreshDrawer();
            }
            else
            {
                PlaySound(SoundCancel, 0.60f);
            }
        }

        private void HandleTechniqueClick(string techniqueId)
        {
            if (adventure.TryEquipTechnique(techniqueId))
            {
                activePreset = null;
                PlaySound(SoundConfirm, 0.72f);
                onLoadoutChanged?.Invoke();
                RefreshDrawer();
            }
            else
            {
                PlaySound(SoundCancel, 0.60f);
            }
        }

        private void AddPresetButton(
            Transform modal,
            RainPassBuildPresetId preset,
            string buttonName,
            string buttonLabel,
            float x,
            float width)
        {
            Button btn = CreateButton(modal, buttonName, buttonLabel,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(x, -546f), new Vector2(width, 34f), 11,
                () => HandleApplyBuildPreset(preset), out Text label);
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 8;
            label.resizeTextMaxSize = 11;
            presetButtons.Add(new DrawerItemBinding(preset.ToString(), btn, label));
        }

        private void HandleApplyBuildPreset(RainPassBuildPresetId preset)
        {
            if (adventure.TryApplyBuildPreset(preset, out _))
            {
                activePreset = preset;
                PlaySound(SoundSynergyUnlock, 0.76f);
                onLoadoutChanged?.Invoke();
                RefreshDrawer();
                RefreshToast();
            }
            else
            {
                PlaySound(SoundCancel, 0.60f);
            }
        }

        private void HandleAffixClick(ChallengeAffixId affixId)
        {
            if (adventure.TryToggleAffix(affixId))
            {
                PlaySound(adventure.IsAffixActive(affixId) ? SoundConfirm : SoundCancel, 0.68f);
                onLoadoutChanged?.Invoke();
                RefreshDrawer();
            }
            else
            {
                PlaySound(SoundCancel, 0.60f);
            }
        }

        private Sprite LoadCharmIcon(CharmSpec charm)
        {
            string path = ResolveCharmIconResourcePath(charm);
            if (charmIconCache.TryGetValue(path, out Sprite cached))
                return cached;
            Sprite loaded = Resources.Load<Sprite>(path);
            charmIconCache[path] = loaded;
            return loaded;
        }

        private static string ResolveCharmIconResourcePath(CharmSpec charm)
        {
            if (charm == null) return "Art/Generated/Charms/iron_deflect_seal";
            switch (charm.Id)
            {
                case "iron_deflect_seal":
                case "obsidian_counter_plate":
                case "sovereign_ember_crown":
                    return "Art/Generated/Charms/iron_deflect_seal";
                case "stormdraw_quiver":
                case "quicksilver_fletching":
                case "gale_step_anklet":
                case "reed_whistle_charm":
                    return "Art/Generated/Charms/stormdraw_quiver";
                case "posture_breaker_crest":
                case "bloodletting_edge":
                case "cinder_anvil_seal":
                    return "Art/Generated/Charms/posture_breaker_crest";
                case "hearthstone_ward":
                case "lantern_pilgrim_bell":
                    return "Art/Generated/Charms/hearthstone_ward";
                default:
                    switch (charm.Category)
                    {
                        case CharmCategory.Offense: return "Art/Generated/Charms/stormdraw_quiver";
                        case CharmCategory.Posture: return "Art/Generated/Charms/posture_breaker_crest";
                        case CharmCategory.Utility: return "Art/Generated/Charms/hearthstone_ward";
                        default: return "Art/Generated/Charms/iron_deflect_seal";
                    }
            }
        }

        private static Image AttachCharmIcon(Transform buttonTransform, Sprite sprite, Text label)
        {
            if (sprite == null || buttonTransform == null) return null;
            var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            iconGo.transform.SetParent(buttonTransform, false);
            var iconRect = (RectTransform)iconGo.transform;
            iconRect.anchorMin = new Vector2(0f, 0.5f);
            iconRect.anchorMax = new Vector2(0f, 0.5f);
            iconRect.pivot = new Vector2(0f, 0.5f);
            iconRect.anchoredPosition = new Vector2(6f, 0f);
            iconRect.sizeDelta = new Vector2(36f, 36f);

            var iconImage = iconGo.GetComponent<Image>();
            iconImage.sprite = sprite;
            iconImage.preserveAspect = true;
            iconImage.color = Color.white;
            iconImage.raycastTarget = false;

            if (label != null)
            {
                var labelRect = (RectTransform)label.transform;
                labelRect.offsetMin = new Vector2(48f, 2f);
                labelRect.offsetMax = new Vector2(-6f, -2f);
                label.alignment = TextAnchor.MiddleLeft;
            }
            return iconImage;
        }

        private static int ResolvePrimaryEnemy(CombatRun run)
        {
            if (run.Locked > 0 && run.Locked < run.Count && run.View(run.Locked).Vitality.Alive)
                return run.Locked;
            for (int actor = 1; actor < run.Count; actor++)
            {
                if (run.View(actor).Vitality.Alive) return actor;
            }
            return 0;
        }

        private static bool HasTag(StatusEffectSpec spec, string tag)
        {
            if (spec == null) return false;
            for (int i = 0; i < spec.Tags.Count; i++)
            {
                if (string.Equals(spec.Tags[i], tag, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        private static string FormatStatusLabel(string statusId)
        {
            switch (statusId)
            {
                case AdventureStatusId.ParryFury: return "PARRY FURY";
                case AdventureStatusId.BleedEdge: return "BLEED EDGE";
                case AdventureStatusId.FocusSurge: return "FOCUS SURGE";
                case AdventureStatusId.GuardBreak: return "GUARD BREAK";
                case AdventureStatusId.IronResolve: return "IRON RESOLVE";
                case AdventureStatusId.GaleMomentum: return "GALE STEP";
                default: return statusId.ToUpperInvariant();
            }
        }

        private static RectTransform CreatePanel(
            Transform parent,
            string name,
            Color color,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 pivot,
            Vector2 anchoredPosition,
            Vector2 sizeDelta)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = sizeDelta;
            go.GetComponent<Image>().color = color;
            return rect;
        }

        private static RectTransform CreateBarFill(RectTransform track, string name, Color color, out Image image)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(track, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            image = go.GetComponent<Image>();
            image.color = color;
            return rect;
        }

        private static RectTransform CreateThresholdTick(RectTransform track, string name, float normalizedX)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(track, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = new Vector2(normalizedX, 0f);
            rect.anchorMax = new Vector2(normalizedX, 1f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(2f, 4f);
            rect.anchoredPosition = Vector2.zero;
            go.GetComponent<Image>().color = InkColor;
            return rect;
        }

        private static void SetThresholdTick(RectTransform tick, float normalizedX)
        {
            float clamped = Mathf.Clamp01(normalizedX);
            tick.anchorMin = new Vector2(clamped, 0f);
            tick.anchorMax = new Vector2(clamped, 1f);
        }

        private static void SetBarRatio(RectTransform fill, float ratio)
        {
            fill.anchorMax = new Vector2(Mathf.Clamp01(ratio), 1f);
        }

        private Text CreateText(
            Transform parent,
            string name,
            string value,
            int fontSize,
            FontStyle style,
            Color color,
            TextAnchor alignment,
            Vector2 anchoredPosition,
            Vector2 sizeDelta,
            Vector2 anchorAndPivot)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = anchorAndPivot;
            rect.anchorMax = anchorAndPivot;
            rect.pivot = anchorAndPivot;
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = sizeDelta;

            var text = go.GetComponent<Text>();
            text.font = font;
            text.text = value;
            text.fontSize = fontSize;
            text.fontStyle = style;
            text.color = color;
            text.alignment = alignment;
            text.raycastTarget = false;
            return text;
        }

        private Button CreateButton(
            Transform parent,
            string name,
            string labelText,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 pivot,
            Vector2 anchoredPosition,
            Vector2 sizeDelta,
            int fontSize,
            Action onClick,
            out Text label)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = sizeDelta;

            var image = go.GetComponent<Image>();
            image.color = Color.white;

            var button = go.GetComponent<Button>();
            button.targetGraphic = image;
            button.colors = Theme.ToButtonColorBlock();
            bool modalButton = drawerOverlayRoot != null && parent.IsChildOf(drawerOverlayRoot.transform) ||
                encounterMenuRoot != null && parent.IsChildOf(encounterMenuRoot.transform);
            button.navigation = new Navigation { mode = modalButton ? Navigation.Mode.Automatic : Navigation.Mode.None };
            button.onClick.AddListener(() => onClick?.Invoke());

            var textGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            textGo.transform.SetParent(go.transform, false);
            var textRect = (RectTransform)textGo.transform;
            StretchFill(textRect);
            textRect.offsetMin = new Vector2(6f, 2f);
            textRect.offsetMax = new Vector2(-6f, -2f);

            label = textGo.GetComponent<Text>();
            label.font = font;
            label.text = labelText;
            label.fontSize = fontSize;
            label.fontStyle = FontStyle.Bold;
            label.color = InkColor;
            label.alignment = TextAnchor.MiddleCenter;
            label.raycastTarget = false;
            return button;
        }

        private static void StretchFill(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static void SetText(Text target, string value)
        {
            if (target != null && !string.Equals(target.text, value, StringComparison.Ordinal))
                target.text = value;
        }

        private static Font ResolveFont()
        {
            Font custom = Resources.Load<Font>("RainPassContract/RainPassUI");
            if (custom != null) return custom;
            Font builtin = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            return builtin != null ? builtin : Font.CreateDynamicFontFromOSFont("Arial", 16);
        }

        private static void DestroyObject(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (UnityEngine.Application.isPlaying) UnityEngine.Object.Destroy(obj);
            else UnityEngine.Object.DestroyImmediate(obj);
        }

        private sealed class SecondaryEnemyBar
        {
            internal SecondaryEnemyBar(RectTransform root, RectTransform healthFill, RectTransform postureFill, Image postureImage)
            {
                Root = root;
                HealthFill = healthFill;
                PostureFill = postureFill;
                PostureImage = postureImage;
            }

            internal RectTransform Root { get; }
            internal RectTransform HealthFill { get; }
            internal RectTransform PostureFill { get; }
            internal Image PostureImage { get; }
        }

        private sealed class DrawerItemBinding
        {
            internal DrawerItemBinding(string id, Button button, Text label, Image icon = null)
            {
                Id = id;
                Button = button;
                Label = label;
                Icon = icon;
            }

            internal string Id { get; }
            internal Button Button { get; }
            internal Text Label { get; }
            internal Image Icon { get; }
        }
    }
}
