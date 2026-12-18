using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;
using AwithGameFrame.Extensions.Presentation;
using AwithGameFrame.Unity.Audio;
using AwithGameFrame.Unity.Presentation;
using BBads.Backpack;
using BBads.Combat;
using BBads.Timeline;
using Test.Application.BBads;
using Test.Domain.BBads;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace BBads.UI
{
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
            public Text TitleText;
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

        private readonly List<OfferCardWidgets> offerCards = new List<OfferCardWidgets>(BBadsCampaignRules.ShopSlotCount);
        private readonly List<TalentButtonWidgets> talentButtons = new List<TalentButtonWidgets>(6);
        private readonly Dictionary<int, int> grantedInventoryVersions = new Dictionary<int, int>();

        private Font uiFont;
        private GameObject canvasRoot;
        private GameObject overlayPanel;
        private Image chapterBannerImage;
        private Button toggleButton;
        private Text headerSummaryText;
        private Text stageInfoText;
        private Text synergiesSummaryText;
        private Text statsSummaryText;
        private Button refreshShopButton;
        private Text refreshShopLabel;
        private Button expandBagButton;
        private Text expandBagLabel;
        private Button autoMergeButton;
        private Button deployStageButton;
        private Button clearStageButton;
        private Button saveButton;
        private GameObject toastBanner;
        private Image toastBackground;
        private Text toastText;

        private UnityUiSoundPlayer soundPlayer;
        private PlayerBase livePlayerBase;
        private BackpackController liveBackpack;
        private ScenarioRunner liveScenarioRunner;
        private CombatWorld liveCombatWorld;
        private bool isCampaignStageActive;
        private bool allowToastWhileCollapsed;
        private bool initialized;
        private bool isDestroyed;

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
        public int LiveGrantedItemCount { get; private set; }

        public event Action<BBadsStageDefinition> StageDeployed;

        public void Configure(BBadsCampaignSession existingSession = null, bool startOpen = false)
        {
            EnsureInitialized(existingSession);
            SetOverlayOpen(startOpen);
            RefreshView();
        }

        public void BindLiveBattle(
            PlayerBase playerBase,
            BackpackController backpack,
            ScenarioRunner scenarioRunner,
            CombatWorld combatWorld)
        {
            UnbindLiveBattleEvents();

            liveCombatWorld = combatWorld;
            livePlayerBase = playerBase != null ? playerBase : (combatWorld != null ? combatWorld.PlayerBase : null);
            liveBackpack = backpack;
            liveScenarioRunner = scenarioRunner;
            grantedInventoryVersions.Clear();
            LiveGrantedItemCount = 0;
            isCampaignStageActive = false;

            if (liveScenarioRunner != null)
            {
                liveScenarioRunner.Completed += OnLiveScenarioCompleted;
            }
            if (livePlayerBase != null)
            {
                livePlayerBase.Destroyed += OnLivePlayerBaseDestroyed;
            }

            if (initialized)
            {
                RefreshView();
            }
        }

        public void SetOverlayOpen(bool open)
        {
            EnsureInitialized(Session);
            IsOverlayOpen = open;
            if (overlayPanel != null)
            {
                overlayPanel.SetActive(open);
            }
            if (open)
            {
                RefreshView();
            }
            else
            {
                allowToastWhileCollapsed = false;
                if (toastBanner != null)
                {
                    toastBanner.SetActive(false);
                }
            }
        }

        public void ToggleOverlay()
        {
            SetOverlayOpen(!IsOverlayOpen);
        }

        public void SelectStage(int stageNumber)
        {
            EnsureInitialized(Session);
            int clamped = Math.Clamp(stageNumber, 1, Math.Max(1, Session.HighestUnlockedStage));
            SelectedStageNumber = clamped;
            if (Session.HasActiveRun && Session.InIntermission)
            {
                Session.TrySelectStage(clamped, out _);
            }
            RefreshView();
        }

        public Task SaveProgressAsync()
        {
            EnsureInitialized(Session);
            if (!Session.CanPersist)
            {
                return Task.CompletedTask;
            }

            return Session.SaveAsync();
        }

        public void RefreshView()
        {
            if (!initialized || Session == null)
            {
                return;
            }

            SelectedStageNumber = Math.Clamp(SelectedStageNumber, 1, Math.Max(1, Session.HighestUnlockedStage));
            UpdateHeader();
            UpdateStageSection();
            UpdateShopSection();
            UpdateSynergiesAndStats();
            UpdateTalentSection();
            UpdateToastBanner(Session.Notifications.Active);
        }

        private void Awake()
        {
            EnsureInitialized(Session);
        }

        private void Update()
        {
            if (Session == null)
            {
                return;
            }

            float dt = Time.unscaledDeltaTime;
            if (dt > 0f)
            {
                Session.Tick(dt);
            }
        }

        private void OnDestroy()
        {
            isDestroyed = true;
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

            if (!Session.HasActiveRun)
            {
                Session.StartRun(1, 1001u);
            }

            SelectedStageNumber = Session.CurrentStageNumber;

            if (initialized)
            {
                return;
            }

            Theme = UiThemeTokens.CreateDefault();
            uiFont = ResolveUiFont();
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
            toggleButton = CreateButton(safeRect, ToggleButtonName, "Campaign / Shop", OnToggleClicked, out _);
            RectTransform toggleRect = (RectTransform)toggleButton.transform;
            toggleRect.anchorMin = new Vector2(0f, 1f);
            toggleRect.anchorMax = new Vector2(0f, 1f);
            toggleRect.pivot = new Vector2(0f, 1f);
            toggleRect.sizeDelta = new Vector2(168f, 38f);
            toggleRect.anchoredPosition = new Vector2(12f, -12f);

            // Toast Notification Banner (top center, hidden when idle)
            BuildToastBanner(safeRect);

            // Collapsible Main Overlay Panel (collapsed by default)
            BuildOverlayPanel(safeRect);
            overlayPanel.SetActive(false);
            IsOverlayOpen = false;
        }

        private void BuildToastBanner(RectTransform parent)
        {
            toastBanner = new GameObject("ToastBanner", typeof(RectTransform), typeof(Image));
            RectTransform rect = (RectTransform)toastBanner.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = new Vector2(0.5f, 1f);
            rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.sizeDelta = new Vector2(460f, 44f);
            rect.anchoredPosition = new Vector2(0f, -88f);

            toastBackground = toastBanner.GetComponent<Image>();
            toastBackground.color = Theme.PanelElevated.ToColor();
            toastBackground.raycastTarget = false;

            toastText = CreateText(rect, "ToastText", string.Empty, Theme.CaptionFontSize, TextAnchor.MiddleCenter, Theme.TextPrimary.ToColor());
            StretchFull(toastText.rectTransform, 10f, 4f);
            toastBanner.SetActive(false);
        }

        private void BuildOverlayPanel(RectTransform parent)
        {
            overlayPanel = new GameObject(OverlayPanelName, typeof(RectTransform), typeof(Image));
            RectTransform scrimRect = (RectTransform)overlayPanel.transform;
            scrimRect.SetParent(parent, false);
            StretchFull(scrimRect);
            overlayPanel.GetComponent<Image>().color = Theme.ScrimOverlay.ToColor();

            GameObject window = new GameObject("Window", typeof(RectTransform), typeof(Image));
            RectTransform windowRect = (RectTransform)window.transform;
            windowRect.SetParent(scrimRect, false);
            windowRect.anchorMin = new Vector2(0.05f, 0.05f);
            windowRect.anchorMax = new Vector2(0.95f, 0.95f);
            windowRect.offsetMin = Vector2.zero;
            windowRect.offsetMax = Vector2.zero;
            window.GetComponent<Image>().color = Theme.PanelElevated.ToColor();

            VerticalLayoutGroup rootLayout = window.AddComponent<VerticalLayoutGroup>();
            int pad = Mathf.RoundToInt(Theme.PanelPadding * 0.75f);
            rootLayout.padding = new RectOffset(pad, pad, pad, pad);
            rootLayout.spacing = Theme.ControlSpacing * 0.75f;
            rootLayout.childControlWidth = true;
            rootLayout.childControlHeight = true;
            rootLayout.childForceExpandWidth = true;
            rootLayout.childForceExpandHeight = false;

            BuildHeaderRow(windowRect);
            BuildStageRow(windowRect);
            BuildShopSection(windowRect);
            BuildStatsAndSynergiesRow(windowRect);
            BuildTalentRow(windowRect);
        }

        private void BuildHeaderRow(RectTransform parent)
        {
            RectTransform headerBox = CreatePanelSection(parent, "HeaderBannerPanel", 58f);

            Sprite bannerSprite = Resources.Load<Sprite>(ChapterBannerResourceKey);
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
            AddLayoutElement(headerSummaryText.gameObject, flexibleWidth: 1f, preferredHeight: 44f);

            saveButton = CreateButton(row, "SaveButton", "Save", OnSaveClicked, out _);
            AddLayoutElement(saveButton.gameObject, preferredWidth: 92f, preferredHeight: 36f);

            Button closeButton = CreateButton(row, "CloseButton", "Close", OnCloseClicked, out _);
            AddLayoutElement(closeButton.gameObject, preferredWidth: 92f, preferredHeight: 36f);
        }

        private void BuildStageRow(RectTransform parent)
        {
            RectTransform box = CreatePanelSection(parent, "StageSection", 104f);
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

            clearStageButton = CreateButton(navRow, "ClearStageBtn", "Simulate Win", OnSimulateStageVictoryClicked, out _);
            AddLayoutElement(clearStageButton.gameObject, preferredWidth: 128f, preferredHeight: 34f);

            stageInfoText = CreateText(box, "StageInfoText", string.Empty, Theme.CaptionFontSize, TextAnchor.MiddleLeft, Theme.TextPrimary.ToColor());
            AddLayoutElement(stageInfoText.gameObject, preferredHeight: 40f);
        }

        private void BuildShopSection(RectTransform parent)
        {
            RectTransform box = CreatePanelSection(parent, "ShopSection", 174f);
            VerticalLayoutGroup layout = box.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(10, 10, 8, 8);
            layout.spacing = 6f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            RectTransform cardsRow = CreateHorizontalRow(box, "OfferCardsRow", 112f, 8f);
            offerCards.Clear();
            for (int i = 0; i < BBadsCampaignRules.ShopSlotCount; i++)
            {
                int slotIndex = i;
                RectTransform card = CreatePanelSection(cardsRow, "OfferCard_" + i, 110f);
                AddLayoutElement(card.gameObject, flexibleWidth: 1f, preferredHeight: 110f);

                VerticalLayoutGroup cardLayout = card.gameObject.AddComponent<VerticalLayoutGroup>();
                cardLayout.padding = new RectOffset(8, 8, 6, 6);
                cardLayout.spacing = 4f;
                cardLayout.childControlWidth = true;
                cardLayout.childControlHeight = true;
                cardLayout.childForceExpandWidth = true;
                cardLayout.childForceExpandHeight = false;

                Text title = CreateText(card, "Title", string.Empty, Theme.CaptionFontSize, TextAnchor.MiddleLeft, Theme.TextPrimary.ToColor());
                AddLayoutElement(title.gameObject, preferredHeight: 24f);

                Text meta = CreateText(card, "Meta", string.Empty, Math.Max(12, Theme.CaptionFontSize - 2), TextAnchor.MiddleLeft, Theme.TextMuted.ToColor());
                AddLayoutElement(meta.gameObject, preferredHeight: 28f);

                RectTransform btnRow = CreateHorizontalRow(card, "Actions", 34f, 6f);
                Button buyBtn = CreateButton(btnRow, "BuyBtn_" + i, "Buy", () => OnBuyOfferClicked(slotIndex), out Text buyLabel);
                AddLayoutElement(buyBtn.gameObject, flexibleWidth: 1f, preferredHeight: 32f);

                Button lockBtn = CreateButton(btnRow, "LockBtn_" + i, "Lock", () => OnToggleLockClicked(slotIndex), out Text lockLabel);
                AddLayoutElement(lockBtn.gameObject, preferredWidth: 74f, preferredHeight: 32f);

                offerCards.Add(new OfferCardWidgets
                {
                    TitleText = title,
                    MetaText = meta,
                    BuyButton = buyBtn,
                    BuyLabel = buyLabel,
                    LockButton = lockBtn,
                    LockLabel = lockLabel
                });
            }

            RectTransform actionsRow = CreateHorizontalRow(box, "ShopActionsRow", 38f, 8f);
            refreshShopButton = CreateButton(actionsRow, "RefreshShopBtn", "Refresh", OnRefreshShopClicked, out refreshShopLabel);
            AddLayoutElement(refreshShopButton.gameObject, flexibleWidth: 1f, preferredHeight: 36f);

            expandBagButton = CreateButton(actionsRow, "ExpandBagBtn", "Expand Bag", OnExpandBagClicked, out expandBagLabel);
            AddLayoutElement(expandBagButton.gameObject, flexibleWidth: 1f, preferredHeight: 36f);

            autoMergeButton = CreateButton(actionsRow, "AutoMergeBtn", "Auto-Merge Items", OnAutoMergeClicked, out _);
            AddLayoutElement(autoMergeButton.gameObject, flexibleWidth: 1f, preferredHeight: 36f);
        }

        private void BuildStatsAndSynergiesRow(RectTransform parent)
        {
            RectTransform row = CreateHorizontalRow(parent, "SynergiesAndStatsRow", 116f, 8f);

            RectTransform synBox = CreatePanelSection(row, "SynergiesBox", 114f);
            AddLayoutElement(synBox.gameObject, flexibleWidth: 1.25f, preferredHeight: 114f);
            synergiesSummaryText = CreateText(synBox, "SynergiesText", string.Empty, Math.Max(12, Theme.CaptionFontSize - 1), TextAnchor.UpperLeft, Theme.TextPrimary.ToColor());
            StretchFull(synergiesSummaryText.rectTransform, 10f, 8f);

            RectTransform statsBox = CreatePanelSection(row, "StatsBox", 114f);
            AddLayoutElement(statsBox.gameObject, flexibleWidth: 1f, preferredHeight: 114f);
            statsSummaryText = CreateText(statsBox, "StatsText", string.Empty, Math.Max(12, Theme.CaptionFontSize - 1), TextAnchor.UpperLeft, Theme.Accent.ToColor());
            StretchFull(statsSummaryText.rectTransform, 10f, 8f);
        }

        private void BuildTalentRow(RectTransform parent)
        {
            RectTransform box = CreatePanelSection(parent, "TalentSection", 88f);
            VerticalLayoutGroup layout = box.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(10, 10, 6, 6);
            layout.spacing = 4f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            Text heading = CreateText(box, "TalentsHeading", "Meta Progression Talents (Spend Campaign Stars / Endless Emblems)", Math.Max(12, Theme.CaptionFontSize - 1), TextAnchor.MiddleLeft, Theme.TextMuted.ToColor());
            AddLayoutElement(heading.gameObject, preferredHeight: 22f);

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

        private void UpdateHeader()
        {
            if (headerSummaryText == null)
            {
                return;
            }

            headerSummaryText.text = string.Format(
                CultureInfo.InvariantCulture,
                "BBADS CAMPAIGN  |  Gold: {0}g  |  Stars: {1} ({2} total)  |  Bag: {3}/{4} (Res {5}/{6})  |  Unlocked: {7}  |  Best Endless: {8}",
                Session.Gold,
                Session.AvailableStars,
                Session.TotalEarnedStars,
                Session.UsedBagSlots,
                Session.BagCapacity,
                Session.UsedReserveSlots,
                BBadsCampaignRules.ReserveCapacity,
                Session.HighestUnlockedStage,
                Session.BestEndlessWave);

            if (saveButton != null)
            {
                saveButton.interactable = Session.CanPersist;
            }
        }

        private void UpdateStageSection()
        {
            if (stageInfoText == null)
            {
                return;
            }

            BBadsStageDefinition stage = BBadsCampaignRules.GetStage(SelectedStageNumber);
            int stars = Session.GetStageStars(stage.StageNumber);
            string bossTag = stage.IsBossStage ? " [BOSS: " + stage.BossUnitId + "]" : string.Empty;
            string modeTag = stage.IsEndless ? "ENDLESS" : ("CH." + stage.Chapter);
            string liveTag = isCampaignStageActive && livePlayerBase != null
                ? string.Format(CultureInfo.InvariantCulture, " | LIVE Hull: {0:F0}/{1:F0}", livePlayerBase.CurrentHealth, livePlayerBase.MaxHealth)
                : string.Empty;

            stageInfoText.text = string.Format(
                CultureInfo.InvariantCulture,
                "[{0}] {1} ({2}){3}\nWaves: {4} | Budget: {5} | Hazard: {6} | Reward: {7}g | Best: {8}/{9}★{10}",
                modeTag,
                stage.StageTitle,
                stage.ChapterName,
                bossTag,
                stage.WaveCount,
                stage.EnemyWaveBudget,
                BBadsCampaignRules.GetHazardDisplayName(stage.Hazard),
                stage.GoldReward + stage.BossBonusGold,
                stars,
                stage.MaxStars,
                liveTag);
        }

        private void UpdateShopSection()
        {
            BBadsShopState shop = Session.Shop;
            bool inShop = Session.HasActiveRun && Session.InIntermission && shop != null;

            for (int i = 0; i < offerCards.Count; i++)
            {
                OfferCardWidgets card = offerCards[i];
                if (!inShop || i >= shop.Offers.Count)
                {
                    card.TitleText.text = "Shop Closed";
                    card.MetaText.text = "Clear wave for intermission";
                    card.BuyButton.interactable = false;
                    card.LockButton.interactable = false;
                    continue;
                }

                BBadsShopOffer offer = shop.Offers[i];
                BBadsShopItemDefinition def = BBadsCampaignRules.GetShopItem(offer.ItemId);
                string synText = def.SecondarySynergy.HasValue
                    ? BBadsCampaignRules.GetSynergyDisplayName(def.PrimarySynergy) + " / " + BBadsCampaignRules.GetSynergyDisplayName(def.SecondarySynergy.Value)
                    : BBadsCampaignRules.GetSynergyDisplayName(def.PrimarySynergy);

                card.TitleText.text = string.Format(CultureInfo.InvariantCulture, "{0} (R{1})", def.DisplayName, def.Rarity);
                card.MetaText.text = string.Format(CultureInfo.InvariantCulture, "{0} | {1} slot(s)", synText, def.SlotSize);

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
        }

        private void UpdateSynergiesAndStats()
        {
            if (synergiesSummaryText != null)
            {
                var sb = new StringBuilder();
                sb.AppendLine("Active Synergies (2 / 4 / 6-Piece):");
                IReadOnlyList<BBadsSynergyBonus> synergies = Session.ActiveSynergies;
                for (int i = 0; i < synergies.Count; i++)
                {
                    BBadsSynergyBonus syn = synergies[i];
                    string badge = syn.IsActive
                        ? string.Format(CultureInfo.InvariantCulture, "[{0}pc ACTIVE]", syn.ActiveTier)
                        : "[0pc]";
                    sb.AppendFormat(
                        CultureInfo.InvariantCulture,
                        "- {0}: {1} {2}\n",
                        BBadsCampaignRules.GetSynergyDisplayName(syn.Synergy),
                        syn.ActiveCount,
                        badge);
                }
                synergiesSummaryText.text = sb.ToString().TrimEnd();
            }

            if (statsSummaryText != null)
            {
                BBadsCombatStatsSnapshot snap = Session.GetEffectiveCombatSnapshot();
                statsSummaryText.text = string.Format(
                    CultureInfo.InvariantCulture,
                    "Effective Combat Stats (StatCollection):\nATK: {0:F1}   |   HP: {1:F0}\nCharge Rate: {2:P0}   |   Armor: {3:F1}\nBase Hull: {4:F0}/{5:F0}   |   Gold Mult: {6:P0}\nActive Synergies: {7}   |   Status Effects: {8}",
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
                    widget.Button.interactable = Session.AvailableStars >= cost;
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
                toastBanner.SetActive(false);
                return;
            }

            if (!IsOverlayOpen && !allowToastWhileCollapsed)
            {
                toastBanner.SetActive(false);
                return;
            }

            toastBanner.SetActive(true);
            toastText.text = string.IsNullOrEmpty(active.Body)
                ? active.Title
                : active.Title + " — " + active.Body;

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

        public bool DeploySelectedStage()
        {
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

            if (Session.InIntermission)
            {
                Session.BeginStageCombat();
            }

            ApplyLiveBattleDeployment();
            isCampaignStageActive = true;
            PlaySound(UiConfirmAudioKey);
            StageDeployed?.Invoke(Session.CurrentStage);
            SetOverlayOpen(false);
            allowToastWhileCollapsed = true;
            RefreshView();
            return true;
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

        private void OnBuyOfferClicked(int slotIndex)
        {
            int previousSynergyTierSum = SumActiveSynergyTiers();
            bool bought = Session.TryBuyOffer(slotIndex, toReserve: false, out _, out _);
            if (bought)
            {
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
            bool toggled = Session.TryToggleShopLock(slotIndex);
            PlaySound(toggled ? UiConfirmAudioKey : UiCancelAudioKey);
            RefreshView();
        }

        private void OnRefreshShopClicked()
        {
            bool refreshed = Session.TryRefreshShop(out _);
            PlaySound(refreshed ? ShopRerollAudioKey : UiCancelAudioKey);
            RefreshView();
        }

        private void OnExpandBagClicked()
        {
            bool expanded = Session.TryExpandBag(out _);
            PlaySound(expanded ? UiConfirmAudioKey : UiCancelAudioKey);
            RefreshView();
        }

        private void OnAutoMergeClicked()
        {
            int merges = Session.AutoMergeAll();
            PlaySound(merges > 0 ? SynergyUnlockAudioKey : UiCancelAudioKey);
            RefreshView();
        }

        private void OnDeployStageClicked()
        {
            DeploySelectedStage();
        }

        private void OnSimulateStageVictoryClicked()
        {
            if (!Session.HasActiveRun)
            {
                Session.TryStartRun(SelectedStageNumber, Session.RunSeed, out _);
            }
            if (Session.InIntermission)
            {
                Session.BeginStageCombat();
            }

            isCampaignStageActive = false;
            Session.CompleteStageVictory(0.90f);
            SelectedStageNumber = Session.CurrentStageNumber;
            PlaySound(VictoryFanfareAudioKey);
            RefreshView();
            TriggerAutoSave();
        }

        private void OnUpgradeTalentClicked(BBadsTalentKind kind)
        {
            bool upgraded = Session.TryUpgradeTalent(kind, out _);
            PlaySound(upgraded ? SynergyUnlockAudioKey : UiCancelAudioKey);
            RefreshView();
        }

        private void OnSaveClicked()
        {
            if (!Session.CanPersist)
            {
                PlaySound(UiCancelAudioKey);
                return;
            }

            PlaySound(UiConfirmAudioKey);
            TriggerAutoSave();
        }

        private void TriggerAutoSave()
        {
            if (Session == null || !Session.CanPersist)
            {
                return;
            }

            Task saveTask = SaveProgressAsync();
            saveTask.ContinueWith(
                task =>
                {
                    if (task.Exception != null)
                    {
                        Debug.LogError("BBads campaign save failed: " + task.Exception.GetBaseException().Message);
                    }
                },
                TaskScheduler.Default);
        }

        private void ApplyLiveBattleDeployment()
        {
            BBadsCombatStatsSnapshot snapshot = Session.GetEffectiveCombatSnapshot();

            if (livePlayerBase != null)
            {
                livePlayerBase.ApplyCampaignHullBonus(
                    snapshot.BaseHullMax,
                    BBadsCampaignRules.BaseHullPoints,
                    refillHealth: true);
            }

            if (liveScenarioRunner != null && !liveScenarioRunner.IsPlaying)
            {
                if (liveBackpack != null)
                {
                    liveBackpack.ResetRuntime();
                    grantedInventoryVersions.Clear();
                }

                liveScenarioRunner.ResetRun();
                liveScenarioRunner.Play();
            }

            GrantPurchasedItemsToLiveBackpack();
        }

        private int GrantPurchasedItemsToLiveBackpack()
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
                if (!string.IsNullOrEmpty(liveItemId) && liveBackpack.TryGrantBonusItem(liveItemId, out _))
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

            isCampaignStageActive = false;
            float remainingHullRatio = livePlayerBase != null ? livePlayerBase.HealthRatio : 1f;
            Session.CompleteStageVictory(remainingHullRatio);
            SelectedStageNumber = Session.CurrentStageNumber;
            allowToastWhileCollapsed = true;
            PlaySound(VictoryFanfareAudioKey);
            RefreshView();
            TriggerAutoSave();
        }

        private void OnLivePlayerBaseDestroyed()
        {
            if (!isCampaignStageActive || Session == null || !Session.HasActiveRun)
            {
                return;
            }

            isCampaignStageActive = false;
            Session.CompleteStageDefeat();
            allowToastWhileCollapsed = true;
            PlaySound(UiCancelAudioKey);
            RefreshView();
            TriggerAutoSave();
        }

        private void UnbindLiveBattleEvents()
        {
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
