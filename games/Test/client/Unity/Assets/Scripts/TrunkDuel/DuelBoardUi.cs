using System;
using System.Collections.Generic;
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
        private static readonly Color Pale = new Color32(233, 244, 226, 255);
        private static readonly Color Quiet = new Color32(164, 189, 175, 255);
        private static readonly Color Green = new Color32(167, 226, 155, 255);
        private static readonly Color Clay = new Color32(234, 169, 129, 255);
        private static readonly Color Gold = new Color32(242, 210, 120, 255);
        private static readonly Color PlayerCell = new Color32(44, 71, 59, 255);
        private static readonly Color RivalCell = new Color32(77, 59, 48, 255);
        private static readonly Color[] HeroColors =
        {
            new Color32(89, 163, 119, 255), new Color32(194, 139, 80, 255), new Color32(122, 155, 207, 255)
        };
        private readonly Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        private readonly Dictionary<int, DuelHero> heroes = new Dictionary<int, DuelHero>();
        private readonly Dictionary<int, Color> heroColors = new Dictionary<int, Color>();
        private readonly RectTransform root, field;
        private readonly RectTransform supplemental;
        private readonly DuelRules rules;
        private int supplementalButtons;
        private readonly Text title, phase, timer, result, competitiveResult, competitiveProgress, playerLife, rivalLife, supplies, hint, summonLabel;
        private readonly Text selectedHero, sellLabel, activeBlessing;
        private readonly Text[] blessingLabels = new Text[2];
        private readonly Button[] blessingButtons = new Button[2];
        private readonly Image backdrop, header, controls, midline;
        private readonly Button readyButton;
        private readonly Text restartCaption;
        private readonly Text leaveCaption;
        private readonly Cell[] player, rival;
        private readonly Fighter[] fighters;
        private readonly int columns, rows;
        private readonly float stride, slotSize;

        internal DuelBoardUi(Transform owner, DuelRules rules, Action summon, Action ready, Action restart,
            Action leave, Action<int, PointerEventData> begin, Action<PointerEventData> drag,
            Action<int, PointerEventData> enter, Action<PointerEventData> end, Action<int> select, Action sell,
            Action<int> chooseBlessing)
        {
            this.rules = rules;
            columns = rules.Columns;
            rows = rules.Rows;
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
            header = Paint(Place(root, "Match header", -550, 245, 1100, 88), Panel);
            controls = Paint(Place(root, "Match controls", -550, -324, 1100, 102), Panel);
            Paint(Place(root, "Player border", -550, 245, 4, 88), Green);
            Paint(Place(root, "Opponent border", 546, 245, 4, 88), Clay);
            title = Label(root, "M001 Duel", "M001 Duel", 34, Pale, new Rect(-528, 281, 330, 43), FontStyle.Bold);
            phase = Label(root, "Round phase", "", 23, Quiet, new Rect(-528, 251, 450, 32));
            timer = Label(root, "Round timer", "", 38, Gold, new Rect(394, 263, 126, 50), FontStyle.Bold, TextAnchor.MiddleRight);
            playerLife = Label(root, "Your life", "", 25, Green, new Rect(-535, 197, 440, 48), FontStyle.Bold);
            rivalLife = Label(root, "Rival life", "", 25, Clay, new Rect(96, 197, 440, 48), FontStyle.Bold, TextAnchor.MiddleRight);
            result = Label(root, "Duel result", "", 36, Gold, new Rect(-216, 195, 432, 47), FontStyle.Bold, TextAnchor.MiddleCenter);
            competitiveResult = Label(root, "M001 Competitive Result", "", 19, Pale, new Rect(-260, 170, 520, 25),
                FontStyle.Bold, TextAnchor.MiddleCenter);
            competitiveProgress = Label(root, "M001 Competitive Result Progress", "", 16, Quiet, new Rect(-260, 149, 520, 21),
                FontStyle.Normal, TextAnchor.MiddleCenter);

            float fieldWidth = Mathf.Min(1040, (2 * columns) * 108);
            stride = Mathf.Min(fieldWidth / (2 * columns), 360f / rows);
            slotSize = stride - 6;
            field = Place(root, "Battlefield", -columns * stride, -14 - rows * stride / 2, 2 * columns * stride, rows * stride);
            midline = Paint(Place(root, "Midline", -1, -14 - rows * stride / 2, 2, rows * stride), Gold);
            int cellCount = columns * rows;
            player = new Cell[cellCount];
            rival = new Cell[cellCount];
            for (int i = 0; i < cellCount; i++)
            {
                int x = i % columns;
                int y = i / columns;
                player[i] = CreateCell("Your cell " + i, x, y, PlayerCell);
                rival[i] = CreateCell("Rival cell " + i, 2 * columns - 1 - x, y, RivalCell);
                player[i].BindPlayer(i, begin, drag, enter, end, select);
            }
            fighters = new Fighter[cellCount * 2];
            for (int i = 0; i < fighters.Length; i++) fighters[i] = CreateFighter();

            supplies = Label(root, "Food counter", "", 25, Gold, new Rect(-528, -264, 286, 34), FontStyle.Bold);
            selectedHero = Label(root, "Selected Hero", "", 16, Pale, new Rect(-528, -290, 292, 24));
            hint = Label(root, "Action feedback", "", 18, Quiet, new Rect(-528, -317, 1056, 27));
            SellButton = MakeButton("Sell Hero", "Sell hero", -400, -273, 160, sell, Gold, out sellLabel);
            sellLabel.name = "Sell Hero Caption";
            SummonButton = MakeButton("Summon", "Summon", -230, -273, 164, summon, Green, out summonLabel);
            readyButton = MakeButton("Ready", "Ready", -56, -273, 132, ready, Green, out _);
            RestartButton = MakeButton("Restart", "Restart", 86, -273, 130, restart, Pale, out restartCaption);
            MakeButton("Return to Showcase", "Back to Showcase", 226, -273, 302, leave, Pale, out leaveCaption);
            activeBlessing = Label(root, "Active Blessing", "", 18, Gold, new Rect(-65, 249, 425, 28),
                FontStyle.Bold, TextAnchor.MiddleCenter);
            for (int i = 0; i < blessingButtons.Length; ++i)
            {
                int option = i;
                string name = $"Blessing Option {i + 1}";
                blessingButtons[i] = MakeButton(name, "", -304 + i * 309, -225, 299, () => chooseBlessing(option), Gold,
                    out blessingLabels[i]);
                blessingLabels[i].name = name + " Caption";
                blessingLabels[i].fontSize = 16;
            }
            supplemental = Stretch(root, "Mode controls");
            supplemental.pivot = new Vector2(.5f, .5f);
            supplemental.offsetMin = supplemental.offsetMax = Vector2.zero;
            Show(false);
        }

        internal Button RestartButton { get; }
        internal Button SummonButton { get; }
        internal Button SellButton { get; }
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

        internal Button AddSupplementalButton(string name, string caption, Action action, bool shareLastSlot = false)
        {
            int slot = shareLastSlot ? supplementalButtons - 1 : supplementalButtons++;
            return MakeButton(name, caption, -166 + slot * 146, 281, 138, action, Pale, out _, supplemental);
        }

        internal Button AddTutorialPracticeButton(Action action) =>
            MakeButton("M098 Practice", "Practice M001", -166, 281, 168, action, Green, out _);

        internal void RenderTutorialControls(DuelTutorialSession tutorial, bool saving, bool saveFailed)
        {
            bool guided = tutorial != null;
            supplemental.gameObject.SetActive(!guided);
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
            restartCaption.text = "Retry";
            leaveCaption.text = "Back to chapters";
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
            var rect = Place(root, "Room code", -166, 245, 136, 33);
            var background = Paint(rect, Panel);
            background.raycastTarget = true;
            var field = rect.gameObject.AddComponent<InputField>();
            field.targetGraphic = background;
            field.characterLimit = 12;
            field.contentType = InputField.ContentType.Alphanumeric;
            field.textComponent = Label(rect, "Entered code", "", 18, Pale, new Rect(5, 0, 126, 33));
            field.placeholder = Label(rect, "Placeholder", "Room code", 18, Quiet, new Rect(5, 0, 126, 33));
            return field;
        }

        internal Button AddRoomButton(string name, int slot, Action action) =>
            MakeButton(name, name, -22 + slot * 143, 240, 135, action, Green, out _);

        internal void Show(bool visible) => root.gameObject.SetActive(visible);

        internal int CellAt(Vector2 screenPosition)
        {
            for (int i = 0; i < player.Length; i++)
                if (RectTransformUtility.RectangleContainsScreenPoint(player[i].Rect, screenPosition)) return i;
            return -1;
        }

        internal void Render(DuelSnapshot match, int seat, int source, int target, int selection, IReadOnlyList<int> preview,
            string feedback, bool canPrepare, bool canRestart, bool showPreparation)
        {
            bool preparing = match.Phase == DuelPhase.Preparing;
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
            RenderPreparation(yourSeat, selection, canPrepare, showPreparation);
            bool showFight = match.Fighters.Count > 0 && !preparing;
            for (int i = 0; i < player.Length; i++)
            {
                bool affected = false;
                foreach (int index in preview) affected |= index == i;
                Color highlight = PlayerCell;
                if (i == source) highlight = new Color32(69, 113, 94, 255);
                else if (i == target && DuelBoard.CanMerge(rules, yourSeat.Cells, source, target)) highlight = new Color32(68, 126, 86, 255);
                else if (affected) highlight = new Color32(129, 104, 48, 255);
                else if (i == selection) highlight = Gold;
                player[i].Selection.interactable = canPrepare && yourSeat.Cells[i] != null;
                SetCell(player[i], showFight ? null : yourSeat.Cells[i], highlight);
                SetCell(rival[i], showFight ? null : rivalSeat.Cells[i], RivalCell);
            }

            int shown = 0;
            if (showFight)
            {
                foreach (var unit in match.Fighters)
                {
                    if (unit.Health <= 0) continue;
                    var fighter = fighters[shown++];
                    Color team = unit.Seat == seat ? Green : Clay;
                    bool skill = match.Phase == DuelPhase.Fighting && unit.LastSkillTick >= 0 && match.FightTick - unit.LastSkillTick < 3;
                    bool attack = match.Phase == DuelPhase.Fighting && unit.LastAttackTick == match.FightTick;
                    fighter.Rect.gameObject.SetActive(true);
                    int x = seat == 0 ? unit.X : 2 * columns - 1 - unit.X;
                    fighter.Rect.anchoredPosition = CellPosition(x, unit.Y) + Vector2.one * 3;
                    fighter.Border.color = skill ? Gold : team;
                    fighter.Body.color = attack ? Color.Lerp(heroColors[unit.HeroId], Pale, .45f) : heroColors[unit.HeroId];
                    fighter.Name.text = heroes[unit.HeroId].Name;
                    fighter.Stars.text = skill ? "Skill" : StarText(unit.Stars);
                    Vector2 healthSize = fighter.Health.rectTransform.sizeDelta;
                    healthSize.x = (slotSize - 16) * ((float)unit.Health / unit.MaxHealth);
                    fighter.Health.rectTransform.sizeDelta = healthSize;
                    fighter.Health.color = team;
                }
            }
            for (int i = shown; i < fighters.Length; i++) fighters[i].Rect.gameObject.SetActive(false);
        }

        private void RenderPreparation(DuelSeatSnapshot seat, int selection, bool canPrepare, bool showPreparation)
        {
            var piece = selection < 0 ? null : seat.Cells[selection];
            SellButton.interactable = canPrepare && piece != null;
            sellLabel.text = piece == null ? "Sell hero" : $"Sell (+{DuelBoard.SellFood(piece)} food)";
            selectedHero.text = piece == null ? "" : $"Selected {heroes[piece.HeroId].Name}  |  {StarText(piece.Stars)}";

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

        private static string BlessingText(DuelBlessing blessing)
        {
            string stats = blessing.BonusHealth > 0 && blessing.BonusDamage > 0 ?
                $"+{blessing.BonusHealth} HP  +{blessing.BonusDamage} damage" : blessing.BonusHealth > 0 ?
                $"+{blessing.BonusHealth} HP" : $"+{blessing.BonusDamage} damage";
            return $"{blessing.Name}  |  {stats}";
        }

        private static string ResultText(int winner, int seat) => winner < 0 ? "Draw" : winner == seat ? "Victory" : "Defeat";

        private static string StarText(int stars) => stars == 1 ? "1 star" : $"{stars} stars";

        private void SetCell(Cell cell, DuelPiece piece, Color background)
        {
            cell.Back.color = background;
            cell.Token.gameObject.SetActive(piece != null);
            if (piece == null) return;
            cell.Token.GetComponent<Image>().color = heroColors[piece.HeroId];
            cell.Hero.text = heroes[piece.HeroId].Name;
            cell.Level.text = $"{StarText(piece.Stars)}  /  Lv {piece.Level}";
        }

        private Cell CreateCell(string name, int x, int y, Color color)
        {
            Vector2 position = CellPosition(x, y);
            var rect = Place(field, name, position.x, position.y, slotSize, slotSize);
            var back = Paint(rect, color);
            back.raycastTarget = true;
            var token = Place(rect, "Hero token", 5, 5, slotSize - 10, slotSize - 10);
            Paint(token, Color.white);
            Paint(Place(token, "Token stripe", 0, slotSize - 16, slotSize - 10, 6), new Color32(255, 255, 255, 82));
            var hero = Label(token, "Hero name", "", 16, Background, new Rect(3, slotSize / 2 - 6, slotSize - 16, 27),
                FontStyle.Bold, TextAnchor.MiddleCenter);
            var level = Label(token, "Hero level", "", 13, Background, new Rect(3, 5, slotSize - 16, 27), FontStyle.Bold, TextAnchor.MiddleCenter);
            token.gameObject.SetActive(false);
            return new Cell(rect, back, token, hero, level);
        }

        private Fighter CreateFighter()
        {
            float size = slotSize - 6;
            var rect = Place(field, "Fighter", 0, 0, size, size);
            var border = Paint(rect, Green);
            var body = Paint(Place(rect, "Fighter body", 3, 3, size - 6, size - 6), Color.white);
            var name = Label(rect, "Fighter name", "", 16, Background, new Rect(5, size / 2 - 5, size - 10, 25),
                FontStyle.Bold, TextAnchor.MiddleCenter);
            var stars = Label(rect, "Fighter stars", "", 13, Background, new Rect(5, 7, size - 10, 23), FontStyle.Bold, TextAnchor.MiddleCenter);
            Paint(Place(rect, "Health track", 5, size - 12, size - 10, 5), Background);
            var bar = Paint(Place(rect, "Health bar", 5, size - 12, size - 10, 5), Green);
            rect.gameObject.SetActive(false);
            return new Fighter(rect, border, body, name, stars, bar);
        }

        private Vector2 CellPosition(int x, int y) => new Vector2(x * stride + 3, (rows - 1 - y) * stride + 3);

        private Button MakeButton(string name, string text, float x, float y, float width, Action action, Color color,
            out Text label, RectTransform parent = null)
        {
            var rect = Place(parent ?? root, name, x, y, width, 43);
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
            label = Label(rect, "Caption", text, 19, color, new Rect(4, 0, width - 8, 43), FontStyle.Bold, TextAnchor.MiddleCenter);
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
            internal readonly RectTransform Rect, Token;
            internal readonly Image Back;
            internal readonly Text Hero, Level;
            internal Button Selection { get; private set; }

            internal Cell(RectTransform rect, Image back, RectTransform token, Text hero, Text level)
            { Rect = rect; Back = back; Token = token; Hero = hero; Level = level; }

            internal void BindPlayer(int index, Action<int, PointerEventData> begin, Action<PointerEventData> drag,
                Action<int, PointerEventData> enter, Action<PointerEventData> end, Action<int> select)
            {
                Selection = Rect.gameObject.AddComponent<Button>();
                Selection.targetGraphic = Back;
                Selection.colors = new ColorBlock
                {
                    normalColor = Color.white, highlightedColor = new Color32(218, 233, 222, 255),
                    selectedColor = new Color32(185, 255, 211, 255), pressedColor = new Color32(174, 214, 187, 255),
                    disabledColor = Color.white, colorMultiplier = 1, fadeDuration = .08f
                };
                Selection.onClick.AddListener(() => select(index));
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
        }

        private sealed class Fighter
        {
            internal readonly RectTransform Rect;
            internal readonly Image Border, Body, Health;
            internal readonly Text Name, Stars;

            internal Fighter(RectTransform rect, Image border, Image body, Text name, Text stars, Image health)
            { Rect = rect; Border = border; Body = body; Name = name; Stars = stars; Health = health; }
        }
    }
}
