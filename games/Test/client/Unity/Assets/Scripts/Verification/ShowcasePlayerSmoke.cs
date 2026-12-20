using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using BBads.Combat;
using BBads.Data;
using Test.Application.BBads;
using Test.Application.Combat;
using Test.Application.Showcase;
using Test.Client.BBads;
using Test.Client.Combat;
using Test.Client.TrunkDuel;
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
                var effectsCard = cards[(int)ShowcaseRoute.Effects];
                var contractCard = cards[(int)ShowcaseRoute.RainPass];
                var bbadsCard = cards[(int)ShowcaseRoute.BBads];
                var duelCard = cards[(int)ShowcaseRoute.TrunkDuel];
                var adventureCard = cards[(int)ShowcaseRoute.RainPassAdventure];
                if (capture) Capture(hub, output, "lobby");
                Need(EventSystem.current.currentSelectedGameObject == adventureCard.gameObject, "Initial focus on Rain Pass Adventure");
                keyboard = InputSystem.AddDevice<Keyboard>();
                pad = InputSystem.AddDevice<Gamepad>();
                await Pulse(keyboard, new UnityEngine.InputSystem.LowLevel.KeyboardState(Key.RightArrow));
                Need(EventSystem.current.currentSelectedGameObject == bbadsCard.gameObject, "Keyboard navigation to BBads");
                await Pulse(keyboard, new UnityEngine.InputSystem.LowLevel.KeyboardState(Key.RightArrow));
                Need(EventSystem.current.currentSelectedGameObject == duelCard.gameObject, "Keyboard navigation to M001");
                await Pulse(pad, new UnityEngine.InputSystem.LowLevel.GamepadState().WithButton(UnityEngine.InputSystem.LowLevel.GamepadButton.DpadLeft));
                Need(EventSystem.current.currentSelectedGameObject == bbadsCard.gameObject, "Gamepad navigation to BBads");
                await Pulse(pad, new UnityEngine.InputSystem.LowLevel.GamepadState().WithButton(UnityEngine.InputSystem.LowLevel.GamepadButton.DpadLeft));
                Need(EventSystem.current.currentSelectedGameObject == adventureCard.gameObject, "Gamepad navigation to Rain Pass Adventure");
                await Pulse(pad, new UnityEngine.InputSystem.LowLevel.GamepadState().WithButton(UnityEngine.InputSystem.LowLevel.GamepadButton.South));
                await ReturnFromAdventure(hub);
                report.enteredAdventureFromGamepad = true;
                InputSystem.RemoveDevice(keyboard);
                keyboard = null;

                Click(effectsCard);
                effectsCard.onClick.Invoke();
                Click(view.Cancel);
                Click(bbadsCard);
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
                Click(effectsCard);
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
                    Click(effectsCard);
                    await Playing(hub);
                    var effect = ShowcaseHub.FindInScene<EffectShowcase>(SceneManager.GetActiveScene());
                    Need(effect != null && effect.Count == 9 && effect.Current != null, "Effect library state");
                    effect.ShowEffect(4);
                    Click(view.Back);
                    await Returned(hub, ShowcaseRoute.Effects);

                    Click(contractCard);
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

                    Click(adventureCard);
                    if (capture && round == 0)
                    {
                        await Playing(hub);
                        var advScene = SceneManager.GetActiveScene();
                        var adventure = ShowcaseHub.FindInScene<CombatShowcase>(advScene);
                        Need(adventure != null && adventure.AdventureReady && !adventure.IsTrialSelection &&
                            adventure.ActiveMapId.HasValue, "Rain Pass Adventure opens the playable region from the lobby");
                        await Task.Delay(180);
                        CaptureActiveScene(output, "rainpass-combat");
                        var drawerToggle = ButtonInScene(advScene, "Campfire Drawer Toggle");
                        if (drawerToggle != null && drawerToggle.isActiveAndEnabled && drawerToggle.IsInteractable())
                        {
                            Click(drawerToggle);
                            await Task.Delay(120);
                            CaptureActiveScene(output, "rainpass-campfire");
                            Click(drawerToggle);
                            await Task.Delay(80);
                        }
                        if (!adventure.CanLeaveAdventure) adventure.Run.TogglePause();
                        Button advBack = null;
                        await WaitAsync(() => adventure.CanLeaveAdventure &&
                            (advBack = ButtonInScene(advScene, "Rain Pass Adventure Back"))?.isActiveAndEnabled == true,
                            "Rain Pass Adventure pause and return control");
                        Click(advBack);
                        await Returned(hub, ShowcaseRoute.RainPassAdventure);
                    }
                    else
                    {
                        await ReturnFromAdventure(hub);
                    }

                    Click(bbadsCard);
                    await Playing(hub);
                    int firstBattle = SceneManager.GetActiveScene().handle;
                    if (round == 0)
                    {
                        if (capture) await CaptureVenomShop(output);
                        Click(BattleButton("BBads Restart"));
                        await WaitAsync(() => hub.Phase == ShowcasePhase.Playing &&
                            SceneManager.GetActiveScene().handle != firstBattle, "BBads restarted in hub");
                    }
                    Need(ShowcaseHub.FindInScene<CsvRuntimeData>(SceneManager.GetActiveScene())?.Units != null, "BBads loaded");
                    if (capture && round == 0)
                    {
                        await Task.Delay(260);
                        CaptureActiveScene(output, "bbads-battle");
                        var battleScene = SceneManager.GetActiveScene();
                        var bbadsBootstrap = ShowcaseHub.FindInScene<BattleDemoBootstrap>(battleScene);
                        Need(bbadsBootstrap?.CampaignHud != null, "BBads campaign shop is present");
                        var shop = bbadsBootstrap.CampaignHud;
                        shop.SetOverlayOpen(true);
                        await Task.Delay(150);
                        CaptureActiveScene(output, "bbads-shop");
                        Click(ButtonInScene(battleScene, "ClaimWelcomeCrateBtn"));
                        Click(ButtonInScene(battleScene, "ArrangeStarterPairBtn"));
                        var startWaves = ButtonInScene(battleScene, "StartStarterWavesBtn");
                        await Task.Yield();
                        Need(startWaves != null && startWaves.isActiveAndEnabled && !shop.BoundScenarioRunner.IsPlaying,
                            "BBads starter layout holds the first wave");
                        CaptureActiveScene(output, "bbads-starter-layout");
                        Click(startWaves);
                        Need(shop.IsCampaignStageActive && shop.BoundScenarioRunner.IsPlaying,
                            "BBads skip starts normal waves");
                    }
                    Click(BattleButton("BBads Exit"));
                    await Returned(hub, ShowcaseRoute.BBads);

                    Click(duelCard);
                    await Playing(hub);
                    var duelScene = SceneManager.GetActiveScene();
                    Need(ShowcaseHub.FindInScene<TrunkDuelView>(duelScene)?.Initialized == true, "M001 practice loaded");
                    if (capture && round == 0)
                    {
                        var summonBtn = ButtonInScene(duelScene, "Summon");
                        for (int s = 0; s < 2 && summonBtn != null && summonBtn.isActiveAndEnabled && summonBtn.IsInteractable(); s++)
                        {
                            Click(summonBtn);
                            await Task.Delay(80);
                        }
                        await Task.Delay(120);
                        CaptureActiveScene(output, "m001-board");
                        var campaignToggle = ButtonInScene(duelScene, "M001 Campaign Roster Toggle");
                        if (campaignToggle != null && campaignToggle.isActiveAndEnabled && campaignToggle.IsInteractable())
                        {
                            Click(campaignToggle);
                            await Task.Delay(220);
                            CaptureActiveScene(output, "m001-campaign");
                            Click(campaignToggle);
                            await Task.Delay(80);
                        }
                    }
                    Click(ButtonInScene(duelScene, "Return to Showcase"));
                    await Returned(hub, ShowcaseRoute.TrunkDuel);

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
                    Click(contractCard);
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

        internal static async Task ReturnFromAdventure(ShowcaseHub hub)
        {
            await Playing(hub);
            var scene = SceneManager.GetActiveScene();
            var adventure = ShowcaseHub.FindInScene<CombatShowcase>(scene);
            Need(adventure != null && adventure.AdventureReady && !adventure.IsTrialSelection &&
                adventure.ActiveMapId.HasValue, "Rain Pass Adventure opens the playable region from the lobby");
            if (!adventure.CanLeaveAdventure) adventure.Run.TogglePause();
            Button back = null;
            await WaitAsync(() => adventure.CanLeaveAdventure &&
                (back = ButtonInScene(scene, "Rain Pass Adventure Back"))?.isActiveAndEnabled == true,
                "Rain Pass Adventure pause and return control");
            Click(back);
            await Returned(hub, ShowcaseRoute.RainPassAdventure);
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

        private static Button ButtonInCamp(RainPassCamp camp, string name) => ButtonInScene(camp.gameObject.scene, name);

        private static Button ButtonInScene(Scene scene, string name) =>
            scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Button>(true))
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

        private static async Task CaptureVenomShop(string output)
        {
            var scene = SceneManager.GetActiveScene();
            var bootstrap = ShowcaseHub.FindInScene<BattleDemoBootstrap>(scene);
            Need(bootstrap?.CampaignHud != null, "BBads campaign shop is present");
            var shop = bootstrap.CampaignHud;
            var session = BBadsCampaignSession.CreateInMemory();
            session.StartRun(seed: 25u);
            for (int stage = 1; stage < 8; stage++)
            {
                Need(session.BeginStageCombat(), "BBads stage 8 screenshot setup");
                session.CompleteStageVictory(1f);
            }
            Need(session.CurrentStageNumber == 8, "BBads reached Blighted Drydock");
            Need(session.TryGrantBonusItem("iron_crate", false, out _, out _) &&
                session.TryGrantBonusItem("venom_flask", false, out _, out _), "BBads [VENOM] offer prerequisites");
            shop.Configure(session, startOpen: true);
            shop.SelectStage(8);
            await Task.Yield();
            Need(shop.GetComponentsInChildren<Text>().Count(label => label.name == "Title" && label.text.Contains("[VENOM]")) == 4,
                "BBads Iron Bastion and Alchemist Venom offers are shown");
            CaptureActiveScene(output, "bbads-venom-shop");
            shop.SetOverlayOpen(false);
        }

        private static void CaptureActiveScene(string path, string state)
        {
            const int width = 1280;
            const int height = 720;
            var target = RenderTexture.GetTemporary(width, height, 24);
            var image = new Texture2D(width, height, TextureFormat.RGB24, false);
            var uiCamera = new GameObject("Demo evidence UI camera").AddComponent<Camera>();
            uiCamera.enabled = false;
            uiCamera.transform.position = new Vector3(0f, 0f, -10000f);
            uiCamera.transform.rotation = Quaternion.identity;
            uiCamera.orthographic = true;
            uiCamera.nearClipPlane = 0.1f;
            uiCamera.farClipPlane = 2f;
            uiCamera.clearFlags = CameraClearFlags.Depth;
            uiCamera.cullingMask = ~0;
            uiCamera.depth = 1000f;
            var previous = RenderTexture.active;
            try
            {
                RenderTexture.active = target;
                GL.Clear(true, true, new Color(0.05f, 0.08f, 0.12f, 1f));

                var sceneCameras = UnityEngine.Object.FindObjectsOfType<Camera>()
                    .Where(cam => cam != null && cam != uiCamera && cam.isActiveAndEnabled && cam.targetTexture == null)
                    .OrderBy(cam => cam.depth)
                    .ToArray();
                foreach (var cam in sceneCameras)
                {
                    var prevTarget = cam.targetTexture;
                    try
                    {
                        cam.targetTexture = target;
                        cam.Render();
                    }
                    finally
                    {
                        cam.targetTexture = prevTarget;
                    }
                }

                var overlayCanvases = UnityEngine.Object.FindObjectsOfType<Canvas>()
                    .Where(c => c != null && c.isActiveAndEnabled && c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceOverlay)
                    .OrderBy(c => c.sortingOrder)
                    .ToArray();
                uiCamera.targetTexture = target;
                foreach (var canvas in overlayCanvases)
                {
                    var prevMode = canvas.renderMode;
                    var prevCam = canvas.worldCamera;
                    var prevPlane = canvas.planeDistance;
                    try
                    {
                        canvas.renderMode = RenderMode.ScreenSpaceCamera;
                        canvas.worldCamera = uiCamera;
                        canvas.planeDistance = 1f;
                        Canvas.ForceUpdateCanvases();
                        uiCamera.Render();
                    }
                    finally
                    {
                        canvas.renderMode = prevMode;
                        canvas.worldCamera = prevCam;
                        canvas.planeDistance = prevPlane;
                    }
                }
                Canvas.ForceUpdateCanvases();

                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                image.Apply();
                var pixels = image.GetPixels32();
                int magenta = 0;
                int nonBlack = 0;
                for (int i = 0; i < pixels.Length; i++)
                {
                    var p = pixels[i];
                    if (p.r > 235 && p.g < 30 && p.b > 235) magenta++;
                    if (p.r > 18 || p.g > 18 || p.b > 18) nonBlack++;
                }
                Need(nonBlack > 500, $"Captured frame '{state}' was unexpectedly blank.");
                Need(magenta < pixels.Length / 200, $"Captured frame '{state}' contained magenta shader pixels ({magenta}).");
                File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(path), $"{state}-{width}x{height}.png"), image.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous;
                uiCamera.targetTexture = null;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.Destroy(image);
                UnityEngine.Object.Destroy(uiCamera.gameObject);
            }
        }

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
            public bool batchMode, passed, cancelledAndReplaced, retriedInitialization, returnedWithDamagedSave, enteredAdventureFromGamepad;
            public int cycles;
            public AssetCounts[] assetCounts = new AssetCounts[3];
        }

        [Serializable]
        private struct AssetCounts { public int meshes, materials, clips; }
    }
}
