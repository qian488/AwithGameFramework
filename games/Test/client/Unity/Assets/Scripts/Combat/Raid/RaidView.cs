using System;
using Test.Application.Combat;
using Test.Domain.Combat;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace Test.Client.Combat
{
    internal sealed class RaidView : IDisposable
    {
        private static readonly Color Ink = new Color32(237, 245, 247, 255);
        private static readonly Color Surface = new Color32(18, 34, 43, 243);
        private static readonly Color Mint = new Color32(147, 235, 194, 255);
        private static readonly Color Gold = new Color32(255, 211, 139, 255);
        private readonly Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        private readonly Text sword, bow, boss, help, title, body, primaryLabel, optionLabel;
        private readonly RectTransform modal;
        private readonly EventSystem events;
        private readonly InputActionAsset pointerActions;
        private Mouse menuMouse;
        private Button selected;
        private bool pointerInitialized;
        internal Button Option { get; }

        internal readonly Canvas Canvas;
        internal readonly Button Primary, Leave;

        internal RaidView(Transform owner, Action apply, Action leave, Action option)
        {
            var ui = new GameObject("Raid UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            ui.transform.SetParent(owner, false);
            Canvas = ui.GetComponent<Canvas>();
            Canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            Canvas.sortingOrder = 70;
            var scaler = ui.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            var root = (RectTransform)ui.transform;
            sword = Hud(root, "Sword HUD", new Vector2(0, 1), new Rect(24, -118, 278, 93), Mint);
            bow = Hud(root, "Bow HUD", Vector2.one, new Rect(-302, -118, 278, 93), Gold);
            boss = Hud(root, "Boss HUD", new Vector2(.5f, 1), new Rect(-228, -113, 456, 88), Ink);
            help = Hud(root, "Battle help", new Vector2(.5f, 0), new Rect(-352, 23, 704, 52), Ink);
            modal = Place(root, "Raid menu", new Vector2(.5f, .5f), new Rect(-292, -143, 584, 286));
            modal.gameObject.AddComponent<Image>().color = Surface;
            title = Label(modal, "Heading", new Rect(-258, 72, 516, 52), 32, Ink, FontStyle.Bold);
            body = Label(modal, "State", new Rect(-258, -59, 516, 131), 19, Ink, FontStyle.Normal);
            Primary = MakeButton(modal, "Raid primary action", new Rect(-258, -115, 249, 47), apply, out primaryLabel);
            Leave = MakeButton(modal, "Return to showcase", new Rect(9, -115, 249, 47), leave, out var exit);
            exit.text = "Back to Showcase";
            Option = MakeButton(modal, "Expedition option", new Rect(-258, -165, 516, 42), option, out optionLabel);
            Option.gameObject.SetActive(false);
            SizeMenu(false);

            var eventHost = new GameObject("Raid pointer input");
            eventHost.transform.SetParent(owner, false);
            eventHost.SetActive(false);
            events = eventHost.AddComponent<EventSystem>();
            var module = eventHost.AddComponent<InputSystemUIInputModule>();
            module.AssignDefaultActions();
            pointerActions = module.actionsAsset;
        }

        internal void Show(RaidSession session, RaidContent content, RaidDevices devices, bool mounted,
            bool saving, string saveIssue)
        {
            Option.gameObject.SetActive(false);
            SizeMenu(false);
            var state = session.State;
            sword.text = Actor("P1  ·  Sword", devices.Label(0), state.Sword, content.Balance);
            bow.text = Actor("P2  ·  Bow", devices.Label(1), state.Bow, content.Balance) +
                (state.ArrowsRemaining is int arrows ? $"\nArrows {arrows}" : "");
            string target = state.Target < 0 ? "" : $"    Target: P{state.Target + 1}";
            boss.text = $"{content.Map.Boss.Name}\nHealth {state.Boss.Vitality.Health}/{content.Balance.BossHealth}" +
                $"   •   Posture {state.Boss.Vitality.Posture}/{content.Balance.BossPosture}\n{state.Boss.Phase}{target}";
            help.text = state.RescueRemaining > 0
                ? $"Ally down   ·   Rescue {state.RescueProgress / 60f:0.0}/{content.Balance.RescueHold / 60f:0.0} s" +
                  $"   ·   {state.RescueRemaining / 60f:0.0} s left"
                : session.AwaitingNeutral && session.Phase == RaidPhase.Fighting ? "Release movement and attacks to continue" :
                "Move: WASD / Left stick   ·   Attack: LMB / RB   ·   Rescue: R / Y";
            bool menu = session.Phase != RaidPhase.Fighting;
            modal.gameObject.SetActive(menu);
            string best = session.BestTicks is int bestTicks ? $"Best time  {bestTicks / 60f:0.0} s" : "Best time  —";
            string seats = session.Device(0) == 0 && session.Device(1) == 0 ? "Waiting for P1 and P2." :
                session.Device(0) == 0 ? "Waiting for P1." : session.Device(1) == 0 ? "Waiting for P2." : "Release controls to continue.";
            title.text = session.Phase switch
            {
                RaidPhase.Lobby => "Cedar Grove Co-op",
                RaidPhase.Paused => "Raid Paused",
                RaidPhase.WaitingForDevices => "Reconnect a Device",
                RaidPhase.Result when state.Outcome == RaidOutcome.Victory => content.Map.Boss.Name + " Defeated",
                RaidPhase.Result => "Raid Failed",
                _ => ""
            };
            body.text = session.Phase switch
            {
                RaidPhase.Lobby => $"Press Enter or A to join, then again to ready.\nBackspace or B cancels readiness or frees the seat.\n\n" +
                    $"P1  {SeatStatus(0)}     ·     P2  {SeatStatus(1)}\n{best}",
                RaidPhase.Paused => "P1 controls this menu. Release gameplay controls before resuming.",
                RaidPhase.WaitingForDevices => $"{seats}\nOn an available device, press Enter or A to claim the missing seat.",
                RaidPhase.Result => $"{state.Tick / 60f:0.0} s   ·   Rescue {(state.RescueUsed ? "used" : "unused")}\n{best}\n" +
                    (saving ? "Saving…" : saveIssue ?? (session.Device(0) == 0 || session.Device(1) == 0 ? seats : "")),
                _ => ""
            };
            bool result = session.Phase == RaidPhase.Result;
            Primary.gameObject.SetActive(session.Phase == RaidPhase.Paused || result);
            bool retrySave = result && saveIssue != null && state.Outcome == RaidOutcome.Victory;
            Primary.interactable = !saving && (!result || retrySave || session.Device(0) != 0 && session.Device(1) != 0);
            primaryLabel.text = session.Phase == RaidPhase.Paused ? "Resume" : retrySave ? "Retry Save" : "Retry Battle";
            Leave.interactable = !saving;

            ActivateMenu(devices.PlayerOne == null && session.Phase == RaidPhase.Lobby ? Mouse.current : devices.PlayerOneMouse,
                mounted && menu);
            if (!menu) selected = null;
            else if (!Available(selected)) Select(Available(Primary) ? Primary : Leave);
            else if (events.isActiveAndEnabled && !events.alreadySelecting && events.currentSelectedGameObject == null)
                events.SetSelectedGameObject(selected.gameObject);

            string SeatStatus(int seat) => session.Device(seat) == 0 ? "Join" : session.Ready(seat) ? "Ready" : "Press to ready";
        }

        internal void ActivateMenu(Mouse mouse, bool visible)
        {
            if (!pointerInitialized || menuMouse != mouse)
            {
                pointerInitialized = true;
                menuMouse = mouse;
                pointerActions.devices = mouse == null ? Array.Empty<InputDevice>() : new InputDevice[] { mouse };
            }
            events.gameObject.SetActive(visible && (EventSystem.current == null || EventSystem.current == events));
        }

        internal void ShowExpedition(string heading, string details, string primary, string option, bool busy)
        {
            SizeMenu(option != null);
            modal.gameObject.SetActive(true);
            title.text = heading;
            body.text = details;
            Primary.gameObject.SetActive(primary != null);
            Primary.interactable = !busy;
            primaryLabel.text = primary;
            Option.gameObject.SetActive(option != null);
            Option.interactable = !busy;
            optionLabel.text = option;
            Leave.interactable = !busy;
            if (!Available(selected)) Select(Available(Primary) ? Primary : Available(Option) ? Option : Leave);
            else if (events.isActiveAndEnabled && !events.alreadySelecting && events.currentSelectedGameObject == null)
                events.SetSelectedGameObject(selected.gameObject);
        }

        private void SizeMenu(bool extended)
        {
            float height = extended ? 350 : 286;
            modal.sizeDelta = new Vector2(584, height);
            modal.anchoredPosition = new Vector2(-292, -height / 2);
        }

        internal void Navigate(int direction, bool confirm)
        {
            if (direction != 0)
            {
                var order = new[] { Primary, Leave, Option };
                int index = Array.IndexOf(order, selected);
                for (int steps = 1; steps <= order.Length; steps++)
                {
                    var next = order[(index + direction * steps + order.Length * 2) % order.Length];
                    if (!Available(next)) continue;
                    Select(next);
                    break;
                }
            }
            if (confirm && Available(selected)) selected.onClick.Invoke();
        }

        private static bool Available(Button button) => button != null && button.isActiveAndEnabled && button.IsInteractable();

        private void Select(Button button)
        {
            selected = button;
            if (events.isActiveAndEnabled && !events.alreadySelecting) events.SetSelectedGameObject(button.gameObject);
        }

        private static string Actor(string name, string device, RaidActor actor, RaidBalance balance) =>
            $"{name}   ·   {device}\n" + (actor.Vitality.Alive
                ? $"Health {actor.Vitality.Health}/{balance.Health}\nPosture {actor.Vitality.Posture}/{balance.Posture}"
                : "Downed");

        private Text Hud(RectTransform root, string name, Vector2 anchor, Rect bounds, Color ink)
        {
            var panel = Place(root, name, anchor, bounds);
            panel.gameObject.AddComponent<Image>().color = Surface;
            return Label(panel, name + " text", new Rect(-bounds.width / 2 + 12, -bounds.height / 2 + 4, bounds.width - 24, bounds.height - 8),
                18, ink, FontStyle.Normal, TextAnchor.MiddleCenter);
        }

        private Button MakeButton(RectTransform parent, string name, Rect bounds, Action action, out Text caption)
        {
            var rect = Place(parent, name, new Vector2(.5f, .5f), bounds);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = rect.gameObject.AddComponent<Image>();
            button.colors = new ColorBlock
            {
                normalColor = new Color32(44, 68, 77, 255), selectedColor = new Color32(64, 113, 109, 255),
                highlightedColor = new Color32(64, 91, 101, 255), pressedColor = new Color32(46, 117, 110, 255),
                disabledColor = new Color32(31, 45, 53, 255), colorMultiplier = 1
            };
            button.onClick.AddListener(() => action());
            caption = Label(rect, "Caption", new Rect(-bounds.width / 2, -bounds.height / 2, bounds.width, bounds.height),
                19, Ink, FontStyle.Bold, TextAnchor.MiddleCenter);
            return button;
        }

        private Text Label(RectTransform parent, string name, Rect bounds, int fontSize, Color ink, FontStyle style,
            TextAnchor alignment = TextAnchor.MiddleLeft)
        {
            var text = Place(parent, name, new Vector2(.5f, .5f), bounds).gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = fontSize;
            text.fontStyle = style;
            text.alignment = alignment;
            text.color = ink;
            text.raycastTarget = false;
            return text;
        }

        private static RectTransform Place(RectTransform parent, string name, Vector2 anchor, Rect bounds)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = Vector2.zero;
            rect.sizeDelta = bounds.size;
            rect.anchoredPosition = bounds.position;
            return rect;
        }

        public void Dispose()
        {
            if (events != null) events.gameObject.SetActive(false);
            if (Canvas != null) Canvas.gameObject.SetActive(false);
            if (pointerActions != null) UnityEngine.Object.Destroy(pointerActions);
        }
    }
}
