using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using AwithGameFrame.Unity.Audio;
using Test.Application.TrunkDuel;
using Test.Domain.TrunkDuel;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Test.Client.TrunkDuel
{
    internal sealed class DuelBoardUi
    {
        private static readonly Color Background = new Color32(17, 28, 25, 255);
        private static readonly Color Panel = new Color32(26, 45, 39, 255);
        private static readonly Color PanelDark = new Color32(16, 29, 25, 240);
        private static readonly Color Pale = new Color32(233, 244, 226, 255);
        private static readonly Color Quiet = new Color32(164, 189, 175, 255);
        private static readonly Color Green = new Color32(167, 226, 155, 255);
        private static readonly Color Clay = new Color32(234, 169, 129, 255);
        private static readonly Color Gold = new Color32(242, 210, 120, 255);
        private static readonly Color BossAmber = new Color32(255, 190, 64, 255);
        private static readonly Color BossPillFill = new Color32(82, 52, 16, 232);
        private static readonly Color Cyan = new Color32(114, 214, 232, 255);
        private static readonly Color CritColor = new Color32(255, 226, 108, 255);
        private static readonly Color KoColor = new Color32(245, 118, 96, 255);
        private static readonly Color GhostBarColor = new Color32(248, 238, 198, 220);
        private static readonly Color PlayerCell = new Color32(44, 71, 59, 255);
        private static readonly Color RivalCell = new Color32(77, 59, 48, 255);
        private static readonly Color MergeGlowColor = new Color32(246, 216, 112, 255);
        private static readonly Color SellNormalColor = new Color32(124, 62, 46, 255);
        private static readonly Color SellHighlightColor = new Color32(154, 78, 56, 255);
        private static readonly Color SellPressedColor = new Color32(178, 90, 64, 255);
        private static readonly Color SellConfirmNormalColor = new Color32(182, 64, 48, 255);
        private static readonly Color SellConfirmHighlightColor = new Color32(212, 78, 58, 255);
        private static readonly Color SellDisabledColor = new Color32(48, 42, 40, 255);
        private static readonly Color NextStageNormalColor = new Color32(46, 118, 82, 255);
        private static readonly Color NextStageHighlightColor = new Color32(62, 148, 102, 255);
        private static readonly Color NextStagePressedColor = new Color32(74, 168, 116, 255);
        private static readonly Color DraftRelicNormalColor = new Color32(168, 126, 36, 255);
        private static readonly Color DraftRelicHighlightColor = new Color32(204, 158, 52, 255);
        private static readonly Color DraftRelicPressedColor = new Color32(226, 178, 68, 255);
        private static readonly Color DraftRelicTextColor = new Color32(255, 248, 224, 255);
        private static readonly Color32 TraitBadgeBgColor = new Color32(10, 16, 15, 224);
        private static readonly Color32 DefaultTokenStripeColor = new Color32(255, 255, 255, 96);
        private static readonly Color[] HeroColors =
        {
            new Color32(89, 163, 119, 255), new Color32(194, 139, 80, 255), new Color32(122, 155, 207, 255)
        };
        private static readonly Color32 PortraitBackdropColor = new Color32(14, 22, 20, 255);
        private static readonly Color32 CaptionStripColor = new Color32(10, 16, 15, 215);
        private static readonly Color32 StarBadgeColor = new Color32(10, 16, 15, 195);
        private static readonly Dictionary<int, string> LegacyHeroPortraitKeys = new Dictionary<int, string>
        {
            { 1, "Art/Generated/Heroes/dawnwatch_paladin" },
            { 2, "Art/Generated/Heroes/dawnwatch_archer" },
            { 3, "Art/Generated/Heroes/stormspire_mage" },
            { 4, "Art/Generated/Heroes/ironroot_warden" },
            { 5, "Art/Generated/Heroes/stormspire_voltknight" },
            { 6, "Art/Generated/Heroes/voidlantern_stalker" }
        };

        private const string SfxHit = "Audio/Generated/deflect_clang";
        private const string SfxSkill = "Audio/Generated/synergy_unlock";
        private const string SfxKo = "Audio/Generated/ui_cancel";

        private readonly Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        private readonly Dictionary<int, DuelHero> heroes = new Dictionary<int, DuelHero>();
        private readonly Dictionary<int, Color> heroColors = new Dictionary<int, Color>();
        private readonly Dictionary<string, Sprite> portraitCache;
        private readonly UnityUiSoundPlayer soundPlayer;
        private readonly RectTransform root, field, fxLayer;
        private readonly RectTransform supplemental;
        private readonly DuelRules rules;
        private int supplementalButtons;
        private readonly Text title, phase, timer, result, competitiveResult, competitiveProgress, playerLife, rivalLife, supplies, hint, summonLabel;
        private readonly Text selectedHero, sellLabel, speedLabel, activeBlessing, nextStageLabel, draftRelicLabel;
        private readonly Text formationAdviceLabel, formationSourceLabel, formationTargetLabel;
        private readonly Button formationAdviceButton;
        private readonly Button compareRelicsButton;
        private readonly Button compareSquadButton;
        private readonly Text compareSquadLabel, squadComparisonContext;
        private readonly RectTransform squadComparisonPanel;
        private readonly Button[] squadOptionButtons = new Button[2];
        private readonly Text[] squadOptionLabels = new Text[2];
        private readonly RectTransform draftRelicRect;
        private readonly Image campaignContextPill;
        private readonly Text campaignContext;
        private readonly Text[] blessingLabels = new Text[2];
        private readonly Button[] blessingButtons = new Button[2];
        private readonly Image backdrop, header, controls, midline;
        private readonly Button readyButton;
        private readonly Text restartCaption;
        private readonly Text leaveCaption;
        private readonly Cell[] player, rival;
        private readonly bool[] mergeCompatible;
        private readonly int[] playerCellHeroIds;
        private readonly bool[] synergyHighlightedCells;
        private readonly float[] cellBounceTimers;
        private readonly Fighter[] fighters;
        private readonly Dictionary<int, Fighter> fighterByUnitId = new Dictionary<int, Fighter>();
        private readonly Dictionary<int, Vector2> lastKnownUnitCenters = new Dictionary<int, Vector2>();
        private readonly Dictionary<int, int> unitHeroIds = new Dictionary<int, int>();
        private readonly List<ProjectileFx> projectilePool = new List<ProjectileFx>();
        private readonly List<FloatingTextFx> floatingTextPool = new List<FloatingTextFx>();
        private readonly List<BurstRingFx> burstRingPool = new List<BurstRingFx>();
        private readonly int columns, rows;
        private readonly float stride, slotSize;

        // Drag ghost
        private readonly RectTransform dragGhostRect;
        private readonly Image dragGhostFrame;
        private readonly Image dragGhostPortrait;
        private readonly Text dragGhostName;
        private readonly Text dragGhostStars;
        private bool dragGhostActive;

        // Live 4x4 Synergy HUD (left flank, Campaign mode)
        private readonly RectTransform synergyRailRoot;
        private readonly SynergyRowUi[] synergyRows;
        private readonly RectTransform synergyTooltipRoot;
        private readonly Text synergyTooltipTitle;
        private readonly Text synergyTooltipBody;
        private readonly Dictionary<string, int> lastActiveSynergyTiers = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, TrunkDuelSynergyDefinition> synergyById = new Dictionary<string, TrunkDuelSynergyDefinition>(StringComparer.Ordinal);
        private readonly StringBuilder synergyTooltipBuilder = new StringBuilder(192);
        private TrunkDuelSynergyEvaluation latestSynergyEval;
        private string pinnedSynergyId;
        private string hoveredSynergyId;
        private Color synergyHighlightColor = Gold;
        private bool hasActiveSynergyHighlight;

        // Post-battle Combat Report (right flank, Campaign mode)
        private readonly RectTransform combatReportRoot;
        private readonly Text combatReportHeader;
        private readonly Text combatReportChecklist;
        private readonly Text combatReportDiagnosis;
        private readonly ReportBarUi[] reportBars;

        private float animTime;
        private int lastProcessedFightTick = -1;
        private float lastHitSfxTime = -10f;
        private float lastCritSfxTime = -10f;
        private float lastSkillSfxTime = -10f;
        private float lastKoSfxTime = -10f;

        internal DuelBoardUi(Transform owner, DuelRules rules, Action summon, Action ready, Action restart,
            Action leave, Action<int, PointerEventData> begin, Action<PointerEventData> drag,
            Action<int, PointerEventData> enter, Action<PointerEventData> end, Action<int> select, Action sell,
            Action<int> chooseBlessing, Action<int> scoutEnemy, Action cycleSpeed = null,
            UnityUiSoundPlayer soundPlayer = null, Dictionary<string, Sprite> sharedSpriteCache = null,
            Action autoArrange = null, Action nextStage = null, Action<int> hoverEnemy = null,
            Action draftRelic = null, Action formationAdvice = null, Action compareRelics = null,
            Action compareSquad = null, Action<int> useSquadOption = null)
        {
            this.rules = rules;
            this.soundPlayer = soundPlayer;
            portraitCache = sharedSpriteCache ?? new Dictionary<string, Sprite>(StringComparer.Ordinal);
            columns = rules.Columns;
            rows = rules.Rows;
            for (int i = 0; i < TrunkDuelExtendedCatalog.Synergies.Count; i++)
            {
                TrunkDuelSynergyDefinition synergy = TrunkDuelExtendedCatalog.Synergies[i];
                synergyById[synergy.Id] = synergy;
            }
            for (int i = 0; i < rules.HeroDefinitions.Count; i++)
            {
                var hero = rules.HeroDefinitions[i];
                heroes.Add(hero.Id, hero);
                heroColors.Add(hero.Id, HeroColors[i % HeroColors.Length]);
            }

            root = new GameObject("Trunk Duel Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler),
                typeof(GraphicRaycaster)).GetComponent<RectTransform>();
            root.SetParent(owner, false);
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 89;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

            backdrop = Paint(Stretch(root, "Backdrop"), Background);

            // Header sits below the top utility strip (y: 314..356) so Campaign toggle & top-center Toast never overlap it.
            header = Paint(Place(root, "Match header", -580, 228, 1160, 82), Panel);
            controls = Paint(Place(root, "Match controls", -580, -346, 1160, 116), Panel);
            Paint(Place(root, "Player border", -580, 228, 4, 82), Green);
            Paint(Place(root, "Opponent border", 576, 228, 4, 82), Clay);

            title = Label(root, "M001 Duel", "M001 Duel", 30, Pale, new Rect(-564, 268, 280, 38), FontStyle.Bold);
            EnableBestFit(title, 16, 30);
            phase = Label(root, "Round phase", "", 20, Quiet, new Rect(-564, 234, 340, 30));
            EnableBestFit(phase, 13, 20);
            timer = Label(root, "Round timer", "", 36, Gold, new Rect(452, 244, 112, 50), FontStyle.Bold, TextAnchor.MiddleRight);

            playerLife = Label(root, "Your life", "", 23, Green, new Rect(-564, 184, 340, 38), FontStyle.Bold);
            rivalLife = Label(root, "Rival life", "", 23, Clay, new Rect(224, 184, 340, 38), FontStyle.Bold, TextAnchor.MiddleRight);
            result = Label(root, "Duel result", "", 34, Gold, new Rect(-216, 184, 432, 40), FontStyle.Bold, TextAnchor.MiddleCenter);
            competitiveResult = Label(root, "M001 Competitive Result", "", 18, Pale, new Rect(-290, 162, 580, 24),
                FontStyle.Bold, TextAnchor.MiddleCenter);
            EnableBestFit(competitiveResult, 12, 18);
            competitiveProgress = Label(root, "M001 Competitive Result Progress", "", 15, Quiet, new Rect(-290, 142, 580, 20),
                FontStyle.Normal, TextAnchor.MiddleCenter);
            EnableBestFit(competitiveProgress, 11, 15);

            float fieldWidth = Mathf.Min(832f, (2 * columns) * 104f);
            stride = Mathf.Min(fieldWidth / (2 * columns), 312f / rows);
            slotSize = stride - 6;
            float fieldLeft = -columns * stride;
            float fieldBottom = -18f - rows * stride / 2f;
            float fieldTotalWidth = 2 * columns * stride;
            float fieldTotalHeight = rows * stride;

            field = Place(root, "Battlefield", fieldLeft, fieldBottom, fieldTotalWidth, fieldTotalHeight);
            midline = Paint(Place(root, "Midline", -1, fieldBottom, 2, fieldTotalHeight), Gold);

            int cellCount = columns * rows;
            player = new Cell[cellCount];
            rival = new Cell[cellCount];
            mergeCompatible = new bool[cellCount];
            playerCellHeroIds = new int[cellCount];
            synergyHighlightedCells = new bool[cellCount];
            cellBounceTimers = new float[cellCount];
            for (int i = 0; i < cellCount; i++)
            {
                int x = i % columns;
                int y = i / columns;
                player[i] = CreateCell("Your cell " + i, x, y, PlayerCell, Green);
                rival[i] = CreateCell("Rival cell " + i, 2 * columns - 1 - x, y, RivalCell, Clay);
                player[i].BindPlayer(i, begin, drag, enter, end, select);
                rival[i].BindEnemy(i, scoutEnemy, hoverEnemy);
                rival[i].Selection.interactable = false;
            }

            fighters = new Fighter[cellCount * 2];
            for (int i = 0; i < fighters.Length; i++) fighters[i] = CreateFighter();

            // Dedicated non-raycasting VFX layer over the battlefield (projectiles, burst rings, floating damage/level callouts).
            fxLayer = Place(root, "Battlefield FX", fieldLeft, fieldBottom, fieldTotalWidth, fieldTotalHeight);

            // Bottom control bar — strictly partitioned into left info column, action button row, and bottom hint strip (zero overlap).
            supplies = Label(root, "Food counter", "", 22, Gold, new Rect(-564, -268, 294, 30), FontStyle.Bold);
            selectedHero = Label(root, "Selected Hero", "", 13, Pale, new Rect(-564, -304, 294, 34));
            EnableBestFit(selectedHero, 10, 14);
            hint = Label(root, "Action feedback", "", 16, Quiet, new Rect(-564, -338, 1128, 26));
            EnableBestFit(hint, 11, 16);

            // Context / Blessing lane sits cleanly between battlefield bottom (-174) and controls top (-230).
            AutoArrangeButton = MakeButton("Auto Arrange", "Auto Arrange", -564, -224, 148,
                () => autoArrange?.Invoke(), Cyan, out Text autoArrangeLabel, height: 32f);
            autoArrangeLabel.name = "Auto Arrange Caption";
            autoArrangeLabel.fontSize = 14;
            EnableBestFit(autoArrangeLabel, 11, 14);
            AutoArrangeButton.gameObject.SetActive(false);

            NextStageButton = MakeButton("M001 Next Stage", "Next Stage", 368, -224, 196,
                () => nextStage?.Invoke(), Gold, out nextStageLabel, height: 32f);
            nextStageLabel.name = "M001 Next Stage Caption";
            nextStageLabel.fontSize = 14;
            EnableBestFit(nextStageLabel, 10, 14);
            ColorBlock nextStageColors = NextStageButton.colors;
            nextStageColors.normalColor = NextStageNormalColor;
            nextStageColors.highlightedColor = NextStageHighlightColor;
            nextStageColors.selectedColor = NextStageHighlightColor;
            nextStageColors.pressedColor = NextStagePressedColor;
            NextStageButton.colors = nextStageColors;
            NextStageButton.gameObject.SetActive(false);

            DraftRelicButton = MakeButton("M001 Draft Relic", "Draft Relic (3)", 192, -224, 166,
                () => draftRelic?.Invoke(), DraftRelicTextColor, out draftRelicLabel, height: 32f);
            draftRelicLabel.name = "M001 Draft Relic Caption";
            draftRelicLabel.fontSize = 14;
            EnableBestFit(draftRelicLabel, 10, 14);
            ColorBlock draftRelicColors = DraftRelicButton.colors;
            draftRelicColors.normalColor = DraftRelicNormalColor;
            draftRelicColors.highlightedColor = DraftRelicHighlightColor;
            draftRelicColors.selectedColor = DraftRelicHighlightColor;
            draftRelicColors.pressedColor = DraftRelicPressedColor;
            DraftRelicButton.colors = draftRelicColors;
            draftRelicRect = DraftRelicButton.GetComponent<RectTransform>();
            DraftRelicButton.gameObject.SetActive(false);

            formationAdviceButton = MakeButton("M001 Formation Advice", "Suggest Move", 368, -224, 196,
                () => formationAdvice?.Invoke(), Cyan, out formationAdviceLabel, height: 32f);
            formationAdviceLabel.fontSize = 14;
            EnableBestFit(formationAdviceLabel, 10, 14);
            formationAdviceButton.gameObject.SetActive(false);
            compareRelicsButton = MakeButton("M001 Compare Relics", "Compare Relics", 368, -224, 196,
                () => compareRelics?.Invoke(), Gold, out Text compareRelicsLabel, height: 32f);
            compareRelicsLabel.fontSize = 14;
            EnableBestFit(compareRelicsLabel, 10, 14);
            compareRelicsButton.gameObject.SetActive(false);
            compareSquadButton = MakeButton("M001 Compare Squad", "Compare Squad", 368, -224, 196,
                () => compareSquad?.Invoke(), Cyan, out compareSquadLabel, height: 32f);
            compareSquadLabel.fontSize = 14;
            EnableBestFit(compareSquadLabel, 10, 14);
            compareSquadButton.gameObject.SetActive(false);
            formationSourceLabel = CreateFormationMarker("M001 Move From", "MOVE FROM", Cyan);
            formationTargetLabel = CreateFormationMarker("M001 Move To", "MOVE TO", Gold);

            campaignContextPill = Paint(Place(root, "M001 Boss Rule Pill", -564, -222, 1128, 28), BossPillFill);
            campaignContextPill.gameObject.SetActive(false);

            campaignContext = Label(root, "M001 Campaign Context", "", 15, Gold,
                new Rect(-564, -222, 1128, 28), alignment: TextAnchor.MiddleCenter);
            EnableBestFit(campaignContext, 11, 15);

            SellButton = MakeButton("Sell Hero", "Sell hero", -256, -294, 154, sell, Gold, out sellLabel);
            sellLabel.name = "Sell Hero Caption";
            EnableBestFit(sellLabel, 12, 17);
            ApplySellButtonColors(confirmArmed: false);

            SummonButton = MakeButton("Summon", "Summon", -92, -294, 152, summon, Green, out summonLabel);
            EnableBestFit(summonLabel, 13, 18);

            readyButton = MakeButton("Ready", "Ready", 70, -294, 114, ready, Green, out Text readyLabel);
            EnableBestFit(readyLabel, 14, 18);

            SpeedButton = MakeButton("Battle Speed", "1x", 194, -294, 68, () => cycleSpeed?.Invoke(), Pale, out speedLabel);
            speedLabel.name = "Battle Speed Caption";
            EnableBestFit(speedLabel, 14, 18);

            RestartButton = MakeButton("Restart", "Restart", 272, -294, 110, restart, Pale, out restartCaption);
            EnableBestFit(restartCaption, 13, 18);

            LeaveButton = MakeButton("Return to Showcase", "Back to Showcase", 392, -294, 172, leave, Pale, out leaveCaption);
            EnableBestFit(leaveCaption, 12, 17);

            activeBlessing = Label(root, "Active Blessing", "", 16, Gold, new Rect(-210, 232, 650, 28),
                FontStyle.Bold, TextAnchor.MiddleCenter);
            EnableBestFit(activeBlessing, 11, 16);

            for (int i = 0; i < blessingButtons.Length; ++i)
            {
                int option = i;
                string name = $"Blessing Option {i + 1}";
                blessingButtons[i] = MakeButton(name, "", -304 + i * 309, -222, 299, () => chooseBlessing(option), Gold,
                    out blessingLabels[i], height: 40f);
                blessingLabels[i].name = name + " Caption";
                blessingLabels[i].fontSize = 15;
                EnableBestFit(blessingLabels[i], 11, 15);
            }

            // Left flank: Live 4x4 Synergy Rail + hover/click tooltip (Campaign battles).
            float leftRailWidth = Mathf.Clamp(632f + fieldLeft - 10f, 118f, 202f);
            synergyRailRoot = CreateSynergyRail(leftRailWidth, fieldBottom, fieldTotalHeight, out synergyRows);
            synergyTooltipRoot = CreateSynergyTooltip(fieldLeft + 8f, fieldBottom + fieldTotalHeight * 0.5f - 86f,
                out synergyTooltipTitle, out synergyTooltipBody);
            synergyRailRoot.gameObject.SetActive(false);
            synergyTooltipRoot.gameObject.SetActive(false);

            // Right flank: Post-Battle Combat Report (Campaign completed battles).
            float fieldRight = fieldLeft + fieldTotalWidth;
            float rightPanelWidth = Mathf.Clamp(632f - (fieldRight + 10f), 118f, 204f);
            combatReportRoot = CreateCombatReportPanel(fieldRight + 10f, fieldBottom, rightPanelWidth, fieldTotalHeight,
                out combatReportHeader, out combatReportChecklist, out combatReportDiagnosis, out reportBars);
            combatReportRoot.gameObject.SetActive(false);
            squadComparisonPanel = Place(root, "M001 Squad Comparison", fieldLeft + 36f, fieldBottom + 34f,
                fieldTotalWidth - 72f, 246f);
            Paint(squadComparisonPanel, Panel);
            float comparisonWidth = squadComparisonPanel.sizeDelta.x;
            squadComparisonContext = Label(squadComparisonPanel, "M001 Squad Comparison Context", "", 16, Pale,
                new Rect(18f, 165f, comparisonWidth - 36f, 65f), FontStyle.Bold, TextAnchor.MiddleCenter);
            EnableBestFit(squadComparisonContext, 12, 16);
            for (int i = 0; i < squadOptionButtons.Length; i++)
            {
                int index = i;
                squadOptionButtons[index] = MakeButton($"M001 Squad Option {i + 1}", "", 18f, 96f - 70f * i,
                    comparisonWidth - 36f, () => useSquadOption?.Invoke(index), Pale, out squadOptionLabels[index],
                    parent: squadComparisonPanel, height: 58f);
                squadOptionLabels[index].fontSize = 16;
                EnableBestFit(squadOptionLabels[index], 11, 16);
            }
            squadComparisonPanel.gameObject.SetActive(false);

            // Cursor-following drag ghost (rendered above battlefield & cells, non-blocking).
            dragGhostRect = CreateDragGhost(out dragGhostFrame, out dragGhostPortrait, out dragGhostName, out dragGhostStars);
            dragGhostRect.gameObject.SetActive(false);

            supplemental = Stretch(root, "Mode controls");
            supplemental.pivot = new Vector2(.5f, .5f);
            supplemental.offsetMin = supplemental.offsetMax = Vector2.zero;
            Show(false);
        }

        internal Button RestartButton { get; }
        internal Button LeaveButton { get; }
        internal Button ReadyButton => readyButton;
        internal Button SummonButton { get; }
        internal Button SellButton { get; }
        internal Button SpeedButton { get; }
        internal Button AutoArrangeButton { get; }
        internal Button NextStageButton { get; }
        internal Button DraftRelicButton { get; }
        internal Button FormationAdviceButton => formationAdviceButton;
        internal Button CompareSquadButton => compareSquadButton;
        internal Button FirstSquadOptionButton => squadOptionButtons[0];
        internal RectTransform SupplementalRoot => root;

        internal void SetTitle(string caption) => title.text = caption;
        internal void SetCompetitiveResult(string caption, string progress)
        {
            competitiveResult.text = caption;
            competitiveProgress.text = progress;
        }

        internal void SetTheme(Color background, Color panel, Color accent)
        {
            backdrop.color = background;
            header.color = controls.color = panel;
            midline.color = accent;
        }

        internal void ResetTheme() => SetTheme(Background, Panel, Gold);

        internal void SetSpeedMultiplier(int multiplier, bool visible)
        {
            SpeedButton.gameObject.SetActive(visible);
            SpeedButton.interactable = visible;
            speedLabel.text = multiplier.ToString(CultureInfo.InvariantCulture) + "x";
            Color accent = multiplier >= 3 ? Gold : multiplier == 2 ? Cyan : Pale;
            speedLabel.color = accent;
            ColorBlock block = SpeedButton.colors;
            block.normalColor = multiplier >= 3
                ? new Color32(94, 78, 38, 255)
                : multiplier == 2
                    ? new Color32(36, 78, 86, 255)
                    : new Color32(49, 77, 65, 255);
            SpeedButton.colors = block;
        }

        internal Button AddSupplementalButton(string name, string caption, Action action, bool shareLastSlot = false)
        {
            int slot = shareLastSlot ? supplementalButtons - 1 : supplementalButtons++;
            Button btn = MakeButton(name, caption, -268 + slot * 138, 266, 130, action, Pale, out Text label, supplemental, height: 40f);
            EnableBestFit(label, 11, 16);
            return btn;
        }

        internal Button AddTutorialPracticeButton(Action action)
        {
            Button btn = MakeButton("M098 Practice", "Practice M001", -268, 266, 168, action, Green, out Text label, height: 40f);
            EnableBestFit(label, 12, 16);
            return btn;
        }

        internal void RenderTutorialControls(DuelTutorialSession tutorial, bool saving, bool saveFailed, bool campaign)
        {
            bool guided = tutorial != null;
            supplemental.gameObject.SetActive(!guided && !campaign);
            leaveCaption.text = "Back to Showcase";
            restartCaption.text = saveFailed ? "Retry save" :
                tutorial?.Step == DuelTutorialStep.Completed ? "Replay" : guided ? "Retry round" : "Restart";
            if (!guided) return;

            bool cellsEnabled = !saving && (tutorial.CanApply(DuelCommandKind.Sell) || tutorial.CanApply(DuelCommandKind.Merge));
            foreach (var cell in player) cell.Selection.interactable &= cellsEnabled;
            SummonButton.interactable &= !saving && tutorial.CanApply(DuelCommandKind.Summon);
            SellButton.interactable &= !saving && tutorial.CanApply(DuelCommandKind.Sell);
            readyButton.interactable &= !saving && tutorial.CanApply(DuelCommandKind.Ready);
            foreach (var button in blessingButtons)
                button.interactable &= !saving && tutorial.CanApply(DuelCommandKind.ChooseBlessing);
            if (tutorial.Match.Phase == DuelPhase.Preparing) timer.text = "";
            RestartButton.interactable = !saving && (saveFailed ||
                tutorial.Step is not (DuelTutorialStep.FirstBattle or DuelTutorialStep.SecondBattle));
        }

        internal void RenderRealmControls()
        {
            supplemental.gameObject.SetActive(false);
            synergyRailRoot.gameObject.SetActive(false);
            synergyTooltipRoot.gameObject.SetActive(false);
            combatReportRoot.gameObject.SetActive(false);
            campaignContextPill.gameObject.SetActive(false);
            campaignContext.color = Gold;
            campaignContext.fontStyle = FontStyle.Normal;
            competitiveResult.color = Pale;
            pinnedSynergyId = null;
            hoveredSynergyId = null;
            ClearSynergyBoardHighlight();
            SetCampaignStripButtons(autoArrangeVisible: false, nextStageVisible: false);
            restartCaption.text = "Retry";
            leaveCaption.text = "Back to chapters";
        }

        internal void RenderCampaignControls(
            TrunkDuelCampaignBattle battle,
            string build,
            string feedback,
            int scoutedSlot,
            string starChecklist = null,
            string formationAdvice = null,
            bool formationAdviceBusy = false,
            TrunkDuelFormationMove formationAdviceMove = null,
            bool formationAdviceReady = false,
            bool showingSquadComparison = false,
            bool squadComparisonBusy = false,
            IReadOnlyList<TrunkDuelRosterSwap> squadOptions = null)
        {
            leaveCaption.text = "Back to Campaign";
            bool preparing = battle.Match.Phase == DuelPhase.Preparing;
            TrunkDuelStageSpec nextStage = null;
            bool hasNextStage = battle.Result != null && battle.Result.Victory && battle.TryGetNextStage(out nextStage);
            string nextStageCaption = hasNextStage ? TrunkDuelCampaignSession.FormatNextStageLabel(nextStage) : null;
            bool showDraftRelic = battle.Result != null && battle.Result.Victory && battle.HasPendingRelicDraft;
            bool showCompareRelics = battle.Result?.Victory == false && battle.HasPendingRelicDraft;
            bool showCompareSquad = battle.CanCompareRoster;
            string draftRelicCaption = showDraftRelic
                ? string.Format(CultureInfo.InvariantCulture, "Draft Relic ({0})", battle.PendingRelicDraftCount)
                : null;
            bool showFormationAdvice = preparing && formationAdvice != null;
            SetCampaignStripButtons(preparing, hasNextStage, nextStageCaption, showDraftRelic, draftRelicCaption,
                showFormationAdvice || showCompareRelics || showCompareSquad);
            ShowFormationAdvice(showFormationAdvice, formationAdviceBusy, formationAdviceMove, formationAdviceReady);
            compareRelicsButton.gameObject.SetActive(showCompareRelics);
            compareSquadButton.gameObject.SetActive(showCompareSquad);
            RenderSquadComparison(showCompareSquad && showingSquadComparison, squadComparisonBusy, squadOptions);
            restartCaption.text = preparing ? "Reset" : battle.Result?.Victory == true ? "Rematch" : "Retry";
            RestartButton.interactable = preparing || battle.Result != null;
            phase.text = preparing ? "Prepare formation" : battle.Result == null ? "Battle" : "Stage complete";
            playerLife.text = "Your formation";
            rivalLife.text = battle.Stage.FormationTheme;
            bool isBossStage = battle.IsBossBattle;
            bool isAscensionBoss = battle.IsAscensionBoss;
            bool hasValidScout = preparing &&
                scoutedSlot >= 0 &&
                scoutedSlot < battle.Match.Opponent.Cells.Count &&
                battle.Match.Opponent.Cells[scoutedSlot] != null;
            competitiveResult.text = isBossStage
                ? (isAscensionBoss ? $"Ascension Boss · {battle.Stage.BossMechanicName}" : battle.Stage.BossMechanicName)
                : build;
            competitiveResult.color = isBossStage && battle.Result == null ? BossAmber : Pale;
            competitiveProgress.text = isBossStage ? build : "";
            string bossMechanic = TrunkDuelCampaignBattle.DescribeBossMechanic(battle.Stage);
            bool showBossPill = isBossStage && battle.Result == null && !string.IsNullOrEmpty(bossMechanic);
            string bossRulePrefix = isAscensionBoss ? "ASCENSION BOSS RULE · " : "BOSS RULE · ";
            campaignContext.text = showBossPill
                ? bossRulePrefix + bossMechanic
                : !string.IsNullOrEmpty(bossMechanic)
                    ? bossMechanic
                    : TrunkDuelExtendedCatalog.GetStageCounterHint(battle.Stage);
            campaignContext.color = showBossPill ? BossAmber : Gold;
            campaignContext.fontStyle = showBossPill ? FontStyle.Bold : FontStyle.Normal;
            campaignContextPill.gameObject.SetActive(showBossPill);

            UpdateLiveSynergies(battle.EvaluatePlayerBoardSynergies(), visible: true);

            if (preparing)
            {
                combatReportRoot.gameObject.SetActive(false);
                timer.text = "";
                if (hasValidScout)
                {
                    DuelPiece enemy = battle.Match.Opponent.Cells[scoutedSlot];
                    DuelFighterStats stats = battle.GetEnemyOpeningStats(scoutedSlot);
                    TrunkDuelHeroSpec hero = TrunkDuelExtendedCatalog.GetHero(enemy.HeroId);
                    string bossTag = isAscensionBoss
                        ? $"  |  Ascension Boss: {battle.Stage.BossMechanicName}"
                        : isBossStage
                            ? $"  |  Boss: {battle.Stage.BossMechanicName}"
                            : string.Empty;
                    competitiveResult.text = $"{hero.Name} · {hero.Faction} {hero.HeroClass} · {enemy.Stars}★{bossTag}";
                    competitiveResult.color = isBossStage ? BossAmber : Pale;
                    competitiveProgress.text = $"Opening stats: {stats.HealthFor(enemy)} HP  ·  {stats.DamageFor(enemy)} ATK  ·  " +
                        $"{stats.Hero.Range} range  ·  {stats.Armor} armor";
                }
                hint.text = feedback.Length != 0 ? feedback : formationAdvice ??
                    "Hover or select an enemy to scout. Move or merge your heroes, then choose Ready.";
            }
            else if (battle.Result != null)
            {
                competitiveResult.text = $"{battle.AlliesAlive}/{battle.AlliesDeployed} allies alive  ·  " +
                    $"{battle.AllyHealthPercent}% squad HP  ·  {battle.EnemiesAlive} enemies alive";
                string goldSegment = battle.Result.BonusGoldGranted > 0
                    ? $"  ·  +{battle.Result.BonusGoldGranted} gold"
                    : string.Empty;
                competitiveProgress.text = battle.Result.Victory
                    ? $"{battle.Result.StarsEarned}★  ·  +{battle.Result.ShardsGranted} shards{goldSegment}  ·  {battle.Result.BattleDurationSeconds}s"
                    : $"{battle.Result.BattleDurationSeconds}s  ·  Retry keeps your formation and food";
                string resolvedChecklist = !string.IsNullOrEmpty(starChecklist)
                    ? starChecklist
                    : battle.FormatStarChecklist();
                if (battle.Report != null)
                {
                    campaignContext.text = battle.Report.Diagnosis;
                    RenderCombatReport(battle.Report, battle.Result.Victory, battle.Result.StarsEarned, resolvedChecklist);
                }
                else if (battle.ToughestSurvivor is { } survivor)
                {
                    campaignContext.text = $"Enemy with most HP left: {GetHeroName(survivor.HeroId)} " +
                        $"({survivor.Health}/{survivor.MaxHealth} HP)";
                }
                hint.text = battle.Result.Victory
                    ? (showDraftRelic
                        ? $"Choose {draftRelicCaption} to claim your boss relic, or {nextStageCaption ?? "Back to Campaign"} to continue."
                        : hasNextStage
                            ? $"Choose {nextStageCaption} to continue, or Back to Campaign to upgrade your roster."
                            : "Back to Campaign to view progression or choose your next stage.")
                    : showCompareRelics
                        ? "Compare Relics to test your pending draft, or Retry to adjust positions."
                        : showCompareSquad
                            ? "Compare Squad to test an unlocked substitute, or Retry to adjust positions."
                            : "Retry to compare a single move, or go Back to Campaign to change the roster.";
            }
            else
            {
                combatReportRoot.gameObject.SetActive(false);
            }
        }

        internal void HideCampaignPanels()
        {
            synergyRailRoot.gameObject.SetActive(false);
            synergyTooltipRoot.gameObject.SetActive(false);
            combatReportRoot.gameObject.SetActive(false);
            campaignContextPill.gameObject.SetActive(false);
            campaignContext.color = Gold;
            campaignContext.fontStyle = FontStyle.Normal;
            competitiveResult.color = Pale;
            SetCampaignStripButtons(autoArrangeVisible: false, nextStageVisible: false);
            ShowFormationAdvice(false, false, null, false);
            compareRelicsButton.gameObject.SetActive(false);
            compareSquadButton.gameObject.SetActive(false);
            squadComparisonPanel.gameObject.SetActive(false);
            pinnedSynergyId = null;
            hoveredSynergyId = null;
            ClearSynergyBoardHighlight();
            lastActiveSynergyTiers.Clear();
        }

        private void SetCampaignStripButtons(
            bool autoArrangeVisible,
            bool nextStageVisible,
            string nextStageCaption = null,
            bool draftRelicVisible = false,
            string draftRelicCaption = null,
            bool comparisonButtonVisible = false)
        {
            if (AutoArrangeButton != null)
            {
                AutoArrangeButton.gameObject.SetActive(autoArrangeVisible);
                AutoArrangeButton.interactable = autoArrangeVisible;
            }

            if (NextStageButton != null)
            {
                NextStageButton.gameObject.SetActive(nextStageVisible);
                NextStageButton.interactable = nextStageVisible;
                if (nextStageVisible && !string.IsNullOrEmpty(nextStageCaption))
                {
                    nextStageLabel.text = nextStageCaption;
                }
            }

            if (DraftRelicButton != null)
            {
                DraftRelicButton.gameObject.SetActive(draftRelicVisible);
                DraftRelicButton.interactable = draftRelicVisible;
                if (draftRelicVisible)
                {
                    float draftX = nextStageVisible ? 192f : 398f;
                    draftRelicRect.anchoredPosition = new Vector2(draftX, -224f);
                    if (!string.IsNullOrEmpty(draftRelicCaption))
                    {
                        draftRelicLabel.text = draftRelicCaption;
                    }
                }
            }

            float left = autoArrangeVisible ? -406f : -564f;
            float right = draftRelicVisible
                ? (nextStageVisible ? 182f : 388f)
                : nextStageVisible || comparisonButtonVisible ? 358f : 564f;
            float width = Mathf.Max(120f, right - left);
            campaignContext.rectTransform.anchoredPosition = new Vector2(left, -222f);
            campaignContext.rectTransform.sizeDelta = new Vector2(width, 28f);
            campaignContextPill.rectTransform.anchoredPosition = new Vector2(left, -222f);
            campaignContextPill.rectTransform.sizeDelta = new Vector2(width, 28f);
        }

        private void ShowFormationAdvice(bool visible, bool busy, TrunkDuelFormationMove move, bool checkedFormation)
        {
            formationAdviceButton.gameObject.SetActive(visible);
            formationAdviceButton.interactable = visible && !busy && (!checkedFormation || move != null);
            formationAdviceLabel.text = busy ? "Checking Moves…" : move != null ? "Apply Suggested Move"
                : checkedFormation ? "No Better Move" : "Suggest Move";
            PositionFormationMarker(formationSourceLabel, visible ? move?.Source : null);
            PositionFormationMarker(formationTargetLabel, visible ? move?.Target : null);
        }

        private void RenderSquadComparison(bool visible, bool busy, IReadOnlyList<TrunkDuelRosterSwap> options)
        {
            compareSquadLabel.text = visible ? "Close Comparison" : "Compare Squad";
            squadComparisonPanel.gameObject.SetActive(visible);
            if (!visible) return;
            string setup = "Default deployment and two summons. You can reposition before Ready.";
            squadComparisonContext.text = busy ? "Checking one substitution at a time…\n" + setup :
                options[0] == null ? "No unlocked substitute improved this opening.\n" + setup :
                $"Current squad: {FormatSquadProjection(options[0].Before)}\n{setup}";
            for (int i = 0; i < squadOptionButtons.Length; i++)
            {
                TrunkDuelRosterSwap option = busy ? null : options[i];
                squadOptionButtons[i].gameObject.SetActive(option != null);
                if (option == null) continue;
                TrunkDuelHeroSpec incoming = TrunkDuelExtendedCatalog.GetHero(option.IncomingHeroId);
                squadOptionLabels[i].text = $"Field {incoming.Name} ({incoming.HeroClass}) for " +
                    $"{GetHeroName(option.OutgoingHeroId)}\n{FormatSquadProjection(option.After)}";
            }
        }

        private static string FormatSquadProjection(TrunkDuelFormationProjection projection) => projection.Victory
            ? $"Projected victory · {projection.AllyHealthPercent}% squad HP"
            : $"Projected defeat · {projection.EnemiesAlive} enemies left · {projection.EnemyHealth:n0} HP";

        private Text CreateFormationMarker(string name, string caption, Color color)
        {
            RectTransform marker = Place(field, name, 0f, 0f, slotSize, 18f);
            Paint(marker, CaptionStripColor);
            Text label = Label(marker, "Caption", caption, 11, color,
                new Rect(0f, 0f, slotSize, 18f), FontStyle.Bold, TextAnchor.MiddleCenter);
            marker.gameObject.SetActive(false);
            return label;
        }

        private void PositionFormationMarker(Text label, int? slot)
        {
            var marker = (RectTransform)label.transform.parent;
            marker.gameObject.SetActive(slot.HasValue);
            if (slot.HasValue)
                marker.anchoredPosition = CellPosition(slot.Value % columns, slot.Value / columns) + new Vector2(0f, slotSize - 18f);
        }

        internal GameObject TutorialFocus(DuelTutorialStep step) => step switch
        {
            DuelTutorialStep.FirstSummon or DuelTutorialStep.SecondSummon => SummonButton.gameObject,
            DuelTutorialStep.FirstMerge or DuelTutorialStep.SecondSell => player[0].Selection.gameObject,
            DuelTutorialStep.FirstReady or DuelTutorialStep.SecondReady => readyButton.gameObject,
            DuelTutorialStep.SecondBlessing => blessingButtons[0].gameObject,
            DuelTutorialStep.RetrySecond => RestartButton.gameObject,
            _ => null
        };

        internal InputField AddRoomCode()
        {
            var rect = Place(root, "Room code", -268, 232, 134, 30);
            var background = Paint(rect, Panel);
            background.raycastTarget = true;
            var field = rect.gameObject.AddComponent<InputField>();
            field.targetGraphic = background;
            field.characterLimit = 12;
            field.contentType = InputField.ContentType.Alphanumeric;
            field.textComponent = Label(rect, "Entered code", "", 16, Pale, new Rect(5, 0, 124, 30));
            field.placeholder = Label(rect, "Placeholder", "Room code", 16, Quiet, new Rect(5, 0, 124, 30));
            return field;
        }

        internal Button AddRoomButton(string name, int slot, Action action)
        {
            Button btn = MakeButton(name, name, -126 + slot * 138, 230, 130, action, Green, out Text label, height: 34f);
            EnableBestFit(label, 12, 16);
            return btn;
        }

        internal void Show(bool visible)
        {
            root.gameObject.SetActive(visible);
            if (!visible)
            {
                ClearDragGhost();
                ClearTransientFx();
                HideCampaignPanels();
            }
        }

        internal int CellAt(Vector2 screenPosition)
        {
            for (int i = 0; i < player.Length; i++)
                if (RectTransformUtility.RectangleContainsScreenPoint(player[i].Rect, screenPosition)) return i;
            return -1;
        }

        internal void SetDragGhost(DuelPiece piece, Vector2 screenPosition)
        {
            if (piece == null)
            {
                ClearDragGhost();
                return;
            }

            dragGhostActive = true;
            dragGhostRect.gameObject.SetActive(true);
            dragGhostRect.SetAsLastSibling();
            Color heroTint = GetHeroColor(piece.HeroId);
            dragGhostFrame.color = new Color(heroTint.r, heroTint.g, heroTint.b, 0.88f);
            Sprite portrait = ResolveHeroPortrait(piece.HeroId);
            if (portrait != null)
            {
                dragGhostPortrait.sprite = portrait;
                dragGhostPortrait.color = new Color(1f, 1f, 1f, 0.82f);
                dragGhostPortrait.enabled = true;
            }
            else
            {
                dragGhostPortrait.sprite = null;
                dragGhostPortrait.enabled = false;
            }
            dragGhostName.text = GetHeroName(piece.HeroId);
            dragGhostStars.text = FormatStarBadge(piece.Stars);
            UpdateDragGhost(screenPosition);
        }

        internal void UpdateDragGhost(Vector2 screenPosition)
        {
            if (!dragGhostActive) return;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(root, screenPosition, null, out Vector2 localPoint))
            {
                dragGhostRect.anchoredPosition = localPoint;
            }
        }

        internal void ClearDragGhost()
        {
            dragGhostActive = false;
            if (dragGhostRect != null) dragGhostRect.gameObject.SetActive(false);
        }

        internal void TriggerCellSummonFx(int cellIndex)
        {
            if ((uint)cellIndex >= player.Length) return;
            cellBounceTimers[cellIndex] = 0.28f;
            Vector2 center = CellCenterInField(cellIndex % columns, cellIndex / columns);
            SpawnBurstRing(center, Green, slotSize * 0.42f, slotSize * 0.92f, 0.34f);
        }

        internal void TriggerMergeFx(int targetCell, int newStars, IReadOnlyList<int> buffedAllies)
        {
            if ((uint)targetCell < player.Length)
            {
                cellBounceTimers[targetCell] = 0.38f;
                Vector2 center = CellCenterInField(targetCell % columns, targetCell / columns);
                SpawnBurstRing(center, Gold, slotSize * 0.38f, slotSize * 1.12f, 0.44f);
                SpawnFloatingText(center + new Vector2(0f, 16f), $"{FormatStarBadge(newStars)} STAR UP!", Gold, 16, 0.85f);
            }

            if (buffedAllies == null) return;
            for (int i = 0; i < buffedAllies.Count; i++)
            {
                int ally = buffedAllies[i];
                if ((uint)ally >= player.Length) continue;
                cellBounceTimers[ally] = 0.30f;
                Vector2 allyCenter = CellCenterInField(ally % columns, ally / columns);
                SpawnBurstRing(allyCenter, Green, slotSize * 0.36f, slotSize * 0.88f, 0.36f);
                SpawnFloatingText(allyCenter + new Vector2(0f, 12f), "+1 LV", Green, 15, 0.80f);
            }
        }

        internal void Tick(float deltaTime)
        {
            if (deltaTime <= 0f || !root.gameObject.activeSelf) return;
            float dt = Mathf.Min(deltaTime, 0.1f);
            animTime += dt;

            // 1. Merge-compatibility pulse & summon/merge cell bounce
            float pulse = 0.5f + 0.5f * Mathf.Sin(animTime * 6.5f);
            for (int i = 0; i < player.Length; i++)
            {
                Cell cell = player[i];
                if (mergeCompatible[i])
                {
                    cell.MergeGlow.enabled = true;
                    cell.MergeGlow.color = new Color(MergeGlowColor.r, MergeGlowColor.g, MergeGlowColor.b, 0.42f + 0.50f * pulse);
                }
                else
                {
                    cell.MergeGlow.enabled = false;
                }

                if (hasActiveSynergyHighlight && synergyHighlightedCells[i])
                {
                    cell.SynergyGlow.enabled = true;
                    cell.SynergyGlow.color = new Color(
                        synergyHighlightColor.r,
                        synergyHighlightColor.g,
                        synergyHighlightColor.b,
                        0.65f + 0.32f * pulse);
                }
                else if (cell.SynergyGlow.enabled)
                {
                    cell.SynergyGlow.enabled = false;
                }

                float scale = 1f;
                if (cellBounceTimers[i] > 0f)
                {
                    cellBounceTimers[i] = Mathf.Max(0f, cellBounceTimers[i] - dt);
                    float t = cellBounceTimers[i] / 0.38f;
                    scale += Mathf.Sin(t * Mathf.PI) * 0.22f;
                }
                else if (mergeCompatible[i])
                {
                    scale += 0.025f * pulse;
                }
                else if (hasActiveSynergyHighlight && synergyHighlightedCells[i])
                {
                    scale += 0.02f * pulse;
                }
                cell.Token.localScale = new Vector3(scale, scale, 1f);
            }

            // 2. Smooth fighter movement interpolation, attack lunge decay, hit-flash decay, & smooth HP/ghost bar drain
            float moveLerp = 1f - Mathf.Exp(-14f * dt);
            float lungeDecay = Mathf.Exp(-16f * dt);
            float hpLerp = 1f - Mathf.Exp(-16f * dt);
            float fullBarWidth = slotSize - 16f;
            for (int i = 0; i < fighters.Length; i++)
            {
                Fighter f = fighters[i];
                if (!f.Active) continue;

                f.VisualPos = Vector2.Lerp(f.VisualPos, f.TargetPos, moveLerp);
                f.LungeOffset *= lungeDecay;
                if (f.LungeOffset.sqrMagnitude < 0.04f) f.LungeOffset = Vector2.zero;
                f.Rect.anchoredPosition = f.VisualPos + f.LungeOffset;

                if (f.HitFlashTimer > 0f)
                {
                    f.HitFlashTimer = Mathf.Max(0f, f.HitFlashTimer - dt);
                    float alpha = (f.HitFlashTimer / 0.14f) * 0.65f;
                    Color fc = f.HitFlashColor;
                    f.HitFlash.color = new Color(fc.r, fc.g, fc.b, alpha);
                    f.HitFlash.enabled = alpha > 0.01f;
                }
                else if (f.HitFlash.enabled)
                {
                    f.HitFlash.enabled = false;
                }

                f.DisplayedHealthRatio = Mathf.Lerp(f.DisplayedHealthRatio, f.TargetHealthRatio, hpLerp);
                if (f.GhostDelayTimer > 0f)
                {
                    f.GhostDelayTimer = Mathf.Max(0f, f.GhostDelayTimer - dt);
                }
                else if (f.GhostHealthRatio > f.DisplayedHealthRatio)
                {
                    f.GhostHealthRatio = Mathf.MoveTowards(f.GhostHealthRatio, f.DisplayedHealthRatio, 1.35f * dt);
                }
                else
                {
                    f.GhostHealthRatio = f.DisplayedHealthRatio;
                }

                Vector2 barSize = f.Health.rectTransform.sizeDelta;
                barSize.x = fullBarWidth * Mathf.Clamp01(f.DisplayedHealthRatio);
                f.Health.rectTransform.sizeDelta = barSize;

                Vector2 ghostSize = f.HealthGhost.rectTransform.sizeDelta;
                ghostSize.x = fullBarWidth * Mathf.Clamp01(f.GhostHealthRatio);
                f.HealthGhost.rectTransform.sizeDelta = ghostSize;
            }

            // 3. Projectiles
            for (int i = 0; i < projectilePool.Count; i++)
            {
                ProjectileFx p = projectilePool[i];
                if (!p.Active) continue;
                p.Elapsed += dt;
                float t = Mathf.Clamp01(p.Elapsed / p.Duration);
                if (t >= 1f)
                {
                    p.Active = false;
                    p.Rect.gameObject.SetActive(false);
                    continue;
                }
                p.Rect.anchoredPosition = Vector2.Lerp(p.StartPos, p.EndPos, t);
            }

            // 4. Floating callouts
            for (int i = 0; i < floatingTextPool.Count; i++)
            {
                FloatingTextFx fx = floatingTextPool[i];
                if (!fx.Active) continue;
                fx.Elapsed += dt;
                float t = Mathf.Clamp01(fx.Elapsed / fx.Duration);
                if (t >= 1f)
                {
                    fx.Active = false;
                    fx.Label.gameObject.SetActive(false);
                    continue;
                }
                fx.Rect.anchoredPosition = fx.StartPos + new Vector2(0f, 34f * t);
                Color c = fx.BaseColor;
                float alpha = t < 0.65f ? 1f : Mathf.Clamp01((1f - t) / 0.35f);
                fx.Label.color = new Color(c.r, c.g, c.b, alpha);
                float pop = t < 0.16f ? 1f + 0.25f * (1f - t / 0.16f) : 1f;
                fx.Rect.localScale = new Vector3(pop, pop, 1f);
            }

            // 5. Burst rings
            for (int i = 0; i < burstRingPool.Count; i++)
            {
                BurstRingFx ring = burstRingPool[i];
                if (!ring.Active) continue;
                ring.Elapsed += dt;
                float t = Mathf.Clamp01(ring.Elapsed / ring.Duration);
                if (t >= 1f)
                {
                    ring.Active = false;
                    ring.Rect.gameObject.SetActive(false);
                    continue;
                }
                float size = Mathf.Lerp(ring.StartSize, ring.EndSize, 1f - (1f - t) * (1f - t));
                ring.Rect.sizeDelta = new Vector2(size, size);
                Color c = ring.BaseColor;
                ring.Image.color = new Color(c.r, c.g, c.b, (1f - t) * 0.72f);
            }

            // 6. Live Synergy activation pulse
            if (synergyRailRoot.gameObject.activeSelf)
            {
                string activeSynergyId = hoveredSynergyId ?? pinnedSynergyId;
                for (int i = 0; i < synergyRows.Length; i++)
                {
                    SynergyRowUi row = synergyRows[i];
                    if (row.PulseTimer > 0f)
                    {
                        row.PulseTimer = Mathf.Max(0f, row.PulseTimer - dt);
                        if (row.PulseTimer > 0f)
                        {
                            float glow = Mathf.Sin((row.PulseTimer / 0.9f) * Mathf.PI);
                            row.Background.color = Color.Lerp(row.BaseBgColor, Gold, glow * 0.45f);
                        }
                        else
                        {
                            bool selected = !string.IsNullOrEmpty(activeSynergyId) &&
                                            string.Equals(row.SynergyId, activeSynergyId, StringComparison.Ordinal);
                            row.Background.color = selected
                                ? Color.Lerp(row.BaseBgColor, row.Dot.color, 0.30f)
                                : row.BaseBgColor;
                        }
                    }
                }
            }
        }

        internal void Render(DuelSnapshot match, int seat, int source, int target, int selection, IReadOnlyList<int> preview,
            string feedback, bool canPrepare, bool canRestart, bool showPreparation, bool allowReposition = false,
            int scoutedEnemySlot = -1, bool sellConfirmArmed = false)
        {
            bool preparing = match.Phase == DuelPhase.Preparing;
            if (preparing || match.FightTick < lastProcessedFightTick)
            {
                lastProcessedFightTick = -1;
                if (preparing)
                {
                    ClearCombatFx();
                    fighterByUnitId.Clear();
                    lastKnownUnitCenters.Clear();
                    unitHeroIds.Clear();
                }
            }

            phase.text = match.Phase switch
            {
                DuelPhase.Preparing => $"Round {match.Round}  /  Prepare",
                DuelPhase.Fighting => $"Round {match.Round}  /  Battle",
                DuelPhase.WaitingForOpponent => "Waiting for the other player",
                DuelPhase.RoundResult => $"Round {match.Round}  /  {ResultText(match.RoundWinner, seat)}",
                _ => $"Round {match.Round}  /  Match complete"
            };
            timer.text = match.Phase is DuelPhase.Preparing or DuelPhase.Fighting
                ? $"{Mathf.CeilToInt((float)match.RemainingTicks / DuelSession.TicksPerSecond)}s" : "";
            result.text = match.Phase == DuelPhase.Finished ? ResultText(match.Winner, seat) : "";
            result.color = match.Winner >= 0 && match.Winner != seat ? Clay : Green;
            var yourSeat = match.Seats[seat];
            var rivalSeat = match.Seats[1 - seat];
            playerLife.text = $"Your life  {yourSeat.Life}";
            rivalLife.text = $"Rival life  {rivalSeat.Life}";
            supplies.text = $"Food  {yourSeat.Food}";
            summonLabel.text = $"Summon  ({rules.SummonCost})";
            hint.text = feedback.Length != 0 ? feedback : preparing ? "Drag matching heroes together to merge. Select a hero to sell it." : "";
            SummonButton.interactable = canPrepare;
            readyButton.interactable = canPrepare;
            RestartButton.interactable = canRestart;
            SetCampaignStripButtons(autoArrangeVisible: false, nextStageVisible: false);
            campaignContextPill.gameObject.SetActive(false);
            campaignContext.text = "";
            campaignContext.color = Gold;
            campaignContext.fontStyle = FontStyle.Normal;
            competitiveResult.color = Pale;
            RenderPreparation(yourSeat, selection, canPrepare, showPreparation, sellConfirmArmed);

            bool showFight = match.Fighters.Count > 0 && !preparing;
            int activeMergeSource = canPrepare && !showFight ? (source >= 0 ? source : selection) : -1;
            Array.Clear(mergeCompatible, 0, mergeCompatible.Length);
            if (activeMergeSource >= 0 && activeMergeSource < yourSeat.Cells.Count && yourSeat.Cells[activeMergeSource] != null)
            {
                for (int i = 0; i < player.Length; i++)
                {
                    if (DuelBoard.CanMerge(rules, yourSeat.Cells, activeMergeSource, i))
                        mergeCompatible[i] = true;
                }
            }

            for (int i = 0; i < player.Length; i++)
            {
                bool affected = false;
                foreach (int index in preview) affected |= index == i;
                Color highlight = PlayerCell;
                if (i == source) highlight = new Color32(69, 113, 94, 255);
                else if (i == target && (allowReposition || DuelBoard.CanMerge(rules, yourSeat.Cells, source, target)))
                    highlight = new Color32(68, 126, 86, 255);
                else if (affected) highlight = new Color32(129, 104, 48, 255);
                else if (i == selection) highlight = Gold;
                else if (mergeCompatible[i]) highlight = new Color32(62, 108, 76, 255);
                player[i].Selection.interactable = canPrepare &&
                    (yourSeat.Cells[i] != null || (allowReposition && selection >= 0));
                playerCellHeroIds[i] = showFight || yourSeat.Cells[i] == null ? 0 : yourSeat.Cells[i].HeroId;
                SetCell(player[i], showFight ? null : yourSeat.Cells[i], highlight);
                if (!mergeCompatible[i]) player[i].MergeGlow.enabled = false;

                bool canScout = allowReposition && canPrepare && rivalSeat.Cells[i] != null;
                rival[i].Selection.interactable = canScout;
                SetCell(rival[i], showFight ? null : rivalSeat.Cells[i], canScout && i == scoutedEnemySlot ? Gold : RivalCell);
            }

            RefreshSynergyBoardHighlight();
            RenderFighters(match, seat, showFight);
        }

        private void RenderFighters(DuelSnapshot match, int seat, bool showFight)
        {
            if (!showFight)
            {
                for (int i = 0; i < fighters.Length; i++)
                {
                    fighters[i].Active = false;
                    fighters[i].UnitId = -1;
                    fighters[i].Rect.gameObject.SetActive(false);
                }
                fighterByUnitId.Clear();
                return;
            }

            // Re-use the same Fighter UI slot per UnitId so position & HP bar interpolation stay smooth!
            var aliveIds = new HashSet<int>();
            foreach (var unit in match.Fighters)
            {
                unitHeroIds[unit.Id] = unit.HeroId;
                int x = seat == 0 ? unit.X : 2 * columns - 1 - unit.X;
                Vector2 cellPos = CellPosition(x, unit.Y) + Vector2.one * 3f;
                lastKnownUnitCenters[unit.Id] = cellPos + new Vector2((slotSize - 6f) * 0.5f, (slotSize - 6f) * 0.5f);

                if (unit.Health <= 0) continue;
                aliveIds.Add(unit.Id);
                Fighter fighter = AcquireFighterSlot(unit.Id, out bool newlyAssigned);
                Color team = unit.Seat == seat ? Green : Clay;
                bool skill = match.Phase == DuelPhase.Fighting && unit.LastSkillTick >= 0 && match.FightTick - unit.LastSkillTick < 3;
                bool attack = match.Phase == DuelPhase.Fighting && unit.LastAttackTick == match.FightTick;
                fighter.Active = true;
                fighter.Rect.gameObject.SetActive(true);
                fighter.TargetPos = cellPos;
                float healthRatio = unit.MaxHealth > 0 ? Mathf.Clamp01((float)unit.Health / unit.MaxHealth) : 0f;
                if (newlyAssigned)
                {
                    fighter.VisualPos = cellPos;
                    fighter.Rect.anchoredPosition = cellPos;
                    fighter.LungeOffset = Vector2.zero;
                    fighter.DisplayedHealthRatio = healthRatio;
                    fighter.GhostHealthRatio = healthRatio;
                    fighter.TargetHealthRatio = healthRatio;
                    fighter.GhostDelayTimer = 0f;
                    fighter.HitFlashTimer = 0f;
                    fighter.HitFlash.enabled = false;
                }
                else
                {
                    if (healthRatio < fighter.TargetHealthRatio - 0.001f)
                    {
                        fighter.GhostDelayTimer = 0.18f;
                    }
                    fighter.TargetHealthRatio = healthRatio;
                }

                Color heroTint = GetHeroColor(unit.HeroId);
                Sprite portrait = ResolveHeroPortrait(unit.HeroId);
                fighter.Border.color = skill ? Gold : team;
                if (portrait != null)
                {
                    fighter.Body.color = PortraitBackdropColor;
                    fighter.Portrait.sprite = portrait;
                    fighter.Portrait.enabled = true;
                    fighter.Portrait.color = attack ? Color.Lerp(Color.white, Gold, .32f) : Color.white;
                }
                else
                {
                    fighter.Body.color = attack ? Color.Lerp(heroTint, Pale, .45f) : heroTint;
                    fighter.Portrait.sprite = null;
                    fighter.Portrait.enabled = false;
                }
                fighter.Name.text = GetHeroName(unit.HeroId);
                fighter.Stars.text = skill ? "★ SKILL" : FormatStarBadge(unit.Stars);
                fighter.Health.color = team;
                if (newlyAssigned)
                {
                    float fullBarWidth = slotSize - 16f;
                    Vector2 barSize = fighter.Health.rectTransform.sizeDelta;
                    barSize.x = fullBarWidth * healthRatio;
                    fighter.Health.rectTransform.sizeDelta = barSize;
                    fighter.HealthGhost.rectTransform.sizeDelta = barSize;
                }
            }

            // Deactivate dead/unused fighter slots
            for (int i = 0; i < fighters.Length; i++)
            {
                Fighter f = fighters[i];
                if (f.Active && !aliveIds.Contains(f.UnitId))
                {
                    fighterByUnitId.Remove(f.UnitId);
                    f.Active = false;
                    f.UnitId = -1;
                    f.Rect.gameObject.SetActive(false);
                }
            }

            // Process per-tick read-only combat telemetry events (attack lunges, ranged streaks, hit-flash, floating numbers, throttled SFX)
            if (match.Phase == DuelPhase.Fighting && match.FightTick > lastProcessedFightTick &&
                match.LastTickEvents != null && match.LastTickEvents.Count > 0)
            {
                lastProcessedFightTick = match.FightTick;
                ProcessCombatEvents(match.LastTickEvents);
            }
        }

        private Fighter AcquireFighterSlot(int unitId, out bool newlyAssigned)
        {
            if (fighterByUnitId.TryGetValue(unitId, out Fighter existing))
            {
                newlyAssigned = false;
                return existing;
            }

            for (int i = 0; i < fighters.Length; i++)
            {
                if (!fighters[i].Active)
                {
                    fighters[i].UnitId = unitId;
                    fighterByUnitId[unitId] = fighters[i];
                    newlyAssigned = true;
                    return fighters[i];
                }
            }

            // Fallback (should not happen since fighters.Length == 2 * cellCount)
            newlyAssigned = true;
            fighters[0].UnitId = unitId;
            fighterByUnitId[unitId] = fighters[0];
            return fighters[0];
        }

        private void ProcessCombatEvents(IReadOnlyList<DuelCombatEvent> events)
        {
            bool playedHit = false;
            bool playedCrit = false;
            bool playedSkill = false;
            bool playedKo = false;

            for (int i = 0; i < events.Count; i++)
            {
                DuelCombatEvent evt = events[i];
                bool hasAttackerPos = lastKnownUnitCenters.TryGetValue(evt.AttackerId, out Vector2 attackerPos);
                bool hasTargetPos = lastKnownUnitCenters.TryGetValue(evt.TargetId, out Vector2 targetPos);

                if (hasAttackerPos && hasTargetPos)
                {
                    int attackerHeroId = unitHeroIds.TryGetValue(evt.AttackerId, out int hid) ? hid : 0;
                    int range = GetHeroRange(attackerHeroId);
                    Vector2 delta = targetPos - attackerPos;
                    if (range <= 1)
                    {
                        if (fighterByUnitId.TryGetValue(evt.AttackerId, out Fighter attackerUi) && delta.sqrMagnitude > 0.1f)
                        {
                            attackerUi.LungeOffset = delta.normalized * 16f;
                        }
                    }
                    else
                    {
                        Color streakColor = evt.IsSkill ? Gold : evt.IsCrit ? CritColor : GetHeroColor(attackerHeroId);
                        SpawnProjectile(attackerPos, targetPos, streakColor, evt.IsSkill ? 0.18f : 0.14f);
                    }
                }

                if (fighterByUnitId.TryGetValue(evt.TargetId, out Fighter targetUi))
                {
                    targetUi.HitFlashTimer = 0.14f;
                    targetUi.HitFlashColor = evt.IsCrit || evt.IsSkill ? Gold : Color.white;
                }

                if (hasTargetPos)
                {
                    Vector2 jitter = new Vector2(((i % 3) - 1) * 12f, 10f + (i % 2) * 8f);
                    if (evt.IsSkill)
                    {
                        string skillLabel = GetHeroSkillShortName(unitHeroIds.TryGetValue(evt.AttackerId, out int aid) ? aid : 0);
                        SpawnFloatingText(targetPos + jitter, $"{skillLabel} -{evt.Damage}", Cyan, 15, 0.78f);
                        SpawnBurstRing(targetPos, Gold, 18f, slotSize * 0.85f, 0.28f);
                        playedSkill = true;
                    }
                    else if (evt.IsCrit)
                    {
                        SpawnFloatingText(targetPos + jitter, $"-{evt.Damage} CRIT!", CritColor, 16, 0.76f);
                        playedCrit = true;
                    }
                    else
                    {
                        SpawnFloatingText(targetPos + jitter, $"-{evt.Damage}", Pale, 13, 0.60f);
                        playedHit = true;
                    }

                    if (evt.IsKill)
                    {
                        SpawnFloatingText(targetPos + new Vector2(0f, 24f), "KO!", KoColor, 17, 0.82f);
                        SpawnBurstRing(targetPos, KoColor, 20f, slotSize * 0.95f, 0.34f);
                        playedKo = true;
                    }
                }
            }

            if (soundPlayer == null) return;
            if (playedKo && animTime - lastKoSfxTime >= 0.18f)
            {
                lastKoSfxTime = animTime;
                soundPlayer.PlayOneShot(SfxKo, 0.34f);
            }
            else if (playedSkill && animTime - lastSkillSfxTime >= 0.22f)
            {
                lastSkillSfxTime = animTime;
                soundPlayer.PlayOneShot(SfxSkill, 0.30f);
            }
            else if (playedCrit && animTime - lastCritSfxTime >= 0.14f)
            {
                lastCritSfxTime = animTime;
                soundPlayer.PlayOneShot(SfxHit, 0.32f);
            }
            else if (playedHit && animTime - lastHitSfxTime >= 0.11f)
            {
                lastHitSfxTime = animTime;
                soundPlayer.PlayOneShot(SfxHit, 0.20f);
            }
        }

        private void RenderPreparation(DuelSeatSnapshot seat, int selection, bool canPrepare, bool showPreparation, bool sellConfirmArmed)
        {
            var piece = selection < 0 ? null : seat.Cells[selection];
            SellButton.interactable = canPrepare && piece != null;
            int refund = DuelBoard.SellFood(piece);
            if (piece == null)
            {
                sellLabel.text = "Sell hero";
                ApplySellButtonColors(confirmArmed: false);
                selectedHero.text = "";
            }
            else
            {
                sellLabel.text = sellConfirmArmed
                    ? $"Confirm Sell (+{refund})"
                    : $"Sell (+{refund} food)";
                ApplySellButtonColors(confirmArmed: sellConfirmArmed);
                selectedHero.text = FormatSelectedHeroDetails(piece);
            }

            activeBlessing.text = !showPreparation ? "" : seat.Blessing != null
                ? $"Blessing active  |  {BlessingText(seat.Blessing)}"
                : seat.BlessingOffers.Count > 0 ? "Choose a blessing  |  Ready skips" : "";
            for (int i = 0; i < blessingButtons.Length; ++i)
            {
                var offer = showPreparation && i < seat.BlessingOffers.Count ? seat.BlessingOffers[i] : null;
                blessingButtons[i].gameObject.SetActive(offer != null);
                blessingButtons[i].interactable = canPrepare && offer != null;
                blessingLabels[i].text = offer == null ? "" : BlessingText(offer);
            }
        }

        private void ApplySellButtonColors(bool confirmArmed)
        {
            ColorBlock colors = SellButton.colors;
            colors.normalColor = confirmArmed ? SellConfirmNormalColor : SellNormalColor;
            colors.highlightedColor = confirmArmed ? SellConfirmHighlightColor : SellHighlightColor;
            colors.selectedColor = confirmArmed ? SellConfirmHighlightColor : SellHighlightColor;
            colors.pressedColor = SellPressedColor;
            colors.disabledColor = SellDisabledColor;
            SellButton.colors = colors;
            sellLabel.color = confirmArmed ? Color.white : Gold;
        }

        private string FormatSelectedHeroDetails(DuelPiece piece)
        {
            string name = GetHeroName(piece.HeroId);
            if (heroes.TryGetValue(piece.HeroId, out DuelHero hero))
            {
                var stats = new DuelFighterStats(hero, 1, 0, 0);
                int hp = stats.HealthFor(piece);
                int atk = stats.DamageFor(piece);
                if (TrunkDuelExtendedCatalog.TryGetHero(piece.HeroId, out TrunkDuelHeroSpec catalogHero))
                {
                    return $"{name} · {catalogHero.Faction} {catalogHero.HeroClass} · {FormatStarBadge(piece.Stars)}\nHP {hp} · ATK {atk} · RNG {hero.Range}";
                }

                return $"{name} · {FormatStarBadge(piece.Stars)} Lv {piece.Level}\nHP {hp} · ATK {atk} · RNG {hero.Range}";
            }

            if (TrunkDuelExtendedCatalog.TryGetHero(piece.HeroId, out TrunkDuelHeroSpec spec))
            {
                return $"{spec.Name} · {spec.Faction} {spec.HeroClass} · {FormatStarBadge(piece.Stars)}\nHP {spec.BaseHealth} · ATK {spec.BaseDamage} · RNG {spec.BaseRange}";
            }

            return $"Selected {name} · {FormatStarBadge(piece.Stars)} Lv {piece.Level}";
        }

        internal void UpdateLiveSynergies(TrunkDuelSynergyEvaluation evaluation, bool visible)
        {
            latestSynergyEval = evaluation;
            synergyRailRoot.gameObject.SetActive(visible && evaluation != null);
            if (!visible || evaluation == null)
            {
                synergyTooltipRoot.gameObject.SetActive(false);
                ClearSynergyBoardHighlight();
                return;
            }

            var ordered = new List<(TrunkDuelSynergyDefinition Def, int Count, TrunkDuelSynergyTier Active)>(TrunkDuelExtendedCatalog.Synergies.Count);
            for (int i = 0; i < TrunkDuelExtendedCatalog.Synergies.Count; i++)
            {
                TrunkDuelSynergyDefinition def = TrunkDuelExtendedCatalog.Synergies[i];
                int count = def.Scope == TrunkDuelSynergyScope.Faction
                    ? evaluation.FactionCounts[def.Faction.Value]
                    : evaluation.ClassCounts[def.HeroClass.Value];
                TrunkDuelSynergyTier active = null;
                for (int t = 0; t < evaluation.TriggeredSynergies.Count; t++)
                {
                    if (string.Equals(evaluation.TriggeredSynergies[t].Definition.Id, def.Id, StringComparison.Ordinal))
                    {
                        active = evaluation.TriggeredSynergies[t].ActiveTier;
                        break;
                    }
                }
                ordered.Add((def, count, active));
            }

            ordered.Sort((a, b) =>
            {
                int aTier = a.Active?.RequiredCount ?? 0;
                int bTier = b.Active?.RequiredCount ?? 0;
                int cmp = bTier.CompareTo(aTier);
                if (cmp != 0) return cmp;
                cmp = b.Count.CompareTo(a.Count);
                return cmp != 0 ? cmp : string.CompareOrdinal(a.Def.Name, b.Def.Name);
            });

            for (int i = 0; i < synergyRows.Length && i < ordered.Count; i++)
            {
                var item = ordered[i];
                SynergyRowUi row = synergyRows[i];
                row.SynergyId = item.Def.Id;
                int nextReq = item.Count >= 2 ? 4 : 2;
                int activeTierReq = item.Active?.RequiredCount ?? 0;

                if (lastActiveSynergyTiers.TryGetValue(item.Def.Id, out int prevTier) && activeTierReq > prevTier)
                {
                    row.PulseTimer = 0.9f;
                }
                lastActiveSynergyTiers[item.Def.Id] = activeTierReq;

                Color accent = GetSynergyAccentColor(item.Def);
                row.Dot.color = activeTierReq > 0 ? accent : Quiet;
                row.BaseBgColor = activeTierReq >= 4
                    ? new Color32(58, 52, 28, 235)
                    : activeTierReq >= 2
                        ? new Color32(34, 62, 50, 235)
                        : new Color32(22, 36, 32, 220);
                if (row.PulseTimer <= 0f) row.Background.color = row.BaseBgColor;

                string tierTag = activeTierReq >= 4 ? "MAX" : activeTierReq >= 2 ? "2pc" : (item.Count == 1 ? "near" : "");
                row.Label.text = string.Format(CultureInfo.InvariantCulture, "{0}", item.Def.Name);
                row.Label.color = activeTierReq > 0 ? Pale : Quiet;
                row.Count.text = string.IsNullOrEmpty(tierTag)
                    ? string.Format(CultureInfo.InvariantCulture, "{0}/{1}", item.Count, nextReq)
                    : string.Format(CultureInfo.InvariantCulture, "{0}/{1} {2}", item.Count, nextReq, tierTag);
                row.Count.color = activeTierReq >= 4 ? Gold : activeTierReq >= 2 ? Green : item.Count == 1 ? Gold : Quiet;
            }

            RefreshSynergyTooltip();
        }

        private void RefreshSynergyTooltip()
        {
            RefreshSynergyRowHighlights();
            RefreshSynergyBoardHighlight();

            string targetId = hoveredSynergyId ?? pinnedSynergyId;
            if (string.IsNullOrEmpty(targetId) || latestSynergyEval == null || !synergyRailRoot.gameObject.activeSelf)
            {
                synergyTooltipRoot.gameObject.SetActive(false);
                return;
            }

            TrunkDuelSynergyDefinition def;
            if (!synergyById.TryGetValue(targetId, out def))
            {
                synergyTooltipRoot.gameObject.SetActive(false);
                return;
            }

            int count = def.Scope == TrunkDuelSynergyScope.Faction
                ? latestSynergyEval.FactionCounts[def.Faction.Value]
                : latestSynergyEval.ClassCounts[def.HeroClass.Value];

            synergyTooltipRoot.gameObject.SetActive(true);
            synergyTooltipRoot.SetAsLastSibling();
            string scopeLabel = def.Scope == TrunkDuelSynergyScope.Faction ? "Faction" : "Class";
            synergyTooltipTitle.text = string.Format(CultureInfo.InvariantCulture, "{0} ({1}) · {2} Unique", def.Name, scopeLabel, count);
            synergyTooltipTitle.color = GetSynergyAccentColor(def);

            synergyTooltipBuilder.Clear();
            for (int t = 0; t < def.Tiers.Count; t++)
            {
                if (t > 0)
                {
                    synergyTooltipBuilder.Append("\n\n");
                }

                TrunkDuelSynergyTier tier = def.Tiers[t];
                bool reached = count >= tier.RequiredCount;
                string state = reached ? "[ACTIVE]" : "[NEXT]";
                synergyTooltipBuilder.Append(state);
                synergyTooltipBuilder.Append(" (");
                synergyTooltipBuilder.Append(tier.RequiredCount);
                synergyTooltipBuilder.Append("): ");
                synergyTooltipBuilder.Append(tier.Summary);
            }
            synergyTooltipBody.text = synergyTooltipBuilder.ToString();
        }

        private void RefreshSynergyRowHighlights()
        {
            if (synergyRows == null)
            {
                return;
            }

            string activeId = hoveredSynergyId ?? pinnedSynergyId;
            for (int i = 0; i < synergyRows.Length; i++)
            {
                SynergyRowUi row = synergyRows[i];
                if (row.PulseTimer > 0f)
                {
                    continue;
                }

                bool selected = !string.IsNullOrEmpty(activeId) &&
                                string.Equals(row.SynergyId, activeId, StringComparison.Ordinal);
                row.Background.color = selected
                    ? Color.Lerp(row.BaseBgColor, row.Dot.color, 0.30f)
                    : row.BaseBgColor;
            }
        }

        private void RefreshSynergyBoardHighlight()
        {
            string activeId = hoveredSynergyId ?? pinnedSynergyId;
            TrunkDuelSynergyDefinition def = null;
            if (!string.IsNullOrEmpty(activeId) && synergyRailRoot.gameObject.activeSelf)
            {
                synergyById.TryGetValue(activeId, out def);
            }

            if (def == null)
            {
                ClearSynergyBoardHighlight();
                return;
            }

            hasActiveSynergyHighlight = false;
            synergyHighlightColor = GetSynergyAccentColor(def);
            Color initialColor = new Color(synergyHighlightColor.r, synergyHighlightColor.g, synergyHighlightColor.b, 0.92f);
            for (int i = 0; i < player.Length; i++)
            {
                int heroId = playerCellHeroIds[i];
                bool matches = false;
                if (heroId > 0)
                {
                    TrunkDuelHeroSpec spec;
                    if (TrunkDuelExtendedCatalog.TryGetHero(heroId, out spec))
                    {
                        matches = def.Scope == TrunkDuelSynergyScope.Faction
                            ? (def.Faction.HasValue && spec.Faction == def.Faction.Value)
                            : (def.HeroClass.HasValue && spec.HeroClass == def.HeroClass.Value);
                    }
                }

                synergyHighlightedCells[i] = matches;
                if (matches)
                {
                    hasActiveSynergyHighlight = true;
                    player[i].SynergyGlow.color = initialColor;
                    player[i].SynergyGlow.enabled = true;
                }
                else
                {
                    player[i].SynergyGlow.enabled = false;
                }
            }
        }

        private void ClearSynergyBoardHighlight()
        {
            hasActiveSynergyHighlight = false;
            for (int i = 0; i < player.Length; i++)
            {
                synergyHighlightedCells[i] = false;
                if (player[i] != null && player[i].SynergyGlow != null)
                {
                    player[i].SynergyGlow.enabled = false;
                }
            }
        }

        private void RenderCombatReport(TrunkDuelBattleReport report, bool victory, int starsEarned, string starChecklist)
        {
            combatReportRoot.gameObject.SetActive(true);
            string mvpText = report.Mvp != null
                ? string.Format(CultureInfo.InvariantCulture, "MVP: {0} ({1} dmg)", report.Mvp.Name, report.Mvp.DamageDealt)
                : "COMBAT REPORT";
            combatReportHeader.text = mvpText;
            combatReportHeader.color = victory ? Gold : Clay;
            combatReportChecklist.text = starChecklist ?? string.Empty;
            combatReportChecklist.color = starsEarned >= 3 ? Green : victory ? Gold : Clay;
            combatReportDiagnosis.text = report.Diagnosis;

            int peakDamage = 1;
            for (int i = 0; i < report.AllyReports.Count; i++)
            {
                if (report.AllyReports[i].DamageDealt > peakDamage)
                    peakDamage = report.AllyReports[i].DamageDealt;
            }

            float maxBarWidth = combatReportRoot.sizeDelta.x - 18f;
            for (int i = 0; i < reportBars.Length; i++)
            {
                ReportBarUi bar = reportBars[i];
                if (i >= report.AllyReports.Count)
                {
                    bar.Root.gameObject.SetActive(false);
                    continue;
                }

                TrunkDuelUnitCombatReport unit = report.AllyReports[i];
                bar.Root.gameObject.SetActive(true);
                string status = unit.Survived ? "OK" : "KO";
                string crown = i == 0 && unit.DamageDealt > 0 ? "★ " : "";
                bar.Name.text = string.Format(CultureInfo.InvariantCulture, "{0}{1} [{2}]", crown, unit.Name, status);
                bar.Name.color = unit.Survived ? Pale : Quiet;
                bar.Stats.text = string.Format(CultureInfo.InvariantCulture,
                    "{0} ({1:0.0}/s) · {2}K {3}C {4}S",
                    unit.DamageDealt, unit.Dps, unit.Kills, unit.CritCount, unit.SkillCasts);
                float ratio = Mathf.Clamp01((float)unit.DamageDealt / peakDamage);
                Vector2 sz = bar.Fill.rectTransform.sizeDelta;
                sz.x = Mathf.Max(4f, maxBarWidth * ratio);
                bar.Fill.rectTransform.sizeDelta = sz;
                bar.Fill.color = i == 0 ? Gold : unit.Survived ? Green : Clay;
            }
        }

        private static string BlessingText(DuelBlessing blessing)
        {
            string stats = blessing.BonusHealth > 0 && blessing.BonusDamage > 0 ?
                $"+{blessing.BonusHealth} HP  +{blessing.BonusDamage} damage" : blessing.BonusHealth > 0 ?
                $"+{blessing.BonusHealth} HP" : $"+{blessing.BonusDamage} damage";
            return $"{blessing.Name}  |  {stats}";
        }

        private static string ResultText(int winner, int seat) => winner < 0 ? "Draw" : winner == seat ? "Victory" : "Defeat";

        private static string StarText(int stars) => stars == 1 ? "1 star" : $"{stars} stars";

        internal static string FormatStarBadge(int stars)
        {
            int clamped = Mathf.Clamp(stars, 1, DuelBoard.MaxStars);
            return clamped switch
            {
                1 => "★",
                2 => "★★",
                3 => "★★★",
                _ => "★★★★"
            };
        }

        private string GetHeroName(int heroId)
        {
            if (heroes.TryGetValue(heroId, out DuelHero hero)) return hero.Name;
            if (TrunkDuelExtendedCatalog.TryGetHero(heroId, out TrunkDuelHeroSpec extended)) return extended.Name;
            return "Hero " + heroId;
        }

        private int GetHeroRange(int heroId)
        {
            if (heroes.TryGetValue(heroId, out DuelHero hero)) return hero.Range;
            if (TrunkDuelExtendedCatalog.TryGetHero(heroId, out TrunkDuelHeroSpec extended)) return extended.BaseRange;
            return 1;
        }

        private string GetHeroSkillShortName(int heroId)
        {
            if (TrunkDuelExtendedCatalog.TryGetHero(heroId, out TrunkDuelHeroSpec extended))
                return extended.ActiveSkill.Name;
            return "SKILL";
        }

        private Color GetHeroColor(int heroId)
        {
            if (heroColors.TryGetValue(heroId, out Color color)) return color;
            if (TrunkDuelExtendedCatalog.TryGetHero(heroId, out TrunkDuelHeroSpec extended))
            {
                return extended.Faction switch
                {
                    TrunkDuelFaction.Dawnwatch => new Color32(214, 168, 78, 255),
                    TrunkDuelFaction.Ironroot => new Color32(79, 162, 114, 255),
                    TrunkDuelFaction.Stormspire => new Color32(84, 149, 214, 255),
                    _ => new Color32(158, 102, 206, 255)
                };
            }
            return HeroColors[Math.Abs(heroId) % HeroColors.Length];
        }

        private static Color GetSynergyAccentColor(TrunkDuelSynergyDefinition def)
        {
            if (def.Scope == TrunkDuelSynergyScope.Faction && def.Faction.HasValue)
            {
                return def.Faction.Value switch
                {
                    TrunkDuelFaction.Dawnwatch => new Color32(214, 168, 78, 255),
                    TrunkDuelFaction.Ironroot => new Color32(79, 162, 114, 255),
                    TrunkDuelFaction.Stormspire => new Color32(84, 149, 214, 255),
                    _ => new Color32(158, 102, 206, 255)
                };
            }

            return def.HeroClass switch
            {
                TrunkDuelHeroClass.Vanguard => Green,
                TrunkDuelHeroClass.Marksman => Clay,
                TrunkDuelHeroClass.Arcanist => Cyan,
                _ => Gold
            };
        }

        private Sprite ResolveHeroPortrait(int heroId)
        {
            string key = ResolvePortraitResourceKey(heroId);
            if (string.IsNullOrEmpty(key)) return null;
            if (portraitCache.TryGetValue(key, out Sprite cached)) return cached;
            Sprite loaded = Resources.Load<Sprite>(key);
            portraitCache[key] = loaded;
            return loaded;
        }

        private static string ResolvePortraitResourceKey(int heroId)
        {
            if (TrunkDuelExtendedCatalog.TryGetHero(heroId, out TrunkDuelHeroSpec extended))
                return extended.PortraitResourceKey;
            if (LegacyHeroPortraitKeys.TryGetValue(heroId, out string legacyKey))
                return legacyKey;
            if (TrunkDuelExtendedCatalog.Heroes.Count > 0 && heroId > 0)
                return TrunkDuelExtendedCatalog.Heroes[(heroId - 1) % TrunkDuelExtendedCatalog.Heroes.Count].PortraitResourceKey;
            return null;
        }

        internal static string FormatUnitTraitTag(TrunkDuelHeroSpec hero)
        {
            if (hero == null)
            {
                return string.Empty;
            }

            string factionCode = hero.Faction switch
            {
                TrunkDuelFaction.Dawnwatch => "DW",
                TrunkDuelFaction.Ironroot => "IR",
                TrunkDuelFaction.Stormspire => "SS",
                _ => "VL"
            };
            string classCode = hero.HeroClass switch
            {
                TrunkDuelHeroClass.Vanguard => "VGD",
                TrunkDuelHeroClass.Marksman => "MRK",
                TrunkDuelHeroClass.Arcanist => "ARC",
                _ => "SUP"
            };
            return string.Format(CultureInfo.InvariantCulture, "{0}·{1}", factionCode, classCode);
        }

        private static Color GetFactionBadgeColor(TrunkDuelFaction faction) => faction switch
        {
            TrunkDuelFaction.Dawnwatch => new Color32(214, 168, 78, 255),
            TrunkDuelFaction.Ironroot => new Color32(79, 162, 114, 255),
            TrunkDuelFaction.Stormspire => new Color32(84, 149, 214, 255),
            _ => new Color32(158, 102, 206, 255)
        };

        private void SetCell(Cell cell, DuelPiece piece, Color background)
        {
            cell.Back.color = background;
            cell.Token.gameObject.SetActive(piece != null);
            if (piece == null) return;
            Color heroTint = GetHeroColor(piece.HeroId);
            cell.TokenBg.color = heroTint;
            Sprite portrait = ResolveHeroPortrait(piece.HeroId);
            if (portrait != null)
            {
                cell.PortraitFrame.color = PortraitBackdropColor;
                cell.Portrait.sprite = portrait;
                cell.Portrait.color = Color.white;
                cell.Portrait.enabled = true;
            }
            else
            {
                cell.PortraitFrame.color = heroTint;
                cell.Portrait.sprite = null;
                cell.Portrait.enabled = false;
            }

            if (TrunkDuelExtendedCatalog.TryGetHero(piece.HeroId, out TrunkDuelHeroSpec catalogHero))
            {
                Color factionColor = GetFactionBadgeColor(catalogHero.Faction);
                cell.TokenStripe.color = factionColor;
                cell.TraitBadge.gameObject.SetActive(true);
                cell.FactionPip.color = factionColor;
                cell.TraitTag.text = FormatUnitTraitTag(catalogHero);
                cell.TraitTag.color = Color.Lerp(factionColor, Pale, 0.35f);
            }
            else
            {
                cell.TokenStripe.color = DefaultTokenStripeColor;
                cell.TraitBadge.gameObject.SetActive(false);
            }

            cell.Hero.text = GetHeroName(piece.HeroId);
            cell.Stars.text = FormatStarBadge(piece.Stars);
            cell.Level.text = $"Lv {piece.Level} · {StarText(piece.Stars)}";
        }

        private Cell CreateCell(string name, int x, int y, Color color, Color teamColor)
        {
            Vector2 position = CellPosition(x, y);
            var rect = Place(field, name, position.x, position.y, slotSize, slotSize);
            var back = Paint(rect, color);
            back.raycastTarget = true;
            var mergeGlow = Paint(Place(rect, "Merge glow", 1, 1, slotSize - 2, slotSize - 2), MergeGlowColor);
            mergeGlow.enabled = false;
            var synergyGlow = Paint(Place(rect, "Synergy highlight", 1, 1, slotSize - 2, slotSize - 2), Cyan);
            synergyGlow.enabled = false;
            float tokenSize = slotSize - 10;
            var token = Place(rect, "Hero token", 5, 5, tokenSize, tokenSize);
            token.pivot = new Vector2(0.5f, 0.5f);
            token.anchoredPosition = new Vector2(5 + tokenSize * 0.5f, 5 + tokenSize * 0.5f);
            var tokenBg = Paint(token, Color.white);
            var portraitFrame = Paint(Place(token, "Portrait frame", -tokenSize * 0.5f + 2, -tokenSize * 0.5f + 2, tokenSize - 4, tokenSize - 4), PortraitBackdropColor);
            var portrait = Paint(Place(token, "Portrait", -tokenSize * 0.5f + 2, -tokenSize * 0.5f + 2, tokenSize - 4, tokenSize - 4), Color.white);
            portrait.preserveAspect = true;
            portrait.raycastTarget = false;
            var tokenStripe = Paint(Place(token, "Token stripe", -tokenSize * 0.5f, tokenSize * 0.5f - 4, tokenSize, 4), DefaultTokenStripeColor);
            Paint(Place(token, "Star badge", -tokenSize * 0.5f + 2, tokenSize * 0.5f - 16, tokenSize - 4, 12), StarBadgeColor);
            var stars = Label(token, "Hero stars", "", 11, Gold, new Rect(-tokenSize * 0.5f + 4, tokenSize * 0.5f - 16, tokenSize - 8, 12),
                FontStyle.Bold, TextAnchor.MiddleCenter);
            EnableBestFit(stars, 8, 11);
            var traitBadge = Place(token, "Trait badge", -tokenSize * 0.5f + 2, tokenSize * 0.5f - 28, tokenSize - 4, 12);
            Paint(traitBadge, TraitBadgeBgColor);
            var factionPip = Paint(Place(traitBadge, "Faction pip", 2, 2, 6, 8), Gold);
            var traitTag = Label(traitBadge, "Trait tag", "", 10, Pale, new Rect(10, 0, tokenSize - 16, 12),
                FontStyle.Bold, TextAnchor.MiddleCenter);
            EnableBestFit(traitTag, 7, 10);
            traitBadge.gameObject.SetActive(false);
            Paint(Place(token, "Health track", -tokenSize * 0.5f + 4, -tokenSize * 0.5f + 30, tokenSize - 8, 4), Background);
            Paint(Place(token, "Health bar", -tokenSize * 0.5f + 4, -tokenSize * 0.5f + 30, tokenSize - 8, 4), teamColor);
            Paint(Place(token, "Caption strip", -tokenSize * 0.5f + 2, -tokenSize * 0.5f + 2, tokenSize - 4, 28), CaptionStripColor);
            var hero = Label(token, "Hero name", "", 11, Pale, new Rect(-tokenSize * 0.5f + 4, -tokenSize * 0.5f + 16, tokenSize - 8, 14),
                FontStyle.Bold, TextAnchor.MiddleCenter);
            EnableBestFit(hero, 8, 11);
            var level = Label(token, "Hero level", "", 10, Quiet, new Rect(-tokenSize * 0.5f + 4, -tokenSize * 0.5f + 2, tokenSize - 8, 14),
                FontStyle.Bold, TextAnchor.MiddleCenter);
            EnableBestFit(level, 8, 10);
            token.gameObject.SetActive(false);
            return new Cell(rect, back, mergeGlow, synergyGlow, token, tokenBg, portraitFrame, portrait, tokenStripe, traitBadge,
                factionPip, traitTag, hero, stars, level);
        }

        private Fighter CreateFighter()
        {
            float size = slotSize - 6;
            var rect = Place(field, "Fighter", 0, 0, size, size);
            var border = Paint(rect, Green);
            var body = Paint(Place(rect, "Fighter body", 3, 3, size - 6, size - 6), PortraitBackdropColor);
            var portrait = Paint(Place(rect, "Portrait", 3, 3, size - 6, size - 6), Color.white);
            portrait.preserveAspect = true;
            portrait.raycastTarget = false;
            var hitFlash = Paint(Place(rect, "Hit flash", 3, 3, size - 6, size - 6), Color.white);
            hitFlash.enabled = false;
            Paint(Place(rect, "Health track", 5, size - 11, size - 10, 6), Background);
            var ghostBar = Paint(Place(rect, "Health ghost", 5, size - 11, size - 10, 6), GhostBarColor);
            var bar = Paint(Place(rect, "Health bar", 5, size - 11, size - 10, 6), Green);
            Paint(Place(rect, "Caption strip", 3, 3, size - 6, 30), CaptionStripColor);
            var name = Label(rect, "Fighter name", "", 12, Pale, new Rect(5, 16, size - 10, 16),
                FontStyle.Bold, TextAnchor.MiddleCenter);
            EnableBestFit(name, 8, 12);
            var stars = Label(rect, "Fighter stars", "", 11, Gold, new Rect(5, 3, size - 10, 14),
                FontStyle.Bold, TextAnchor.MiddleCenter);
            EnableBestFit(stars, 8, 11);
            rect.gameObject.SetActive(false);
            return new Fighter(rect, border, body, portrait, hitFlash, name, stars, bar, ghostBar);
        }

        private RectTransform CreateDragGhost(out Image frame, out Image portrait, out Text nameLabel, out Text starsLabel)
        {
            float size = (slotSize - 8f) * 1.06f;
            var rect = Place(root, "Drag Ghost", 0, 0, size, size);
            rect.pivot = new Vector2(0.5f, 0.5f);
            frame = Paint(rect, new Color(1f, 1f, 1f, 0.85f));
            var inner = Paint(Place(rect, "Inner", -size * 0.5f + 3, -size * 0.5f + 3, size - 6, size - 6),
                new Color(PortraitBackdropColor.r / 255f, PortraitBackdropColor.g / 255f, PortraitBackdropColor.b / 255f, 0.82f));
            inner.raycastTarget = false;
            portrait = Paint(Place(rect, "GhostPortrait", -size * 0.5f + 3, -size * 0.5f + 3, size - 6, size - 6), new Color(1f, 1f, 1f, 0.82f));
            portrait.preserveAspect = true;
            Paint(Place(rect, "GhostBadge", -size * 0.5f + 3, size * 0.5f - 20, size - 6, 17), new Color32(10, 16, 15, 200));
            starsLabel = Label(rect, "GhostStars", "", 11, Gold, new Rect(-size * 0.5f + 4, size * 0.5f - 20, size - 8, 17),
                FontStyle.Bold, TextAnchor.MiddleCenter);
            Paint(Place(rect, "GhostCaption", -size * 0.5f + 3, -size * 0.5f + 3, size - 6, 20), new Color32(10, 16, 15, 210));
            nameLabel = Label(rect, "GhostName", "", 11, Pale, new Rect(-size * 0.5f + 4, -size * 0.5f + 4, size - 8, 18),
                FontStyle.Bold, TextAnchor.MiddleCenter);
            EnableBestFit(nameLabel, 8, 11);
            return rect;
        }

        private RectTransform CreateSynergyRail(float width, float bottomY, float height, out SynergyRowUi[] rowsOut)
        {
            var rail = Place(root, "Live Synergy Rail", -632f, bottomY, width, height);
            Paint(rail, PanelDark);
            Paint(Place(rail, "Accent", 0, height - 3, width, 3), Gold);
            var headerText = Label(rail, "SynergyRailTitle", "LIVE SYNERGIES (4×4)", 12, Gold,
                new Rect(8, height - 24, width - 16, 20), FontStyle.Bold, TextAnchor.MiddleLeft);
            EnableBestFit(headerText, 9, 12);

            int count = TrunkDuelExtendedCatalog.Synergies.Count;
            rowsOut = new SynergyRowUi[count];
            float availableHeight = height - 30f;
            float rowHeight = Mathf.Floor((availableHeight - (count - 1) * 3f) / count);
            for (int i = 0; i < count; i++)
            {
                float y = height - 28f - (i + 1) * rowHeight - i * 3f;
                var rowRect = Place(rail, "SynergyRow_" + i, 6, y, width - 12, rowHeight);
                var bg = Paint(rowRect, new Color32(22, 36, 32, 220));
                bg.raycastTarget = true;
                var dot = Paint(Place(rowRect, "Dot", 5, rowHeight * 0.5f - 4, 8, 8), Quiet);
                var label = Label(rowRect, "Name", "", 12, Pale, new Rect(17, 0, width - 88, rowHeight),
                    FontStyle.Bold, TextAnchor.MiddleLeft);
                EnableBestFit(label, 9, 12);
                var countLabel = Label(rowRect, "Count", "", 11, Quiet, new Rect(width - 74, 0, 56, rowHeight),
                    FontStyle.Bold, TextAnchor.MiddleRight);
                EnableBestFit(countLabel, 8, 11);

                var rowUi = new SynergyRowUi(bg, dot, label, countLabel);
                rowsOut[i] = rowUi;

                var btn = rowRect.gameObject.AddComponent<Button>();
                btn.targetGraphic = bg;
                btn.transition = Selectable.Transition.None;
                btn.onClick.AddListener(() =>
                {
                    pinnedSynergyId = string.Equals(pinnedSynergyId, rowUi.SynergyId, StringComparison.Ordinal)
                        ? null
                        : rowUi.SynergyId;
                    RefreshSynergyTooltip();
                });

                var trigger = rowRect.gameObject.AddComponent<EventTrigger>();
                var enterEntry = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
                enterEntry.callback.AddListener(_ =>
                {
                    hoveredSynergyId = rowUi.SynergyId;
                    RefreshSynergyTooltip();
                });
                trigger.triggers.Add(enterEntry);

                var exitEntry = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
                exitEntry.callback.AddListener(_ =>
                {
                    if (string.Equals(hoveredSynergyId, rowUi.SynergyId, StringComparison.Ordinal))
                    {
                        hoveredSynergyId = null;
                        RefreshSynergyTooltip();
                    }
                });
                trigger.triggers.Add(exitEntry);
            }
            return rail;
        }

        private RectTransform CreateSynergyTooltip(float x, float y, out Text heading, out Text body)
        {
            var tip = Place(root, "Synergy Tooltip", x, y, 278f, 172f);
            Paint(tip, new Color32(14, 24, 21, 246));
            Paint(Place(tip, "TopBorder", 0, 169, 278, 3), Gold);
            heading = Label(tip, "TooltipTitle", "", 14, Gold, new Rect(10, 142, 258, 24), FontStyle.Bold, TextAnchor.MiddleLeft);
            EnableBestFit(heading, 11, 14);
            body = Label(tip, "TooltipBody", "", 12, Pale, new Rect(10, 8, 258, 130), FontStyle.Normal, TextAnchor.UpperLeft);
            body.horizontalOverflow = HorizontalWrapMode.Wrap;
            body.verticalOverflow = VerticalWrapMode.Truncate;
            return tip;
        }

        private RectTransform CreateCombatReportPanel(float x, float bottomY, float width, float height,
            out Text heading, out Text checklist, out Text diagnosis, out ReportBarUi[] barsOut)
        {
            var panel = Place(root, "Post Battle Report", x, bottomY, width, height);
            Paint(panel, PanelDark);
            Paint(Place(panel, "Accent", 0, height - 3, width, 3), Gold);

            heading = Label(panel, "ReportHeader", "COMBAT REPORT", 12, Gold,
                new Rect(8, height - 24, width - 16, 18), FontStyle.Bold, TextAnchor.MiddleLeft);
            EnableBestFit(heading, 9, 12);

            Paint(Place(panel, "ReportStarChecklistBg", 8, height - 56, width - 16, 30), new Color32(22, 38, 33, 235));
            checklist = Label(panel, "ReportStarChecklist", "", 10, Gold,
                new Rect(12, height - 55, width - 24, 28), FontStyle.Bold, TextAnchor.MiddleLeft);
            checklist.horizontalOverflow = HorizontalWrapMode.Wrap;
            checklist.verticalOverflow = VerticalWrapMode.Truncate;
            EnableBestFit(checklist, 7, 10);

            diagnosis = Label(panel, "ReportDiagnosis", "", 10, Quiet,
                new Rect(8, height - 88, width - 16, 30), FontStyle.Normal, TextAnchor.UpperLeft);
            diagnosis.horizontalOverflow = HorizontalWrapMode.Wrap;
            diagnosis.verticalOverflow = VerticalWrapMode.Truncate;
            EnableBestFit(diagnosis, 8, 10);

            const int maxRows = 6;
            barsOut = new ReportBarUi[maxRows];
            float available = height - 94f;
            float rowH = Mathf.Floor((available - (maxRows - 1) * 2f) / maxRows);
            for (int i = 0; i < maxRows; i++)
            {
                float y = height - 92f - (i + 1) * rowH - i * 2f;
                var rowRect = Place(panel, "ReportRow_" + i, 8, y, width - 16, rowH);
                var nameText = Label(rowRect, "UnitName", "", 11, Pale, new Rect(0, rowH - 14, width - 16, 13),
                    FontStyle.Bold, TextAnchor.MiddleLeft);
                EnableBestFit(nameText, 8, 11);
                var statsText = Label(rowRect, "UnitStats", "", 10, Quiet, new Rect(0, 7, width - 16, 12),
                    FontStyle.Normal, TextAnchor.MiddleLeft);
                EnableBestFit(statsText, 8, 10);
                Paint(Place(rowRect, "Track", 0, 1, width - 16, 5), Background);
                var fill = Paint(Place(rowRect, "Fill", 0, 1, width - 16, 5), Green);
                barsOut[i] = new ReportBarUi(rowRect, nameText, statsText, fill);
                rowRect.gameObject.SetActive(false);
            }
            return panel;
        }

        private void SpawnProjectile(Vector2 start, Vector2 end, Color color, float duration)
        {
            ProjectileFx fx = null;
            for (int i = 0; i < projectilePool.Count; i++)
            {
                if (!projectilePool[i].Active)
                {
                    fx = projectilePool[i];
                    break;
                }
            }

            if (fx == null)
            {
                var rect = Place(fxLayer, "ProjectileFx", 0, 0, 22f, 5f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                var img = Paint(rect, color);
                fx = new ProjectileFx(rect, img);
                projectilePool.Add(fx);
            }

            Vector2 delta = end - start;
            float angle = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;
            fx.Active = true;
            fx.StartPos = start;
            fx.EndPos = end;
            fx.Duration = duration;
            fx.Elapsed = 0f;
            fx.Image.color = color;
            fx.Rect.anchoredPosition = start;
            fx.Rect.localRotation = Quaternion.Euler(0f, 0f, angle);
            fx.Rect.gameObject.SetActive(true);
        }

        private void SpawnFloatingText(Vector2 pos, string content, Color color, int fontSize, float duration)
        {
            FloatingTextFx fx = null;
            for (int i = 0; i < floatingTextPool.Count; i++)
            {
                if (!floatingTextPool[i].Active)
                {
                    fx = floatingTextPool[i];
                    break;
                }
            }

            if (fx == null)
            {
                var text = Label(fxLayer, "FloatFx", "", fontSize, color, new Rect(0, 0, 150, 24),
                    FontStyle.Bold, TextAnchor.MiddleCenter);
                text.horizontalOverflow = HorizontalWrapMode.Overflow;
                text.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                fx = new FloatingTextFx(text.rectTransform, text);
                floatingTextPool.Add(fx);
            }

            fx.Active = true;
            fx.StartPos = pos;
            fx.BaseColor = color;
            fx.Duration = duration;
            fx.Elapsed = 0f;
            fx.Label.text = content;
            fx.Label.fontSize = fontSize;
            fx.Label.color = color;
            fx.Rect.anchoredPosition = pos;
            fx.Rect.localScale = Vector3.one;
            fx.Label.gameObject.SetActive(true);
        }

        private void SpawnBurstRing(Vector2 center, Color color, float startSize, float endSize, float duration)
        {
            BurstRingFx fx = null;
            for (int i = 0; i < burstRingPool.Count; i++)
            {
                if (!burstRingPool[i].Active)
                {
                    fx = burstRingPool[i];
                    break;
                }
            }

            if (fx == null)
            {
                var rect = Place(fxLayer, "BurstRingFx", 0, 0, startSize, startSize);
                rect.pivot = new Vector2(0.5f, 0.5f);
                var img = Paint(rect, color);
                fx = new BurstRingFx(rect, img);
                burstRingPool.Add(fx);
            }

            fx.Active = true;
            fx.BaseColor = color;
            fx.StartSize = startSize;
            fx.EndSize = endSize;
            fx.Duration = duration;
            fx.Elapsed = 0f;
            fx.Rect.anchoredPosition = center;
            fx.Rect.sizeDelta = new Vector2(startSize, startSize);
            fx.Image.color = new Color(color.r, color.g, color.b, 0.72f);
            fx.Rect.gameObject.SetActive(true);
        }

        private void ClearCombatFx()
        {
            for (int i = 0; i < projectilePool.Count; i++)
            {
                projectilePool[i].Active = false;
                projectilePool[i].Rect.gameObject.SetActive(false);
            }
            for (int i = 0; i < floatingTextPool.Count; i++)
            {
                floatingTextPool[i].Active = false;
                floatingTextPool[i].Label.gameObject.SetActive(false);
            }
            for (int i = 0; i < burstRingPool.Count; i++)
            {
                burstRingPool[i].Active = false;
                burstRingPool[i].Rect.gameObject.SetActive(false);
            }
        }

        private void ClearTransientFx()
        {
            ClearCombatFx();
            Array.Clear(cellBounceTimers, 0, cellBounceTimers.Length);
            Array.Clear(mergeCompatible, 0, mergeCompatible.Length);
            Array.Clear(playerCellHeroIds, 0, playerCellHeroIds.Length);
            ClearSynergyBoardHighlight();
        }

        private Vector2 CellPosition(int x, int y) => new Vector2(x * stride + 3, (rows - 1 - y) * stride + 3);

        private Vector2 CellCenterInField(int x, int y) => CellPosition(x, y) + new Vector2(slotSize * 0.5f, slotSize * 0.5f);

        private Button MakeButton(string name, string text, float x, float y, float width, Action action, Color color,
            out Text label, RectTransform parent = null, float height = 43f)
        {
            var rect = Place(parent ?? root, name, x, y, width, height);
            var body = Paint(rect, Color.white);
            body.raycastTarget = true;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = body;
            button.colors = new ColorBlock
            {
                colorMultiplier = 1, fadeDuration = .08f,
                normalColor = new Color32(49, 77, 65, 255), highlightedColor = new Color32(67, 106, 88, 255),
                selectedColor = new Color32(67, 106, 88, 255), pressedColor = new Color32(79, 127, 91, 255),
                disabledColor = new Color32(33, 53, 46, 255)
            };
            label = Label(rect, "Caption", text, 18, color, new Rect(4, 0, width - 8, height), FontStyle.Bold, TextAnchor.MiddleCenter);
            button.onClick.AddListener(() => action());
            return button;
        }

        private Text Label(RectTransform parent, string name, string content, int size, Color color, Rect bounds,
            FontStyle style = FontStyle.Normal, TextAnchor alignment = TextAnchor.MiddleLeft)
        {
            var text = Place(parent, name, bounds.x, bounds.y, bounds.width, bounds.height).gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.fontStyle = style;
            text.color = color;
            text.alignment = alignment;
            text.raycastTarget = false;
            text.text = content;
            return text;
        }

        private static void EnableBestFit(Text text, int minSize, int maxSize)
        {
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = minSize;
            text.resizeTextMaxSize = maxSize;
        }

        private static RectTransform Place(RectTransform parent, string name, float x, float y, float width, float height)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = parent.pivot;
            rect.pivot = Vector2.zero;
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);
            return rect;
        }

        private static RectTransform Stretch(RectTransform parent, string name)
        {
            var rect = Place(parent, name, 0, 0, 0, 0);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return rect;
        }

        private static Image Paint(RectTransform rect, Color color)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private sealed class Cell
        {
            internal readonly RectTransform Rect, Token, TraitBadge;
            internal readonly Image Back, MergeGlow, SynergyGlow, TokenBg, PortraitFrame, Portrait, TokenStripe, FactionPip;
            internal readonly Text TraitTag, Hero, Stars, Level;
            internal Button Selection { get; private set; }

            internal Cell(RectTransform rect, Image back, Image mergeGlow, Image synergyGlow, RectTransform token, Image tokenBg,
                Image portraitFrame, Image portrait, Image tokenStripe, RectTransform traitBadge, Image factionPip,
                Text traitTag, Text hero, Text stars, Text level)
            {
                Rect = rect; Back = back; MergeGlow = mergeGlow; SynergyGlow = synergyGlow; Token = token; TokenBg = tokenBg;
                PortraitFrame = portraitFrame; Portrait = portrait; TokenStripe = tokenStripe;
                TraitBadge = traitBadge; FactionPip = factionPip; TraitTag = traitTag;
                Hero = hero; Stars = stars; Level = level;
            }

            internal void BindPlayer(int index, Action<int, PointerEventData> begin, Action<PointerEventData> drag,
                Action<int, PointerEventData> enter, Action<PointerEventData> end, Action<int> select)
            {
                BindSelection(() => select(index));
                var events = Rect.gameObject.AddComponent<EventTrigger>();
                Add(EventTriggerType.BeginDrag, data => begin(index, data));
                Add(EventTriggerType.Drag, drag);
                Add(EventTriggerType.PointerEnter, data => enter(index, data));
                Add(EventTriggerType.EndDrag, end);

                void Add(EventTriggerType type, Action<PointerEventData> callback)
                {
                    var entry = new EventTrigger.Entry { eventID = type };
                    entry.callback.AddListener(data => callback((PointerEventData)data));
                    events.triggers.Add(entry);
                }
            }

            internal void BindEnemy(int index, Action<int> scout, Action<int> hover)
            {
                BindSelection(() => scout(index));
                if (hover == null)
                {
                    return;
                }

                var events = Rect.gameObject.AddComponent<EventTrigger>();
                var enterEntry = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
                enterEntry.callback.AddListener(_ => hover(index));
                events.triggers.Add(enterEntry);

                var exitEntry = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
                exitEntry.callback.AddListener(_ => hover(-1));
                events.triggers.Add(exitEntry);
            }

            internal void BindSelection(Action select)
            {
                Selection = Rect.gameObject.AddComponent<Button>();
                Selection.targetGraphic = Back;
                Selection.colors = new ColorBlock
                {
                    normalColor = Color.white, highlightedColor = new Color32(218, 233, 222, 255),
                    selectedColor = new Color32(185, 255, 211, 255), pressedColor = new Color32(174, 214, 187, 255),
                    disabledColor = Color.white, colorMultiplier = 1, fadeDuration = .08f
                };
                Selection.onClick.AddListener(() => select());
            }
        }

        private sealed class Fighter
        {
            internal readonly RectTransform Rect;
            internal readonly Image Border, Body, Portrait, HitFlash, Health, HealthGhost;
            internal readonly Text Name, Stars;
            internal bool Active;
            internal int UnitId = -1;
            internal Vector2 VisualPos;
            internal Vector2 TargetPos;
            internal Vector2 LungeOffset;
            internal float HitFlashTimer;
            internal Color HitFlashColor = Color.white;
            internal float DisplayedHealthRatio = 1f;
            internal float TargetHealthRatio = 1f;
            internal float GhostHealthRatio = 1f;
            internal float GhostDelayTimer;

            internal Fighter(RectTransform rect, Image border, Image body, Image portrait, Image hitFlash,
                Text name, Text stars, Image health, Image healthGhost)
            {
                Rect = rect; Border = border; Body = body; Portrait = portrait; HitFlash = hitFlash;
                Name = name; Stars = stars; Health = health; HealthGhost = healthGhost;
            }
        }

        private sealed class ProjectileFx
        {
            internal readonly RectTransform Rect;
            internal readonly Image Image;
            internal bool Active;
            internal Vector2 StartPos;
            internal Vector2 EndPos;
            internal float Elapsed;
            internal float Duration;

            internal ProjectileFx(RectTransform rect, Image image) { Rect = rect; Image = image; }
        }

        private sealed class FloatingTextFx
        {
            internal readonly RectTransform Rect;
            internal readonly Text Label;
            internal bool Active;
            internal Vector2 StartPos;
            internal Color BaseColor;
            internal float Elapsed;
            internal float Duration;

            internal FloatingTextFx(RectTransform rect, Text label) { Rect = rect; Label = label; }
        }

        private sealed class BurstRingFx
        {
            internal readonly RectTransform Rect;
            internal readonly Image Image;
            internal bool Active;
            internal Color BaseColor;
            internal float StartSize;
            internal float EndSize;
            internal float Elapsed;
            internal float Duration;

            internal BurstRingFx(RectTransform rect, Image image) { Rect = rect; Image = image; }
        }

        private sealed class SynergyRowUi
        {
            internal readonly Image Background;
            internal readonly Image Dot;
            internal readonly Text Label;
            internal readonly Text Count;
            internal string SynergyId = string.Empty;
            internal Color BaseBgColor;
            internal float PulseTimer;

            internal SynergyRowUi(Image background, Image dot, Text label, Text count)
            {
                Background = background; Dot = dot; Label = label; Count = count;
            }
        }

        private sealed class ReportBarUi
        {
            internal readonly RectTransform Root;
            internal readonly Text Name;
            internal readonly Text Stats;
            internal readonly Image Fill;

            internal ReportBarUi(RectTransform root, Text name, Text stats, Image fill)
            {
                Root = root; Name = name; Stats = stats; Fill = fill;
            }
        }
    }
}
