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
        private static readonly Color Ink = new Color(0.95f, 0.92f, 0.86f, 1f);
        private static readonly Color Muted = new Color(0.72f, 0.75f, 0.78f, 1f);
        private static readonly Color Gold = new Color(0.92f, 0.72f, 0.36f, 1f);
        private static readonly Color Vermilion = new Color(0.84f, 0.28f, 0.22f, 1f);
        private static readonly Color Night = new Color(0.04f, 0.06f, 0.09f, 1f);
        private static readonly Color Surface = new Color(0.07f, 0.09f, 0.13f, 0.92f);
        private static readonly Color Mint = new Color(0.55f, 0.88f, 0.74f, 1f);

        private static readonly (int Slot, string Title, string Description, string Badge, string Icon, Color32 Accent)[] RouteCards =
        {
            (0, "Rain Pass Adventure", "6 mist-shrouded chapters · Deflect, Shadow Step & Boss Gauntlet", "FLAGSHIP CAMPAIGN  ·  3D PARRY ACTION", "Art/Generated/Charms/iron_deflect_seal", new Color32(236, 184, 92, 255)),
            (1, "Rain Pass Contract", "Hunt the Cedar Sentinel bounty contract", "", "Art/Generated/Charms/iron_deflect_seal", new Color32(140, 225, 186, 255)),
            (3, "Rain Pass Co-op", "Challenge the Cedar Sentinel with an ally", "", "Art/Generated/Charms/posture_breaker_crest", new Color32(118, 212, 224, 255)),
            (4, "Co-op Expedition", "Fight, rest at campfires, and advance together", "", "Art/Generated/Charms/hearthstone_ward", new Color32(232, 168, 108, 255)),
            (5, "Online PvP", "Duel a friend or server-hosted samurai bot", "", "Art/Generated/Charms/stormdraw_quiver", new Color32(214, 152, 245, 255)),
            (2, "Routes and Trials", "Original rainy pass, trials & boss duels", "", "Art/Generated/Charms/posture_breaker_crest", new Color32(124, 174, 242, 255))
        };

        private readonly Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        private readonly RectTransform lobby, prompt;
        private readonly EventSystem input;
        private readonly UnitySelectionScope lobbySelection;
        private readonly Text status;
        private readonly Action cancelLoad, cancelReturn, goBack;
        private readonly Button[] allLobbyButtons;
        private readonly Image[] cardFocusBars;
        private readonly Image[] cardBackgrounds;
        private readonly Color[] cardAccentColors;
        private GameObject focusBeforePrompt;
        private GameObject lastHighlighted;
        private ShowcasePhase? previous;
        private bool promptWasVisible;

        internal readonly Canvas Canvas;
        internal readonly Button[] Cards = new Button[RouteCards.Length];
        internal readonly Button Cancel, Back, Retry, Stay, Forfeit;

        internal ShowcaseHubView(Transform owner, Action<ShowcaseRoute> enter, Action cancel, Action back,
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

            // Full-bleed Sekiro / Ghost of Tsushima atmospheric lobby key art
            var keyArtTex = Resources.Load<Texture2D>("Art/Generated/rainpass_lobby_keyart");
            if (keyArtTex != null)
            {
                var artRect = Place(lobby, "Lobby Key Art", default);
                artRect.anchorMin = Vector2.zero;
                artRect.anchorMax = Vector2.one;
                artRect.offsetMin = artRect.offsetMax = Vector2.zero;
                var raw = artRect.gameObject.AddComponent<RawImage>();
                raw.texture = keyArtTex;
                raw.raycastTarget = false;
                // Slight horizontal crop compensation to fill 16:9 from 3:2 smoothly
                raw.uvRect = new Rect(0f, 0.06f, 1f, 0.88f);

                // Left sumi-e ink gradient scrim so left menu reads razor-sharp while right ronin shines
                var scrimRect = Place(lobby, "Ink Scrim", default);
                scrimRect.anchorMin = Vector2.zero;
                scrimRect.anchorMax = Vector2.one;
                scrimRect.offsetMin = scrimRect.offsetMax = Vector2.zero;
                var scrim = scrimRect.gameObject.AddComponent<RawImage>();
                scrim.texture = CreateLeftScrimTexture();
                scrim.raycastTarget = false;
            }

            // Top-left calligraphy title block
            var crimsonRule = Place(lobby, "Title Accent Rule", new Rect(-584, 244, 4, 72));
            var crimsonRuleImg = crimsonRule.gameObject.AddComponent<Image>();
            crimsonRuleImg.color = Vermilion;
            crimsonRuleImg.raycastTarget = false;

            Label(lobby, "RAIN PASS", 44, Ink, new Rect(-568, 266, 460, 52), FontStyle.Bold);
            Label(lobby, "BLADE OF THE MIST  ·  3D PARRY ACTION", 12, Gold, new Rect(-566, 242, 460, 22), FontStyle.Bold);

            // Subtle bottom-right controls strip
            var hintBg = Place(lobby, "Controls Strip", new Rect(156, -342, 446, 28));
            var hintImg = hintBg.gameObject.AddComponent<Image>();
            hintImg.color = new Color(0.03f, 0.05f, 0.08f, 0.68f);
            hintImg.raycastTarget = false;
            var controlsHint = Label(hintBg, "Arrows / D-Pad: Select  |  Enter / A: Play  |  Esc: Back  |  F4: Perf",
                12, Muted, new Rect(-216, -14, 432, 28));
            controlsHint.alignment = TextAnchor.MiddleCenter;

            // Section labels inside left column
            Label(lobby, "SOLO CAMPAIGN", 12, Gold, new Rect(-584, 206, 460, 20), FontStyle.Bold);
            var divider = Place(lobby, "Section Divider", new Rect(-584, -42, 480, 1));
            var dividerImg = divider.gameObject.AddComponent<Image>();
            dividerImg.color = new Color(0.92f, 0.72f, 0.36f, 0.42f);
            dividerImg.raycastTarget = false;
            Label(lobby, "CO-OP & DUELS", 12, Gold, new Rect(-584, -66, 460, 20), FontStyle.Bold);

            var lobbyButtons = new Button[Cards.Length];
            allLobbyButtons = lobbyButtons;
            cardFocusBars = new Image[lobbyButtons.Length];
            cardBackgrounds = new Image[lobbyButtons.Length];
            cardAccentColors = new Color[lobbyButtons.Length];
            for (int index = 0; index < RouteCards.Length; index++)
            {
                var route = (ShowcaseRoute)index;
                var definition = RouteCards[index];
                var card = MakeCard(definition.Slot, definition.Title, definition.Title, definition.Description, definition.Badge, definition.Accent,
                    definition.Icon, () => enter(route));
                Cards[index] = lobbyButtons[definition.Slot] = card;
            }
            for (int slot = 0; slot < lobbyButtons.Length; ++slot)
            {
                int prevSlot = (slot - 1 + lobbyButtons.Length) % lobbyButtons.Length;
                int nextSlot = (slot + 1) % lobbyButtons.Length;
                lobbyButtons[slot].navigation = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnUp = lobbyButtons[prevSlot],
                    selectOnDown = lobbyButtons[nextSlot],
                    selectOnLeft = lobbyButtons[prevSlot],
                    selectOnRight = lobbyButtons[nextSlot]
                };
            }

            status = Label(lobby, "", 17, Ink, new Rect(-584, -342, 520, 40));
            Cancel = MakeButton(lobby, "Cancel loading", "Cancel", new Rect(-60, -342, 168, 42), cancel);
            Retry = MakeButton(lobby, "Retry transition", "Retry", new Rect(-60, -342, 168, 42), retry);

            Back = MakeButton(root, "Return to showcase", "Back to Showcase", new Rect(0, 0, 206, 44), back);
            RectTransform backRect = (RectTransform)Back.transform;
            backRect.anchorMin = backRect.anchorMax = new Vector2(1, 0);
            backRect.pivot = new Vector2(1, 0);
            backRect.anchoredPosition = new Vector2(-22, 22);
            prompt = Fill(root, "Confirm exit", new Color32(7, 10, 16, 210));
            var dialog = Place(prompt, "Confirmation", new Rect(-270, -118, 540, 236));
            dialog.gameObject.AddComponent<Image>().color = Surface;
            Label(dialog, "Leave the duel?", 30, Ink, new Rect(-232, 50, 464, 46), FontStyle.Bold);
            Label(dialog, "Leaving now forfeits the duel.", 20, Muted, new Rect(-232, 4, 464, 40));
            Stay = MakeButton(dialog, "Stay in duel", "Stay", new Rect(-232, -82, 220, 50), stay);
            Forfeit = MakeButton(dialog, "Confirm duel exit", "Forfeit and Leave", new Rect(12, -82, 220, 50), forfeit);

            var eventHost = new GameObject("Showcase Input");
            eventHost.transform.SetParent(owner, false);
            input = eventHost.AddComponent<EventSystem>();
            eventHost.AddComponent<InputSystemUIInputModule>().AssignDefaultActions();
            lobbySelection = new UnitySelectionScope(lobby);
        }

        private static Texture2D CreateLeftScrimTexture()
        {
            const int w = 128;
            var tex = new Texture2D(w, 1, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };
            var cols = new Color32[w];
            for (int x = 0; x < w; x++)
            {
                float t = (float)x / (w - 1);
                // Strong dark ink wash on left 0..0.44, smoothly clearing across 0.44..0.72 so right artwork shines
                float a = t < 0.40f ? 0.86f : Mathf.Lerp(0.86f, 0.08f, Mathf.SmoothStep(0f, 1f, (t - 0.40f) / 0.36f));
                cols[x] = new Color32(7, 10, 15, (byte)Mathf.Clamp(Mathf.RoundToInt(a * 255f), 0, 255));
            }
            tex.SetPixels32(cols);
            tex.Apply(false, true);
            return tex;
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
                var bg = cardBackgrounds[i];
                bool focused = allLobbyButtons[i] != null && allLobbyButtons[i].gameObject == selected;
                Color accent = cardAccentColors[i];
                if (bar != null)
                    bar.color = focused ? accent : new Color(accent.r, accent.g, accent.b, 0.20f);
                if (bg != null)
                    bg.color = focused ? new Color(0.14f, 0.17f, 0.22f, 0.92f) : new Color(0.06f, 0.08f, 0.12f, 0.80f);
            }
        }

        internal void UpdateInput(ShowcasePhase phase, ShowcaseRoute route, bool confirming)
        {
            if (HasCancelInput())
            {
                if (confirming) cancelReturn();
                else if (phase == ShowcasePhase.Loading) cancelLoad();
                else if (route != ShowcaseRoute.OnlinePvp && Back.gameObject.activeSelf) goBack();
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
            // Left-hand vertical cinematic Sekiro menu stack leaving the right artwork clear
            bool featured = slot == 0;
            float left = -584f;
            float width = 480f;
            float height = featured ? 92f : 60f;
            float bottom = slot switch
            {
                0 => 106f,
                1 => 36f,
                2 => -32f,
                3 => -136f,
                4 => -204f,
                _ => -272f
            };
            var card = MakeButton(lobby, name, "", new Rect(left, bottom, width, height), action);
            var bgImage = card.GetComponent<Image>();
            bgImage.color = new Color(0.06f, 0.08f, 0.12f, 0.80f);
            cardBackgrounds[slot] = bgImage;

            var rect = (RectTransform)card.transform;
            var accent = Fill(rect, "Accent", accentColor);
            accent.anchorMax = new Vector2(0, 1);
            accent.sizeDelta = new Vector2(featured ? 5 : 3, 0);
            accent.GetComponent<Image>().raycastTarget = false;

            var focusBar = Fill(rect, "FocusBar", new Color(accentColor.r, accentColor.g, accentColor.b, 0.20f));
            focusBar.anchorMin = new Vector2(0, 0);
            focusBar.anchorMax = new Vector2(1, 0);
            focusBar.pivot = new Vector2(0.5f, 0);
            focusBar.offsetMin = Vector2.zero;
            focusBar.offsetMax = Vector2.zero;
            focusBar.sizeDelta = new Vector2(0, 2);
            var focusImage = focusBar.GetComponent<Image>();
            focusImage.raycastTarget = false;
            cardFocusBars[slot] = focusImage;
            cardAccentColors[slot] = accentColor;

            var sprite = string.IsNullOrEmpty(iconKey) ? null : Resources.Load<Sprite>(iconKey);
            float textLeft = -224f;
            float textWidth = 446f;
            if (sprite != null)
            {
                float size = featured ? 56f : 38f;
                var thumb = Place(rect, "Artwork", new Rect(-224f, -size / 2f, size, size));
                var thumbImage = thumb.gameObject.AddComponent<Image>();
                thumbImage.sprite = sprite;
                thumbImage.preserveAspect = true;
                thumbImage.raycastTarget = false;
                textLeft = -214f + size;
                textWidth = 224f - textLeft;
            }
            if (featured && !string.IsNullOrEmpty(badge))
            {
                Label(rect, badge, 10, accentColor, new Rect(textLeft, 22, textWidth, 16), FontStyle.Bold);
                Label(rect, title, 21, Ink, new Rect(textLeft, -6, textWidth, 28), FontStyle.Bold);
                Label(rect, description, 12, Muted, new Rect(textLeft, -34, textWidth, 24));
            }
            else
            {
                Label(rect, title, 18, Ink, new Rect(textLeft, 1, textWidth, 24), FontStyle.Bold);
                Label(rect, description, 12, Muted, new Rect(textLeft, -24, textWidth, 22));
            }
            return card;
        }

        private Button MakeButton(RectTransform parent, string name, string caption, Rect bounds, Action action)
        {
            var rect = Place(parent, name, bounds);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = new Color(0.08f, 0.10f, 0.14f, 0.88f);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.18f, 1.14f, 1.06f, 1f);
            colors.selectedColor = new Color(1.22f, 1.16f, 1.04f, 1f);
            colors.pressedColor = new Color(0.85f, 0.82f, 0.78f, 1f);
            colors.fadeDuration = 0.05f;
            button.colors = colors;
            if (!string.IsNullOrEmpty(caption))
            {
                var text = Label(rect, caption, 17, Gold,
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
