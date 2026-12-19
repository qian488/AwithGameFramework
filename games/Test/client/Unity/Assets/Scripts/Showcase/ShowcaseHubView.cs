using System;
using AwithGameFrame.Extensions.Presentation;
using AwithGameFrame.Unity.Presentation;
using Test.Application.Showcase;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Test.Client.Showcase
{
    internal sealed class ShowcaseHubView
    {
        private static readonly UiThemeTokens Theme = UiThemeTokens.CreateDefault();
        private static readonly Color Ink = Theme.TextPrimary.ToColor();
        private static readonly Color Muted = Theme.TextMuted.ToColor();
        private static readonly Color Night = Theme.CanvasBackground.ToColor();
        private static readonly Color Surface = Theme.PanelSurface.ToColor();
        private static readonly Color Mint = Theme.Accent.ToColor();
        private const int ColumnCount = 3;
        private static readonly (int Slot, string Title, string Description, string Badge, string Icon, Color32 Accent)[] RouteCards =
        {
            (9, "Effect Library", "Preview nine particle effects", "", "Art/Generated/Charms/hearthstone_ward", new Color32(129, 174, 251, 255)),
            (3, "Rain Pass Contract", "Take the Cedar Sentinel contract", "", "Art/Generated/Charms/iron_deflect_seal", new Color32(140, 225, 186, 255)),
            (1, "BBads Battle", "Build a bag to defend your base", "2D BACKPACK TD · 15 STAGES", "Art/Generated/bbads_chapter_banner", new Color32(252, 195, 118, 255)),
            (7, "Dual-Mode Tournament", "Play two modes head to head", "", "Art/Generated/Charms/stormdraw_quiver", new Color32(221, 159, 249, 255)),
            (4, "Rain Pass Co-op", "Fight the Cedar Sentinel together", "", "Art/Generated/Charms/posture_breaker_crest", new Color32(130, 216, 221, 255)),
            (6, "Co-op Expedition", "Fight, rest, and push on together", "", "Art/Generated/Charms/hearthstone_ward", new Color32(229, 172, 116, 255)),
            (2, "M001 Duel", "Merge heroes and build a team", "MERGE AUTOBATTLER · 16 STAGES", "Art/Generated/Heroes/dawnwatch_paladin", new Color32(186, 225, 131, 255)),
            (0, "Rain Pass Adventure", "Explore, parry, and counter", "3D PARRY ACTION · 6 ZONES", "Art/Generated/Charms/iron_deflect_seal", new Color32(140, 225, 186, 255))
        };

        private readonly Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        private readonly RectTransform lobby, prompt;
        private readonly EventSystem input;
        private readonly UnitySelectionScope lobbySelection;
        private readonly Text status;
        private readonly Action cancelLoad, cancelReturn, goBack;
        private readonly Button quickMatch, tutorial;
        private readonly Button[] allLobbyButtons;
        private readonly Image[] cardFocusBars;
        private readonly Color[] cardAccentColors;
        private GameObject focusBeforePrompt;
        private GameObject lastHighlighted;
        private ShowcasePhase? previous;
        private bool promptWasVisible;

        internal readonly Canvas Canvas;
        internal readonly Button[] Cards = new Button[RouteCards.Length];
        internal readonly Button Cancel, Back, Retry, Stay, Forfeit;
        internal Button Tutorial => tutorial;

        internal ShowcaseHubView(Transform owner, Action<ShowcaseRoute> enter, Action findMatch, Action startTutorial, Action cancel, Action back,
            Action retry, Action stay, Action forfeit)
        {
            cancelLoad = cancel;
            cancelReturn = stay;
            goBack = back;
            var canvas = new GameObject("Showcase UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler),
                typeof(GraphicRaycaster));
            canvas.transform.SetParent(owner, false);
            Canvas = canvas.GetComponent<Canvas>();
            Canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            Canvas.sortingOrder = 90;
            var scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            RectTransform root = (RectTransform)canvas.transform;
            lobby = Fill(root, "Lobby", Night);
            lobby.gameObject.AddComponent<UnitySafeAreaFitter>();
            Label(lobby, "Test Showcase", 42, Ink, new Rect(-546, 250, 480, 50), FontStyle.Bold);
            var controlsHint = Label(lobby, "Arrows / D-Pad: Select  |  Enter / A: Play  |  Esc / B: Back  |  F4: Perf",
                13, Muted, new Rect(-46, 258, 592, 28));
            controlsHint.alignment = TextAnchor.MiddleRight;
            Label(lobby, "Featured Boutique Demos", 16, Mint, new Rect(-546, 222, 420, 24), FontStyle.Bold);
            var divider = Place(lobby, "Section Divider", new Rect(-546, 92, 1092, 2));
            var dividerImg = divider.gameObject.AddComponent<Image>();
            dividerImg.color = new Color32(52, 72, 98, 170);
            dividerImg.raycastTarget = false;
            Label(lobby, "More to play", 18, Ink, new Rect(-546, 56, 1092, 28), FontStyle.Bold);
            var lobbyButtons = new Button[Cards.Length + 2];
            allLobbyButtons = lobbyButtons;
            cardFocusBars = new Image[lobbyButtons.Length];
            cardAccentColors = new Color[lobbyButtons.Length];
            for (int index = 0; index < RouteCards.Length; index++)
            {
                var route = (ShowcaseRoute)index;
                var definition = RouteCards[index];
                var card = MakeCard(definition.Slot, definition.Title, definition.Title, definition.Description, definition.Badge, definition.Accent,
                    definition.Icon, () => enter(route));
                Cards[index] = lobbyButtons[definition.Slot] = card;
            }
            quickMatch = lobbyButtons[8] = MakeCard(8, "M001 Quick Match", "Find Match", "Queue for a local M001 match", "",
                Mint, "Art/Generated/Heroes/stormspire_voltknight", findMatch);
            tutorial = lobbyButtons[5] = MakeCard(5, "M098 First Match", "First Match", "Learn M001 in a guided match", "",
                RouteCards[(int)ShowcaseRoute.TrunkDuel].Accent, "Art/Generated/Heroes/dawnwatch_archer", startTutorial);
            for (int slot = 0; slot < lobbyButtons.Length; ++slot)
            {
                int column = slot % ColumnCount;
                int rowStart = slot - column;
                int rowEnd = Math.Min(rowStart + ColumnCount, lobbyButtons.Length) - 1;
                int columnEnd = column + (lobbyButtons.Length - 1 - column) / ColumnCount * ColumnCount;
                lobbyButtons[slot].navigation = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnLeft = rowStart == rowEnd ? null : lobbyButtons[slot > rowStart ? slot - 1 : rowEnd],
                    selectOnRight = rowStart == rowEnd ? null : lobbyButtons[slot < rowEnd ? slot + 1 : rowStart],
                    selectOnUp = lobbyButtons[slot >= ColumnCount ? slot - ColumnCount : columnEnd],
                    selectOnDown = lobbyButtons[slot + ColumnCount < lobbyButtons.Length ? slot + ColumnCount : column]
                };
            }
            status = Label(lobby, "", 20, Ink, new Rect(-546, -326, 806, 62));
            Cancel = MakeButton(lobby, "Cancel loading", "Cancel", new Rect(338, -318, 208, 50), cancel);
            Retry = MakeButton(lobby, "Retry transition", "Retry", new Rect(338, -318, 208, 50), retry);

            Back = MakeButton(root, "Return to showcase", "Back to Showcase", new Rect(0, 0, 206, 44), back);
            RectTransform backRect = (RectTransform)Back.transform;
            backRect.anchorMin = backRect.anchorMax = new Vector2(1, 0);
            backRect.pivot = new Vector2(1, 0);
            backRect.anchoredPosition = new Vector2(-22, 22);
            prompt = Fill(root, "Confirm exit", new Color32(9, 15, 22, 200));
            var dialog = Place(prompt, "Confirmation", new Rect(-270, -118, 540, 236));
            dialog.gameObject.AddComponent<Image>().color = Surface;
            Label(dialog, "Leave tournament?", 30, Ink, new Rect(-232, 50, 464, 46), FontStyle.Bold);
            Label(dialog, "Leaving now forfeits the tournament.", 20, Muted, new Rect(-232, 4, 464, 40));
            Stay = MakeButton(dialog, "Stay in tournament", "Stay", new Rect(-232, -82, 220, 50), stay);
            Forfeit = MakeButton(dialog, "Confirm tournament exit", "Forfeit and Leave", new Rect(12, -82, 220, 50), forfeit);

            var eventHost = new GameObject("Showcase Input");
            eventHost.transform.SetParent(owner, false);
            input = eventHost.AddComponent<EventSystem>();
            eventHost.AddComponent<InputSystemUIInputModule>().AssignDefaultActions();
            lobbySelection = new UnitySelectionScope(lobby);
        }

        internal static string Title(ShowcaseRoute route) => RouteCards[(int)route].Title;

        internal void Show(ShowcasePhase phase, ShowcaseRoute route, bool allowBack, bool confirming)
        {
            bool inLobby = phase != ShowcasePhase.Playing;
            bool loading = phase == ShowcasePhase.Loading;
            bool error = phase is ShowcasePhase.LoadFailed or ShowcasePhase.ReturnFailed;
            bool selectable = phase is ShowcasePhase.Lobby or ShowcasePhase.LoadFailed;
            bool changingPhase = previous != phase;
            if (confirming && !promptWasVisible) focusBeforePrompt = EventSystem.current?.currentSelectedGameObject;

            lobby.gameObject.SetActive(inLobby);
            Back.gameObject.SetActive(allowBack && !inLobby && !confirming);
            prompt.gameObject.SetActive(confirming);
            Cancel.gameObject.SetActive(loading);
            Retry.gameObject.SetActive(error);
            foreach (var card in Cards) card.interactable = selectable;
            quickMatch.interactable = selectable;
            tutorial.interactable = selectable;
            status.text = phase switch
            {
                ShowcasePhase.Loading => $"Loading {Title(route)}…",
                ShowcasePhase.Returning => "Returning to the showcase…",
                ShowcasePhase.LoadFailed => $"Could not open {Title(route)}. Retry or choose another demo.",
                ShowcasePhase.ReturnFailed => "Could not finish closing the demo. Retry to return.",
                _ => ""
            };

            bool ownInput = inLobby || ((allowBack || confirming) && (EventSystem.current == null || EventSystem.current == input));
            SetInput(ownInput);
            if (confirming && !promptWasVisible) Select(Stay.gameObject);
            else if (!confirming && promptWasVisible && !inLobby)
            {
                var currentFocus = EventSystem.current?.currentSelectedGameObject;
                if (currentFocus == null || !currentFocus.activeInHierarchy)
                    Select(focusBeforePrompt != null && focusBeforePrompt.activeInHierarchy ? focusBeforePrompt :
                        Back.gameObject.activeSelf ? Back.gameObject : null);
                focusBeforePrompt = null;
            }
            else if (changingPhase && inLobby)
            {
                if (loading) Select(Cancel.gameObject);
                else if (error) Select(Retry.gameObject);
                else if (selectable)
                {
                    lobbySelection.Remember(Cards[(int)route]);
                    lobbySelection.Restore(input, Cards[(int)route], reset: true);
                }
                else Select(null);
            }
            else if (changingPhase && allowBack && EventSystem.current == input)
                Select(Back.gameObject);
            else if (selectable && input.isActiveAndEnabled && EventSystem.current == input &&
                     input.currentSelectedGameObject != null)
            {
                lobbySelection.Remember(input.currentSelectedGameObject.GetComponent<Selectable>());
            }

            previous = phase;
            promptWasVisible = confirming;
            UpdateFocusHighlight();
        }

        private void UpdateFocusHighlight()
        {
            var selected = input != null && input.isActiveAndEnabled ? input.currentSelectedGameObject : null;
            if (selected == lastHighlighted) return;
            lastHighlighted = selected;
            for (int i = 0; i < allLobbyButtons.Length; i++)
            {
                var bar = cardFocusBars[i];
                if (bar == null) continue;
                bool focused = allLobbyButtons[i] != null && allLobbyButtons[i].gameObject == selected;
                Color accent = cardAccentColors[i];
                bar.color = focused ? accent : new Color(accent.r, accent.g, accent.b, 0.14f);
            }
        }

        internal void UpdateInput(ShowcasePhase phase, ShowcaseRoute route, bool confirming)
        {
            if (HasCancelInput())
            {
                if (confirming) cancelReturn();
                else if (phase == ShowcasePhase.Loading) cancelLoad();
                else if (route != ShowcaseRoute.Tournament && Back.gameObject.activeSelf) goBack();
                return;
            }

            if ((phase == ShowcasePhase.Lobby || phase == ShowcasePhase.LoadFailed) &&
                input.isActiveAndEnabled && EventSystem.current == input &&
                input.currentSelectedGameObject == null && HasKeyboardOrGamepadNavigation())
            {
                lobbySelection.Restore(input, Cards[(int)route]);
            }
        }

        private static bool HasCancelInput()
        {
            foreach (var device in InputSystem.devices)
            {
                if (device is Keyboard kb && kb.escapeKey.wasPressedThisFrame) return true;
                if (device is Gamepad pad && pad.buttonEast.wasPressedThisFrame) return true;
            }
            return false;
        }

        private static bool HasKeyboardOrGamepadNavigation()
        {
            foreach (var device in InputSystem.devices)
            {
                if (device is Keyboard kb && (kb.tabKey.wasPressedThisFrame || kb.upArrowKey.wasPressedThisFrame ||
                    kb.downArrowKey.wasPressedThisFrame || kb.leftArrowKey.wasPressedThisFrame ||
                    kb.rightArrowKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame))
                    return true;

                if (device is Gamepad pad && (pad.dpad.up.wasPressedThisFrame || pad.dpad.down.wasPressedThisFrame ||
                    pad.dpad.left.wasPressedThisFrame || pad.dpad.right.wasPressedThisFrame ||
                    pad.buttonSouth.wasPressedThisFrame || pad.leftStick.ReadValue().sqrMagnitude > 0.25f))
                    return true;
            }
            return false;
        }

        internal void SuspendLobbyInput()
        {
            SetInput(false);
        }

        private void SetInput(bool enabled)
        {
            if (enabled == input.gameObject.activeSelf) return;
            if (!enabled && EventSystem.current == input) input.SetSelectedGameObject(null);
            input.gameObject.SetActive(enabled);
        }

        private static void Select(GameObject target) => EventSystem.current?.SetSelectedGameObject(target);

        private Button MakeCard(int slot, string name, string title, string description, string badge, Color accentColor, string iconKey, Action action)
        {
            int row = slot / ColumnCount;
            bool featured = row == 0;
            float left = -546 + slot % ColumnCount * 368;
            float bottom = featured ? 104 : -25 - (row - 1) * 82;
            float height = featured ? 112 : 70;
            var card = MakeButton(lobby, name, "", new Rect(left, bottom, 356, height), action);
            var rect = (RectTransform)card.transform;
            var accent = Fill(rect, "Accent", accentColor);
            accent.anchorMax = new Vector2(0, 1);
            accent.sizeDelta = new Vector2(5, 0);
            accent.GetComponent<Image>().raycastTarget = false;

            var focusBar = Fill(rect, "FocusBar", new Color(accentColor.r, accentColor.g, accentColor.b, 0.14f));
            focusBar.anchorMin = new Vector2(0, 0);
            focusBar.anchorMax = new Vector2(1, 0);
            focusBar.pivot = new Vector2(0.5f, 0);
            focusBar.offsetMin = Vector2.zero;
            focusBar.offsetMax = Vector2.zero;
            focusBar.sizeDelta = new Vector2(0, 3);
            var focusImage = focusBar.GetComponent<Image>();
            focusImage.raycastTarget = false;
            cardFocusBars[slot] = focusImage;
            cardAccentColors[slot] = accentColor;

            var sprite = string.IsNullOrEmpty(iconKey) ? null : Resources.Load<Sprite>(iconKey);
            float textLeft = -158;
            float textWidth = 320;
            if (sprite != null)
            {
                float size = featured ? 68 : 44;
                var thumb = Place(rect, "Artwork", new Rect(-164, -size / 2, size, size));
                var thumbImage = thumb.gameObject.AddComponent<Image>();
                thumbImage.sprite = sprite;
                thumbImage.preserveAspect = true;
                thumbImage.raycastTarget = false;
                textLeft = -154 + size;
                textWidth = 162 - textLeft;
            }
            if (featured && !string.IsNullOrEmpty(badge))
            {
                Label(rect, badge, 11, accentColor, new Rect(textLeft, 28, textWidth, 18), FontStyle.Bold);
                Label(rect, title, 21, Ink, new Rect(textLeft, -2, textWidth, 28), FontStyle.Bold);
                Label(rect, description, 14, Muted, new Rect(textLeft, -38, textWidth, 34));
            }
            else
            {
                Label(rect, title, featured ? 24 : 20, Ink, new Rect(textLeft, featured ? 5 : 1, textWidth, 30), FontStyle.Bold);
                Label(rect, description, 15, Muted, new Rect(textLeft, featured ? -34 : -32, textWidth, featured ? 38 : 32));
            }
            return card;
        }

        private Button MakeButton(RectTransform parent, string name, string caption, Rect bounds, Action action)
        {
            var rect = Place(parent, name, bounds);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = Color.white;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.colors = Theme.ToButtonColorBlock(fadeDuration: 0f);
            if (!string.IsNullOrEmpty(caption))
            {
                var text = Label(rect, caption, 19, Mint,
                    new Rect(-bounds.width / 2, -bounds.height / 2, bounds.width, bounds.height), FontStyle.Bold);
                text.alignment = TextAnchor.MiddleCenter;
            }
            button.onClick.AddListener(() => action());
            return button;
        }

        private Text Label(RectTransform parent, string value, int size, Color color, Rect bounds, FontStyle style = FontStyle.Normal)
        {
            var rect = Place(parent, "Label", bounds);
            var text = rect.gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.fontStyle = style;
            text.color = color;
            text.alignment = TextAnchor.MiddleLeft;
            text.raycastTarget = false;
            text.text = value;
            return text;
        }

        private static RectTransform Place(RectTransform parent, string name, Rect bounds)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
            rect.pivot = Vector2.zero;
            rect.sizeDelta = bounds.size;
            rect.anchoredPosition = bounds.position;
            return rect;
        }

        private static RectTransform Fill(RectTransform parent, string name, Color color)
        {
            var rect = Place(parent, name, default);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            rect.gameObject.AddComponent<Image>().color = color;
            return rect;
        }
    }
}
