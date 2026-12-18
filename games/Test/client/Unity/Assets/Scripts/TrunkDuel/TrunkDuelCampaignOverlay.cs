using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Extensions.Presentation;
using AwithGameFrame.Unity.Audio;
using AwithGameFrame.Unity.Presentation;
using Test.Application.TrunkDuel;
using Test.Domain.TrunkDuel;
using UnityEngine;
using UnityEngine.UI;

namespace Test.Client.TrunkDuel
{
    internal sealed class TrunkDuelCampaignOverlay : IDisposable
    {
        private enum OverlayTab
        {
            Campaign = 0,
            Roster = 1,
            Relics = 2
        }

        private static readonly Color32 DawnwatchColor = new Color32(214, 168, 78, 255);
        private static readonly Color32 IronrootColor = new Color32(79, 162, 114, 255);
        private static readonly Color32 StormspireColor = new Color32(84, 149, 214, 255);
        private static readonly Color32 VoidlanternColor = new Color32(158, 102, 206, 255);

        private static readonly Color32 CommonRarityColor = new Color32(148, 170, 184, 255);
        private static readonly Color32 RareRarityColor = new Color32(94, 168, 232, 255);
        private static readonly Color32 MythicRarityColor = new Color32(238, 184, 86, 255);
        private static readonly Color32 VictoryColor = new Color32(114, 224, 164, 255);
        private static readonly Color32 DefeatColor = new Color32(242, 174, 108, 255);

        private const string SfxUiConfirm = "Audio/Generated/ui_confirm";
        private const string SfxUiCancel = "Audio/Generated/ui_cancel";
        private const string SfxShopBuy = "Audio/Generated/shop_buy";
        private const string SfxShopReroll = "Audio/Generated/shop_reroll";
        private const string SfxSynergyUnlock = "Audio/Generated/synergy_unlock";
        private const string SfxVictoryFanfare = "Audio/Generated/victory_fanfare";

        private readonly UiThemeTokens theme;
        private readonly Font font;
        private readonly Func<bool> shouldSuppressToggle;
        private readonly Dictionary<string, Sprite> portraitCache = new Dictionary<string, Sprite>(StringComparer.Ordinal);
        private readonly CancellationTokenSource lifetimeCts = new CancellationTokenSource();
        private readonly UnityUiSoundPlayer soundPlayer;

        private readonly GameObject safeAreaHost;
        private readonly Button toggleButton;
        private readonly GameObject modalScrim;
        private readonly Text summaryText;
        private readonly Text statusFooterText;
        private readonly RectTransform contentContainer;
        private readonly Button[] tabButtons = new Button[3];

        private readonly GameObject toastRoot;
        private readonly Image toastAccentStrip;
        private readonly Text toastTitleText;
        private readonly Text toastBodyText;

        private TrunkDuelCampaignSession session;
        private TrunkDuelStageClearResult lastBattleResult;
        private string lastBattleSummaryHeading = string.Empty;
        private string lastBattleBreakdown = string.Empty;
        private OverlayTab activeTab = OverlayTab.Campaign;
        private int selectedChapter = 1;
        private int selectedHeroId = 101;
        private bool persistInFlight;
        private bool persistPending;
        private bool disposed;

        internal TrunkDuelCampaignOverlay(RectTransform canvasRoot, Func<bool> shouldSuppressToggle)
        {
            if (canvasRoot == null)
            {
                throw new ArgumentNullException(nameof(canvasRoot));
            }

            this.shouldSuppressToggle = shouldSuppressToggle;
            theme = UiThemeTokens.CreateDefault();
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            session = TrunkDuelCampaignSession.CreateInMemory();
            session.Notifications.Changed += OnNotificationChanged;

            RectTransform safeRect = CreateRect(canvasRoot, "TrunkDuel Campaign SafeArea");
            StretchFull(safeRect);
            safeRect.gameObject.AddComponent<UnitySafeAreaFitter>();
            safeAreaHost = safeRect.gameObject;
            soundPlayer = new UnityUiSoundPlayer(safeAreaHost.transform);

            toggleButton = CreateToggleButton(safeRect);
            modalScrim = CreateModalPanel(safeRect, out summaryText, out statusFooterText, out contentContainer);
            modalScrim.SetActive(false);

            toastRoot = CreateToastBar(safeRect, out toastAccentStrip, out toastTitleText, out toastBodyText);
            toastRoot.SetActive(false);

            RefreshAll();
            _ = LoadPersistedSessionAsync();
        }

        internal bool IsOpen => !disposed && modalScrim != null && modalScrim.activeSelf;

        internal void SyncButtonVisibility(bool visible)
        {
            if (disposed || toggleButton == null)
            {
                return;
            }

            bool suppressed = shouldSuppressToggle != null && shouldSuppressToggle();
            bool showButton = visible && !suppressed;
            if (toggleButton.gameObject.activeSelf != showButton)
            {
                toggleButton.gameObject.SetActive(showButton);
            }

            if (suppressed && IsOpen)
            {
                SetOpen(false);
            }
        }

        internal void SetOpen(bool open)
        {
            if (disposed || modalScrim == null)
            {
                return;
            }

            if (open && shouldSuppressToggle != null && shouldSuppressToggle())
            {
                return;
            }

            modalScrim.SetActive(open);
            if (open)
            {
                RefreshAll();
            }
        }

        internal void Tick(float deltaSeconds)
        {
            if (disposed || session == null)
            {
                return;
            }

            if (deltaSeconds > 0f)
            {
                session.TickNotifications(deltaSeconds);
            }
        }

        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            if (session != null)
            {
                session.Notifications.Changed -= OnNotificationChanged;
            }

            lifetimeCts.Cancel();
            lifetimeCts.Dispose();
            soundPlayer?.Dispose();

            if (safeAreaHost != null)
            {
                UnityEngine.Object.Destroy(safeAreaHost);
            }
        }

        private async Task LoadPersistedSessionAsync()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            await Task.CompletedTask;
#else
            try
            {
                string saveDir = System.IO.Path.Combine(UnityEngine.Application.persistentDataPath, "TrunkDuelCampaign");
                TrunkDuelCampaignSession loaded = await TrunkDuelCampaignSession.LoadOrCreateAsync(
                    saveDir,
                    TrunkDuelCampaignSession.DefaultSaveSlot,
                    cancellationToken: lifetimeCts.Token);

                if (disposed)
                {
                    return;
                }

                if (session != null)
                {
                    session.Notifications.Changed -= OnNotificationChanged;
                }

                session = loaded;
                session.Notifications.Changed += OnNotificationChanged;
                if (IsOpen)
                {
                    RefreshAll();
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception error)
            {
                Debug.LogWarning("[TrunkDuelCampaignOverlay] Failed to load persisted campaign save; using in-memory session. " + error.Message);
            }
#endif
        }

        private void RequestPersist()
        {
            if (disposed || session == null || !session.HasPersistence)
            {
                return;
            }

            if (persistInFlight)
            {
                persistPending = true;
                return;
            }

            _ = PersistSessionAsync();
        }

        private async Task PersistSessionAsync()
        {
            if (disposed || session == null || !session.HasPersistence)
            {
                return;
            }

            persistInFlight = true;
            try
            {
                do
                {
                    persistPending = false;
                    if (disposed || session == null || !session.HasPersistence)
                    {
                        break;
                    }

                    await session.SaveAsync(lifetimeCts.Token);
                }
                while (persistPending && !disposed);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception error)
            {
                Debug.LogWarning("[TrunkDuelCampaignOverlay] Failed to save campaign progress: " + error.Message);
            }
            finally
            {
                persistInFlight = false;
            }
        }

        private Button CreateToggleButton(RectTransform parent)
        {
            RectTransform rect = CreateRect(parent, "M001 Campaign Roster Toggle");
            rect.anchorMin = new Vector2(1f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 1f);
            rect.anchoredPosition = new Vector2(-12f, -8f);
            rect.sizeDelta = new Vector2(194f, 34f);

            Image bg = rect.gameObject.AddComponent<Image>();
            bg.color = theme.PanelSurface.ToColor32();

            RectTransform accentBar = CreateRect(rect, "Accent");
            accentBar.anchorMin = new Vector2(0f, 0f);
            accentBar.anchorMax = new Vector2(0f, 1f);
            accentBar.pivot = new Vector2(0f, 0.5f);
            accentBar.sizeDelta = new Vector2(4f, 0f);
            accentBar.anchoredPosition = Vector2.zero;
            accentBar.gameObject.AddComponent<Image>().color = theme.Accent.ToColor32();

            Button button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = bg;
            button.colors = theme.ToButtonColorBlock();
            button.onClick.AddListener(() =>
            {
                bool nextOpen = !IsOpen;
                soundPlayer.PlayOneShot(nextOpen ? SfxUiConfirm : SfxUiCancel, 0.65f);
                SetOpen(nextOpen);
            });

            Text label = CreateText(rect, "Caption", "Campaign & Roster", theme.CaptionFontSize, theme.TextPrimary.ToColor32(), FontStyle.Bold, TextAnchor.MiddleCenter);
            StretchFull(label.rectTransform);
            return button;
        }

        private GameObject CreateModalPanel(
            RectTransform parent,
            out Text summary,
            out Text footer,
            out RectTransform body)
        {
            RectTransform scrim = CreateRect(parent, "M001 Campaign Scrim");
            StretchFull(scrim);
            Image scrimImage = scrim.gameObject.AddComponent<Image>();
            scrimImage.color = theme.ScrimOverlay.ToColor32();
            scrimImage.raycastTarget = true;

            RectTransform window = CreateRect(scrim, "M001 Campaign Window");
            window.anchorMin = new Vector2(0.5f, 0.5f);
            window.anchorMax = new Vector2(0.5f, 0.5f);
            window.pivot = new Vector2(0.5f, 0.5f);
            window.sizeDelta = new Vector2(1120f, 610f);
            window.gameObject.AddComponent<Image>().color = theme.CanvasBackground.ToColor32();

            VerticalLayoutGroup rootLayout = window.gameObject.AddComponent<VerticalLayoutGroup>();
            int pad = Mathf.RoundToInt(theme.PanelPadding * 0.65f);
            rootLayout.padding = new RectOffset(pad, pad, pad, pad);
            rootLayout.spacing = theme.ControlSpacing * 0.75f;
            rootLayout.childControlWidth = true;
            rootLayout.childControlHeight = true;
            rootLayout.childForceExpandWidth = true;
            rootLayout.childForceExpandHeight = false;

            // Header bar
            RectTransform header = CreateRect(window, "Header");
            header.gameObject.AddComponent<LayoutElement>().preferredHeight = 64f;
            header.gameObject.AddComponent<Image>().color = theme.PanelElevated.ToColor32();
            HorizontalLayoutGroup headerLayout = header.gameObject.AddComponent<HorizontalLayoutGroup>();
            headerLayout.padding = new RectOffset(14, 14, 8, 8);
            headerLayout.spacing = 10f;
            headerLayout.childControlWidth = true;
            headerLayout.childControlHeight = true;
            headerLayout.childForceExpandWidth = false;

            RectTransform titleBlock = CreateRect(header, "TitleBlock");
            titleBlock.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            VerticalLayoutGroup titleLayout = titleBlock.gameObject.AddComponent<VerticalLayoutGroup>();
            titleLayout.spacing = 2f;
            titleLayout.childControlWidth = true;
            titleLayout.childControlHeight = true;
            titleLayout.childForceExpandHeight = false;

            Text heading = CreateText(titleBlock, "Heading", "TrunkDuel · Campaign & 16-Hero Roster", 22, theme.TextPrimary.ToColor32(), FontStyle.Bold, TextAnchor.MiddleLeft);
            heading.gameObject.AddComponent<LayoutElement>().preferredHeight = 26f;

            summary = CreateText(titleBlock, "Summary", "", 14, theme.Accent.ToColor32(), FontStyle.Normal, TextAnchor.MiddleLeft);
            summary.gameObject.AddComponent<LayoutElement>().preferredHeight = 20f;

            tabButtons[0] = CreateStyledButton(header, "Tab Campaign", "Campaign (16+)", 148f, 40f, () => SwitchTab(OverlayTab.Campaign));
            tabButtons[1] = CreateStyledButton(header, "Tab Roster", "Roster & Synergies", 162f, 40f, () => SwitchTab(OverlayTab.Roster));
            tabButtons[2] = CreateStyledButton(header, "Tab Relics", "Relic Draft (24)", 148f, 40f, () => SwitchTab(OverlayTab.Relics));
            CreateStyledButton(header, "Close Campaign", "Close", 84f, 40f, () =>
            {
                soundPlayer.PlayOneShot(SfxUiCancel, 0.62f);
                SetOpen(false);
            }, isDanger: true);

            // Body container
            body = CreateRect(window, "Content");
            LayoutElement bodyLayout = body.gameObject.AddComponent<LayoutElement>();
            bodyLayout.flexibleHeight = 1f;
            bodyLayout.minHeight = 460f;

            // Footer bar
            RectTransform footerRect = CreateRect(window, "Footer");
            footerRect.gameObject.AddComponent<LayoutElement>().preferredHeight = 28f;
            footerRect.gameObject.AddComponent<Image>().color = theme.PanelElevated.ToColor32();
            footer = CreateText(footerRect, "Footer Text", "Select a stage, toggle your 6-hero synergy deck, or draft seeded relics.", 14, theme.TextMuted.ToColor32(), FontStyle.Normal, TextAnchor.MiddleLeft);
            footer.rectTransform.anchorMin = Vector2.zero;
            footer.rectTransform.anchorMax = Vector2.one;
            footer.rectTransform.offsetMin = new Vector2(12f, 0f);
            footer.rectTransform.offsetMax = new Vector2(-12f, 0f);

            return scrim.gameObject;
        }

        private GameObject CreateToastBar(
            RectTransform parent,
            out Image accentStrip,
            out Text title,
            out Text body)
        {
            RectTransform rect = CreateRect(parent, "M001 Campaign Toast");
            rect.anchorMin = new Vector2(0.5f, 0f);
            rect.anchorMax = new Vector2(0.5f, 0f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.anchoredPosition = new Vector2(0f, 10f);
            rect.sizeDelta = new Vector2(560f, 54f);
            rect.gameObject.AddComponent<Image>().color = theme.PanelElevated.ToColor32();

            RectTransform stripRect = CreateRect(rect, "SeverityStrip");
            stripRect.anchorMin = new Vector2(0f, 0f);
            stripRect.anchorMax = new Vector2(0f, 1f);
            stripRect.pivot = new Vector2(0f, 0.5f);
            stripRect.sizeDelta = new Vector2(6f, 0f);
            stripRect.anchoredPosition = Vector2.zero;
            accentStrip = stripRect.gameObject.AddComponent<Image>();
            accentStrip.color = theme.Accent.ToColor32();

            title = CreateText(rect, "ToastTitle", "", 16, theme.TextPrimary.ToColor32(), FontStyle.Bold, TextAnchor.MiddleLeft);
            title.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            title.rectTransform.anchorMax = new Vector2(1f, 1f);
            title.rectTransform.offsetMin = new Vector2(16f, 0f);
            title.rectTransform.offsetMax = new Vector2(-12f, -2f);

            body = CreateText(rect, "ToastBody", "", 13, theme.TextMuted.ToColor32(), FontStyle.Normal, TextAnchor.MiddleLeft);
            body.rectTransform.anchorMin = new Vector2(0f, 0f);
            body.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            body.rectTransform.offsetMin = new Vector2(16f, 2f);
            body.rectTransform.offsetMax = new Vector2(-12f, 0f);

            return rect.gameObject;
        }

        private void OnNotificationChanged(NotificationMessage message)
        {
            if (disposed || toastRoot == null)
            {
                return;
            }

            if (message == null)
            {
                toastRoot.SetActive(false);
                return;
            }

            toastRoot.SetActive(true);
            toastTitleText.text = message.Title;
            toastBodyText.text = message.Body;
            toastAccentStrip.color = GetSeverityColor(message.Severity);
        }

        private Color32 GetSeverityColor(NotificationSeverity severity)
        {
            switch (severity)
            {
                case NotificationSeverity.Success:
                    return new Color32(114, 224, 164, 255);
                case NotificationSeverity.Warning:
                    return new Color32(242, 198, 98, 255);
                case NotificationSeverity.Error:
                    return theme.Danger.ToColor32();
                default:
                    return theme.Accent.ToColor32();
            }
        }

        private void SwitchTab(OverlayTab tab)
        {
            if (activeTab != tab)
            {
                soundPlayer.PlayOneShot(SfxUiConfirm, 0.62f);
            }

            activeTab = tab;
            RefreshAll();
        }

        private void RefreshAll()
        {
            if (disposed || session == null)
            {
                return;
            }

            int deckPower = session.ComputeActiveDeckPower();
            string endlessLabel = session.IsEndlessUnlocked
                ? "Endless E-" + Math.Max(TrunkDuelExtendedCatalog.EndlessStartFloor, session.HighestEndlessFloor).ToString(CultureInfo.InvariantCulture)
                : "Endless Locked";

            summaryText.text = string.Format(
                CultureInfo.InvariantCulture,
                "Stage {0}/16  ·  ★ {1}/48  ·  Shards {2}  ·  Heroes {3}/16  ·  Deck Power {4}  ·  {5}",
                session.HighestClearedStage,
                session.TotalStars,
                session.Shards,
                session.UnlockedHeroIds.Count,
                deckPower,
                endlessLabel);

            for (int i = 0; i < tabButtons.Length; i++)
            {
                bool active = (int)activeTab == i;
                Image img = tabButtons[i].GetComponent<Image>();
                if (img != null)
                {
                    img.color = active ? theme.AccentSelected.ToColor32() : theme.PanelSurface.ToColor32();
                }
            }

            ClearChildren(contentContainer);

            switch (activeTab)
            {
                case OverlayTab.Campaign:
                    BuildCampaignTab(deckPower);
                    break;
                case OverlayTab.Roster:
                    BuildRosterTab(deckPower);
                    break;
                case OverlayTab.Relics:
                    BuildRelicsTab();
                    break;
            }
        }

        private void BuildCampaignTab(int deckPower)
        {
            RectTransform wrapper = CreateRect(contentContainer, "CampaignRoot");
            StretchFull(wrapper);
            VerticalLayoutGroup layout = wrapper.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 8f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            // Chapter selector row
            RectTransform chapterRow = CreateRect(wrapper, "ChapterRow");
            chapterRow.gameObject.AddComponent<LayoutElement>().preferredHeight = 36f;
            HorizontalLayoutGroup rowLayout = chapterRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            rowLayout.spacing = 8f;
            rowLayout.childControlWidth = true;
            rowLayout.childControlHeight = true;
            rowLayout.childForceExpandWidth = true;

            for (int i = 0; i < TrunkDuelExtendedCatalog.Chapters.Count; i++)
            {
                TrunkDuelChapterSpec chapter = TrunkDuelExtendedCatalog.Chapters[i];
                int chapterNum = chapter.ChapterNumber;
                Button btn = CreateStyledButton(
                    chapterRow,
                    "Chapter " + chapterNum.ToString(CultureInfo.InvariantCulture),
                    string.Format(CultureInfo.InvariantCulture, "Ch {0}: {1}", chapterNum, chapter.Name),
                    0f,
                    36f,
                    () =>
                    {
                        soundPlayer.PlayOneShot(SfxUiConfirm, 0.62f);
                        selectedChapter = chapterNum;
                        RefreshAll();
                    });

                if (selectedChapter == chapterNum)
                {
                    btn.GetComponent<Image>().color = theme.AccentSelected.ToColor32();
                }
            }

            Button endlessBtn = CreateStyledButton(
                chapterRow,
                "Chapter Endless",
                session.IsEndlessUnlocked ? "Endless Tower (17+)" : "Endless (Clear 4-4)",
                0f,
                36f,
                () =>
                {
                    soundPlayer.PlayOneShot(SfxUiConfirm, 0.62f);
                    selectedChapter = TrunkDuelExtendedCatalog.CampaignChapterCount + 1;
                    RefreshAll();
                });
            if (selectedChapter > TrunkDuelExtendedCatalog.CampaignChapterCount)
            {
                endlessBtn.GetComponent<Image>().color = theme.AccentSelected.ToColor32();
            }

            // Chapter banner
            RectTransform banner = CreateRect(wrapper, "ChapterBanner");
            banner.gameObject.AddComponent<LayoutElement>().preferredHeight = 46f;
            banner.gameObject.AddComponent<Image>().color = theme.PanelElevated.ToColor32();
            string bannerCaption;
            if (selectedChapter <= TrunkDuelExtendedCatalog.CampaignChapterCount)
            {
                TrunkDuelChapterSpec ch = TrunkDuelExtendedCatalog.Chapters[selectedChapter - 1];
                bannerCaption = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} — {1}\nChapter Boss Mechanic [{2}]: {3}",
                    ch.Name,
                    ch.Subtitle,
                    ch.BossMechanicTitle,
                    ch.BossMechanicSummary);
            }
            else
            {
                bannerCaption = session.IsEndlessUnlocked
                    ? string.Format(
                        CultureInfo.InvariantCulture,
                        "Endless Ascension Tower (Floor 17+) · Highest Cleared Floor: {0}\nEnemies scale every floor and award fresh 3-Choice Relic Drafts on victory.",
                        session.HighestEndlessFloor)
                    : "Endless Tower unlocks after defeating Chapter 4 Boss (Stage 4-4: Sovereign of Eclipse).";
            }

            Text bannerText = CreateText(banner, "BannerText", bannerCaption, 13, theme.TextPrimary.ToColor32(), FontStyle.Normal, TextAnchor.MiddleLeft);
            bannerText.rectTransform.anchorMin = Vector2.zero;
            bannerText.rectTransform.anchorMax = Vector2.one;
            bannerText.rectTransform.offsetMin = new Vector2(14f, 4f);
            bannerText.rectTransform.offsetMax = new Vector2(-14f, -4f);

            // Battle summary + active synergy/relic breakdown strip
            BuildBattleSummaryPanel(wrapper, deckPower);

            // Stage cards container (2x2 grid)
            RectTransform stageGrid = CreateRect(wrapper, "StageGrid");
            stageGrid.gameObject.AddComponent<LayoutElement>().flexibleHeight = 1f;
            GridLayoutGroup grid = stageGrid.gameObject.AddComponent<GridLayoutGroup>();
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 2;
            grid.cellSize = new Vector2(538f, 146f);
            grid.spacing = new Vector2(12f, 10f);

            IReadOnlyList<TrunkDuelStageSpec> stages = GetDisplayedStages();
            for (int i = 0; i < stages.Count; i++)
            {
                BuildStageCard(stageGrid, stages[i], deckPower);
            }
        }

        private void BuildBattleSummaryPanel(RectTransform parent, int deckPower)
        {
            RectTransform panel = CreateRect(parent, "BattleSummaryPanel");
            panel.gameObject.AddComponent<LayoutElement>().preferredHeight = 58f;
            panel.gameObject.AddComponent<Image>().color = theme.PanelElevated.ToColor32();

            Color32 stripColor = lastBattleResult == null
                ? theme.Accent.ToColor32()
                : lastBattleResult.Victory ? VictoryColor : DefeatColor;
            RectTransform strip = CreateRect(panel, "SummaryAccent");
            strip.anchorMin = new Vector2(0f, 0f);
            strip.anchorMax = new Vector2(0f, 1f);
            strip.pivot = new Vector2(0f, 0.5f);
            strip.sizeDelta = new Vector2(5f, 0f);
            strip.anchoredPosition = Vector2.zero;
            Image stripImage = strip.gameObject.AddComponent<Image>();
            stripImage.color = stripColor;
            stripImage.raycastTarget = false;

            string headingText;
            string breakdownText;
            if (lastBattleResult != null && !string.IsNullOrEmpty(lastBattleSummaryHeading))
            {
                headingText = lastBattleSummaryHeading;
                breakdownText = lastBattleBreakdown;
            }
            else
            {
                int readyHeroes = CountUnlockableHeroes();
                string heroReadySuffix = readyHeroes > 0
                    ? string.Format(CultureInfo.InvariantCulture, "  ·  {0} Hero(es) Ready to Unlock!", readyHeroes)
                    : string.Empty;
                headingText = string.Format(
                    CultureInfo.InvariantCulture,
                    "Active Squad: {0}/6 Heroes  ·  Deck Power {1}  ·  {2} Active Synergies  ·  {3} Equipped Relics{4}",
                    session.ActiveDeckHeroIds.Count,
                    deckPower,
                    session.ActiveSynergies.TriggeredSynergies.Count,
                    session.EquippedRelicIds.Count,
                    heroReadySuffix);
                breakdownText = FormatSynergyAndRelicBreakdown();
            }

            Text heading = CreateText(panel, "BattleSummaryHeading", headingText, 13, stripColor, FontStyle.Bold, TextAnchor.MiddleLeft);
            heading.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            heading.rectTransform.anchorMax = new Vector2(1f, 1f);
            heading.rectTransform.offsetMin = new Vector2(14f, 0f);
            heading.rectTransform.offsetMax = new Vector2(-12f, -2f);

            Text detail = CreateText(panel, "BattleSummaryBreakdown", breakdownText, 12, theme.TextMuted.ToColor32(), FontStyle.Normal, TextAnchor.MiddleLeft);
            detail.rectTransform.anchorMin = new Vector2(0f, 0f);
            detail.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            detail.rectTransform.offsetMin = new Vector2(14f, 2f);
            detail.rectTransform.offsetMax = new Vector2(-12f, 0f);
        }

        private IReadOnlyList<TrunkDuelStageSpec> GetDisplayedStages()
        {
            if (selectedChapter <= TrunkDuelExtendedCatalog.CampaignChapterCount)
            {
                return TrunkDuelExtendedCatalog.GetStagesInChapter(selectedChapter);
            }

            int baseFloor = Math.Max(TrunkDuelExtendedCatalog.EndlessStartFloor, session.HighestEndlessFloor);
            var list = new List<TrunkDuelStageSpec>(4);
            for (int offset = 0; offset < 4; offset++)
            {
                list.Add(TrunkDuelExtendedCatalog.GetStage(baseFloor + offset));
            }

            return list;
        }

        private void BuildStageCard(RectTransform parent, TrunkDuelStageSpec stage, int deckPower)
        {
            bool unlocked = session.IsStageUnlocked(stage.StageNumber);
            int stars = session.GetBestStars(stage.StageNumber);

            RectTransform card = CreateRect(parent, "Stage " + stage.StageCode);
            card.gameObject.AddComponent<Image>().color = unlocked ? theme.PanelSurface.ToColor32() : theme.Disabled.ToColor32();

            VerticalLayoutGroup layout = card.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(12, 12, 7, 7);
            layout.spacing = 3f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            string bossTag = stage.IsChapterBoss ? "  [BOSS]" : string.Empty;
            string starDisplay = FormatStars(stars);
            Text header = CreateText(
                card,
                "StageTitle",
                string.Format(CultureInfo.InvariantCulture, "{0} · {1}{2}   {3}", stage.StageCode, stage.Name, bossTag, starDisplay),
                16,
                stage.IsChapterBoss ? MythicRarityColor : theme.TextPrimary.ToColor32(),
                FontStyle.Bold,
                TextAnchor.MiddleLeft);
            header.gameObject.AddComponent<LayoutElement>().preferredHeight = 22f;

            string mechanicLine = string.IsNullOrEmpty(stage.BossMechanicName)
                ? string.Format(CultureInfo.InvariantCulture, "Theme: {0}  ·  Enemy {1}★ Formation ({2} units)", stage.FormationTheme, stage.EnemyStarTier, stage.EnemyHeroIds.Count)
                : string.Format(CultureInfo.InvariantCulture, "Theme: {0}  ·  Boss: {1}", stage.FormationTheme, stage.BossMechanicName);
            Text info = CreateText(card, "StageTheme", mechanicLine, 13, theme.TextMuted.ToColor32(), FontStyle.Normal, TextAnchor.MiddleLeft);
            info.gameObject.AddComponent<LayoutElement>().preferredHeight = 18f;

            Color32 powerColor = deckPower >= stage.RecommendedPower ? theme.Accent.ToColor32() : MythicRarityColor;
            Text powerLine = CreateText(
                card,
                "StagePower",
                string.Format(CultureInfo.InvariantCulture, "Recommended Power: {0} (Your Deck: {1})  ·  Reward: +{2} Shards",
                    stage.RecommendedPower, deckPower, stars == 0 ? stage.FirstClearShards : stage.RepeatClearShards),
                12,
                powerColor,
                FontStyle.Normal,
                TextAnchor.MiddleLeft);
            powerLine.gameObject.AddComponent<LayoutElement>().preferredHeight = 17f;

            // Enemy squad portrait preview row
            RectTransform enemyRow = CreateRect(card, "EnemyPortraits");
            enemyRow.gameObject.AddComponent<LayoutElement>().preferredHeight = 26f;
            HorizontalLayoutGroup enemyLayout = enemyRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            enemyLayout.spacing = 4f;
            enemyLayout.childControlWidth = false;
            enemyLayout.childControlHeight = false;
            enemyLayout.childForceExpandWidth = false;
            enemyLayout.childForceExpandHeight = false;
            enemyLayout.childAlignment = TextAnchor.MiddleLeft;

            int shownEnemies = Math.Min(6, stage.EnemyHeroIds.Count);
            for (int e = 0; e < shownEnemies; e++)
            {
                if (!TrunkDuelExtendedCatalog.TryGetHero(stage.EnemyHeroIds[e], out TrunkDuelHeroSpec enemy))
                {
                    continue;
                }

                RectTransform thumb = CreateRect(enemyRow, "Enemy_" + enemy.Key);
                thumb.sizeDelta = new Vector2(24f, 24f);
                Image frame = thumb.gameObject.AddComponent<Image>();
                frame.color = GetFactionColor(enemy.Faction);
                frame.raycastTarget = false;

                RectTransform inner = CreateRect(thumb, "Portrait");
                inner.anchorMin = Vector2.zero;
                inner.anchorMax = Vector2.one;
                inner.offsetMin = new Vector2(1.5f, 1.5f);
                inner.offsetMax = new Vector2(-1.5f, -1.5f);
                Image portraitImg = inner.gameObject.AddComponent<Image>();
                portraitImg.raycastTarget = false;
                Sprite sprite = LoadHeroPortrait(enemy.PortraitResourceKey);
                if (sprite != null)
                {
                    portraitImg.sprite = sprite;
                    portraitImg.preserveAspect = true;
                    portraitImg.color = unlocked ? Color.white : new Color(0.5f, 0.5f, 0.5f, 1f);
                }
                else
                {
                    portraitImg.color = theme.PanelElevated.ToColor32();
                }
            }

            Button challengeBtn = CreateStyledButton(
                card,
                "Challenge " + stage.StageCode,
                unlocked ? (stars > 0 ? "Replay Stage" : "Play / Battle Stage") : "Locked",
                0f,
                32f,
                () => ExecuteStageChallenge(stage.StageNumber));
            challengeBtn.interactable = unlocked;
        }

        private void ExecuteStageChallenge(int stageNumber)
        {
            try
            {
                int deckPower = session.ComputeActiveDeckPower();
                TrunkDuelStageClearResult result = session.SimulateStageEncounter(stageNumber);
                lastBattleResult = result;

                var unlockedHeroNames = new List<string>();
                if (result.Victory)
                {
                    soundPlayer.PlayOneShot(SfxVictoryFanfare, 0.82f);
                    AutoUnlockMilestoneHeroes(unlockedHeroNames);

                    var milestones = new List<string>();
                    if (result.FirstClear && !result.Stage.IsEndless && result.Stage.StageNumber < TrunkDuelExtendedCatalog.CampaignStageCount)
                    {
                        TrunkDuelStageSpec nextStage = TrunkDuelExtendedCatalog.GetStage(result.Stage.StageNumber + 1);
                        milestones.Add("Unlocked " + nextStage.StageCode);
                    }

                    if (result.ChapterJustCleared)
                    {
                        milestones.Add("Chapter " + result.Stage.ChapterNumber.ToString(CultureInfo.InvariantCulture) + " Cleared + Relic Draft Ready");
                    }
                    else if (result.Stage.IsEndless)
                    {
                        milestones.Add("Relic Draft Ready");
                    }

                    if (result.EndlessJustUnlocked)
                    {
                        milestones.Add("Endless Tower Unlocked");
                    }

                    if (unlockedHeroNames.Count > 0)
                    {
                        milestones.Add("Heroes Unlocked: " + string.Join(", ", unlockedHeroNames));
                    }

                    string milestoneSuffix = milestones.Count > 0 ? "  ·  " + string.Join(" · ", milestones) : string.Empty;
                    lastBattleSummaryHeading = string.Format(
                        CultureInfo.InvariantCulture,
                        "VICTORY · {0} {1}  |  {2} (Best {3}★)  ·  +{4} Shards  ·  Life {5}  ·  {6}s{7}",
                        result.Stage.StageCode,
                        result.Stage.Name,
                        FormatStars(result.StarsEarned),
                        result.BestStars,
                        result.ShardsGranted,
                        result.RemainingLife,
                        result.BattleDurationSeconds,
                        milestoneSuffix);
                    lastBattleBreakdown = FormatSynergyAndRelicBreakdown();

                    statusFooterText.text = string.Format(
                        CultureInfo.InvariantCulture,
                        "Cleared {0} ({1}★) · +{2} Shards · Total ★ {3}/48{4}",
                        result.Stage.StageCode,
                        result.StarsEarned,
                        result.ShardsGranted,
                        session.TotalStars,
                        milestoneSuffix);
                }
                else
                {
                    soundPlayer.PlayOneShot(SfxUiCancel, 0.60f);
                    lastBattleSummaryHeading = string.Format(
                        CultureInfo.InvariantCulture,
                        "DEFEAT · {0} {1}  |  Deck Power {2} vs Recommended {3}  ·  Promote heroes, tune synergies, or draft relics",
                        result.Stage.StageCode,
                        result.Stage.Name,
                        deckPower,
                        result.Stage.RecommendedPower);
                    lastBattleBreakdown = FormatSynergyAndRelicBreakdown();
                    statusFooterText.text = string.Format(
                        CultureInfo.InvariantCulture,
                        "Defeat on {0}. Deck Power {1}/{2}. Upgrade heroes, tune synergies, or draft relics.",
                        result.Stage.StageCode,
                        deckPower,
                        result.Stage.RecommendedPower);
                }

                if (session.Notifications.Active != null)
                {
                    OnNotificationChanged(session.Notifications.Active);
                }

                RequestPersist();
                RefreshAll();
            }
            catch (Exception error)
            {
                soundPlayer.PlayOneShot(SfxUiCancel, 0.60f);
                statusFooterText.text = error.Message;
            }
        }

        private void AutoUnlockMilestoneHeroes(List<string> unlockedNames)
        {
            IReadOnlyList<TrunkDuelHeroSpec> allHeroes = TrunkDuelExtendedCatalog.Heroes;
            for (int i = 0; i < allHeroes.Count; i++)
            {
                TrunkDuelHeroSpec hero = allHeroes[i];
                if (session.IsHeroUnlocked(hero.Id))
                {
                    continue;
                }

                if (session.TotalStars >= hero.UnlockStarRequirement &&
                    session.CanUnlockHero(hero.Id, out _) &&
                    session.TryUnlockHero(hero.Id, out _))
                {
                    unlockedNames.Add(hero.Name);
                }
            }
        }

        private int CountUnlockableHeroes()
        {
            int count = 0;
            IReadOnlyList<TrunkDuelHeroSpec> allHeroes = TrunkDuelExtendedCatalog.Heroes;
            for (int i = 0; i < allHeroes.Count; i++)
            {
                if (!session.IsHeroUnlocked(allHeroes[i].Id) && session.CanUnlockHero(allHeroes[i].Id, out _))
                {
                    count++;
                }
            }

            return count;
        }

        private string FormatSynergyAndRelicBreakdown()
        {
            IReadOnlyList<TrunkDuelActiveSynergy> activeSynergies = session.ActiveSynergies.TriggeredSynergies;
            string synergyText;
            if (activeSynergies.Count == 0)
            {
                synergyText = "None (pair 2+ matching faction/class in Roster)";
            }
            else
            {
                var names = new List<string>(activeSynergies.Count);
                for (int i = 0; i < activeSynergies.Count; i++)
                {
                    names.Add(activeSynergies[i].ActiveTier.Title);
                }

                synergyText = string.Join(", ", names);
            }

            IReadOnlyList<int> equipped = session.EquippedRelicIds;
            string relicText;
            if (equipped.Count == 0)
            {
                relicText = "None";
            }
            else
            {
                int cap = Math.Min(4, equipped.Count);
                var names = new List<string>(cap);
                for (int i = 0; i < cap; i++)
                {
                    if (TrunkDuelExtendedCatalog.TryGetRelic(equipped[i], out TrunkDuelRelicSpec relic))
                    {
                        names.Add(relic.Name);
                    }
                }

                relicText = string.Join(", ", names);
                if (equipped.Count > cap)
                {
                    relicText += string.Format(CultureInfo.InvariantCulture, " (+{0} more)", equipped.Count - cap);
                }
            }

            return string.Format(
                CultureInfo.InvariantCulture,
                "Active Synergies ({0}): {1}  |  Relics ({2}): {3}",
                activeSynergies.Count,
                synergyText,
                equipped.Count,
                relicText);
        }

        private void BuildRosterTab(int deckPower)
        {
            RectTransform wrapper = CreateRect(contentContainer, "RosterRoot");
            StretchFull(wrapper);
            HorizontalLayoutGroup row = wrapper.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.spacing = 12f;
            row.childControlWidth = true;
            row.childControlHeight = true;
            row.childForceExpandWidth = false;

            // Left: 4x4 grid of 16 Heroes
            RectTransform gridHost = CreateRect(wrapper, "HeroGridHost");
            LayoutElement gridElem = gridHost.gameObject.AddComponent<LayoutElement>();
            gridElem.preferredWidth = 768f;
            gridElem.flexibleHeight = 1f;

            GridLayoutGroup grid = gridHost.gameObject.AddComponent<GridLayoutGroup>();
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 4;
            grid.cellSize = new Vector2(186f, 110f);
            grid.spacing = new Vector2(8f, 8f);

            IReadOnlyList<TrunkDuelHeroSpec> heroes = TrunkDuelExtendedCatalog.Heroes;
            for (int i = 0; i < heroes.Count; i++)
            {
                BuildHeroCard(gridHost, heroes[i]);
            }

            // Right: Synergy & Selected Hero Inspector
            RectTransform sidebar = CreateRect(wrapper, "SynergySidebar");
            LayoutElement sideElem = sidebar.gameObject.AddComponent<LayoutElement>();
            sideElem.flexibleWidth = 1f;
            sideElem.flexibleHeight = 1f;
            sidebar.gameObject.AddComponent<Image>().color = theme.PanelElevated.ToColor32();

            VerticalLayoutGroup sideLayout = sidebar.gameObject.AddComponent<VerticalLayoutGroup>();
            sideLayout.padding = new RectOffset(12, 12, 10, 10);
            sideLayout.spacing = 6f;
            sideLayout.childControlWidth = true;
            sideLayout.childControlHeight = true;
            sideLayout.childForceExpandWidth = true;
            sideLayout.childForceExpandHeight = false;

            Text deckHeader = CreateText(
                sidebar,
                "DeckHeader",
                string.Format(CultureInfo.InvariantCulture, "Active Deck ({0}/6) · Power {1}", session.ActiveDeckHeroIds.Count, deckPower),
                16,
                theme.Accent.ToColor32(),
                FontStyle.Bold,
                TextAnchor.MiddleLeft);
            deckHeader.gameObject.AddComponent<LayoutElement>().preferredHeight = 24f;

            // Active Synergies Breakdown
            TrunkDuelSynergyEvaluation eval = session.ActiveSynergies;
            for (int i = 0; i < TrunkDuelExtendedCatalog.Synergies.Count; i++)
            {
                TrunkDuelSynergyDefinition def = TrunkDuelExtendedCatalog.Synergies[i];
                int count = def.Scope == TrunkDuelSynergyScope.Faction
                    ? eval.FactionCounts[def.Faction.Value]
                    : eval.ClassCounts[def.HeroClass.Value];

                TrunkDuelActiveSynergy triggered = null;
                for (int t = 0; t < eval.TriggeredSynergies.Count; t++)
                {
                    if (string.Equals(eval.TriggeredSynergies[t].Definition.Id, def.Id, StringComparison.Ordinal))
                    {
                        triggered = eval.TriggeredSynergies[t];
                        break;
                    }
                }

                string line = triggered != null
                    ? string.Format(CultureInfo.InvariantCulture, "● {0} ({1}/4) — {2}", def.Name, count, triggered.ActiveTier.Summary)
                    : string.Format(CultureInfo.InvariantCulture, "○ {0} ({1}/2)", def.Name, count);

                Text synText = CreateText(
                    sidebar,
                    "Syn_" + def.Id,
                    line,
                    12,
                    triggered != null ? theme.Accent.ToColor32() : theme.TextMuted.ToColor32(),
                    triggered != null ? FontStyle.Bold : FontStyle.Normal,
                    TextAnchor.MiddleLeft);
                synText.gameObject.AddComponent<LayoutElement>().preferredHeight = triggered != null ? 30f : 18f;
            }

            // Selected hero promotion control
            if (TrunkDuelExtendedCatalog.TryGetHero(selectedHeroId, out TrunkDuelHeroSpec inspected))
            {
                bool unlocked = session.IsHeroUnlocked(inspected.Id);
                int stars = session.GetHeroStarLevel(inspected.Id);
                TrunkDuelHeroCombatSnapshot snap = session.ComputeHeroCombatSnapshot(inspected.Id);

                Text heroDetail = CreateText(
                    sidebar,
                    "InspectedHero",
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "Selected: {0} ({1}★)\nHP {2:0} · DMG {3:0} · ASPD {4:0.00} · ARM {5:0}\nSkill: {6}",
                        inspected.Name,
                        stars,
                        snap.EffectiveHealth,
                        snap.EffectiveDamage,
                        snap.EffectiveAttackSpeed,
                        snap.EffectiveArmor,
                        inspected.ActiveSkill.Name),
                    12,
                    theme.TextPrimary.ToColor32(),
                    FontStyle.Normal,
                    TextAnchor.UpperLeft);
                heroDetail.gameObject.AddComponent<LayoutElement>().preferredHeight = 62f;

                Button promoteBtn = CreateStyledButton(
                    sidebar,
                    "PromoteHero",
                    !unlocked
                        ? "Unlock Hero First"
                        : stars >= TrunkDuelCampaignSession.MaxHeroStarLevel
                            ? "Max 3-Star Reached"
                            : "Promote Star (20 Shards)",
                    0f,
                    34f,
                    () =>
                    {
                        if (session.TryPromoteHeroStar(inspected.Id, shardCost: 20))
                        {
                            soundPlayer.PlayOneShot(SfxShopBuy, 0.74f);
                            statusFooterText.text = string.Format(CultureInfo.InvariantCulture, "Promoted {0} to {1}★!", inspected.Name, session.GetHeroStarLevel(inspected.Id));
                            RequestPersist();
                            RefreshAll();
                        }
                        else
                        {
                            soundPlayer.PlayOneShot(SfxUiCancel, 0.55f);
                            statusFooterText.text = "Need 20 Shards to promote an unlocked hero below 3★.";
                        }
                    });
                promoteBtn.interactable = unlocked && stars < TrunkDuelCampaignSession.MaxHeroStarLevel && session.Shards >= 20;
            }
        }

        private void BuildHeroCard(RectTransform parent, TrunkDuelHeroSpec hero)
        {
            bool unlocked = session.IsHeroUnlocked(hero.Id);
            bool inDeck = false;
            for (int i = 0; i < session.ActiveDeckHeroIds.Count; i++)
            {
                if (session.ActiveDeckHeroIds[i] == hero.Id)
                {
                    inDeck = true;
                    break;
                }
            }

            int stars = session.GetHeroStarLevel(hero.Id);
            TrunkDuelHeroCombatSnapshot snap = session.ComputeHeroCombatSnapshot(hero.Id);

            RectTransform card = CreateRect(parent, "Hero_" + hero.Key);
            Image bg = card.gameObject.AddComponent<Image>();
            bg.color = inDeck
                ? theme.AccentSelected.ToColor32()
                : unlocked
                    ? theme.PanelSurface.ToColor32()
                    : theme.Disabled.ToColor32();

            Button button = card.gameObject.AddComponent<Button>();
            button.targetGraphic = bg;
            button.colors = theme.ToButtonColorBlock();
            button.onClick.AddListener(() => OnHeroCardClicked(hero));

            // Portrait container (left side 56x86)
            RectTransform portraitBox = CreateRect(card, "Portrait");
            portraitBox.anchorMin = new Vector2(0f, 0.5f);
            portraitBox.anchorMax = new Vector2(0f, 0.5f);
            portraitBox.pivot = new Vector2(0f, 0.5f);
            portraitBox.anchoredPosition = new Vector2(8f, 0f);
            portraitBox.sizeDelta = new Vector2(56f, 88f);
            PopulatePortraitBadge(portraitBox, hero, unlocked);

            // Right text block
            RectTransform textArea = CreateRect(card, "Info");
            textArea.anchorMin = new Vector2(0f, 0f);
            textArea.anchorMax = new Vector2(1f, 1f);
            textArea.offsetMin = new Vector2(70f, 6f);
            textArea.offsetMax = new Vector2(-6f, -6f);

            VerticalLayoutGroup infoLayout = textArea.gameObject.AddComponent<VerticalLayoutGroup>();
            infoLayout.spacing = 2f;
            infoLayout.childControlWidth = true;
            infoLayout.childControlHeight = true;
            infoLayout.childForceExpandHeight = false;

            Text nameText = CreateText(textArea, "Name", hero.Name, 13, theme.TextPrimary.ToColor32(), FontStyle.Bold, TextAnchor.MiddleLeft);
            nameText.gameObject.AddComponent<LayoutElement>().preferredHeight = 18f;

            Text traitText = CreateText(
                textArea,
                "Traits",
                string.Format(CultureInfo.InvariantCulture, "{0} · {1}", hero.Faction, hero.HeroClass),
                11,
                GetFactionColor(hero.Faction),
                FontStyle.Normal,
                TextAnchor.MiddleLeft);
            traitText.gameObject.AddComponent<LayoutElement>().preferredHeight = 16f;

            Text statsText = CreateText(
                textArea,
                "Stats",
                string.Format(CultureInfo.InvariantCulture, "{0}  HP {1:0} · ATK {2:0}", FormatStars(stars), snap.EffectiveHealth, snap.EffectiveDamage),
                11,
                theme.TextMuted.ToColor32(),
                FontStyle.Normal,
                TextAnchor.MiddleLeft);
            statsText.gameObject.AddComponent<LayoutElement>().preferredHeight = 16f;

            string stateLabel;
            Color32 stateColor;
            if (inDeck)
            {
                stateLabel = "IN DECK (Click to remove)";
                stateColor = theme.Accent.ToColor32();
            }
            else if (unlocked)
            {
                stateLabel = "OWNED (Click to deploy)";
                stateColor = theme.TextPrimary.ToColor32();
            }
            else
            {
                bool canUnlock = session.CanUnlockHero(hero.Id, out string reason);
                stateLabel = canUnlock ? "UNLOCK NOW!" : reason;
                stateColor = canUnlock ? MythicRarityColor : theme.TextMuted.ToColor32();
            }

            Text stateText = CreateText(textArea, "State", stateLabel, 11, stateColor, FontStyle.Bold, TextAnchor.MiddleLeft);
            stateText.gameObject.AddComponent<LayoutElement>().preferredHeight = 32f;
        }

        private void PopulatePortraitBadge(RectTransform portraitBox, TrunkDuelHeroSpec hero, bool unlocked)
        {
            Color32 factionColor = GetFactionColor(hero.Faction);
            Image frame = portraitBox.gameObject.AddComponent<Image>();
            frame.color = factionColor;
            frame.raycastTarget = false;

            RectTransform inner = CreateRect(portraitBox, "Inner");
            inner.anchorMin = Vector2.zero;
            inner.anchorMax = Vector2.one;
            inner.offsetMin = new Vector2(2f, 2f);
            inner.offsetMax = new Vector2(-2f, -2f);
            Image innerImg = inner.gameObject.AddComponent<Image>();
            innerImg.raycastTarget = false;

            Sprite portrait = LoadHeroPortrait(hero.PortraitResourceKey);
            if (portrait != null)
            {
                innerImg.sprite = portrait;
                innerImg.preserveAspect = true;
                innerImg.color = unlocked ? Color.white : new Color(0.45f, 0.45f, 0.45f, 1f);
                return;
            }

            // Crisp themed monogram badge fallback when a generated sprite asset is not present.
            innerImg.color = unlocked
                ? new Color32((byte)(factionColor.r / 4), (byte)(factionColor.g / 4), (byte)(factionColor.b / 4), 255)
                : theme.Disabled.ToColor32();

            Text monogram = CreateText(
                inner,
                "Monogram",
                hero.Monogram,
                22,
                unlocked ? factionColor : theme.TextMuted.ToColor32(),
                FontStyle.Bold,
                TextAnchor.MiddleCenter);
            monogram.rectTransform.anchorMin = new Vector2(0f, 0.28f);
            monogram.rectTransform.anchorMax = new Vector2(1f, 1f);
            monogram.rectTransform.offsetMin = Vector2.zero;
            monogram.rectTransform.offsetMax = Vector2.zero;

            RectTransform classTag = CreateRect(inner, "ClassTag");
            classTag.anchorMin = new Vector2(0f, 0f);
            classTag.anchorMax = new Vector2(1f, 0.28f);
            classTag.offsetMin = Vector2.zero;
            classTag.offsetMax = Vector2.zero;
            classTag.gameObject.AddComponent<Image>().color = new Color32(10, 16, 24, 210);

            Text classCode = CreateText(classTag, "ClassCode", GetClassShortCode(hero.HeroClass), 11, theme.TextPrimary.ToColor32(), FontStyle.Bold, TextAnchor.MiddleCenter);
            StretchFull(classCode.rectTransform);
        }

        private Sprite LoadHeroPortrait(string resourceKey)
        {
            if (portraitCache.TryGetValue(resourceKey, out Sprite cached))
            {
                return cached;
            }

            Sprite loaded = Resources.Load<Sprite>(resourceKey);
            portraitCache[resourceKey] = loaded;
            return loaded;
        }

        private void OnHeroCardClicked(TrunkDuelHeroSpec hero)
        {
            selectedHeroId = hero.Id;
            string reason;
            if (!session.IsHeroUnlocked(hero.Id))
            {
                if (session.TryUnlockHero(hero.Id, out reason))
                {
                    soundPlayer.PlayOneShot(SfxSynergyUnlock, 0.78f);
                    statusFooterText.text = reason;
                    RequestPersist();
                }
                else
                {
                    soundPlayer.PlayOneShot(SfxUiCancel, 0.55f);
                    statusFooterText.text = reason;
                }
            }
            else
            {
                HashSet<string> previousSynergies = CaptureActiveSynergyKeys(session.ActiveSynergies);
                if (session.TryToggleHeroInDeck(hero.Id, out reason))
                {
                    bool newlyActivated = HasNewSynergyTier(previousSynergies, session.ActiveSynergies);
                    soundPlayer.PlayOneShot(newlyActivated ? SfxSynergyUnlock : SfxUiConfirm, newlyActivated ? 0.78f : 0.65f);
                    statusFooterText.text = string.Format(
                        CultureInfo.InvariantCulture,
                        "Updated Active Deck ({0}/6) · Active Synergies: {1}.",
                        session.ActiveDeckHeroIds.Count,
                        session.ActiveSynergies.TriggeredSynergies.Count);
                    RequestPersist();
                }
                else
                {
                    soundPlayer.PlayOneShot(SfxUiCancel, 0.55f);
                    statusFooterText.text = reason;
                }
            }

            RefreshAll();
        }

        private static HashSet<string> CaptureActiveSynergyKeys(TrunkDuelSynergyEvaluation evaluation)
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            if (evaluation == null)
            {
                return keys;
            }

            for (int i = 0; i < evaluation.TriggeredSynergies.Count; i++)
            {
                TrunkDuelActiveSynergy active = evaluation.TriggeredSynergies[i];
                keys.Add(active.Definition.Id + ":" + active.ActiveTier.RequiredCount.ToString(CultureInfo.InvariantCulture));
            }

            return keys;
        }

        private static bool HasNewSynergyTier(HashSet<string> previousKeys, TrunkDuelSynergyEvaluation current)
        {
            if (current == null)
            {
                return false;
            }

            for (int i = 0; i < current.TriggeredSynergies.Count; i++)
            {
                TrunkDuelActiveSynergy active = current.TriggeredSynergies[i];
                string key = active.Definition.Id + ":" + active.ActiveTier.RequiredCount.ToString(CultureInfo.InvariantCulture);
                if (!previousKeys.Contains(key))
                {
                    return true;
                }
            }

            return false;
        }

        private void BuildRelicsTab()
        {
            RectTransform wrapper = CreateRect(contentContainer, "RelicsRoot");
            StretchFull(wrapper);
            VerticalLayoutGroup layout = wrapper.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 12f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            // Action Bar
            RectTransform topBar = CreateRect(wrapper, "RelicActions");
            topBar.gameObject.AddComponent<LayoutElement>().preferredHeight = 42f;
            HorizontalLayoutGroup barLayout = topBar.gameObject.AddComponent<HorizontalLayoutGroup>();
            barLayout.spacing = 10f;
            barLayout.childControlWidth = true;
            barLayout.childControlHeight = true;
            barLayout.childForceExpandWidth = false;

            CreateStyledButton(topBar, "RollDraft", "Roll 3-Choice Relic Draft", 220f, 38f, () =>
            {
                soundPlayer.PlayOneShot(SfxShopReroll, 0.70f);
                session.RollRelicDraftChoices(3);
                statusFooterText.text = string.Format(CultureInfo.InvariantCulture, "Rolled deterministic 3-Choice Relic Draft (Seed {0}, Round {1}).", session.DraftSeed, session.DraftRound);
                RefreshAll();
            });

            CreateStyledButton(topBar, "ClearRunRelics", "Reset Equipped Relics", 190f, 38f, () =>
            {
                soundPlayer.PlayOneShot(SfxUiCancel, 0.60f);
                session.ClearEquippedRelics();
                statusFooterText.text = "Cleared equipped run relics.";
                RequestPersist();
                RefreshAll();
            }, isDanger: true);

            Text discovery = CreateText(
                topBar,
                "Discovery",
                string.Format(CultureInfo.InvariantCulture, "Discovered: {0} / 24 Relics  ·  Equipped This Run: {1}", session.OwnedRelicIds.Count, session.EquippedRelicIds.Count),
                15,
                theme.Accent.ToColor32(),
                FontStyle.Bold,
                TextAnchor.MiddleRight);
            discovery.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;

            // 3-Choice Draft Row
            RectTransform draftRow = CreateRect(wrapper, "DraftChoices");
            draftRow.gameObject.AddComponent<LayoutElement>().preferredHeight = 200f;
            HorizontalLayoutGroup draftLayout = draftRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            draftLayout.spacing = 12f;
            draftLayout.childControlWidth = true;
            draftLayout.childControlHeight = true;
            draftLayout.childForceExpandWidth = true;

            IReadOnlyList<TrunkDuelRelicSpec> choices = session.CurrentDraftChoices;
            if (choices.Count == 0)
            {
                RectTransform emptyBox = CreateRect(draftRow, "NoDraft");
                emptyBox.gameObject.AddComponent<Image>().color = theme.PanelSurface.ToColor32();
                Text prompt = CreateText(
                    emptyBox,
                    "Prompt",
                    "Click 'Roll 3-Choice Relic Draft' or clear a Chapter Boss / Endless Floor to draft a blessing.",
                    16,
                    theme.TextMuted.ToColor32(),
                    FontStyle.Normal,
                    TextAnchor.MiddleCenter);
                StretchFull(prompt.rectTransform);
            }
            else
            {
                for (int i = 0; i < choices.Count; i++)
                {
                    BuildRelicDraftCard(draftRow, choices[i]);
                }
            }

            // Equipped Relics Panel
            RectTransform equippedPanel = CreateRect(wrapper, "EquippedRelics");
            equippedPanel.gameObject.AddComponent<LayoutElement>().flexibleHeight = 1f;
            equippedPanel.gameObject.AddComponent<Image>().color = theme.PanelElevated.ToColor32();
            VerticalLayoutGroup eqLayout = equippedPanel.gameObject.AddComponent<VerticalLayoutGroup>();
            eqLayout.padding = new RectOffset(14, 14, 10, 10);
            eqLayout.spacing = 6f;
            eqLayout.childControlWidth = true;
            eqLayout.childControlHeight = true;
            eqLayout.childForceExpandHeight = false;

            Text eqHeading = CreateText(equippedPanel, "EqTitle", "Active Run Relics (Applied via StatCollection & StatusEffectContainer)", 15, theme.TextPrimary.ToColor32(), FontStyle.Bold, TextAnchor.MiddleLeft);
            eqHeading.gameObject.AddComponent<LayoutElement>().preferredHeight = 22f;

            if (session.EquippedRelicIds.Count == 0)
            {
                Text none = CreateText(equippedPanel, "EqNone", "No relics equipped yet.", 14, theme.TextMuted.ToColor32(), FontStyle.Normal, TextAnchor.MiddleLeft);
                none.gameObject.AddComponent<LayoutElement>().preferredHeight = 22f;
            }
            else
            {
                int displayCount = Math.Min(6, session.EquippedRelicIds.Count);
                for (int i = 0; i < displayCount; i++)
                {
                    TrunkDuelRelicSpec relic = TrunkDuelExtendedCatalog.GetRelic(session.EquippedRelicIds[i]);
                    Text line = CreateText(
                        equippedPanel,
                        "EqRelic_" + relic.Key,
                        string.Format(CultureInfo.InvariantCulture, "[{0}] {1} — {2}", relic.Rarity, relic.Name, relic.Description),
                        13,
                        GetRarityColor(relic.Rarity),
                        FontStyle.Normal,
                        TextAnchor.MiddleLeft);
                    line.gameObject.AddComponent<LayoutElement>().preferredHeight = 20f;
                }
            }
        }

        private void BuildRelicDraftCard(RectTransform parent, TrunkDuelRelicSpec relic)
        {
            RectTransform card = CreateRect(parent, "Draft_" + relic.Key);
            card.gameObject.AddComponent<Image>().color = theme.PanelSurface.ToColor32();

            VerticalLayoutGroup layout = card.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(14, 14, 12, 12);
            layout.spacing = 8f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            Text rarityText = CreateText(card, "Rarity", relic.Rarity.ToString().ToUpperInvariant(), 13, GetRarityColor(relic.Rarity), FontStyle.Bold, TextAnchor.MiddleLeft);
            rarityText.gameObject.AddComponent<LayoutElement>().preferredHeight = 18f;

            Text nameText = CreateText(card, "RelicName", relic.Name, 18, theme.TextPrimary.ToColor32(), FontStyle.Bold, TextAnchor.MiddleLeft);
            nameText.gameObject.AddComponent<LayoutElement>().preferredHeight = 26f;

            Text descText = CreateText(card, "RelicDesc", relic.Description, 14, theme.TextMuted.ToColor32(), FontStyle.Normal, TextAnchor.UpperLeft);
            descText.gameObject.AddComponent<LayoutElement>().flexibleHeight = 1f;

            CreateStyledButton(card, "Pick_" + relic.Key, "Draft Relic", 0f, 36f, () =>
            {
                if (session.TryPickDraftRelic(relic.Id, out TrunkDuelRelicSpec picked))
                {
                    soundPlayer.PlayOneShot(SfxShopBuy, 0.75f);
                    statusFooterText.text = string.Format(CultureInfo.InvariantCulture, "Equipped [{0}] {1}. New Deck Power: {2}.", picked.Rarity, picked.Name, session.ComputeActiveDeckPower());
                    RequestPersist();
                    RefreshAll();
                }
            });
        }

        private Button CreateStyledButton(
            RectTransform parent,
            string name,
            string caption,
            float preferredWidth,
            float preferredHeight,
            Action onClick,
            bool isDanger = false)
        {
            RectTransform rect = CreateRect(parent, name);
            LayoutElement layoutElem = rect.gameObject.AddComponent<LayoutElement>();
            layoutElem.preferredHeight = preferredHeight;
            if (preferredWidth > 0f)
            {
                layoutElem.preferredWidth = preferredWidth;
            }

            Image bg = rect.gameObject.AddComponent<Image>();
            bg.color = isDanger ? theme.Danger.ToColor32() : theme.PanelSurface.ToColor32();

            Button btn = rect.gameObject.AddComponent<Button>();
            btn.targetGraphic = bg;
            ColorBlock block = theme.ToButtonColorBlock();
            if (isDanger)
            {
                block.normalColor = theme.Danger.ToColor32();
            }

            btn.colors = block;
            btn.onClick.AddListener(() => onClick());

            Text label = CreateText(rect, name + " Caption", caption, 14, theme.TextPrimary.ToColor32(), FontStyle.Bold, TextAnchor.MiddleCenter);
            StretchFull(label.rectTransform);
            return btn;
        }

        private Text CreateText(
            Transform parent,
            string name,
            string content,
            int size,
            Color32 color,
            FontStyle style,
            TextAnchor alignment)
        {
            RectTransform rect = CreateRect(parent, name);
            Text text = rect.gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.color = color;
            text.fontStyle = style;
            text.alignment = alignment;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.raycastTarget = false;
            text.text = content;
            return text;
        }

        private static RectTransform CreateRect(Transform parent, string name)
        {
            RectTransform rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }

        private static void StretchFull(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static void ClearChildren(RectTransform container)
        {
            for (int i = container.childCount - 1; i >= 0; i--)
            {
                UnityEngine.Object.Destroy(container.GetChild(i).gameObject);
            }
        }

        private static string FormatStars(int stars)
        {
            if (stars <= 0)
            {
                return "☆☆☆";
            }

            if (stars == 1)
            {
                return "★☆☆";
            }

            if (stars == 2)
            {
                return "★★☆";
            }

            return "★★★";
        }

        private static Color32 GetFactionColor(TrunkDuelFaction faction)
        {
            switch (faction)
            {
                case TrunkDuelFaction.Dawnwatch:
                    return DawnwatchColor;
                case TrunkDuelFaction.Ironroot:
                    return IronrootColor;
                case TrunkDuelFaction.Stormspire:
                    return StormspireColor;
                default:
                    return VoidlanternColor;
            }
        }

        private static Color32 GetRarityColor(TrunkDuelRelicRarity rarity)
        {
            switch (rarity)
            {
                case TrunkDuelRelicRarity.Rare:
                    return RareRarityColor;
                case TrunkDuelRelicRarity.Mythic:
                    return MythicRarityColor;
                default:
                    return CommonRarityColor;
            }
        }

        private static string GetClassShortCode(TrunkDuelHeroClass heroClass)
        {
            switch (heroClass)
            {
                case TrunkDuelHeroClass.Vanguard:
                    return "VGD";
                case TrunkDuelHeroClass.Marksman:
                    return "MRK";
                case TrunkDuelHeroClass.Arcanist:
                    return "ARC";
                default:
                    return "SUP";
            }
        }
    }
}
