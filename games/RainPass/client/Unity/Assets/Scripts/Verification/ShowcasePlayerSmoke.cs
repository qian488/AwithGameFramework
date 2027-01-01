using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Test.Application.Combat;
using Test.Application.Showcase;
using Test.Client.Combat;
using Test.Domain.Combat;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Test.Client.Showcase
{
    internal static class ShowcasePlayerSmoke
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Start()
        {
            if (UnityEngine.Application.isEditor) return;
            var captureDir = RainPassCamp.Argument("-visual-capture");
            if (!string.IsNullOrEmpty(captureDir))
            {
                _ = RunVisualCaptureAsync(captureDir);
                return;
            }
            var output = RainPassCamp.Argument("-showcase-smoke");
            if (!string.IsNullOrEmpty(output)) _ = RunAsync(output);
        }

        private static async Task RunVisualCaptureAsync(string directory)
        {
            string error = null;
            try
            {
                Directory.CreateDirectory(directory);
                UnityEngine.Application.runInBackground = true;
                Screen.SetResolution(1280, 720, FullScreenMode.Windowed);
                var hub = await ReadyAsync();
                await WaitFramesAsync(8);

                // 1. Capture atmospheric Rain Pass lobby screen
                await CapturePngAsync(Path.Combine(directory, "rainpass-lobby-1280x720.png"));

                // 2. Enter Rain Pass Adventure (Cedar Outskirts courtyard with campfire, lanterns, moonlit sky, sculpted kasa ronin)
                Click(hub.View.Cards[(int)ShowcaseRoute.RainPassAdventure]);
                await Playing(hub);
                var scene = SceneManager.GetActiveScene();
                var combat = ShowcaseHub.FindInScene<CombatShowcase>(scene);
                Need(combat != null && combat.AdventureReady, "Adventure did not initialize for visual capture.");
                // Skip defense practice straight into full courtyard combat if practice is active
                combat.Run.EnterCourtyardAfterPractice();
                combat.Run.Queue(CombatButtons.Lock);
                await WaitFramesAsync(18);
                await CapturePngAsync(Path.Combine(directory, "rainpass-combat-1280x720.png"));

                // 3. Also enter original rainy pass lane (wet basalt pavers, shrine lanterns, heavy rain, moonlit backdrop)
                combat.ShowTrialSelection();
                await WaitFramesAsync(4);
                combat.RestartRun();
                combat.Run.Queue(CombatButtons.Lock);
                await WaitFramesAsync(18);
                await CapturePngAsync(Path.Combine(directory, "rainpass-rainlane-1280x720.png"));
            }
            catch (Exception failure) { error = failure.ToString(); Debug.LogError(error); }
            finally
            {
                File.WriteAllText(Path.Combine(directory, "rainpass-capture-report.json"),
                    JsonUtility.ToJson(new Report { passed = error == null, error = error }));
                UnityEngine.Application.Quit(error == null ? 0 : 1);
            }
        }

        private static async Task WaitFramesAsync(int count)
        {
            for (int i = 0; i < count; i++)
                await Task.Yield();
        }

        private static Task CapturePngAsync(string path)
        {
            var tcs = new TaskCompletionSource<bool>();
            var host = new GameObject("VisualCaptureCoroutine");
            UnityEngine.Object.DontDestroyOnLoad(host);
            host.AddComponent<CaptureRunner>().Begin(path, tcs);
            return tcs.Task;
        }

        private sealed class CaptureRunner : MonoBehaviour
        {
            internal void Begin(string path, TaskCompletionSource<bool> tcs)
            {
                StartCoroutine(CaptureRoutine(path, tcs));
            }

            private System.Collections.IEnumerator CaptureRoutine(string path, TaskCompletionSource<bool> tcs)
            {
                yield return new WaitForEndOfFrame();
                Texture2D shot = null;
                try
                {
                    shot = ScreenCapture.CaptureScreenshotAsTexture();
                    File.WriteAllBytes(path, shot.EncodeToPNG());
                    tcs.TrySetResult(true);
                }
                catch (Exception ex)
                {
                    tcs.TrySetException(ex);
                }
                finally
                {
                    if (shot != null) Destroy(shot);
                    Destroy(gameObject);
                }
            }
        }

        private static async Task RunAsync(string output)
        {
            string error = null;
            try
            {
                UnityEngine.Application.runInBackground = true;
                var hub = await ReadyAsync();
                Click(hub.View.Cards[(int)ShowcaseRoute.RainPassAdventure]);
                await ReturnFromAdventure(hub);
                Click(hub.View.Cards[(int)ShowcaseRoute.RainPassTrials]);
                await Playing(hub);
                var trials = ShowcaseHub.FindInScene<CombatShowcase>(SceneManager.GetActiveScene());
                Need(trials != null && trials.OnlineSelectionReady, "Routes and trials opened the original combat selection");
                Click(hub.View.Back);
                await Returned(hub, ShowcaseRoute.RainPassTrials);
                Click(hub.View.Cards[(int)ShowcaseRoute.RainPass]);
                await Playing(hub);
                Need(ShowcaseHub.FindInScene<RainPassCamp>(SceneManager.GetActiveScene()) != null, "Contract camp loaded");
                Click(hub.View.Back);
                await Returned(hub, ShowcaseRoute.RainPass);
            }
            catch (Exception failure) { error = failure.ToString(); Debug.LogError(error); }
            finally
            {
                File.WriteAllText(output, JsonUtility.ToJson(new Report { passed = error == null, error = error }));
                UnityEngine.Application.Quit(error == null ? 0 : 1);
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
                SceneManager.GetActiveScene().path == ShowcaseHub.ScenePath && hub.Pvp == null, "Scene and session cleanup");
            Need(UnityEngine.Object.FindObjectsOfType<EventSystem>().Count(events => events.isActiveAndEnabled) == 1 &&
                EventSystem.current.currentSelectedGameObject == hub.View.Cards[(int)route].gameObject, "Input ownership and focus");
            Need(UnityEngine.Object.FindObjectsOfType<AudioSource>().Length == 0, "Gameplay audio sources remained after return");
        }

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

        [Serializable]
        private sealed class Report
        {
            public bool passed;
            public string error;
        }
    }
}
