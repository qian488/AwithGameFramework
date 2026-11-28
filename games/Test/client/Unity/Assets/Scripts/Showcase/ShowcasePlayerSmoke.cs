using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using BBads.Data;
using Test.Application.Combat;
using Test.Application.Showcase;
using Test.Client.BBads;
using Test.Client.Combat;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Test.Client.Showcase
{
    internal static class ShowcasePlayerSmoke
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Start()
        {
            var output = RainPassCamp.Argument("-showcase-smoke");
            if (!UnityEngine.Application.isEditor && !string.IsNullOrEmpty(output)) _ = RunAsync(output);
        }

        private static async Task RunAsync(string output)
        {
            var report = new Report { version = UnityEngine.Application.unityVersion, batchMode = UnityEngine.Application.isBatchMode };
            bool capture = RainPassCamp.Argument("-showcase-capture") == "yes";
            Gamepad pad = null;
            Keyboard keyboard = null;
            try
            {
                UnityEngine.Application.runInBackground = true;
                var hub = await ReadyAsync();
                var view = hub.View;
                var cards = view.Cards;
                if (capture) Capture(hub, output, "lobby");
                Need(EventSystem.current.currentSelectedGameObject == cards[0].gameObject, "Initial focus");
                keyboard = InputSystem.AddDevice<Keyboard>();
                pad = InputSystem.AddDevice<Gamepad>();
                await Pulse(keyboard, new UnityEngine.InputSystem.LowLevel.KeyboardState(Key.RightArrow));
                Need(EventSystem.current.currentSelectedGameObject == cards[1].gameObject, "Keyboard navigation");
                await Pulse(pad, new UnityEngine.InputSystem.LowLevel.GamepadState().WithButton(UnityEngine.InputSystem.LowLevel.GamepadButton.DpadLeft));
                Need(EventSystem.current.currentSelectedGameObject == cards[0].gameObject, "Gamepad navigation");
                await Pulse(pad, new UnityEngine.InputSystem.LowLevel.GamepadState().WithButton(UnityEngine.InputSystem.LowLevel.GamepadButton.South));
                await Playing(hub);
                Need(ShowcaseHub.FindInScene<EffectShowcase>(SceneManager.GetActiveScene())?.Current != null, "Particle preview");
                await Pulse(pad, new UnityEngine.InputSystem.LowLevel.GamepadState().WithButton(UnityEngine.InputSystem.LowLevel.GamepadButton.East));
                await Returned(hub, ShowcaseRoute.Effects);
                InputSystem.RemoveDevice(keyboard);
                keyboard = null;

                Click(cards[0]);
                cards[0].onClick.Invoke();
                Click(view.Cancel);
                Click(cards[2]);
                await Playing(hub);
                Need(ShowcaseHub.FindInScene<CsvRuntimeData>(SceneManager.GetActiveScene())?.Units != null &&
                    SceneManager.sceneCount == 2, "Cancelled native load must not leave a scene");
                Click(BattleButton("BBads Exit"));
                await Returned(hub, ShowcaseRoute.BBads);
                report.cancelledAndReplaced = true;

                var release = new TaskCompletionSource<bool>();
                hub.BeforeInitialize = async (_, token) =>
                {
                    await release.Task;
                    token.ThrowIfCancellationRequested();
                    throw new InvalidOperationException("Injected initialization failure after native load.");
                };
                Click(cards[0]);
                await WaitAsync(() => hub.OwnedSceneCount == 1, "Native load before initialization");
                if (capture) Capture(hub, output, "loading");
                release.SetResult(true);
                await WaitAsync(() => hub.Phase == ShowcasePhase.LoadFailed, "Initialization rollback");
                Need(hub.OwnedSceneCount == 0 && SceneManager.sceneCount == 1 &&
                    EventSystem.current.currentSelectedGameObject == view.Retry.gameObject, "Failure cleanup and retry focus");
                if (capture) Capture(hub, output, "error");
                hub.BeforeInitialize = null;
                Click(view.Retry);
                await Playing(hub);
                Click(view.Back);
                await Returned(hub, ShowcaseRoute.Effects);
                report.retriedInitialization = true;

                for (int round = 0; round < 3; round++)
                {
                    Click(cards[0]);
                    await Playing(hub);
                    var effect = ShowcaseHub.FindInScene<EffectShowcase>(SceneManager.GetActiveScene());
                    Need(effect != null && effect.Count == 9 && effect.Current != null, "Effect library state");
                    effect.ShowEffect(4);
                    Click(view.Back);
                    await Returned(hub, ShowcaseRoute.Effects);

                    Click(cards[1]);
                    await Playing(hub);
                    var camp = ShowcaseHub.FindInScene<RainPassCamp>(SceneManager.GetActiveScene());
                    Click(ButtonInCamp(camp, "Accept contract"));
                    await WaitAsync(() => camp.Phase == ContractPhase.Battle && camp.ActiveShowcase != null, "Rain Pass battle");
                    Need(!view.Back.isActiveAndEnabled, "Rain Pass keeps its in-battle exit");
                    camp.ActiveShowcase.Run.TogglePause();
                    await WaitAsync(() => ButtonInCamp(camp, "Retreat to camp")?.isActiveAndEnabled == true, "Retreat button");
                    Click(ButtonInCamp(camp, "Retreat to camp"));
                    await WaitAsync(() => camp.CanLeaveCamp && view.Back.isActiveAndEnabled, "Rain Pass returned to camp");
                    Click(view.Back);
                    await Returned(hub, ShowcaseRoute.RainPass);

                    Click(cards[2]);
                    await Playing(hub);
                    int firstBattle = SceneManager.GetActiveScene().handle;
                    if (round == 0)
                    {
                        Click(BattleButton("BBads Restart"));
                        await WaitAsync(() => hub.Phase == ShowcasePhase.Playing &&
                            SceneManager.GetActiveScene().handle != firstBattle, "BBads restarted in hub");
                    }
                    Need(ShowcaseHub.FindInScene<CsvRuntimeData>(SceneManager.GetActiveScene())?.Units != null, "BBads loaded");
                    Click(BattleButton("BBads Exit"));
                    await Returned(hub, ShowcaseRoute.BBads);
                    var unload = Resources.UnloadUnusedAssets();
                    await WaitAsync(() => unload.isDone, "Unused asset sweep");
                    report.assetCounts[round] = RuntimeAssets();
                    report.cycles++;
                }
                Need(report.assetCounts.Skip(1).All(count => count.meshes <= report.assetCounts[0].meshes &&
                    count.materials <= report.assetCounts[0].materials && count.clips <= report.assetCounts[0].clips),
                    "Runtime assets grew after warmup: " + JsonUtility.ToJson(report));
                string data = RainPassCamp.Argument("-contract-data");
                if (data != null && Path.GetFullPath(data) == Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output)), "contract-data"))
                {
                    string saveDirectory = Path.Combine(data, "RainPassContract");
                    Directory.CreateDirectory(saveDirectory);
                    string brokenSlot = Path.Combine(saveDirectory, "slot-1.save");
                    using (var file = File.Open(brokenSlot, FileMode.CreateNew)) file.WriteByte(0);
                    Click(cards[1]);
                    await Playing(hub);
                    var camp = ShowcaseHub.FindInScene<RainPassCamp>(SceneManager.GetActiveScene());
                    Need(camp.Phase == ContractPhase.Opening, "Rain Pass reported the damaged save.");
                    Click(view.Back);
                    await Returned(hub, ShowcaseRoute.RainPass);
                    report.returnedWithDamagedSave = true;
                }
                report.passed = true;
            }
            catch (Exception error) { report.error = error.ToString(); Debug.LogError(report.error); }
            finally
            {
                if (pad != null) InputSystem.RemoveDevice(pad);
                if (keyboard != null) InputSystem.RemoveDevice(keyboard);
                File.WriteAllText(output, JsonUtility.ToJson(report, true));
                UnityEngine.Application.Quit(report.passed ? 0 : 1);
            }
        }

        private static async Task Pulse<T>(InputDevice device, T state)
            where T : struct, UnityEngine.InputSystem.LowLevel.IInputStateTypeInfo
        {
            InputSystem.QueueStateEvent(device, state);
            await Task.Delay(100);
            InputSystem.QueueStateEvent(device, default(T));
            await Task.Delay(100);
        }

        internal static async Task<ShowcaseHub> ReadyAsync()
        {
            ShowcaseHub hub = null;
            await WaitAsync(() =>
            {
                if (hub == null) hub = UnityEngine.Object.FindObjectOfType<ShowcaseHub>();
                if (hub?.Failure != null) throw new InvalidOperationException("The showcase failed to start.", hub.Failure);
                return hub != null && hub.IsReady && hub.View.Cards[0].isActiveAndEnabled;
            }, "Showcase cold start");
            Need(SceneManager.GetActiveScene().path == ShowcaseHub.ScenePath, "Showcase boot scene");
            return hub;
        }

        internal static Task Playing(ShowcaseHub hub) => WaitAsync(() =>
        {
            if (hub.Phase == ShowcasePhase.LoadFailed) throw new InvalidOperationException("Showcase route failed. See the earlier log.");
            return hub.Phase == ShowcasePhase.Playing && !hub.View.Cards[0].isActiveAndEnabled;
        }, "Showcase gameplay entry");

        internal static async Task Returned(ShowcaseHub hub, ShowcaseRoute route)
        {
            await WaitAsync(() => hub.Phase == ShowcasePhase.Lobby && hub.View.Cards[(int)route].isActiveAndEnabled, "Returned to showcase");
            Need(hub.OwnedSceneCount == 0 && SceneManager.sceneCount == 1 &&
                SceneManager.GetActiveScene().path == ShowcaseHub.ScenePath && hub.Tournament == null, "Scene and session cleanup");
            Need(UnityEngine.Object.FindObjectsOfType<EventSystem>().Count(events => events.isActiveAndEnabled) == 1 &&
                EventSystem.current.currentSelectedGameObject == hub.View.Cards[(int)route].gameObject, "Input ownership and focus");
            Need(UnityEngine.Object.FindObjectsOfType<AudioSource>().Length == 0, "Gameplay audio sources remained after return");
        }

        private static Button BattleButton(string name) => UnityEngine.Object.FindObjectsOfType<Button>()
            .SingleOrDefault(button => button.name == name);

        private static Button ButtonInCamp(RainPassCamp camp, string name) =>
            camp.gameObject.scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Button>(true))
                .SingleOrDefault(button => button.name == name);

        internal static void Click(Button button)
        {
            Need(button != null && button.isActiveAndEnabled && button.IsInteractable(),
                "Expected active button: " + (button == null ? "missing" : button.name));
            button.onClick.Invoke();
        }

        internal static void Need(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        internal static async Task WaitAsync(Func<bool> condition, string label)
        {
            float deadline = Time.realtimeSinceStartup + 30;
            while (!condition())
            {
                if (Time.realtimeSinceStartup >= deadline) throw new TimeoutException(label);
                await Task.Yield();
            }
        }

        private static AssetCounts RuntimeAssets() => new AssetCounts
        {
            meshes = Resources.FindObjectsOfTypeAll<Mesh>().Length,
            materials = Resources.FindObjectsOfTypeAll<Material>().Length,
            clips = Resources.FindObjectsOfTypeAll<AudioClip>().Length
        };

        private static void Capture(ShowcaseHub hub, string path, string state)
        {
            var canvas = hub.View.Canvas;
            var camera = new GameObject("Showcase evidence camera").AddComponent<Camera>();
            camera.enabled = false;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.cullingMask = 1 << canvas.gameObject.layer;
            foreach (var size in new[] { new Vector2Int(1280, 720), new Vector2Int(1920, 1080) })
            {
                var target = RenderTexture.GetTemporary(size.x, size.y, 24);
                var image = new Texture2D(size.x, size.y, TextureFormat.RGB24, false);
                var previous = RenderTexture.active;
                try
                {
                    canvas.renderMode = RenderMode.ScreenSpaceCamera;
                    canvas.worldCamera = camera;
                    canvas.planeDistance = 1f;
                    camera.targetTexture = target;
                    Canvas.ForceUpdateCanvases();
                    ValidateLayout(canvas, camera, size);
                    camera.Render();
                    RenderTexture.active = target;
                    image.ReadPixels(new Rect(0, 0, size.x, size.y), 0, 0);
                    image.Apply();
                    Need(image.GetPixels32().Count(pixel => pixel.r > 130 && pixel.g > 160 && pixel.b > 160) > 100,
                        "The showcase screenshot did not contain readable UI.");
                    File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(path), $"{state}-{size.x}x{size.y}.png"), image.EncodeToPNG());
                }
                finally
                {
                    RenderTexture.active = previous;
                    camera.targetTexture = null;
                    RenderTexture.ReleaseTemporary(target);
                    UnityEngine.Object.Destroy(image);
                }
            }
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.worldCamera = null;
            UnityEngine.Object.Destroy(camera.gameObject);
        }

        private static void ValidateLayout(Canvas canvas, Camera camera, Vector2Int size)
        {
            var corners = new Vector3[4];
            foreach (var graphic in canvas.GetComponentsInChildren<Graphic>())
            {
                graphic.rectTransform.GetWorldCorners(corners);
                foreach (Vector3 corner in corners)
                {
                    Vector2 point = RectTransformUtility.WorldToScreenPoint(camera, corner);
                    Need(point.x >= -2 && point.x <= size.x + 2 && point.y >= -2 && point.y <= size.y + 2,
                        $"'{graphic.name}' is outside the {size.x}x{size.y} frame.");
                }
                if (graphic is Text label && !string.IsNullOrEmpty(label.text))
                    Need(label.preferredHeight <= label.rectTransform.rect.height + 1 &&
                        label.preferredWidth <= label.rectTransform.rect.width + 1, $"Text is clipped: '{label.text}'.");
            }
        }

        [Serializable]
        private sealed class Report
        {
            public string version, error;
            public bool batchMode, passed, cancelledAndReplaced, retriedInitialization, returnedWithDamagedSave;
            public int cycles;
            public AssetCounts[] assetCounts = new AssetCounts[3];
        }

        [Serializable]
        private struct AssetCounts { public int meshes, materials, clips; }
    }
}
