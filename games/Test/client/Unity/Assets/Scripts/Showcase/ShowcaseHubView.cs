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
        private static readonly string[] Titles = { "Effect Library", "Rain Pass", "BBads Battle", "Dual-Mode Tournament", "Rain Pass Co-op", "Co-op Expedition", "M001 Duel" };
        private static readonly string[] Descriptions =
            { "Preview nine particle effects", "6 regions, 12 charms & Boss duels",
                "15-stage backpack shop & synergies", "Play two combat modes head-to-head",
                "Fight the Cedar Sentinel in co-op", "Clear a route, rest & push forward",
                "16 heroes, 24 relics & 16 stages" };
        private static readonly string[] CardIcons =
            { "Art/Generated/Charms/hearthstone_ward", "Art/Generated/Charms/iron_deflect_seal",
                "Art/Generated/bbads_chapter_banner", "Art/Generated/Charms/stormdraw_quiver",
                "Art/Generated/Charms/posture_breaker_crest", "Art/Generated/Charms/hearthstone_ward",
                "Art/Generated/Heroes/dawnwatch_paladin" };
        private static readonly Color32[] Accents =
            { new Color32(129, 174, 251, 255), new Color32(140, 225, 186, 255),
                new Color32(252, 195, 118, 255), new Color32(221, 159, 249, 255),
                new Color32(130, 216, 221, 255), new Color32(229, 172, 116, 255), new Color32(186, 225, 131, 255) };

        private readonly Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        private readonly RectTransform lobby, prompt;
        private readonly EventSystem input;
        private readonly UnitySelectionScope lobbySelection;
        private readonly Text status;
        private readonly Action cancelLoad, cancelReturn, goBack;
        private readonly Button quickMatch, tutorial;
        private GameObject focusBeforePrompt;
        private ShowcasePhase? previous;
        private bool promptWasVisible;

        internal readonly Canvas Canvas;
        internal readonly Button[] Cards = new Button[Titles.Length];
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
            Label(lobby, "Test Showcase", 46, Ink, new Rect(-466, 206, 930, 56), FontStyle.Bold);
            Label(lobby, "AwithGameFrame Boutique Demo  ·  F4 Perf HUD  ·  Keyboard / Mouse / Gamepad", 16, Muted, new Rect(-466, 176, 930, 26));
            for (int i = 0; i < Cards.Length; i++)
            {
                var route = (ShowcaseRoute)i;
                Cards[i] = MakeCard(i, Titles[i], Titles[i], Descriptions[i], Accents[i], CardIcons[i], () => enter(route));
            }
            quickMatch = MakeCard(Cards.Length, "M001 Quick Match", "Find Match", "Queue for local M001 matchmaking", Mint, "Art/Generated/Heroes/stormspire_voltknight", findMatch);
            tutorial = MakeCard(Cards.Length + 1, "M098 First Match", "First Match", "Learn M001 in a guided match", Accents[6], "Art/Generated/Heroes/dawnwatch_archer", startTutorial);
            var lobbyButtons = new Button[Cards.Length + 2];
            Array.Copy(Cards, lobbyButtons, Cards.Length);
            lobbyButtons[Cards.Length] = quickMatch;
            lobbyButtons[Cards.Length + 1] = tutorial;
            for (int i = 0; i < lobbyButtons.Length; ++i)
            {
                int peer = i ^ 1;
                int column = i % 2;
                int lastInColumn = lobbyButtons.Length - 1;
                if (lastInColumn % 2 != column) --lastInColumn;
                lobbyButtons[i].navigation = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnLeft = peer < lobbyButtons.Length ? lobbyButtons[peer] : quickMatch,
                    selectOnRight = peer < lobbyButtons.Length ? lobbyButtons[peer] : quickMatch,
                    selectOnUp = lobbyButtons[i >= 2 ? i - 2 : lastInColumn],
                    selectOnDown = lobbyButtons[i + 2 < lobbyButtons.Length ? i + 2 : column]
                };
            }
            status = Label(lobby, "", 20, Ink, new Rect(-464, -326, 706, 62));
            Cancel = MakeButton(lobby, "Cancel loading", "Cancel", new Rect(256, -318, 208, 50), cancel);
            Retry = MakeButton(lobby, "Retry transition", "Retry", new Rect(256, -318, 208, 50), retry);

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
                ShowcasePhase.Loading => $"Loading {Titles[(int)route]}…",
                ShowcasePhase.Returning => "Returning to the showcase…",
                ShowcasePhase.LoadFailed => $"Could not open {Titles[(int)route]}. Retry or choose another demo.",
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

        private Button MakeCard(int slot, string name, string title, string description, Color accentColor, string iconKey, Action action)
        {
            float left = slot % 2 == 0 ? -464 : 12;
            float bottom = 90 - (slot / 2) * 88;
            var card = MakeButton(lobby, name, "", new Rect(left, bottom, 452, 76), action);
            var rect = (RectTransform)card.transform;
            var accent = Fill(rect, "Accent", accentColor);
            accent.anchorMax = new Vector2(0, 1);
            accent.sizeDelta = new Vector2(5, 0);
            accent.GetComponent<Image>().raycastTarget = false;
            var sprite = string.IsNullOrEmpty(iconKey) ? null : Resources.Load<Sprite>(iconKey);
            float textLeft = -198;
            float textWidth = 392;
            if (sprite != null)
            {
                var thumb = Place(rect, "Artwork", new Rect(-212, -28, 56, 56));
                var thumbImage = thumb.gameObject.AddComponent<Image>();
                thumbImage.sprite = sprite;
                thumbImage.preserveAspect = true;
                thumbImage.raycastTarget = false;
                textLeft = -146;
                textWidth = 358;
            }
            Label(rect, title, 24, Ink, new Rect(textLeft, 2, textWidth, 32), FontStyle.Bold);
            Label(rect, description, 16, Muted, new Rect(textLeft, -28, textWidth, 26));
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
