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
using UnityEngine.EventSystems;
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

        private static readonly Color32 CommonRarityColor = new Color32(106, 154, 198, 255);
        private static readonly Color32 RareRarityColor = new Color32(62, 206, 184, 255);
        private static readonly Color32 MythicRarityColor = new Color32(242, 194, 82, 255);
        private static readonly Color32 VictoryColor = new Color32(114, 224, 164, 255);
        private static readonly Color32 DefeatColor = new Color32(242, 174, 108, 255);
        private static readonly Color32 PendingDraftHighlight = new Color32(142, 108, 38, 255);

        private const string SfxUiConfirm = "Audio/Generated/ui_confirm";
        private const string SfxUiCancel = "Audio/Generated/ui_cancel";
        private const string SfxShopBuy = "Audio/Generated/shop_buy";
        private const string SfxShopReroll = "Audio/Generated/shop_reroll";
        private const string SfxSynergyUnlock = "Audio/Generated/synergy_unlock";
        private const string SfxVictoryFanfare = "Audio/Generated/victory_fanfare";

        private readonly UiThemeTokens theme;
        private readonly Font font;
        private readonly Func<bool> shouldSuppressToggle;
        private readonly Func<string> getSaveDirectory;
        private readonly Action<int> startBattle;
        private readonly Action<GameObject> focus;
        private readonly Dictionary<string, Sprite> portraitCache;
        private readonly CancellationTokenSource lifetimeCts = new CancellationTokenSource();
        private readonly UnityUiSoundPlayer soundPlayer;
        private readonly bool ownsSoundPlayer;

        private readonly GameObject safeAreaHost;
        private readonly Button toggleButton;
        private readonly GameObject modalScrim;
        private readonly Text summaryText;
        private readonly Text statusFooterText;
        private readonly RectTransform contentContainer;
        private readonly Button[] tabButtons = new Button[3];
        private readonly Text[] tabLabels = new Text[3];

        private readonly GameObject toastRoot;
        private readonly Image toastAccentStrip;
        private readonly Text toastTitleText;
        private readonly Text toastBodyText;

        private TrunkDuelCampaignSession session;
        private TrunkDuelStageClearResult lastBattleResult;
        private TrunkDuelBattleReport lastBattleReport;
        private TrunkDuelCampaignBattle relicComparisonBattle;
        private Action<TrunkDuelCampaignBattle> retryWithDraftedRelic;
        private string lastBattleSummaryHeading = string.Empty;
        private string lastBattleBreakdown = string.Empty;
        private OverlayTab activeTab = OverlayTab.Campaign;
        private TrunkDuelFaction? selectedRosterFactionFilter;
        private int selectedChapter = 1;
        private int selectedHeroId = 101;
        private string inspectedSynergyId = "syn_faction_dawnwatch";
        private Text rosterSynergyDetailTitle;
        private Text rosterSynergyDetailBody;
        private bool persistInFlight;
        private bool persistPending;
        private bool loading;
        private Task loadTask;
        private Task persistTask = Task.CompletedTask;
        private bool disposed;

        internal TrunkDuelCampaignOverlay(RectTransform canvasRoot, Func<bool> shouldSuppressToggle,
            Func<string> getSaveDirectory, Action<int> startBattle, Action<GameObject> focus,
            UnityUiSoundPlayer sharedSoundPlayer = null, Dictionary<string, Sprite> sharedSpriteCache = null)
        {
            if (canvasRoot == null)
            {
                throw new ArgumentNullException(nameof(canvasRoot));
            }

            this.shouldSuppressToggle = shouldSuppressToggle;
            this.getSaveDirectory = getSaveDirectory;
            this.startBattle = startBattle;
            this.focus = focus;
            portraitCache = sharedSpriteCache ?? new Dictionary<string, Sprite>(StringComparer.Ordinal);
            theme = UiThemeTokens.CreateDefault();
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            session = TrunkDuelCampaignSession.CreateInMemory();
            session.Notifications.Changed += OnNotificationChanged;

            RectTransform safeRect = CreateRect(canvasRoot, "TrunkDuel Campaign SafeArea");
            StretchFull(safeRect);
            safeRect.gameObject.AddComponent<UnitySafeAreaFitter>();
            safeAreaHost = safeRect.gameObject;
            if (sharedSoundPlayer != null)
            {
                soundPlayer = sharedSoundPlayer;
                ownsSoundPlayer = false;
            }
            else
            {
                soundPlayer = new UnityUiSoundPlayer(safeAreaHost.transform);
                ownsSoundPlayer = true;
            }

            toggleButton = CreateToggleButton(safeRect);
            modalScrim = CreateModalPanel(safeRect, out summaryText, out statusFooterText, out contentContainer);
            modalScrim.SetActive(false);

            toastRoot = CreateToastBar(safeRect, out toastAccentStrip, out toastTitleText, out toastBodyText);
            toastRoot.SetActive(false);
        }

        internal bool IsOpen => !disposed && modalScrim != null && modalScrim.activeSelf;
        internal bool HasPendingRelicDraft => !disposed && session != null && session.HasPendingRelicDraft;
        internal int PendingRelicDraftCount => !disposed && session != null ? session.CurrentDraftChoices.Count : 0;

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
                loadTask ??= LoadPersistedSessionAsync();
                RefreshAll();
                focus(tabButtons[(int)activeTab].gameObject);
            }
            else
            {
                ClearRelicComparison();
            }
        }

        internal void OpenRelicDraftTab(TrunkDuelCampaignBattle comparison = null,
            Action<TrunkDuelCampaignBattle> retry = null)
        {
            if (disposed || modalScrim == null)
            {
                return;
            }

            if (shouldSuppressToggle != null && shouldSuppressToggle())
            {
                return;
            }

            relicComparisonBattle = comparison;
            retryWithDraftedRelic = retry;
            activeTab = OverlayTab.Relics;
            SetOpen(true);
        }

        private void ClearRelicComparison()
        {
            relicComparisonBattle = null;
            retryWithDraftedRelic = null;
        }

        internal TrunkDuelCampaignBattle CreateBattle(int stageNumber, DuelRules layout) =>
            session.StartBattle(stageNumber, layout);

        internal string FormatActiveBuild() => string.Format(CultureInfo.InvariantCulture,
            "{0} active synergies · {1} equipped relics", session.ActiveSynergies.TriggeredSynergies.Count,
            session.EquippedRelicIds.Count);

        internal Task FlushPersistenceAsync() => persistTask;
        internal void SaveSquadChange() => RequestPersist();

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
            if (ownsSoundPlayer)
            {
                soundPlayer?.Dispose();
            }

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
            loading = true;
            try
            {
                TrunkDuelCampaignSession loaded = await TrunkDuelCampaignSession.LoadOrCreateAsync(
                    getSaveDirectory(),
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
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception error)
            {
                Debug.LogWarning("[TrunkDuelCampaignOverlay] Failed to load persisted campaign save; using in-memory session. " + error.Message);
            }
            finally
            {
                loading = false;
                if (IsOpen) RefreshAll();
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

            persistTask = PersistSessionAsync();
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
            // Positioned in the top-right utility strip (y: +324..+356) completely clear of DuelBoardUi header (y <= +310).
            RectTransform rect = CreateRect(parent, "M001 Campaign Roster Toggle");
            rect.anchorMin = new Vector2(1f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 1f);
            rect.anchoredPosition = new Vector2(-14f, -4f);
            rect.sizeDelta = new Vector2(196f, 32f);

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
            window.anchoredPosition = new Vector2(0f, -14f);
            window.sizeDelta = new Vector2(1136f, 594f);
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
            EnableBestFit(summary, 10, 14);

            tabButtons[0] = CreateStyledButton(header, "Tab Campaign", "Campaign (16+)", 148f, 40f, () => SwitchTab(OverlayTab.Campaign));
            tabButtons[1] = CreateStyledButton(header, "Tab Roster", "Roster & Synergies", 162f, 40f, () => SwitchTab(OverlayTab.Roster));
            tabButtons[2] = CreateStyledButton(header, "Tab Relics", "Relic Draft (24)", 156f, 40f, () => SwitchTab(OverlayTab.Relics));
            for (int i = 0; i < tabButtons.Length; i++)
            {
                tabLabels[i] = tabButtons[i].GetComponentInChildren<Text>();
            }
            CreateStyledButton(header, "Close Campaign", "Close", 84f, 40f, () =>
            {
                soundPlayer.PlayOneShot(SfxUiCancel, 0.62f);
                SetOpen(false);
            }, isDanger: true);

            // Body container
            body = CreateRect(window, "Content");
            LayoutElement bodyLayout = body.gameObject.AddComponent<LayoutElement>();
            bodyLayout.flexibleHeight = 1f;
            bodyLayout.minHeight = 454f;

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
            // Positioned top-center (y: +314..+356) so it never covers DuelBoardUi hint or modal Footer.
            RectTransform rect = CreateRect(parent, "M001 Campaign Toast");
            rect.anchorMin = new Vector2(0.5f, 1f);
            rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, -4f);
            rect.sizeDelta = new Vector2(500f, 42f);
            rect.gameObject.AddComponent<Image>().color = theme.PanelElevated.ToColor32();

            RectTransform stripRect = CreateRect(rect, "SeverityStrip");
            stripRect.anchorMin = new Vector2(0f, 0f);
            stripRect.anchorMax = new Vector2(0f, 1f);
            stripRect.pivot = new Vector2(0f, 0.5f);
            stripRect.sizeDelta = new Vector2(6f, 0f);
            stripRect.anchoredPosition = Vector2.zero;
            accentStrip = stripRect.gameObject.AddComponent<Image>();
            accentStrip.color = theme.Accent.ToColor32();

            title = CreateText(rect, "ToastTitle", "", 15, theme.TextPrimary.ToColor32(), FontStyle.Bold, TextAnchor.MiddleLeft);
            title.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            title.rectTransform.anchorMax = new Vector2(1f, 1f);
            title.rectTransform.offsetMin = new Vector2(16f, 0f);
            title.rectTransform.offsetMax = new Vector2(-12f, -1f);
            EnableBestFit(title, 11, 15);

            body = CreateText(rect, "ToastBody", "", 12, theme.TextMuted.ToColor32(), FontStyle.Normal, TextAnchor.MiddleLeft);
            body.rectTransform.anchorMin = new Vector2(0f, 0f);
            body.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            body.rectTransform.offsetMin = new Vector2(16f, 1f);
            body.rectTransform.offsetMax = new Vector2(-12f, 0f);
            EnableBestFit(body, 9, 12);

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
            if (loading)
            {
                return;
            }

            if (activeTab != tab)
            {
                soundPlayer.PlayOneShot(SfxUiConfirm, 0.62f);
            }

            if (tab != OverlayTab.Relics) ClearRelicComparison();
            activeTab = tab;
            RefreshAll();
        }

        private void RefreshAll()
        {
            if (disposed || session == null)
            {
                return;
            }

            if (loading)
            {
                summaryText.text = "Loading campaign progress…";
                ClearChildren(contentContainer);
                Text waitLabel = CreateText(contentContainer, "LoadingMessage", "Loading saved campaign progress…", 16, theme.TextMuted.ToColor32(), FontStyle.Normal, TextAnchor.MiddleCenter);
                StretchFull(waitLabel.rectTransform);
                return;
            }

            int deckPower = session.ComputeActiveDeckPower();
            string endlessLabel = session.IsEndlessUnlocked
                ? "Endless E-" + Math.Max(TrunkDuelExtendedCatalog.EndlessStartFloor, session.HighestEndlessFloor).ToString(CultureInfo.InvariantCulture)
                : "Endless Locked";
            string streakSuffix = session.CurrentWinStreak > 0 || session.BestWinStreak > 0
                ? string.Format(
                    CultureInfo.InvariantCulture,
                    "  ·  Streak {0} (Best {1})",
                    session.CurrentWinStreak,
                    session.BestWinStreak)
                : string.Empty;
            string goldSuffix = session.Gold > 0
                ? string.Format(CultureInfo.InvariantCulture, "  ·  Gold {0}", session.Gold)
                : string.Empty;

            summaryText.text = string.Format(
                CultureInfo.InvariantCulture,
                "Stage {0}/16  ·  ★ {1}/48  ·  Shards {2}{7}  ·  Heroes {3}/16  ·  Deck Power {4}  ·  {5}{6}",
                session.HighestClearedStage,
                session.TotalStars,
                session.Shards,
                session.UnlockedHeroIds.Count,
                deckPower,
                endlessLabel,
                streakSuffix,
                goldSuffix);

            bool pendingDraft = session.HasPendingRelicDraft;
            if (tabLabels[2] != null)
            {
                tabLabels[2].text = pendingDraft ? "Relic Draft (NEW!)" : "Relic Draft (24)";
                tabLabels[2].color = pendingDraft && activeTab != OverlayTab.Relics
                    ? MythicRarityColor
                    : theme.TextPrimary.ToColor32();
            }

            for (int i = 0; i < tabButtons.Length; i++)
            {
                bool active = (int)activeTab == i;
                Image img = tabButtons[i].GetComponent<Image>();
                if (img != null)
                {
                    if (active)
                    {
                        img.color = theme.AccentSelected.ToColor32();
                    }
                    else if (i == 2 && pendingDraft)
                    {
                        img.color = PendingDraftHighlight;
                    }
                    else
                    {
                        img.color = theme.PanelSurface.ToColor32();
                    }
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
            layout.spacing = 6f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            // Chapter selector row
            RectTransform chapterRow = CreateRect(wrapper, "ChapterRow");
            chapterRow.gameObject.AddComponent<LayoutElement>().preferredHeight = 30f;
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
                    30f,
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
                30f,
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

            // Chapter banner (includes Boss Counter-Hint or Endless Milestone Progress Bar)
            RectTransform banner = CreateRect(wrapper, "ChapterBanner");
            banner.gameObject.AddComponent<LayoutElement>().preferredHeight = 52f;
            banner.gameObject.AddComponent<Image>().color = theme.PanelElevated.ToColor32();
            if (selectedChapter <= TrunkDuelExtendedCatalog.CampaignChapterCount)
            {
                TrunkDuelChapterSpec ch = TrunkDuelExtendedCatalog.Chapters[selectedChapter - 1];
                TrunkDuelStageSpec boss = TrunkDuelExtendedCatalog.GetStage(selectedChapter * TrunkDuelExtendedCatalog.StagesPerChapter);
                string bannerCaption = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} — {1}  |  {2}\nTactical Hint: {3}",
                    ch.Name,
                    ch.Subtitle,
                    TrunkDuelCampaignBattle.DescribeBossMechanic(boss),
                    TrunkDuelExtendedCatalog.GetStageCounterHint(boss));

                Text bannerText = CreateText(banner, "BannerText", bannerCaption, 12, theme.TextPrimary.ToColor32(), FontStyle.Normal, TextAnchor.MiddleLeft);
                bannerText.rectTransform.anchorMin = Vector2.zero;
                bannerText.rectTransform.anchorMax = Vector2.one;
                bannerText.rectTransform.offsetMin = new Vector2(14f, 3f);
                bannerText.rectTransform.offsetMax = new Vector2(-14f, -3f);
                EnableBestFit(bannerText, 9, 12);
            }
            else
            {
                TrunkDuelEndlessMilestone milestone = session.GetNextEndlessMilestone();
                string endlessHeader = session.IsEndlessUnlocked
                    ? string.Format(
                        CultureInfo.InvariantCulture,
                        "Endless Ascension Tower (Floor 17+) · Best Floor: {0}  |  {1}",
                        session.HighestEndlessFloor > 0 ? "E-" + session.HighestEndlessFloor.ToString(CultureInfo.InvariantCulture) : "None",
                        milestone.Summary)
                    : string.Format(
                        CultureInfo.InvariantCulture,
                        "Endless Tower unlocks after Stage 4-4  |  {0}",
                        milestone.Summary);

                Text bannerText = CreateText(banner, "BannerText", endlessHeader, 12, theme.TextPrimary.ToColor32(), FontStyle.Bold, TextAnchor.MiddleLeft);
                bannerText.rectTransform.anchorMin = new Vector2(0f, 0.38f);
                bannerText.rectTransform.anchorMax = new Vector2(1f, 1f);
                bannerText.rectTransform.offsetMin = new Vector2(14f, 0f);
                bannerText.rectTransform.offsetMax = new Vector2(-14f, -2f);
                EnableBestFit(bannerText, 9, 12);

                RectTransform track = CreateRect(banner, "EndlessMilestoneTrack");
                track.anchorMin = new Vector2(0f, 0f);
                track.anchorMax = new Vector2(1f, 0f);
                track.pivot = new Vector2(0.5f, 0f);
                track.offsetMin = new Vector2(14f, 6f);
                track.offsetMax = new Vector2(-14f, 16f);
                track.gameObject.AddComponent<Image>().color = theme.CanvasBackground.ToColor32();

                RectTransform fill = CreateRect(track, "EndlessMilestoneFill");
                fill.anchorMin = new Vector2(0f, 0f);
                fill.anchorMax = new Vector2(Mathf.Clamp01(milestone.Progress), 1f);
                fill.offsetMin = Vector2.zero;
                fill.offsetMax = Vector2.zero;
                fill.gameObject.AddComponent<Image>().color = MythicRarityColor;
            }

            // Battle summary + active synergy/relic breakdown strip
            BuildBattleSummaryPanel(wrapper, deckPower);

            // Stage cards container (2x2 grid — row height 128 ensures row-2 buttons never clip)
            RectTransform stageGrid = CreateRect(wrapper, "StageGrid");
            stageGrid.gameObject.AddComponent<LayoutElement>().flexibleHeight = 1f;
            GridLayoutGroup grid = stageGrid.gameObject.AddComponent<GridLayoutGroup>();
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 2;
            grid.cellSize = new Vector2(548f, 128f);
            grid.spacing = new Vector2(12f, 6f);

            IReadOnlyList<TrunkDuelStageSpec> stages = GetDisplayedStages();
            for (int i = 0; i < stages.Count; i++)
            {
                BuildStageCard(stageGrid, stages[i]);
            }
        }

        private void BuildBattleSummaryPanel(RectTransform parent, int deckPower)
        {
            bool hasReport = lastBattleResult != null && lastBattleReport != null && lastBattleReport.AllyReports.Count > 0;
            RectTransform panel = CreateRect(parent, "BattleSummaryPanel");
            panel.gameObject.AddComponent<LayoutElement>().preferredHeight = hasReport ? 82f : 52f;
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
                breakdownText = lastBattleReport != null && !string.IsNullOrEmpty(lastBattleReport.Diagnosis)
                    ? lastBattleReport.Diagnosis + "  ·  " + lastBattleBreakdown
                    : lastBattleBreakdown;
            }
            else
            {
                int readyHeroes = CountUnlockableHeroes();
                string heroReadySuffix = readyHeroes > 0
                    ? string.Format(CultureInfo.InvariantCulture, "  ·  {0} Hero(es) Ready to Unlock!", readyHeroes)
                    : string.Empty;
                string draftSuffix = session.HasPendingRelicDraft ? "  ·  Relic Draft Ready!" : string.Empty;
                headingText = string.Format(
                    CultureInfo.InvariantCulture,
                    "Active Squad: {0}/6 Heroes  ·  Deck Power {1}  ·  {2} Active Synergies  ·  {3} Equipped Relics{4}{5}",
                    session.ActiveDeckHeroIds.Count,
                    deckPower,
                    session.ActiveSynergies.TriggeredSynergies.Count,
                    session.EquippedRelicIds.Count,
                    heroReadySuffix,
                    draftSuffix);
                breakdownText = FormatSynergyAndRelicBreakdown();
            }

            if (!hasReport)
            {
                Text heading = CreateText(panel, "BattleSummaryHeading", headingText, 13, stripColor, FontStyle.Bold, TextAnchor.MiddleLeft);
                heading.rectTransform.anchorMin = new Vector2(0f, 0.5f);
                heading.rectTransform.anchorMax = new Vector2(1f, 1f);
                heading.rectTransform.offsetMin = new Vector2(14f, 0f);
                heading.rectTransform.offsetMax = new Vector2(-12f, -2f);
                EnableBestFit(heading, 10, 13);

                Text detail = CreateText(panel, "BattleSummaryBreakdown", breakdownText, 12, theme.TextMuted.ToColor32(), FontStyle.Normal, TextAnchor.MiddleLeft);
                detail.rectTransform.anchorMin = new Vector2(0f, 0f);
                detail.rectTransform.anchorMax = new Vector2(1f, 0.5f);
                detail.rectTransform.offsetMin = new Vector2(14f, 2f);
                detail.rectTransform.offsetMax = new Vector2(-12f, 0f);
                EnableBestFit(detail, 10, 12);
                return;
            }

            RectTransform inner = CreateRect(panel, "SummaryInner");
            inner.anchorMin = Vector2.zero;
            inner.anchorMax = Vector2.one;
            inner.offsetMin = new Vector2(14f, 4f);
            inner.offsetMax = new Vector2(-12f, -4f);
            VerticalLayoutGroup innerLayout = inner.gameObject.AddComponent<VerticalLayoutGroup>();
            innerLayout.spacing = 2f;
            innerLayout.childControlWidth = true;
            innerLayout.childControlHeight = true;
            innerLayout.childForceExpandWidth = true;
            innerLayout.childForceExpandHeight = false;

            Text rHeading = CreateText(inner, "BattleSummaryHeading", headingText, 13, stripColor, FontStyle.Bold, TextAnchor.MiddleLeft);
            rHeading.gameObject.AddComponent<LayoutElement>().preferredHeight = 17f;
            EnableBestFit(rHeading, 10, 13);

            Text rDetail = CreateText(inner, "BattleSummaryBreakdown", breakdownText, 11, theme.TextMuted.ToColor32(), FontStyle.Normal, TextAnchor.MiddleLeft);
            rDetail.gameObject.AddComponent<LayoutElement>().preferredHeight = 15f;
            EnableBestFit(rDetail, 9, 11);

            // Compact horizontal damage bars row for top 4 allies
            RectTransform barRow = CreateRect(inner, "DamageBarsRow");
            barRow.gameObject.AddComponent<LayoutElement>().preferredHeight = 34f;
            HorizontalLayoutGroup barLayout = barRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            barLayout.spacing = 8f;
            barLayout.childControlWidth = true;
            barLayout.childControlHeight = true;
            barLayout.childForceExpandWidth = true;

            int peak = 1;
            for (int i = 0; i < lastBattleReport.AllyReports.Count; i++)
            {
                if (lastBattleReport.AllyReports[i].DamageDealt > peak)
                    peak = lastBattleReport.AllyReports[i].DamageDealt;
            }

            int shown = Math.Min(4, lastBattleReport.AllyReports.Count);
            for (int i = 0; i < shown; i++)
            {
                TrunkDuelUnitCombatReport unit = lastBattleReport.AllyReports[i];
                RectTransform cell = CreateRect(barRow, "DmgUnit_" + i.ToString(CultureInfo.InvariantCulture));
                cell.gameObject.AddComponent<Image>().color = theme.PanelSurface.ToColor32();
                VerticalLayoutGroup cellLayout = cell.gameObject.AddComponent<VerticalLayoutGroup>();
                cellLayout.padding = new RectOffset(6, 6, 3, 3);
                cellLayout.spacing = 2f;
                cellLayout.childControlWidth = true;
                cellLayout.childControlHeight = true;
                cellLayout.childForceExpandHeight = false;

                string mvpPrefix = i == 0 && unit.DamageDealt > 0 ? "★ MVP " : "";
                Text unitLabel = CreateText(cell, "Label",
                    string.Format(CultureInfo.InvariantCulture, "{0}{1} · {2} dmg ({3:0.0}/s) · {4}K",
                        mvpPrefix, unit.Name, unit.DamageDealt, unit.Dps, unit.Kills),
                    11, i == 0 ? MythicRarityColor : theme.TextPrimary.ToColor32(), FontStyle.Bold, TextAnchor.MiddleLeft);
                unitLabel.gameObject.AddComponent<LayoutElement>().preferredHeight = 15f;
                EnableBestFit(unitLabel, 8, 11);

                RectTransform track = CreateRect(cell, "Track");
                track.gameObject.AddComponent<LayoutElement>().preferredHeight = 7f;
                track.gameObject.AddComponent<Image>().color = theme.CanvasBackground.ToColor32();

                RectTransform fill = CreateRect(track, "Fill");
                float ratio = Mathf.Clamp01((float)unit.DamageDealt / peak);
                fill.anchorMin = new Vector2(0f, 0f);
                fill.anchorMax = new Vector2(Mathf.Max(0.04f, ratio), 1f);
                fill.offsetMin = Vector2.zero;
                fill.offsetMax = Vector2.zero;
                fill.gameObject.AddComponent<Image>().color = i == 0 ? MythicRarityColor : unit.Survived ? VictoryColor : DefeatColor;
            }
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

        private void BuildStageCard(RectTransform parent, TrunkDuelStageSpec stage)
        {
            bool unlocked = session.IsStageUnlocked(stage.StageNumber);
            int stars = session.GetBestStars(stage.StageNumber);

            RectTransform card = CreateRect(parent, "Stage " + stage.StageCode);
            card.gameObject.AddComponent<Image>().color = unlocked ? theme.PanelSurface.ToColor32() : theme.Disabled.ToColor32();

            VerticalLayoutGroup layout = card.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(10, 10, 4, 4);
            layout.spacing = 2f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            bool isBoss = TrunkDuelCampaignSession.IsBossEncounter(stage);
            bool isAscensionBoss = TrunkDuelCampaignSession.IsAscensionBossStage(stage);
            string bossTag = isAscensionBoss ? "  [ASCENSION BOSS]" : isBoss ? "  [BOSS]" : string.Empty;
            string starDisplay = FormatStars(stars);
            Text header = CreateText(
                card,
                "StageTitle",
                string.Format(CultureInfo.InvariantCulture, "{0} · {1}{2}   {3}", stage.StageCode, stage.Name, bossTag, starDisplay),
                14,
                isBoss ? MythicRarityColor : theme.TextPrimary.ToColor32(),
                FontStyle.Bold,
                TextAnchor.MiddleLeft);
            header.gameObject.AddComponent<LayoutElement>().preferredHeight = 18f;
            EnableBestFit(header, 10, 14);

            string mechanicLine = !isBoss
                ? string.Format(CultureInfo.InvariantCulture, "Theme: {0}  ·  Enemy {1}★ Formation ({2} units)", stage.FormationTheme, stage.EnemyStarTier, stage.EnemyHeroIds.Count)
                : string.Format(CultureInfo.InvariantCulture, "Theme: {0}  ·  Boss: {1}", stage.FormationTheme, stage.BossMechanicName);
            Text info = CreateText(card, "StageTheme", mechanicLine, 11, theme.TextMuted.ToColor32(), FontStyle.Normal, TextAnchor.MiddleLeft);
            info.gameObject.AddComponent<LayoutElement>().preferredHeight = 14f;
            EnableBestFit(info, 9, 11);

            Text counterHint = CreateText(
                card,
                "StageCounterHint",
                TrunkDuelExtendedCatalog.GetStageCounterHint(stage),
                11,
                RareRarityColor,
                FontStyle.Normal,
                TextAnchor.MiddleLeft);
            counterHint.gameObject.AddComponent<LayoutElement>().preferredHeight = 14f;
            EnableBestFit(counterHint, 8, 11);

            int bonusGold = isAscensionBoss ? TrunkDuelCampaignSession.GetAscensionBossBonusGold(stage.StageNumber) : 0;
            string goldRewardTag = bonusGold > 0
                ? string.Format(CultureInfo.InvariantCulture, " · +{0} Gold", bonusGold)
                : string.Empty;
            Text powerLine = CreateText(
                card,
                "StagePower",
                string.Format(CultureInfo.InvariantCulture, "Clear: +{0} Shards{2}  ·  3★: 60% squad HP within {1}s",
                    stars == 0 ? stage.FirstClearShards : stage.RepeatClearShards, stage.ThreeStarMaxDurationSeconds, goldRewardTag),
                11,
                theme.Accent.ToColor32(),
                FontStyle.Normal,
                TextAnchor.MiddleLeft);
            powerLine.gameObject.AddComponent<LayoutElement>().preferredHeight = 14f;
            EnableBestFit(powerLine, 9, 11);

            // Enemy squad portrait preview row
            RectTransform enemyRow = CreateRect(card, "EnemyPortraits");
            enemyRow.gameObject.AddComponent<LayoutElement>().preferredHeight = 22f;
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
                thumb.sizeDelta = new Vector2(22f, 22f);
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
                unlocked ? (stars > 0 ? "Prepare Rematch" : "Prepare Battle") : "Locked",
                0f,
                26f,
                () => StartStageChallenge(stage.StageNumber));
            challengeBtn.interactable = unlocked;
        }

        private void StartStageChallenge(int stageNumber)
        {
            if (loading)
            {
                return;
            }

            try
            {
                startBattle(stageNumber);
                soundPlayer.PlayOneShot(SfxUiConfirm, 0.65f);
            }
            catch (InvalidOperationException error)
            {
                soundPlayer.PlayOneShot(SfxUiCancel, 0.60f);
                statusFooterText.text = error.Message;
            }
        }

        internal void CompleteBattle(TrunkDuelCampaignBattle battle)
        {
            try
            {
                TrunkDuelStageClearResult result = battle.Complete();
                lastBattleResult = result;
                lastBattleReport = battle.Report;
                lastBattleBreakdown = string.Format(CultureInfo.InvariantCulture,
                    "Allies alive {0}/{1} · Squad HP {2}% · Enemies alive {3} · {4}",
                    battle.AlliesAlive, battle.AlliesDeployed, battle.AllyHealthPercent, battle.EnemiesAlive, FormatActiveBuild());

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

                    if (result.BonusGoldGranted > 0)
                    {
                        milestones.Add(string.Format(CultureInfo.InvariantCulture, "Ascension Boss +{0} Gold", result.BonusGoldGranted));
                    }

                    if (unlockedHeroNames.Count > 0)
                    {
                        milestones.Add("Heroes Unlocked: " + string.Join(", ", unlockedHeroNames));
                    }

                    string goldSummarySegment = result.BonusGoldGranted > 0
                        ? string.Format(CultureInfo.InvariantCulture, "  ·  +{0} Gold", result.BonusGoldGranted)
                        : string.Empty;
                    string milestoneSuffix = milestones.Count > 0 ? "  ·  " + string.Join(" · ", milestones) : string.Empty;
                    lastBattleSummaryHeading = string.Format(
                        CultureInfo.InvariantCulture,
                        "VICTORY · {0} {1}  |  {2} (Best {3}★)  ·  +{4} Shards{6}  ·  {5}s",
                        result.Stage.StageCode,
                        result.Stage.Name,
                        FormatStars(result.StarsEarned),
                        result.BestStars,
                        result.ShardsGranted,
                        result.BattleDurationSeconds,
                        goldSummarySegment);

                    statusFooterText.text = string.Format(
                        CultureInfo.InvariantCulture,
                        "Cleared {0} ({1}★) · +{2} Shards{5} · Total ★ {3}/48{4}",
                        result.Stage.StageCode,
                        result.StarsEarned,
                        result.ShardsGranted,
                        session.TotalStars,
                        milestoneSuffix,
                        goldSummarySegment);
                }
                else
                {
                    soundPlayer.PlayOneShot(SfxUiCancel, 0.60f);
                    lastBattleSummaryHeading = string.Format(
                        CultureInfo.InvariantCulture,
                        "DEFEAT · {0} {1}  |  {2}s",
                        result.Stage.StageCode,
                        result.Stage.Name,
                        result.BattleDurationSeconds);
                    statusFooterText.text = string.Format(
                        CultureInfo.InvariantCulture,
                        "Defeat on {0}. Move vanguards toward the center line, then protect your ranged heroes behind them.",
                        result.Stage.StageCode);
                }

                if (session.Notifications.Active != null)
                {
                    OnNotificationChanged(session.Notifications.Active);
                }

                RequestPersist();
                if (IsOpen) RefreshAll();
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

            // Left: Faction filter chips + 4x4 grid of up to 16 Heroes (fits 1280x720 & 1920x1080 with zero overlap)
            RectTransform leftColumn = CreateRect(wrapper, "RosterLeftColumn");
            LayoutElement leftElem = leftColumn.gameObject.AddComponent<LayoutElement>();
            leftElem.preferredWidth = 740f;
            leftElem.flexibleHeight = 1f;

            VerticalLayoutGroup leftLayout = leftColumn.gameObject.AddComponent<VerticalLayoutGroup>();
            leftLayout.spacing = 6f;
            leftLayout.childControlWidth = true;
            leftLayout.childControlHeight = true;
            leftLayout.childForceExpandWidth = true;
            leftLayout.childForceExpandHeight = false;

            RectTransform filterBar = CreateRect(leftColumn, "M001 Roster Filter Bar");
            filterBar.gameObject.AddComponent<LayoutElement>().preferredHeight = 28f;
            HorizontalLayoutGroup filterLayout = filterBar.gameObject.AddComponent<HorizontalLayoutGroup>();
            filterLayout.spacing = 6f;
            filterLayout.childControlWidth = true;
            filterLayout.childControlHeight = true;
            filterLayout.childForceExpandWidth = true;
            filterLayout.childForceExpandHeight = true;

            CreateRosterFilterChip(filterBar, "M001 Filter All", "All (16)", null);
            CreateRosterFilterChip(filterBar, "M001 Filter Dawnwatch", "Dawnwatch (4)", TrunkDuelFaction.Dawnwatch);
            CreateRosterFilterChip(filterBar, "M001 Filter Ironroot", "Ironroot (4)", TrunkDuelFaction.Ironroot);
            CreateRosterFilterChip(filterBar, "M001 Filter Stormspire", "Stormspire (4)", TrunkDuelFaction.Stormspire);
            CreateRosterFilterChip(filterBar, "M001 Filter Voidlantern", "Voidlantern (4)", TrunkDuelFaction.Voidlantern);

            RectTransform gridHost = CreateRect(leftColumn, "HeroGridHost");
            LayoutElement gridElem = gridHost.gameObject.AddComponent<LayoutElement>();
            gridElem.flexibleHeight = 1f;

            GridLayoutGroup grid = gridHost.gameObject.AddComponent<GridLayoutGroup>();
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 4;
            grid.cellSize = new Vector2(179f, 99f);
            grid.spacing = new Vector2(8f, 6f);

            IReadOnlyList<TrunkDuelHeroSpec> heroes = TrunkDuelExtendedCatalog.Heroes;
            for (int i = 0; i < heroes.Count; i++)
            {
                if (selectedRosterFactionFilter.HasValue && heroes[i].Faction != selectedRosterFactionFilter.Value)
                {
                    continue;
                }

                BuildHeroCard(gridHost, heroes[i]);
            }

            // Right: Synergy & Selected Hero Inspector (360px wide, scrollable traits + full 2pc/4pc inspector)
            RectTransform sidebar = CreateRect(wrapper, "SynergySidebar");
            LayoutElement sideElem = sidebar.gameObject.AddComponent<LayoutElement>();
            sideElem.flexibleWidth = 1f;
            sideElem.flexibleHeight = 1f;
            sidebar.gameObject.AddComponent<Image>().color = theme.PanelElevated.ToColor32();

            VerticalLayoutGroup sideLayout = sidebar.gameObject.AddComponent<VerticalLayoutGroup>();
            sideLayout.padding = new RectOffset(10, 10, 8, 8);
            sideLayout.spacing = 4f;
            sideLayout.childControlWidth = true;
            sideLayout.childControlHeight = true;
            sideLayout.childForceExpandWidth = true;
            sideLayout.childForceExpandHeight = false;

            Text deckHeader = CreateText(
                sidebar,
                "DeckHeader",
                string.Format(CultureInfo.InvariantCulture, "Active Deck ({0}/6) · Power {1}", session.ActiveDeckHeroIds.Count, deckPower),
                15,
                theme.Accent.ToColor32(),
                FontStyle.Bold,
                TextAnchor.MiddleLeft);
            deckHeader.gameObject.AddComponent<LayoutElement>().preferredHeight = 20f;
            EnableBestFit(deckHeader, 11, 15);

            // Live Synergy Breakpoint Recommendation strip
            RectTransform adviceBox = CreateRect(sidebar, "SynergyAdviceBox");
            adviceBox.gameObject.AddComponent<LayoutElement>().preferredHeight = 36f;
            adviceBox.gameObject.AddComponent<Image>().color = theme.PanelSurface.ToColor32();
            RectTransform adviceStrip = CreateRect(adviceBox, "AdviceAccent");
            adviceStrip.anchorMin = new Vector2(0f, 0f);
            adviceStrip.anchorMax = new Vector2(0f, 1f);
            adviceStrip.pivot = new Vector2(0f, 0.5f);
            adviceStrip.sizeDelta = new Vector2(4f, 0f);
            adviceStrip.anchoredPosition = Vector2.zero;
            adviceStrip.gameObject.AddComponent<Image>().color = MythicRarityColor;

            string recommendation = session.EvaluateSynergyRecommendation(out _);
            Text adviceText = CreateText(
                adviceBox,
                "SynergyAdviceText",
                recommendation,
                11,
                MythicRarityColor,
                FontStyle.Bold,
                TextAnchor.MiddleLeft);
            adviceText.rectTransform.anchorMin = Vector2.zero;
            adviceText.rectTransform.anchorMax = Vector2.one;
            adviceText.rectTransform.offsetMin = new Vector2(10f, 2f);
            adviceText.rectTransform.offsetMax = new Vector2(-8f, -2f);
            EnableBestFit(adviceText, 8, 11);

            Button autoBuildBtn = CreateStyledButton(
                sidebar,
                "M001 Auto Build Squad",
                "Auto-Build Best Squad",
                0f,
                28f,
                OnAutoBuildBestSquadClicked);
            autoBuildBtn.GetComponent<Image>().color = theme.AccentSelected.ToColor32();
            Text autoBuildLabel = autoBuildBtn.GetComponentInChildren<Text>();
            if (autoBuildLabel != null)
            {
                autoBuildLabel.fontSize = 13;
                EnableBestFit(autoBuildLabel, 10, 13);
            }

            // Scrollable 8-trait Synergy list (click or hover any trait for complete 2pc & 4pc bonuses)
            RectTransform synScroll = CreateVerticalScrollView(sidebar, "SynergyScroll", 134f, out RectTransform synListContent);
            synScroll.gameObject.AddComponent<Image>().color = theme.CanvasBackground.ToColor32();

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

                string tier2Summary = def.Tiers.Count > 0 ? def.Tiers[0].Summary : string.Empty;
                string tier4Summary = def.Tiers.Count > 1 ? def.Tiers[1].Summary : string.Empty;
                bool active2 = count >= 2;
                bool active4 = count >= 4;

                RectTransform rowRect = CreateRect(synListContent, "Syn_" + def.Id);
                rowRect.gameObject.AddComponent<LayoutElement>().preferredHeight = 36f;
                Image rowBg = rowRect.gameObject.AddComponent<Image>();
                rowBg.color = string.Equals(inspectedSynergyId, def.Id, StringComparison.Ordinal)
                    ? theme.AccentSelected.ToColor32()
                    : triggered != null
                        ? new Color32(34, 58, 49, 255)
                        : theme.PanelSurface.ToColor32();
                rowBg.raycastTarget = true;

                Button rowBtn = rowRect.gameObject.AddComponent<Button>();
                rowBtn.targetGraphic = rowBg;
                rowBtn.transition = Selectable.Transition.None;
                string capturedId = def.Id;
                rowBtn.onClick.AddListener(() =>
                {
                    inspectedSynergyId = capturedId;
                    UpdateRosterSynergyDetail(eval);
                    RefreshAll();
                });

                EventTrigger trigger = rowRect.gameObject.AddComponent<EventTrigger>();
                EventTrigger.Entry enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
                enter.callback.AddListener(_ =>
                {
                    inspectedSynergyId = capturedId;
                    UpdateRosterSynergyDetail(eval);
                });
                trigger.triggers.Add(enter);

                VerticalLayoutGroup rLayout = rowRect.gameObject.AddComponent<VerticalLayoutGroup>();
                rLayout.padding = new RectOffset(8, 8, 2, 2);
                rLayout.spacing = 1f;
                rLayout.childControlWidth = true;
                rLayout.childControlHeight = true;
                rLayout.childForceExpandHeight = false;

                string dot = active4 ? "★" : active2 ? "●" : "○";
                string nextTarget = active2 ? "4" : "2";
                Text headLine = CreateText(
                    rowRect,
                    "Title",
                    string.Format(CultureInfo.InvariantCulture, "{0} {1} ({2}/{3})", dot, def.Name, count, nextTarget),
                    12,
                    active4 ? MythicRarityColor : active2 ? theme.Accent.ToColor32() : theme.TextPrimary.ToColor32(),
                    FontStyle.Bold,
                    TextAnchor.MiddleLeft);
                headLine.gameObject.AddComponent<LayoutElement>().preferredHeight = 16f;
                EnableBestFit(headLine, 9, 12);

                string subLine = active4
                    ? "(4) " + tier4Summary
                    : active2
                        ? "(2) " + tier2Summary + " | Next (4): " + tier4Summary
                        : "(2) " + tier2Summary;
                Text previewText = CreateText(
                    rowRect,
                    "Preview",
                    subLine,
                    10,
                    active2 ? theme.TextPrimary.ToColor32() : theme.TextMuted.ToColor32(),
                    FontStyle.Normal,
                    TextAnchor.MiddleLeft);
                previewText.gameObject.AddComponent<LayoutElement>().preferredHeight = 15f;
                EnableBestFit(previewText, 8, 10);
            }

            // Full 2-Piece & 4-Piece Synergy Detail Box
            RectTransform synDetailBox = CreateRect(sidebar, "SynergyDetailBox");
            synDetailBox.gameObject.AddComponent<LayoutElement>().preferredHeight = 82f;
            synDetailBox.gameObject.AddComponent<Image>().color = theme.PanelSurface.ToColor32();
            VerticalLayoutGroup detLayout = synDetailBox.gameObject.AddComponent<VerticalLayoutGroup>();
            detLayout.padding = new RectOffset(8, 8, 5, 5);
            detLayout.spacing = 3f;
            detLayout.childControlWidth = true;
            detLayout.childControlHeight = true;
            detLayout.childForceExpandHeight = false;

            rosterSynergyDetailTitle = CreateText(synDetailBox, "SynDetailTitle", "", 12, MythicRarityColor, FontStyle.Bold, TextAnchor.MiddleLeft);
            rosterSynergyDetailTitle.gameObject.AddComponent<LayoutElement>().preferredHeight = 17f;
            EnableBestFit(rosterSynergyDetailTitle, 9, 12);

            rosterSynergyDetailBody = CreateText(synDetailBox, "SynDetailBody", "", 11, theme.TextPrimary.ToColor32(), FontStyle.Normal, TextAnchor.UpperLeft);
            rosterSynergyDetailBody.gameObject.AddComponent<LayoutElement>().flexibleHeight = 1f;
            EnableBestFit(rosterSynergyDetailBody, 9, 11);
            UpdateRosterSynergyDetail(eval);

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
                heroDetail.gameObject.AddComponent<LayoutElement>().preferredHeight = 52f;
                EnableBestFit(heroDetail, 9, 12);

                Button promoteBtn = CreateStyledButton(
                    sidebar,
                    "PromoteHero",
                    !unlocked
                        ? "Unlock Hero First"
                        : stars >= TrunkDuelCampaignSession.MaxHeroStarLevel
                            ? "Max 3-Star Reached"
                            : "Promote Star (20 Shards)",
                    0f,
                    30f,
                    () =>
                    {
                        if (loading)
                        {
                            return;
                        }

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
                promoteBtn.interactable = !loading && unlocked && stars < TrunkDuelCampaignSession.MaxHeroStarLevel && session.Shards >= 20;
            }
        }

        private void UpdateRosterSynergyDetail(TrunkDuelSynergyEvaluation eval)
        {
            if (rosterSynergyDetailTitle == null || rosterSynergyDetailBody == null || eval == null)
            {
                return;
            }

            TrunkDuelSynergyDefinition def = TrunkDuelExtendedCatalog.Synergies[0];
            for (int i = 0; i < TrunkDuelExtendedCatalog.Synergies.Count; i++)
            {
                if (string.Equals(TrunkDuelExtendedCatalog.Synergies[i].Id, inspectedSynergyId, StringComparison.Ordinal))
                {
                    def = TrunkDuelExtendedCatalog.Synergies[i];
                    break;
                }
            }

            int count = def.Scope == TrunkDuelSynergyScope.Faction
                ? eval.FactionCounts[def.Faction.Value]
                : eval.ClassCounts[def.HeroClass.Value];

            string scopeText = def.Scope == TrunkDuelSynergyScope.Faction ? "Faction" : "Class";
            rosterSynergyDetailTitle.text = string.Format(CultureInfo.InvariantCulture, "{0} ({1}) · {2} in Active Deck", def.Name, scopeText, count);

            var lines = new List<string>(def.Tiers.Count);
            for (int t = 0; t < def.Tiers.Count; t++)
            {
                TrunkDuelSynergyTier tier = def.Tiers[t];
                string tag = count >= tier.RequiredCount ? "[ACTIVE]" : "[LOCKED]";
                lines.Add(string.Format(CultureInfo.InvariantCulture, "{0} {1}: {2}", tag, tier.Title, tier.Summary));
            }
            rosterSynergyDetailBody.text = string.Join("\n", lines);
        }

        private void CreateRosterFilterChip(
            RectTransform parent,
            string name,
            string caption,
            TrunkDuelFaction? factionFilter)
        {
            bool selected = selectedRosterFactionFilter == factionFilter;
            Button chip = CreateStyledButton(
                parent,
                name,
                caption,
                0f,
                28f,
                () =>
                {
                    if (loading)
                    {
                        return;
                    }

                    soundPlayer.PlayOneShot(SfxUiConfirm, 0.58f);
                    selectedRosterFactionFilter = factionFilter;
                    RefreshAll();
                });

            Image bg = chip.GetComponent<Image>();
            if (bg != null)
            {
                if (selected)
                {
                    bg.color = factionFilter.HasValue
                        ? Color.Lerp(GetFactionColor(factionFilter.Value), theme.AccentSelected.ToColor32(), 0.45f)
                        : theme.AccentSelected.ToColor32();
                }
                else
                {
                    bg.color = theme.PanelSurface.ToColor32();
                }
            }

            if (factionFilter.HasValue)
            {
                RectTransform pip = CreateRect(chip.GetComponent<RectTransform>(), "FactionAccent");
                pip.anchorMin = new Vector2(0f, 0f);
                pip.anchorMax = new Vector2(0f, 1f);
                pip.pivot = new Vector2(0f, 0.5f);
                pip.sizeDelta = new Vector2(4f, 0f);
                pip.anchoredPosition = Vector2.zero;
                Image pipImage = pip.gameObject.AddComponent<Image>();
                pipImage.color = GetFactionColor(factionFilter.Value);
                pipImage.raycastTarget = false;
            }

            Text label = chip.GetComponentInChildren<Text>();
            if (label != null)
            {
                label.fontSize = 12;
                label.color = selected
                    ? theme.TextPrimary.ToColor32()
                    : factionFilter.HasValue
                        ? GetFactionColor(factionFilter.Value)
                        : theme.TextPrimary.ToColor32();
                EnableBestFit(label, 9, 12);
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

            // Portrait container (left side 48x80)
            RectTransform portraitBox = CreateRect(card, "Portrait");
            portraitBox.anchorMin = new Vector2(0f, 0.5f);
            portraitBox.anchorMax = new Vector2(0f, 0.5f);
            portraitBox.pivot = new Vector2(0f, 0.5f);
            portraitBox.anchoredPosition = new Vector2(6f, 0f);
            portraitBox.sizeDelta = new Vector2(48f, 80f);
            PopulatePortraitBadge(portraitBox, hero, unlocked);

            // Right text block
            RectTransform textArea = CreateRect(card, "Info");
            textArea.anchorMin = new Vector2(0f, 0f);
            textArea.anchorMax = new Vector2(1f, 1f);
            textArea.offsetMin = new Vector2(60f, 4f);
            textArea.offsetMax = new Vector2(-5f, -4f);

            VerticalLayoutGroup infoLayout = textArea.gameObject.AddComponent<VerticalLayoutGroup>();
            infoLayout.spacing = 2f;
            infoLayout.childControlWidth = true;
            infoLayout.childControlHeight = true;
            infoLayout.childForceExpandHeight = false;

            Text nameText = CreateText(textArea, "Name", hero.Name, 13, theme.TextPrimary.ToColor32(), FontStyle.Bold, TextAnchor.MiddleLeft);
            nameText.gameObject.AddComponent<LayoutElement>().preferredHeight = 17f;
            EnableBestFit(nameText, 9, 13);

            Text traitText = CreateText(
                textArea,
                "Traits",
                string.Format(CultureInfo.InvariantCulture, "{0} · {1}", hero.Faction, hero.HeroClass),
                11,
                GetFactionColor(hero.Faction),
                FontStyle.Normal,
                TextAnchor.MiddleLeft);
            traitText.gameObject.AddComponent<LayoutElement>().preferredHeight = 14f;
            EnableBestFit(traitText, 8, 11);

            Text statsText = CreateText(
                textArea,
                "Stats",
                string.Format(CultureInfo.InvariantCulture, "{0} HP {1:0} · ATK {2:0}", FormatStars(stars), snap.EffectiveHealth, snap.EffectiveDamage),
                11,
                theme.TextMuted.ToColor32(),
                FontStyle.Normal,
                TextAnchor.MiddleLeft);
            statsText.gameObject.AddComponent<LayoutElement>().preferredHeight = 14f;
            EnableBestFit(statsText, 8, 11);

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
            stateText.gameObject.AddComponent<LayoutElement>().preferredHeight = 28f;
            EnableBestFit(stateText, 8, 11);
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

        private void OnAutoBuildBestSquadClicked()
        {
            if (loading)
            {
                return;
            }

            if (session.TryApplyBestSynergyDeck(null, out string summary))
            {
                soundPlayer.PlayOneShot(SfxSynergyUnlock, 0.78f);
                statusFooterText.text = summary;
                if (session.Notifications.Active != null)
                {
                    OnNotificationChanged(session.Notifications.Active);
                }

                RequestPersist();
                RefreshAll();
            }
            else
            {
                soundPlayer.PlayOneShot(SfxUiCancel, 0.55f);
                statusFooterText.text = summary;
            }
        }

        private void OnHeroCardClicked(TrunkDuelHeroSpec hero)
        {
            if (loading)
            {
                return;
            }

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
            layout.spacing = 10f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            // Action Bar
            RectTransform topBar = CreateRect(wrapper, "RelicActions");
            topBar.gameObject.AddComponent<LayoutElement>().preferredHeight = 40f;
            HorizontalLayoutGroup barLayout = topBar.gameObject.AddComponent<HorizontalLayoutGroup>();
            barLayout.spacing = 10f;
            barLayout.childControlWidth = true;
            barLayout.childControlHeight = true;
            barLayout.childForceExpandWidth = false;

            bool hasPending = session.HasPendingRelicDraft;
            bool comparing = relicComparisonBattle != null;
            string rollCaption = hasPending
                ? string.Format(CultureInfo.InvariantCulture, "Draft Pending (R{0}) · Pick 1 Below", session.DraftRound)
                : "Roll 3-Choice Relic Draft";
            Button rollBtn = CreateStyledButton(topBar, "RollDraft", rollCaption, 260f, 36f, () =>
            {
                if (loading)
                {
                    return;
                }

                if (session.HasPendingRelicDraft)
                {
                    soundPlayer.PlayOneShot(SfxUiConfirm, 0.55f);
                    statusFooterText.text = string.Format(
                        CultureInfo.InvariantCulture,
                        "Deterministic draft for Seed {0} / Round {1} is already ready — pick 1 of the 3 relics below to advance.",
                        session.DraftSeed,
                        session.DraftRound);
                    return;
                }

                soundPlayer.PlayOneShot(SfxShopReroll, 0.70f);
                session.RollRelicDraftChoices(3);
                statusFooterText.text = string.Format(CultureInfo.InvariantCulture, "Rolled deterministic 3-Choice Relic Draft (Seed {0}, Round {1}).", session.DraftSeed, session.DraftRound);
                RefreshAll();
            });
            if (hasPending)
            {
                rollBtn.GetComponent<Image>().color = PendingDraftHighlight;
            }

            Button clearButton = CreateStyledButton(topBar, "ClearRunRelics", "Reset Equipped Relics", 184f, 36f, () =>
            {
                if (loading)
                {
                    return;
                }

                soundPlayer.PlayOneShot(SfxUiCancel, 0.60f);
                session.ClearEquippedRelics();
                statusFooterText.text = "Cleared equipped run relics.";
                RequestPersist();
                RefreshAll();
            }, isDanger: true);
            clearButton.interactable = !comparing;

            Text discovery = CreateText(
                topBar,
                "Discovery",
                comparing
                    ? $"{relicComparisonBattle.Stage.StageCode} · Same formation and enemy. Adding one relic."
                    : string.Format(CultureInfo.InvariantCulture, "Discovered: {0} / 24 Relics  ·  Equipped This Run: {1}",
                        session.OwnedRelicIds.Count, session.EquippedRelicIds.Count),
                14,
                theme.Accent.ToColor32(),
                FontStyle.Bold,
                TextAnchor.MiddleRight);
            discovery.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            EnableBestFit(discovery, 11, 14);

            // 3-Choice Draft Row
            RectTransform draftRow = CreateRect(wrapper, "DraftChoices");
            draftRow.gameObject.AddComponent<LayoutElement>().preferredHeight = 228f;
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

            // Scrollable Equipped Relics Panel (all equipped relics visible, no 6-item cap)
            RectTransform equippedPanel = CreateRect(wrapper, "EquippedRelics");
            equippedPanel.gameObject.AddComponent<LayoutElement>().flexibleHeight = 1f;
            equippedPanel.gameObject.AddComponent<Image>().color = theme.PanelElevated.ToColor32();
            VerticalLayoutGroup eqLayout = equippedPanel.gameObject.AddComponent<VerticalLayoutGroup>();
            eqLayout.padding = new RectOffset(12, 12, 8, 8);
            eqLayout.spacing = 5f;
            eqLayout.childControlWidth = true;
            eqLayout.childControlHeight = true;
            eqLayout.childForceExpandHeight = false;

            Text eqHeading = CreateText(
                equippedPanel,
                "EqTitle",
                string.Format(CultureInfo.InvariantCulture, "Active Run Relics ({0} Equipped · Scrollable)", session.EquippedRelicIds.Count),
                14,
                theme.TextPrimary.ToColor32(),
                FontStyle.Bold,
                TextAnchor.MiddleLeft);
            eqHeading.gameObject.AddComponent<LayoutElement>().preferredHeight = 20f;

            if (session.EquippedRelicIds.Count == 0)
            {
                Text none = CreateText(equippedPanel, "EqNone", "No relics equipped yet.", 13, theme.TextMuted.ToColor32(), FontStyle.Normal, TextAnchor.MiddleLeft);
                none.gameObject.AddComponent<LayoutElement>().preferredHeight = 20f;
            }
            else
            {
                RectTransform scroll = CreateVerticalScrollView(equippedPanel, "EquippedRelicsScroll", 0f, out RectTransform scrollContent, flexibleHeight: true);
                scroll.gameObject.AddComponent<Image>().color = theme.CanvasBackground.ToColor32();

                for (int i = 0; i < session.EquippedRelicIds.Count; i++)
                {
                    TrunkDuelRelicSpec relic = TrunkDuelExtendedCatalog.GetRelic(session.EquippedRelicIds[i]);
                    RectTransform row = CreateRect(scrollContent, "EqRelic_" + relic.Key);
                    row.gameObject.AddComponent<LayoutElement>().preferredHeight = 26f;
                    HorizontalLayoutGroup rowLayout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
                    rowLayout.padding = new RectOffset(6, 6, 2, 2);
                    rowLayout.spacing = 8f;
                    rowLayout.childControlWidth = true;
                    rowLayout.childControlHeight = true;
                    rowLayout.childForceExpandWidth = false;

                    RectTransform iconRect = CreateRect(row, "Icon");
                    LayoutElement iconElem = iconRect.gameObject.AddComponent<LayoutElement>();
                    iconElem.preferredWidth = 22f;
                    iconElem.preferredHeight = 22f;
                    Image iconImg = iconRect.gameObject.AddComponent<Image>();
                    iconImg.raycastTarget = false;
                    Sprite charm = LoadHeroPortrait(TrunkDuelExtendedCatalog.GetRelicIconResourceKey(relic));
                    if (charm != null)
                    {
                        iconImg.sprite = charm;
                        iconImg.preserveAspect = true;
                        iconImg.color = Color.white;
                    }
                    else
                    {
                        iconImg.color = GetRarityColor(relic.Rarity);
                    }

                    Text line = CreateText(
                        row,
                        "Text",
                        string.Format(CultureInfo.InvariantCulture, "[{0}] {1} — {2}", relic.Rarity, relic.Name, relic.Description),
                        12,
                        GetRarityColor(relic.Rarity),
                        FontStyle.Normal,
                        TextAnchor.MiddleLeft);
                    line.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
                    EnableBestFit(line, 10, 12);
                }
            }
        }

        private void BuildRelicDraftCard(RectTransform parent, TrunkDuelRelicSpec relic)
        {
            Color32 rarityColor = GetRarityColor(relic.Rarity);

            // Outer rarity-colored border frame
            RectTransform card = CreateRect(parent, "Draft_" + relic.Key);
            card.gameObject.AddComponent<Image>().color = rarityColor;

            // Inner card body inset by 3px to reveal crisp rarity frame
            RectTransform body = CreateRect(card, "CardBody");
            body.anchorMin = Vector2.zero;
            body.anchorMax = Vector2.one;
            body.offsetMin = new Vector2(3f, 3f);
            body.offsetMax = new Vector2(-3f, -3f);
            body.gameObject.AddComponent<Image>().color = theme.PanelSurface.ToColor32();

            VerticalLayoutGroup layout = body.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(10, 10, 8, 10);
            layout.spacing = 6f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            // Top rarity ribbon
            RectTransform ribbon = CreateRect(body, "RarityRibbon");
            ribbon.gameObject.AddComponent<LayoutElement>().preferredHeight = 22f;
            ribbon.gameObject.AddComponent<Image>().color = new Color32(
                (byte)(rarityColor.r / 3),
                (byte)(rarityColor.g / 3),
                (byte)(rarityColor.b / 3),
                255);
            Text rarityText = CreateText(ribbon, "Rarity", relic.Rarity.ToString().ToUpperInvariant() + " RELIC", 12, rarityColor, FontStyle.Bold, TextAnchor.MiddleCenter);
            StretchFull(rarityText.rectTransform);

            // Icon + Title + Power Delta row
            RectTransform headerRow = CreateRect(body, "RelicHeader");
            headerRow.gameObject.AddComponent<LayoutElement>().preferredHeight = 52f;
            HorizontalLayoutGroup hLayout = headerRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            hLayout.spacing = 10f;
            hLayout.childControlWidth = true;
            hLayout.childControlHeight = true;
            hLayout.childForceExpandWidth = false;

            RectTransform iconFrame = CreateRect(headerRow, "IconFrame");
            LayoutElement frameElem = iconFrame.gameObject.AddComponent<LayoutElement>();
            frameElem.preferredWidth = 50f;
            frameElem.preferredHeight = 50f;
            iconFrame.gameObject.AddComponent<Image>().color = rarityColor;

            RectTransform iconInner = CreateRect(iconFrame, "RelicIcon");
            iconInner.anchorMin = Vector2.zero;
            iconInner.anchorMax = Vector2.one;
            iconInner.offsetMin = new Vector2(2f, 2f);
            iconInner.offsetMax = new Vector2(-2f, -2f);
            Image iconImg = iconInner.gameObject.AddComponent<Image>();
            iconImg.raycastTarget = false;
            Sprite charmSprite = LoadHeroPortrait(TrunkDuelExtendedCatalog.GetRelicIconResourceKey(relic));
            if (charmSprite != null)
            {
                iconImg.sprite = charmSprite;
                iconImg.preserveAspect = true;
                iconImg.color = Color.white;
            }
            else
            {
                iconImg.color = theme.PanelElevated.ToColor32();
            }

            RectTransform titleCol = CreateRect(headerRow, "TitleCol");
            titleCol.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            VerticalLayoutGroup titleColLayout = titleCol.gameObject.AddComponent<VerticalLayoutGroup>();
            titleColLayout.spacing = 2f;
            titleColLayout.childControlWidth = true;
            titleColLayout.childControlHeight = true;
            titleColLayout.childForceExpandHeight = false;

            Text nameText = CreateText(titleCol, "RelicName", relic.Name, 16, theme.TextPrimary.ToColor32(), FontStyle.Bold, TextAnchor.MiddleLeft);
            nameText.gameObject.AddComponent<LayoutElement>().preferredHeight = 24f;
            EnableBestFit(nameText, 12, 16);

            TrunkDuelFormationProjection projection = default;
            bool projected = relicComparisonBattle != null && relicComparisonBattle.TryPreviewDraftRelic(relic.Id, out projection);
            string deltaLabel;
            Color32 deltaColor;
            if (projected)
            {
                deltaLabel = projection.Victory
                    ? $"Projected victory · {projection.AllyHealthPercent}% squad HP"
                    : $"Projected defeat · {projection.EnemiesAlive} enemies left · {projection.EnemyHealth:n0} HP";
                deltaColor = projection.Victory ? VictoryColor : DefeatColor;
            }
            else
            {
                int powerDelta = session.PreviewRelicPowerDelta(relic.Id);
                deltaLabel = powerDelta.ToString("+0;-0;0", CultureInfo.InvariantCulture) + " Deck Power";
                deltaColor = VictoryColor;
            }
            Text deltaText = CreateText(titleCol, "PowerDelta", deltaLabel, 13, deltaColor, FontStyle.Bold, TextAnchor.MiddleLeft);
            deltaText.gameObject.AddComponent<LayoutElement>().preferredHeight = 20f;
            EnableBestFit(deltaText, 10, 13);

            // Stat preview tag strip
            string statTags = TrunkDuelCampaignSession.FormatRelicStatPreview(relic);
            if (!string.IsNullOrEmpty(statTags))
            {
                Text statTagText = CreateText(body, "RelicStatTags", statTags, 12, rarityColor, FontStyle.Bold, TextAnchor.MiddleLeft);
                statTagText.gameObject.AddComponent<LayoutElement>().preferredHeight = 18f;
                EnableBestFit(statTagText, 9, 12);
            }

            Text descText = CreateText(body, "RelicDesc", relic.Description, 13, theme.TextMuted.ToColor32(), FontStyle.Normal, TextAnchor.UpperLeft);
            descText.gameObject.AddComponent<LayoutElement>().flexibleHeight = 1f;
            EnableBestFit(descText, 10, 13);

            CreateStyledButton(body, "Pick_" + relic.Key, projected ? "Draft & Retry" : "Draft Relic", 0f, 34f, () =>
            {
                if (loading)
                {
                    return;
                }

                if (relicComparisonBattle != null)
                {
                    if (relicComparisonBattle.TryDraftRelicAndRetry(relic.Id, out TrunkDuelCampaignBattle retry))
                    {
                        Action<TrunkDuelCampaignBattle> resume = retryWithDraftedRelic;
                        soundPlayer.PlayOneShot(SfxShopBuy, 0.75f);
                        RequestPersist();
                        SetOpen(false);
                        resume?.Invoke(retry);
                    }
                    return;
                }

                if (session.TryPickDraftRelic(relic.Id, out TrunkDuelRelicSpec picked))
                {
                    soundPlayer.PlayOneShot(SfxShopBuy, 0.75f);
                    statusFooterText.text = string.Format(CultureInfo.InvariantCulture, "Equipped [{0}] {1}. New Deck Power: {2}.", picked.Rarity, picked.Name, session.ComputeActiveDeckPower());
                    RequestPersist();
                    RefreshAll();
                }
            });
        }

        private RectTransform CreateVerticalScrollView(
            RectTransform parent,
            string name,
            float preferredHeight,
            out RectTransform content,
            bool flexibleHeight = false)
        {
            RectTransform scrollRectTransform = CreateRect(parent, name);
            LayoutElement elem = scrollRectTransform.gameObject.AddComponent<LayoutElement>();
            if (flexibleHeight)
            {
                elem.flexibleHeight = 1f;
            }
            else
            {
                elem.preferredHeight = preferredHeight;
            }

            RectTransform viewport = CreateRect(scrollRectTransform, "Viewport");
            StretchFull(viewport);
            viewport.gameObject.AddComponent<RectMask2D>();

            content = CreateRect(viewport, "Content");
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;

            VerticalLayoutGroup vLayout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            vLayout.padding = new RectOffset(4, 4, 4, 4);
            vLayout.spacing = 4f;
            vLayout.childControlWidth = true;
            vLayout.childControlHeight = true;
            vLayout.childForceExpandWidth = true;
            vLayout.childForceExpandHeight = false;

            ContentSizeFitter fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            ScrollRect scroll = scrollRectTransform.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 24f;
            return scrollRectTransform;
        }

        private static void EnableBestFit(Text text, int minSize, int maxSize)
        {
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = minSize;
            text.resizeTextMaxSize = maxSize;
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
                GameObject child = container.GetChild(i).gameObject;
                child.SetActive(false);
                UnityEngine.Object.Destroy(child);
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
