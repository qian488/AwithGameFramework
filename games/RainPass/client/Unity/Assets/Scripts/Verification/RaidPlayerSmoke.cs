using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AwithGameFrame.Gameplay.Input;
using Test.Application.Combat;
using Test.Application.Showcase;
using Test.Client.Showcase;
using Test.Domain.Combat;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.Users;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using static Test.Client.Showcase.ShowcasePlayerSmoke;
using InputActionPhase = AwithGameFrame.Gameplay.Input.InputActionPhase;
using PlaneVector = System.Numerics.Vector2;

namespace Test.Client.Combat
{
    internal static class RaidPlayerSmoke
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Start()
        {
            string output = RainPassCamp.Argument("-raid-smoke");
            if (!UnityEngine.Application.isEditor && !string.IsNullOrEmpty(output)) _ = RunAsync(output);
        }

        private static async Task RunAsync(string output)
        {
            var report = new Report { unity = UnityEngine.Application.unityVersion };
            Keyboard keyboard = null;
            Gamepad firstPad = null, secondPad = null, replacement = null;
            try
            {
                UnityEngine.Application.runInBackground = true;
                QualitySettings.vSyncCount = 0;
                UnityEngine.Application.targetFrameRate = 60;
                var hub = await ReadyAsync();
                var raid = await EnterAsync(hub);
                if (int.TryParse(RainPassCamp.Argument("-raid-best"), out int best))
                {
                    Need(raid.Session.BestTicks == best, "Saved best time after process restart");
                    report.bestTicks = best;
                    report.passed = true;
                    return;
                }

                keyboard = InputSystem.AddDevice<Keyboard>();
                firstPad = InputSystem.AddDevice<Gamepad>();
                secondPad = InputSystem.AddDevice<Gamepad>();
                replacement = InputSystem.AddDevice<Gamepad>();
                int usersBefore = InputUser.all.Count;
                await PressKey(keyboard, Key.Enter);
                await Pad(firstPad, GamepadButton.South);
                Need(raid.Session.Device(0) == keyboard.deviceId && raid.Session.Device(1) == firstPad.deviceId, "Mixed device seats");
                await PressKey(keyboard, Key.Enter);
                await Pad(firstPad, GamepadButton.South);
                await WaitAsync(() => raid.Session.Phase == RaidPhase.Fighting && !raid.Session.AwaitingNeutral, "Mixed device start");
                PlaneVector swordStart = raid.Session.State.Sword.Position, bowStart = raid.Session.State.Bow.Position;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.D, Key.K));
                Queue(firstPad, new PlaneVector(-.75f, 0));
                await WaitAsync(() => raid.Session.State.Sword.Position.X > swordStart.X + .08f &&
                    raid.Session.State.Bow.Position.X < bowStart.X - .08f, "Concurrent independent movement");
                Need(raid.Session.State.Sword.Guarding && !raid.Session.State.Bow.Guarding, "Independent guard");
                report.mixedDevices = true;

                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Escape));
                Queue(firstPad, default, GamepadButton.RightShoulder);
                await WaitAsync(() => raid.Session.Phase == RaidPhase.Paused, "P1 pause");
                await Pad(secondPad, GamepadButton.South);
                Need(raid.Session.Phase == RaidPhase.Paused, "Unpaired device cannot submit the shared menu");
                Queue(firstPad, default, GamepadButton.South, GamepadButton.RightShoulder);
                await Frames();
                Need(raid.Session.Phase == RaidPhase.Paused, "P2 cannot submit the shared menu");
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                await Frames();
                await PressKey(keyboard, Key.Enter);
                int pausedAt = raid.Session.State.Tick;
                await Frames(5);
                Need(raid.Session.Phase == RaidPhase.Fighting && raid.Session.AwaitingNeutral &&
                    raid.Session.State.Tick == pausedAt, "Pause holds the step until combat inputs are released");
                Queue(firstPad, default);
                await WaitAsync(() => raid.Session.State.Tick > pausedAt, "Resume with neutral controls");
                Need(raid.Session.State.Bow.Phase == AttackPhase.Ready, "No carried attack after pause");
                report.pauseIsolated = true;

                Queue(firstPad, default, GamepadButton.LeftShoulder);
                await WaitAsync(() => raid.Session.State.Bow.Guarding, "P2 guard before removal");
                InputSystem.RemoveDevice(firstPad);
                await WaitAsync(() => raid.Session.Phase == RaidPhase.WaitingForDevices, "P2 removal");
                int disconnectedAt = raid.Session.State.Tick;
                int rescueAt = raid.Session.State.RescueRemaining;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
                await Frames(6);
                Need(raid.Session.State.Tick == disconnectedAt && raid.Session.State.RescueRemaining == rescueAt, "Device waiting freezes the clock");
                Capture(raid, output, "device-wait");
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                Queue(replacement, PlaneVector.UnitX, GamepadButton.South, GamepadButton.RightShoulder);
                await WaitAsync(() => raid.Session.Device(1) == replacement.deviceId, "Replacement claimed P2");
                Need(raid.Session.Phase == RaidPhase.WaitingForDevices && raid.Session.State.Tick == disconnectedAt, "Replacement has to release controls");
                Queue(replacement, default);
                await WaitAsync(() => raid.Session.State.Tick > disconnectedAt, "Replacement resumed");
                Need(!raid.Session.State.Bow.Guarding && raid.Session.State.Bow.Phase == AttackPhase.Ready, "Released old guard and replacement attack");
                report.replacedDevice = true;
                await PressKey(keyboard, Key.Escape);
                Click(raid.View.Leave);
                await Returned(hub, ShowcaseRoute.RainPassCoop);
                Need(InputUser.all.Count == usersBefore, "Device pairing released");

                raid = await EnterAsync(hub);
                await Pad(secondPad, GamepadButton.South);
                await Pad(replacement, GamepadButton.South);
                Need(raid.Session.Device(0) == secondPad.deviceId && raid.Session.Device(1) == replacement.deviceId &&
                    secondPad.layout == replacement.layout, "Same layout devices assigned in join order");
                await Pad(secondPad, GamepadButton.East);
                Need(raid.Session.Device(0) == 0, "Lobby device seat released");
                await Pad(secondPad, GamepadButton.South);
                await Pad(secondPad, GamepadButton.South);
                await Pad(replacement, GamepadButton.South);
                await WaitAsync(() => raid.Session.Phase == RaidPhase.Fighting, "Two-gamepad ready");
                report.twoGamepads = true;
                Capture(raid, output, "battle");
                await WaitAsync(() => !raid.Session.State.Sword.Vitality.Alive, "Sword down from actual enemy strikes");
                var session = raid.Session;
                while (session.State.RescueProgress < 12 && session.Phase == RaidPhase.Fighting)
                {
                    var offset = session.State.Sword.Position - session.State.Bow.Position;
                    if (offset.LengthSquared() < 1.62f * 1.62f)
                        Queue(replacement, default, GamepadButton.LeftShoulder, GamepadButton.North);
                    else Queue(replacement, PlaneVector.Normalize(offset));
                    await Task.Yield();
                }
                Need(session.State.RescueProgress >= 12, "Started rescuing after a down");
                Capture(raid, output, "rescue");
                InputSystem.RemoveDevice(secondPad);
                await WaitAsync(() => session.Phase == RaidPhase.WaitingForDevices, "Device lost during rescue");
                int rescueProgress = session.State.RescueProgress;
                int rescueRemaining = session.State.RescueRemaining;
                await Frames(5);
                Need(rescueProgress > 0 && session.State.RescueProgress == rescueProgress &&
                    session.State.RescueRemaining == rescueRemaining, "Active rescue and its deadline freeze on disconnect");
                secondPad = InputSystem.AddDevice<Gamepad>();
                await Pad(secondPad, GamepadButton.South);
                Need(session.Phase == RaidPhase.WaitingForDevices, "Rescue may not carry held input through reconnect");
                Queue(replacement, default, GamepadButton.LeftShoulder);
                await Frames(5);
                Queue(replacement, default);
                await WaitAsync(() => session.State.RescueProgress == 0, "Rescue interrupted on release");
                Queue(replacement, default, GamepadButton.LeftShoulder, GamepadButton.North);
                await WaitAsync(() => session.State.RescueUsed || session.Phase == RaidPhase.Result, "Completed rescue");
                Need(session.State.RescueUsed && session.State.Sword.Vitality.Alive, "Teammate revived");
                report.rescue = true;
                Queue(replacement, default);
                await WaitAsync(() => session.Phase == RaidPhase.Result, "Squad defeat");
                Need(session.State.Outcome == RaidOutcome.Defeat, "Defeat after used rescue");
                await Pad(secondPad, GamepadButton.South);
                Need(session.Device(0) == secondPad.deviceId && session.Device(1) == replacement.deviceId &&
                    !session.State.RescueUsed && session.Phase == RaidPhase.Fighting, "Retry retained devices and reset combat");
                await WinAsync(session, secondPad, replacement);
                await WaitAsync(() => session.BestTicks.HasValue, "Saving victory result");
                report.bestTicks = session.BestTicks.Value;
                Capture(raid, output, "victory");
                Click(raid.View.Leave);
                await Returned(hub, ShowcaseRoute.RainPassCoop);
                Need(InputUser.all.Count == usersBefore, "Raid released both InputUsers");
                Click(hub.View.Cards[(int)ShowcaseRoute.RainPass]);
                await Playing(hub);
                var camp = UnityEngine.Object.FindObjectOfType<RainPassCamp>();
                Need(camp != null && camp.CanLeaveCamp, "Single-player route ready after leaving co-op");
                Click(InCamp(camp, "Accept contract"));
                await WaitAsync(() => camp.Phase == ContractPhase.Battle && camp.ActiveShowcase != null, "Solo battle after co-op");
                bool soloMoved = false;
                using (camp.ActiveShowcase.Host.Events.Subscribe<InputActionEvent>(action =>
                    soloMoved |= action.Action == "forward" && action.Phase == InputActionPhase.Pressed))
                {
                    Queue(replacement, PlaneVector.UnitY);
                    await WaitAsync(() => soloMoved, "Solo battle accepts input from the released gamepad.");
                }
                Queue(replacement, default);
                camp.ActiveShowcase.Run.TogglePause();
                await WaitAsync(() => InCamp(camp, "Retreat to camp")?.isActiveAndEnabled == true, "Solo retreat");
                Click(InCamp(camp, "Retreat to camp"));
                await WaitAsync(() => camp.CanLeaveCamp && hub.View.Back.isActiveAndEnabled, "Camp returned after co-op");
                Click(hub.View.Back);
                await Returned(hub, ShowcaseRoute.RainPass);
                report.returnedToSolo = true;
                report.passed = true;
            }
            catch (Exception error)
            {
                report.error = error.ToString();
                Debug.LogError(report.error);
            }
            finally
            {
                foreach (InputDevice device in new InputDevice[] { keyboard, firstPad, secondPad, replacement })
                    if (device?.added == true) InputSystem.RemoveDevice(device);
                File.WriteAllText(output, JsonUtility.ToJson(report, true));
                UnityEngine.Application.Quit(report.passed ? 0 : 1);
            }
        }

        private static async Task<RainPassRaid> EnterAsync(ShowcaseHub hub)
        {
            Click(hub.View.Cards[(int)ShowcaseRoute.RainPassCoop]);
            await Playing(hub);
            Need(hub.Raid != null && hub.Raid.Initialized, "Raid scene is ready");
            await Frames();
            return hub.Raid;
        }

        private static Button InCamp(RainPassCamp camp, string name) =>
            camp.gameObject.scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Button>(true))
                .SingleOrDefault(button => button.name == name);

        internal static async Task WinAsync(RaidSession session, Gamepad sword, Gamepad bow)
        {
            const int limit = 1800;
            bool attack = false;
            int next = 0;
            while (session.Phase == RaidPhase.Fighting && session.State.Tick < limit)
            {
                var state = session.State;
                bool guard = state.Boss.Phase == AttackPhase.Windup && state.Boss.Move.Windup - state.Boss.Elapsed <= 6;
                var offset = state.Boss.Position - state.Sword.Position;
                var move = offset.LengthSquared() < 1.85f * 1.85f ? default : PlaneVector.Normalize(offset);
                if (state.Tick >= next)
                {
                    next = state.Tick + 3;
                    attack = !attack;
                }
                Queue(sword, move, guard ? new[] { GamepadButton.LeftShoulder } : attack ? new[] { GamepadButton.RightShoulder } : Array.Empty<GamepadButton>());
                Queue(bow, default, attack ? new[] { GamepadButton.RightShoulder } : Array.Empty<GamepadButton>());
                await Task.Yield();
            }
            Queue(sword, default);
            Queue(bow, default);
            Need(session.State.Outcome == RaidOutcome.Victory,
                $"Co-op victory at tick {session.State.Tick}, boss HP {session.State.Boss.Vitality.Health}, outcome {session.State.Outcome}");
        }

        private static void Queue(Gamepad device, PlaneVector stick, params GamepadButton[] buttons)
        {
            var state = new GamepadState { leftStick = new Vector2(stick.X, stick.Y) };
            foreach (GamepadButton button in buttons) state = state.WithButton(button);
            InputSystem.QueueStateEvent(device, state);
        }

        internal static async Task Pad(Gamepad device, GamepadButton button)
        {
            Queue(device, default, button);
            await Frames();
            Queue(device, default);
            await Frames();
        }

        private static async Task PressKey(Keyboard device, Key key)
        {
            InputSystem.QueueStateEvent(device, new KeyboardState(key));
            await Frames();
            InputSystem.QueueStateEvent(device, new KeyboardState());
            await Frames();
        }

        private static async Task Frames(int frames = 3)
        {
            int end = Time.frameCount + frames;
            while (Time.frameCount < end) await Task.Yield();
        }

        internal static void Capture(RainPassRaid raid, string output, string name)
        {
            var camera = raid.Arena.Camera;
            var canvas = raid.View.Canvas;
            foreach (var size in new[] { new Vector2Int(1280, 720), new Vector2Int(1920, 1080) })
            {
                var target = RenderTexture.GetTemporary(size.x, size.y, 24);
                var image = new Texture2D(size.x, size.y, TextureFormat.RGB24, false);
                var previous = RenderTexture.active;
                try
                {
                    camera.targetTexture = target;
                    canvas.renderMode = RenderMode.ScreenSpaceCamera;
                    canvas.worldCamera = camera;
                    canvas.planeDistance = 1f;
                    Canvas.ForceUpdateCanvases();
                    CheckFrame(raid, camera, canvas, size);
                    camera.Render();
                    RenderTexture.active = target;
                    image.ReadPixels(new Rect(0, 0, size.x, size.y), 0, 0);
                    image.Apply();
                    File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(output), $"{name}-{size.x}x{size.y}.png"), image.EncodeToPNG());
                }
                finally
                {
                    RenderTexture.active = previous;
                    canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                    canvas.worldCamera = null;
                    camera.targetTexture = null;
                    RenderTexture.ReleaseTemporary(target);
                    UnityEngine.Object.Destroy(image);
                }
            }
        }

        private static void CheckFrame(RainPassRaid raid, Camera camera, Canvas canvas, Vector2Int size)
        {
            foreach (int x in new[] { -1, 1 })
            foreach (int z in new[] { -1, 1 })
            {
                var corner = raid.Arena.At(new PlaneVector(x * RaidRules.HalfWidth, z * RaidRules.HalfDepth), 1.8f);
                Vector3 point = camera.WorldToViewportPoint(corner);
                Need(point.x > .05f && point.x < .95f && point.y > .12f && point.y < .84f, "Shared camera covers the four playable corners");
            }
            var corners = new Vector3[4];
            foreach (var graphic in canvas.GetComponentsInChildren<Graphic>())
            {
                graphic.rectTransform.GetWorldCorners(corners);
                foreach (var corner in corners)
                {
                    Vector2 point = RectTransformUtility.WorldToScreenPoint(camera, corner);
                    Need(point.x >= -2 && point.x <= size.x + 2 && point.y >= -2 && point.y <= size.y + 2,
                        $"{graphic.name} exceeds the {size.x}x{size.y} image");
                }
                if (graphic is Text label)
                    Need(label.preferredHeight <= label.rectTransform.rect.height + 1, $"Clipped text in {label.name}: {label.text}");
            }
        }

        [Serializable]
        private sealed class Report
        {
            public string unity, error;
            public bool passed, mixedDevices, pauseIsolated, replacedDevice, twoGamepads, rescue, returnedToSolo;
            public int bestTicks;
        }
    }
}
