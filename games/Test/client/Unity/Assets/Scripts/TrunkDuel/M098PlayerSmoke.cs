using System;
using System.IO;
using System.Threading.Tasks;
using Test.Application.Showcase;
using Test.Application.TrunkDuel;
using Test.Client.Combat;
using Test.Client.Showcase;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Test.Client.TrunkDuel
{
    internal static class M098PlayerSmoke
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Start()
        {
            string output = RainPassCamp.Argument("-m098-smoke");
            if (!UnityEngine.Application.isEditor && !string.IsNullOrEmpty(output)) _ = RunAsync(output);
        }

        private static async Task RunAsync(string output)
        {
            var report = new Report { unity = UnityEngine.Application.unityVersion };
            try
            {
                UnityEngine.Application.runInBackground = true;
                bool resume = RainPassCamp.Argument("-m098-smoke-phase") == "resume";
                var hub = await ShowcasePlayerSmoke.ReadyAsync();
                ShowcasePlayerSmoke.Click(hub.View.Tutorial);
                await ShowcasePlayerSmoke.Playing(hub);
                var duel = ShowcaseHub.FindInScene<TrunkDuelView>(SceneManager.GetActiveScene());
                await WaitStep(duel, resume ? DuelTutorialStep.SecondSell : DuelTutorialStep.FirstSummon);
                report.openedRound = duel.Match.Round;

                if (!resume)
                {
                    ShowcasePlayerSmoke.Need(!Find<Button>(duel, "Ready").IsInteractable(), "Early ready is disabled");
                    await Press(duel, "Summon");
                    await Press(duel, "Summon");
                    await WaitStep(duel, DuelTutorialStep.FirstMerge);
                    DragMerge(duel);
                    await WaitStep(duel, DuelTutorialStep.FirstReady);
                    await Press(duel, "Ready");
                    await WaitStep(duel, DuelTutorialStep.SecondSell);
                    report.checkpointRound = duel.Match.Round;
                }
                else
                {
                    await Press(duel, "Your cell 0");
                    await Press(duel, "Sell Hero");
                    await WaitStep(duel, DuelTutorialStep.SecondSummon);
                    await Press(duel, "Summon");
                    await Press(duel, "Blessing Option 1");
                    await WaitStep(duel, DuelTutorialStep.SecondReady);
                    report.blessing = duel.Match.Player.Blessing.Name;
                    await Press(duel, "Ready");
                    await WaitStep(duel, DuelTutorialStep.Completed);
                    await Press(duel, "M098 Practice");
                    ShowcasePlayerSmoke.Need(duel.TutorialStep == null && duel.Match.Round == 1 &&
                        duel.Match.Phase == DuelPhase.Preparing, "Completion opens normal M001 practice");
                    report.practiceRound = duel.Match.Round;
                }
                await Press(duel, "Return to Showcase");
                await ShowcasePlayerSmoke.Returned(hub, ShowcaseRoute.TrunkDuel);
                report.passed = true;
            }
            catch (Exception error)
            {
                report.error = error.ToString();
                Debug.LogException(error);
            }
            File.WriteAllText(output, JsonUtility.ToJson(report, prettyPrint: true));
            UnityEngine.Application.Quit(report.passed ? 0 : 1);
        }

        private static Task WaitStep(TrunkDuelView duel, DuelTutorialStep step) =>
            ShowcasePlayerSmoke.WaitAsync(() => duel.TutorialStep == step, step.ToString());

        private static async Task Press(TrunkDuelView duel, string name)
        {
            var button = Find<Button>(duel, name);
            await ShowcasePlayerSmoke.WaitAsync(() => button.isActiveAndEnabled && button.IsInteractable(), name);
            ShowcasePlayerSmoke.Click(button);
        }

        private static void DragMerge(TrunkDuelView duel)
        {
            Canvas.ForceUpdateCanvases();
            var from = Find<RectTransform>(duel, "Your cell 0");
            var target = Find<RectTransform>(duel, "Your cell 1");
            var pointer = new PointerEventData(EventSystem.current)
            {
                button = PointerEventData.InputButton.Left,
                position = RectTransformUtility.WorldToScreenPoint(null, from.TransformPoint(from.rect.center))
            };
            ExecuteEvents.Execute(from.gameObject, pointer, ExecuteEvents.beginDragHandler);
            pointer.position = RectTransformUtility.WorldToScreenPoint(null, target.TransformPoint(target.rect.center));
            ExecuteEvents.Execute(from.gameObject, pointer, ExecuteEvents.dragHandler);
            ExecuteEvents.Execute(from.gameObject, pointer, ExecuteEvents.endDragHandler);
        }

        private static T Find<T>(TrunkDuelView duel, string name) where T : Component
        {
            foreach (var root in duel.gameObject.scene.GetRootGameObjects())
            foreach (var component in root.GetComponentsInChildren<T>(true))
                if (component.name == name) return component;
            throw new InvalidOperationException($"Missing M098 control '{name}'.");
        }

        [Serializable]
        private sealed class Report
        {
            public bool passed;
            public string unity, blessing, error;
            public int openedRound, checkpointRound, practiceRound;
        }
    }
}
