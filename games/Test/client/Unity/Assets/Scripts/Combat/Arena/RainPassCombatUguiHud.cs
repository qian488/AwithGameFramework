using System;
using System.Collections.Generic;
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

        internal const string SoundConfirm = "Audio/Generated/ui_confirm";
        internal const string SoundCancel = "Audio/Generated/ui_cancel";
        internal const string SoundSynergyUnlock = "Audio/Generated/synergy_unlock";
        internal const string SoundVictoryFanfare = "Audio/Generated/victory_fanfare";
        internal const string SoundDeflectClang = "Audio/Generated/deflect_clang";

        private static readonly UiThemeTokens Theme = UiThemeTokens.CreateDefault();
        private static readonly Color SurfaceColor = Theme.PanelSurface.ToColor();
        private static readonly Color ElevatedColor = Theme.PanelElevated.ToColor();
        private static readonly Color ScrimColor = Theme.ScrimOverlay.ToColor();
        private static readonly Color InkColor = Theme.TextPrimary.ToColor();
        private static readonly Color MutedColor = Theme.TextMuted.ToColor();
        private static readonly Color AccentColor = Theme.Accent.ToColor();
        private static readonly Color DangerColor = Theme.Danger.ToColor();
        private static readonly Color AmberColor = new Color(0.95f, 0.72f, 0.34f, 1f);
        private static readonly Color BarTrackColor = new Color(0.08f, 0.11f, 0.15f, 0.94f);
        private static readonly Color HealthFillColor = new Color(0.24f, 0.76f, 0.70f, 1f);
        private static readonly Color BossHealthColor = new Color(0.88f, 0.29f, 0.26f, 1f);

        private readonly RainPassAdventureSession adventure;
        private readonly Action<AdventureRegionId> onRegionSelected;
        private readonly Action onLoadoutChanged;
        private readonly Font font;
        private readonly UnityUiSoundPlayer uiSound;
        private readonly Dictionary<string, Sprite> charmIconCache = new Dictionary<string, Sprite>(StringComparer.Ordinal);

        private GameObject canvasRoot;
        private GameObject ownedEventSystem;
        private RectTransform safeAreaRoot;

        // Top-Left Region Header
        private Text regionTitleText;
        private Text regionSubtitleText;
        private Text objectiveText;
        private Text progressMetaText;

        // Top-Center Boss / Target Multi-Phase Bar
        private GameObject bossPanel;
        private Text bossNameText;
        private Text bossPhaseText;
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

        // Center Impact Banner, Finish Hold & Reticles
        private GameObject impactBannerRoot;
        private Text impactBannerText;
        private GameObject finishPromptRoot;
        private RectTransform finishHoldFill;
        private GameObject lockReticleRoot;
        private RectTransform lockReticleRect;
        private GameObject bowCrosshairRoot;

        // Drawer Toggle & Campfire/Charms Drawer
        private Text drawerToggleLabel;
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

        private bool disposed;
        private bool visible;
        private bool drawerOpen;

        internal RainPassCombatUguiHud(
            Transform owner,
            RainPassAdventureSession adventureSession,
            Action<AdventureRegionId> regionSelectedCallback = null,
            Action loadoutChangedCallback = null)
        {
            adventure = adventureSession ?? throw new ArgumentNullException(nameof(adventureSession));
            onRegionSelected = regionSelectedCallback;
            onLoadoutChanged = loadoutChangedCallback;
            font = ResolveFont();
            uiSound = new UnityUiSoundPlayer(owner);

            BuildCanvas(owner);
            BuildTopLeftRegionHeader();
            BuildTopCenterBossBar();
            BuildTopRightToast();
            BuildBottomLeftPlayerHud();
            BuildCenterIndicators();
            BuildBottomRightControls();
            BuildCampfireDrawer();

            SetVisible(false);
        }

        internal bool IsVisible => visible && !disposed;
        internal bool IsDrawerOpen => drawerOpen && visible && !disposed;

        internal void SetVisible(bool show)
        {
            if (disposed || canvasRoot == null) return;
            visible = show;
            if (!show) drawerOpen = false;
            canvasRoot.SetActive(show);
            if (drawerOverlayRoot != null) drawerOverlayRoot.SetActive(show && drawerOpen);
        }

        internal void SetDrawerOpen(bool open, bool playSound = false)
        {
            if (disposed || !visible) return;
            bool changed = drawerOpen != open;
            drawerOpen = open;
            if (drawerOverlayRoot != null) drawerOverlayRoot.SetActive(drawerOpen);
            if (drawerOpen) RefreshDrawer();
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

        internal void ReleaseAudio()
        {
            uiSound?.ReleaseSources();
        }

        internal void Refresh(CombatRun run, PassSpace space, Camera lens, string impactCue, Color impactColor)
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

            if (drawerOpen) RefreshDrawer();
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
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            var safeNode = new GameObject("SafeArea", typeof(RectTransform), typeof(UnitySafeAreaFitter));
            safeNode.transform.SetParent(canvasRoot.transform, false);
            safeAreaRoot = (RectTransform)safeNode.transform;
            StretchFill(safeAreaRoot);

            if (EventSystem.current == null)
            {
                ownedEventSystem = new GameObject("RainPass HUD EventSystem");
                ownedEventSystem.transform.SetParent(owner, false);
                ownedEventSystem.AddComponent<EventSystem>();
                var uiModule = ownedEventSystem.AddComponent<InputSystemUIInputModule>();
                uiModule.AssignDefaultActions();
            }
        }

        private void BuildTopLeftRegionHeader()
        {
            RectTransform panel = CreatePanel(safeAreaRoot, "Region Header", ElevatedColor,
                new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(24f, -20f), new Vector2(360f, 112f));

            RectTransform accent = CreatePanel(panel, "Accent", AmberColor,
                new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                Vector2.zero, new Vector2(4f, 0f));
            accent.offsetMin = Vector2.zero;
            accent.offsetMax = new Vector2(4f, 0f);

            regionTitleText = CreateText(panel, "Title", "CEDAR OUTSKIRTS", 22, FontStyle.Bold, InkColor,
                TextAnchor.MiddleLeft, new Vector2(16f, -8f), new Vector2(332f, 28f), new Vector2(0f, 1f));
            regionSubtitleText = CreateText(panel, "Subtitle", "CH.1 · GROVE OUTRIDER", 13, FontStyle.Bold, AmberColor,
                TextAnchor.MiddleLeft, new Vector2(16f, -38f), new Vector2(332f, 20f), new Vector2(0f, 1f));
            objectiveText = CreateText(panel, "Objective", "Deflect the quick cuts.", 13, FontStyle.Normal, MutedColor,
                TextAnchor.MiddleLeft, new Vector2(16f, -60f), new Vector2(332f, 22f), new Vector2(0f, 1f));
            progressMetaText = CreateText(panel, "Meta", "CAMPFIRE RK.0  ·  0 SEALS  ·  NG+0", 12, FontStyle.Bold, AccentColor,
                TextAnchor.MiddleLeft, new Vector2(16f, -86f), new Vector2(332f, 18f), new Vector2(0f, 1f));
        }

        private void BuildTopCenterBossBar()
        {
            RectTransform panel = CreatePanel(safeAreaRoot, "Boss Bar Panel", ElevatedColor,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -20f), new Vector2(468f, 78f));
            bossPanel = panel.gameObject;

            bossNameText = CreateText(panel, "Boss Name", "GROVE OUTRIDER", 17, FontStyle.Bold, InkColor,
                TextAnchor.MiddleLeft, new Vector2(14f, -8f), new Vector2(260f, 22f), new Vector2(0f, 1f));
            bossPhaseText = CreateText(panel, "Boss Phase", "PHASE I", 12, FontStyle.Bold, AmberColor,
                TextAnchor.MiddleRight, new Vector2(-14f, -8f), new Vector2(180f, 22f), new Vector2(1f, 1f));

            RectTransform hpTrack = CreatePanel(panel, "Boss HP Track", BarTrackColor,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -36f), new Vector2(-28f, 15f));
            bossHealthFill = CreateBarFill(hpTrack, "Boss HP Fill", BossHealthColor, out _);
            bossPhase2Tick = CreateThresholdTick(hpTrack, "Phase2 Tick", 0.65f);
            bossPhase3Tick = CreateThresholdTick(hpTrack, "Phase3 Tick", 0.30f);

            RectTransform postureTrack = CreatePanel(panel, "Boss Posture Track", BarTrackColor,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -57f), new Vector2(-28f, 10f));
            bossPostureFill = CreateBarFill(postureTrack, "Boss Posture Fill", AmberColor, out bossPostureImage);

            bossPanel.SetActive(false);
        }

        private void BuildTopRightToast()
        {
            RectTransform panel = CreatePanel(safeAreaRoot, "Notification Toast", ElevatedColor,
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-24f, -20f), new Vector2(332f, 74f));
            toastPanel = panel.gameObject;

            RectTransform bar = CreatePanel(panel, "Toast Accent", AccentColor,
                new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                Vector2.zero, new Vector2(4f, 0f));
            bar.offsetMin = Vector2.zero;
            bar.offsetMax = new Vector2(4f, 0f);
            toastAccentBar = bar.GetComponent<Image>();

            toastTitleText = CreateText(panel, "Toast Title", "", 15, FontStyle.Bold, InkColor,
                TextAnchor.MiddleLeft, new Vector2(14f, -8f), new Vector2(308f, 22f), new Vector2(0f, 1f));
            toastBodyText = CreateText(panel, "Toast Body", "", 12, FontStyle.Normal, MutedColor,
                TextAnchor.UpperLeft, new Vector2(14f, -32f), new Vector2(308f, 36f), new Vector2(0f, 1f));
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
        }

        private void BuildCenterIndicators()
        {
            RectTransform impact = CreatePanel(safeAreaRoot, "Impact Banner", new Color(0.05f, 0.08f, 0.12f, 0.78f),
                new Vector2(0.5f, 0.68f), new Vector2(0.5f, 0.68f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(310f, 44f));
            impactBannerRoot = impact.gameObject;
            impactBannerText = CreateText(impact, "Impact Text", "", 22, FontStyle.Bold, AmberColor,
                TextAnchor.MiddleCenter, Vector2.zero, new Vector2(300f, 40f), new Vector2(0.5f, 0.5f));
            impactBannerRoot.SetActive(false);

            RectTransform finish = CreatePanel(safeAreaRoot, "Finish Prompt", ElevatedColor,
                new Vector2(0.5f, 0.28f), new Vector2(0.5f, 0.28f), new Vector2(0.5f, 0.5f),
                Vector2.zero, new Vector2(240f, 48f));
            finishPromptRoot = finish.gameObject;
            CreateText(finish, "Finish Label", "HOLD LMB  ·  FINISH", 15, FontStyle.Bold, AmberColor,
                TextAnchor.MiddleCenter, new Vector2(0f, -6f), new Vector2(228f, 22f), new Vector2(0.5f, 1f));
            RectTransform finishTrack = CreatePanel(finish, "Finish Track", BarTrackColor,
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 8f), new Vector2(204f, 8f));
            finishHoldFill = CreateBarFill(finishTrack, "Finish Fill", AmberColor, out _);
            finishPromptRoot.SetActive(false);

            var lockNode = new GameObject("Lock Reticle", typeof(RectTransform));
            lockNode.transform.SetParent(safeAreaRoot, false);
            lockReticleRect = (RectTransform)lockNode.transform;
            lockReticleRect.anchorMin = new Vector2(0.5f, 0.5f);
            lockReticleRect.anchorMax = new Vector2(0.5f, 0.5f);
            lockReticleRect.pivot = new Vector2(0.5f, 0.5f);
            lockReticleRect.sizeDelta = new Vector2(26f, 26f);
            CreateText(lockReticleRect, "Diamond", "<>", 18, FontStyle.Bold, AmberColor,
                TextAnchor.MiddleCenter, Vector2.zero, new Vector2(32f, 26f), new Vector2(0.5f, 0.5f));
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
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(14f, 2f));
            CreatePanel(crossRect, "V", AmberColor, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(2f, 14f));
            bowCrosshairRoot = crossNode;
            bowCrosshairRoot.SetActive(false);
        }

        private void BuildBottomRightControls()
        {
            RectTransform panel = CreatePanel(safeAreaRoot, "Controls Hint Panel", ElevatedColor,
                new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f),
                new Vector2(-24f, 22f), new Vector2(316f, 114f));

            CreateText(panel, "Line1", "LMB Strike   RMB Deflect   SPACE Dodge", 12, FontStyle.Bold, InkColor,
                TextAnchor.MiddleLeft, new Vector2(14f, -10f), new Vector2(290f, 18f), new Vector2(0f, 1f));
            CreateText(panel, "Line2", "1 Sword   2 Bow   E Technique   Q Tonic", 12, FontStyle.Normal, MutedColor,
                TextAnchor.MiddleLeft, new Vector2(14f, -32f), new Vector2(290f, 18f), new Vector2(0f, 1f));
            CreateText(panel, "Line3", "MMB Lock   ESC Pause", 11, FontStyle.Normal, MutedColor,
                TextAnchor.MiddleLeft, new Vector2(14f, -52f), new Vector2(290f, 16f), new Vector2(0f, 1f));

            CreateButton(panel, "Campfire Drawer Toggle", "CAMPFIRE & CHARMS  [TAB]",
                new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                new Vector2(0f, 10f), new Vector2(288f, 32f), 13, ToggleDrawer, out drawerToggleLabel);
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
                Vector2.zero, new Vector2(1060f, 610f));

            RectTransform topBar = CreatePanel(modal, "Top Accent", AmberColor,
                new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                Vector2.zero, new Vector2(0f, 3f));
            topBar.offsetMin = new Vector2(0f, -3f);
            topBar.offsetMax = Vector2.zero;

            CreateText(modal, "Drawer Title", "CAMPFIRE & CHARMS", 24, FontStyle.Bold, InkColor,
                TextAnchor.MiddleLeft, new Vector2(22f, -14f), new Vector2(310f, 32f), new Vector2(0f, 1f));
            drawerHeaderMetaText = CreateText(modal, "Drawer Meta", "", 14, FontStyle.Bold, AmberColor,
                TextAnchor.MiddleLeft, new Vector2(22f, -48f), new Vector2(540f, 22f), new Vector2(0f, 1f));

            upgradeCampfireButton = CreateButton(modal, "Upgrade Campfire", "KINDLE (+1 RANK)",
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-346f, -16f), new Vector2(180f, 36f), 12, HandleUpgradeCampfire, out upgradeCampfireLabel);
            ascendNgPlusButton = CreateButton(modal, "Ascend NG+", "ASCEND NG+",
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-180f, -16f), new Vector2(156f, 36f), 12, HandleAscendNgPlus, out ascendNgPlusLabel);
            CreateButton(modal, "Close Drawer", "RESUME [TAB]",
                new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-22f, -16f), new Vector2(146f, 36f), 12, () => SetDrawerOpen(false, playSound: true), out _);

            // Section 1: 6 Regions / Chapters
            CreateText(modal, "Regions Heading", "CHAPTERS & SHORTCUTS", 13, FontStyle.Bold, AccentColor,
                TextAnchor.MiddleLeft, new Vector2(22f, -82f), new Vector2(300f, 20f), new Vector2(0f, 1f));
            for (int i = 0; i < RainPassAdventureRules.Regions.Count; i++)
            {
                AdventureRegionSpec region = RainPassAdventureRules.Regions[i];
                AdventureRegionId capturedId = region.Id;
                float x = 22f + i * 170f;
                Button btn = CreateButton(modal, "Region_" + region.Id, region.Name,
                    new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(x, -106f), new Vector2(162f, 54f), 11,
                    () => HandleSelectRegion(capturedId), out Text label);
                regionButtons.Add(new DrawerItemBinding(region.Id.ToString(), btn, label));
            }

            // Section 2: 12 Charms / Relics (3 columns x 4 rows)
            CreateText(modal, "Charms Heading", "CHARMS & RELICS (EQUIP OR UNLOCK WITH SEALS)", 13, FontStyle.Bold, AccentColor,
                TextAnchor.MiddleLeft, new Vector2(22f, -172f), new Vector2(460f, 20f), new Vector2(0f, 1f));
            for (int i = 0; i < RainPassAdventureRules.Charms.Count; i++)
            {
                CharmSpec charm = RainPassAdventureRules.Charms[i];
                string capturedId = charm.Id;
                int col = i % 3;
                int row = i / 3;
                float x = 22f + col * 342f;
                float y = -196f - row * 54f;
                Button btn = CreateButton(modal, "Charm_" + charm.Id, charm.Name,
                    new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(x, y), new Vector2(332f, 48f), 11,
                    () => HandleCharmClick(capturedId), out Text label);
                Image iconImage = AttachCharmIcon(btn.transform, LoadCharmIcon(charm), label);
                charmButtons.Add(new DrawerItemBinding(charm.Id, btn, label, iconImage));
            }

            // Section 3: 6 Weapon Techniques
            CreateText(modal, "Tech Heading", "WEAPON TECHNIQUES (3 SWORD · 3 BOW)", 13, FontStyle.Bold, AccentColor,
                TextAnchor.MiddleLeft, new Vector2(22f, -420f), new Vector2(400f, 20f), new Vector2(0f, 1f));
            for (int i = 0; i < RainPassAdventureRules.Techniques.Count; i++)
            {
                WeaponTechniqueSpec tech = RainPassAdventureRules.Techniques[i];
                string capturedId = tech.Id;
                float x = 22f + i * 170f;
                Button btn = CreateButton(modal, "Tech_" + tech.Id, tech.Name,
                    new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(x, -444f), new Vector2(162f, 44f), 11,
                    () => HandleTechniqueClick(capturedId), out Text label);
                techniqueButtons.Add(new DrawerItemBinding(tech.Id, btn, label));
            }

            // Section 4: 4 NG+ Challenge Affixes
            CreateText(modal, "Affix Heading", "CHALLENGE AFFIXES (MULTIPLY SEAL REWARDS)", 13, FontStyle.Bold, AmberColor,
                TextAnchor.MiddleLeft, new Vector2(22f, -498f), new Vector2(420f, 20f), new Vector2(0f, 1f));
            for (int i = 0; i < RainPassAdventureRules.Affixes.Count; i++)
            {
                ChallengeAffixSpec affix = RainPassAdventureRules.Affixes[i];
                ChallengeAffixId capturedId = affix.Id;
                float x = 22f + i * 256f;
                Button btn = CreateButton(modal, "Affix_" + affix.Id, affix.Name,
                    new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                    new Vector2(x, -522f), new Vector2(246f, 38f), 11,
                    () => HandleAffixClick(capturedId), out Text label);
                affixButtons.Add(new DrawerItemBinding(affix.Id.ToString(), btn, label));
            }

            // Footer: Live Stat Summary
            drawerStatsSummaryText = CreateText(modal, "Stats Summary", "", 13, FontStyle.Bold, InkColor,
                TextAnchor.MiddleLeft, new Vector2(22f, 14f), new Vector2(1016f, 26f), new Vector2(0f, 0f));

            drawerOverlayRoot.SetActive(false);
        }

        private void RefreshHeader(CombatRun run, AdventureRegionSpec region)
        {
            string routeName = run.Map != null ? run.Map.Name : region.Name;
            regionTitleText.text = routeName.ToUpperInvariant();

            string area = run.TrialOpponent != null
                ? run.TrialOpponent.Name
                : run.Map != null
                    ? (run.Encounter == Encounter.Courtyard ? run.Map.Patrol.Name : run.Map.Boss.Name)
                    : $"CH.{region.ChapterNumber} · {(run.Encounter == Encounter.Gate ? region.BossName : region.Name)}";
            regionSubtitleText.text = area.ToUpperInvariant();

            if (run.Status == RunStatus.Proceed)
                objectiveText.text = "Gate open. Advance toward the boss arena.";
            else if (run.Map != null)
                objectiveText.text = run.Encounter == Encounter.Courtyard ? run.Map.Advice : run.Map.BossAdvice;
            else
                objectiveText.text = region.Subtitle;

            progressMetaText.text = $"CAMPFIRE RK.{adventure.CampfireRank}  ·  {adventure.Seals} SEALS  ·  CHARMS {adventure.UsedCharmSlots}/{adventure.CharmSlotBudget}  ·  NG+{adventure.NgPlusTier}";
        }

        private void RefreshPlayerBars(CombatRun run, AdventureCombatBalance balance)
        {
            FighterView player = run.View(0);
            float hpRatio = player.HealthLimit > 0 ? Mathf.Clamp01((float)player.Vitality.Health / player.HealthLimit) : 0f;
            float postureRatio = player.PostureLimit > 0 ? Mathf.Clamp01((float)player.Vitality.Posture / player.PostureLimit) : 0f;

            SetBarRatio(playerHealthFill, hpRatio);
            playerHealthText.text = $"{player.Vitality.Health}/{player.HealthLimit}";

            SetBarRatio(playerPostureFill, postureRatio);
            playerPostureImage.color = player.Broken ? DangerColor : AmberColor;
            playerPostureStateText.text = player.Broken ? "BROKEN" : run.DeflectRemaining > 0 ? "DEFLECT" : "READY";
            playerPostureStateText.color = player.Broken ? DangerColor : run.DeflectRemaining > 0 ? AccentColor : MutedColor;

            WeaponTechniqueSpec tech = adventure.GetEquippedTechnique(run.Weapon);
            string techName = tech != null ? tech.Name.ToUpperInvariant() : "NONE";
            if (run.Weapon == PlayerWeapon.Bow)
            {
                weaponBadgeText.text = run.ArrowsRemaining > 0
                    ? $"BOW  ·  {run.ArrowsRemaining}/{run.QuiverCapacity} ARROWS  ·  {techName}"
                    : "QUIVER EMPTY  ·  PRESS [1] SWORD";
                weaponBadgeText.color = run.ArrowsRemaining > 0 ? InkColor : AmberColor;
            }
            else
            {
                weaponBadgeText.text = $"SWORD  ·  {techName}  (DMG {balance.PlayerSwordDamage})";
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
            cooldownStripText.text = $"[E] TECH {techCd}   ·   [Q] TONIC {adventure.HealingCharges}/{adventure.MaxHealingCharges} ({tonicCd})";
        }

        private void RefreshBossBar(CombatRun run, AdventureRegionSpec region)
        {
            int targetActor = ResolvePrimaryEnemy(run);
            if (targetActor <= 0)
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

            SetThresholdTick(bossPhase2Tick, region.Phase2HealthThreshold);
            SetThresholdTick(bossPhase3Tick, region.Phase3HealthThreshold);

            string enemyName = run.TrialOpponent != null
                ? run.TrialOpponent.Name
                : run.Map != null
                    ? (run.Encounter == Encounter.Gate ? run.Map.Boss.Name : run.Map.Patrol.Name)
                    : (run.Encounter == Encounter.Gate ? region.BossName : "Pass Sentinel");
            bossNameText.text = enemyName.ToUpperInvariant();

            BossPhase phase = run.Encounter == Encounter.Gate
                ? adventure.UpdateBossHealth(enemy.Vitality.Health, enemy.HealthLimit)
                : RainPassAdventureRules.EvaluateBossPhase(adventure.CurrentRegion, enemy.Vitality.Health, enemy.HealthLimit);

            if (phase == BossPhase.Phase3Desperation)
            {
                bossPhaseText.text = "PHASE III · DESPERATION";
                bossPhaseText.color = DangerColor;
            }
            else if (phase == BossPhase.Phase2Enrage)
            {
                bossPhaseText.text = "PHASE II · ENRAGE";
                bossPhaseText.color = AmberColor;
            }
            else
            {
                bossPhaseText.text = "PHASE I · OPENING";
                bossPhaseText.color = AccentColor;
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
                statusBadgeLabels[i].text = label + stacks + time;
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
            toastTitleText.text = message.Title.ToUpperInvariant();
            toastBodyText.text = message.Body;
            toastAccentBar.color = message.Severity == NotificationSeverity.Error ? DangerColor
                : message.Severity == NotificationSeverity.Warning ? AmberColor
                : message.Severity == NotificationSeverity.Success ? AccentColor : InkColor;
        }

        private void RefreshCenterIndicators(CombatRun run, PassSpace space, Camera lens, string impactCue, Color impactColor)
        {
            bool showImpact = !string.IsNullOrEmpty(impactCue) && !drawerOpen;
            impactBannerRoot.SetActive(showImpact);
            if (showImpact)
            {
                impactBannerText.text = impactCue;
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
                    Vector3 worldPos = space.Fighter(run.Locked).Root.position + Vector3.up * 1.65f;
                    Vector3 screenPos = lens.WorldToScreenPoint(worldPos);
                    if (screenPos.z > 0f && RectTransformUtility.ScreenPointToLocalPointInRectangle(
                        safeAreaRoot, new Vector2(screenPos.x, screenPos.y), null, out Vector2 local))
                    {
                        lockReticleRect.anchoredPosition = local;
                        showLock = true;
                    }
                }
            }
            lockReticleRoot.SetActive(showLock);
        }

        private void RefreshDrawer()
        {
            drawerHeaderMetaText.text =
                $"CAMPFIRE RANK {adventure.CampfireRank}/{RainPassAdventureRules.MaxCampfireRank}  ·  " +
                $"SEALS: {adventure.Seals}  ·  SLOTS: {adventure.UsedCharmSlots}/{adventure.CharmSlotBudget}  ·  NG+{adventure.NgPlusTier}";

            bool canUpgrade = adventure.CampfireRank < RainPassAdventureRules.MaxCampfireRank;
            if (canUpgrade)
            {
                int cost = RainPassAdventureRules.GetCampfireUpgradeCost(adventure.CampfireRank);
                upgradeCampfireLabel.text = $"KINDLE RK.{adventure.CampfireRank + 1} ({cost} S)";
                upgradeCampfireButton.interactable = adventure.Seals >= cost;
            }
            else
            {
                upgradeCampfireLabel.text = "CAMPFIRE MAXED";
                upgradeCampfireButton.interactable = false;
            }

            ascendNgPlusButton.interactable = adventure.CanAscendNgPlus;
            ascendNgPlusLabel.text = adventure.CanAscendNgPlus
                ? $"ASCEND NG+{adventure.NgPlusTier + 1}"
                : $"CLEAR CH.6 FOR NG+{adventure.NgPlusTier + 1}";

            for (int i = 0; i < RainPassAdventureRules.Regions.Count; i++)
            {
                AdventureRegionSpec region = RainPassAdventureRules.Regions[i];
                DrawerItemBinding binding = regionButtons[i];
                bool unlocked = adventure.IsRegionUnlocked(region.Id);
                bool current = adventure.CurrentRegion == region.Id;
                bool shortcut = adventure.HasShortcut(region.Id);
                string tag = current ? "[ACTIVE]" : shortcut ? "[SHORTCUT]" : unlocked ? "[OPEN]" : "[LOCKED]";
                binding.Label.text = $"CH.{region.ChapterNumber} {region.Name}\n{tag} · {region.BossName}";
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
                binding.Label.text = $"{charm.Name} ({charm.SlotCost}S)  {state}\n{charm.Category}";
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
                binding.Label.text = $"{tech.Name}\n{tech.WeaponKind} · {tech.CooldownSeconds:0.#}s {state}";
                binding.Button.interactable = unlocked;
                binding.Label.color = equipped ? AccentColor : unlocked ? InkColor : MutedColor;
            }

            for (int i = 0; i < RainPassAdventureRules.Affixes.Count; i++)
            {
                ChallengeAffixSpec affix = RainPassAdventureRules.Affixes[i];
                DrawerItemBinding binding = affixButtons[i];
                bool active = adventure.IsAffixActive(affix.Id);
                int pct = (int)Math.Round(affix.SealMultiplierBonus * 100f);
                binding.Label.text = $"{affix.Name} (+{pct}% S)  {(active ? "[ON]" : "[OFF]")}";
                binding.Label.color = active ? AmberColor : InkColor;
            }

            AdventureCombatBalance bal = adventure.ComputeCombatBalance();
            drawerStatsSummaryText.text =
                $"LIVE STATS  |  HP {bal.PlayerMaxHealth}  ·  POSTURE {bal.PlayerMaxPosture}  ·  " +
                $"SWORD {bal.PlayerSwordDamage}  ·  BOW {bal.PlayerBowDamage}  ·  QUIVER {bal.PlayerQuiverCapacity}  ·  " +
                $"DEFLECT {bal.PlayerDeflectTicks}t  ·  SEALS x{bal.SealRewardMultiplier:0.00}";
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

        private void HandleAscendNgPlus()
        {
            if (adventure.TryAscendNgPlus())
            {
                PlaySound(SoundVictoryFanfare, 0.82f);
                onLoadoutChanged?.Invoke();
                RefreshDrawer();
            }
            else
            {
                PlaySound(SoundCancel, 0.60f);
            }
        }

        private void HandleSelectRegion(AdventureRegionId regionId)
        {
            if (adventure.TrySelectRegion(regionId))
            {
                PlaySound(SoundConfirm, 0.74f);
                onRegionSelected?.Invoke(regionId);
                if (drawerOpen) RefreshDrawer();
            }
            else
            {
                PlaySound(SoundCancel, 0.60f);
            }
        }

        private void HandleCharmClick(string charmId)
        {
            bool wasUnlocked = adventure.IsCharmUnlocked(charmId);
            bool changed = wasUnlocked
                ? adventure.TryToggleCharm(charmId)
                : adventure.TryUnlockCharm(charmId);
            if (changed)
            {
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
                PlaySound(SoundConfirm, 0.72f);
                onLoadoutChanged?.Invoke();
                RefreshDrawer();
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
            button.navigation = new Navigation { mode = Navigation.Mode.None };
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

        private static Font ResolveFont()
        {
            Font builtin = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            return builtin != null ? builtin : Font.CreateDynamicFontFromOSFont("Arial", 16);
        }

        private static void DestroyObject(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (UnityEngine.Application.isPlaying) UnityEngine.Object.Destroy(obj);
            else UnityEngine.Object.DestroyImmediate(obj);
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
