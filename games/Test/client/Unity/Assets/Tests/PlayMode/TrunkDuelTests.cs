using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AwithGameFrame.Core.Hosting;
using NUnit.Framework;
using Test.Application.Showcase;
using Test.Application.TrunkDuel;
using Test.Client.Showcase;
using Test.Client.TrunkDuel;
using Test.Domain.TrunkDuel;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Test.Client.Tests
{
    public sealed class TrunkDuelTests
    {
        private string tutorialData;
        private ShowcaseHub tutorialHub;

        [UnityTest]
        public IEnumerator LobbyRoutePlaysRestartsAndReleasesADuel()
        {
            yield return SceneManager.LoadSceneAsync(ShowcaseHub.ScenePath);
            var startup = ShowcasePlayerSmoke.ReadyAsync();
            yield return Await(startup);
            var hub = startup.Result;
            var card = hub.View.Cards[(int)ShowcaseRoute.TrunkDuel];
            Click(card);
            yield return Await(ShowcasePlayerSmoke.Playing(hub));

            var scene = SceneManager.GetActiveScene();
            var duel = ShowcaseHub.FindInScene<TrunkDuelView>(scene);
            Assert.That(duel, Is.Not.Null);
            Assert.That(duel.Initialized, Is.True);
            Assert.That(EventSystem.current.gameObject.scene, Is.EqualTo(scene));
            Assert.That(hub.OwnedSceneCount, Is.EqualTo(1));
            var firstMatch = duel.Match;
            int initialFood = firstMatch.Player.Food;
            int summonLimit = firstMatch.Player.Cells.Count;
            var summon = Find<Button>(duel, "Summon");
            for (int count = 0; count < summonLimit && CanSummon(firstMatch); ++count)
            {
                Click(summon);
                yield return null;
            }
            Assert.That(firstMatch.Player.Food, Is.LessThan(initialFood));
            int exhaustedFood = firstMatch.Player.Food;
            Click(summon);
            Assert.That(firstMatch.Player.Food, Is.EqualTo(exhaustedFood));
            Assert.That(Find<Text>(duel, "Action feedback").text, Is.EqualTo("Not enough food."));

            var merge = FindMerge(firstMatch.Player);
            Assert.That(merge.Allies, Is.Not.Empty, "The default opening must show an ally affected by a merge.");
            int[] oldLevels = merge.Allies.Select(cell => firstMatch.Player.Cells[cell].Level).ToArray();
            int oldStars = firstMatch.Player.Cells[merge.Target].Stars;
            DragMerge(duel, merge.Source, merge.Target, merge.Allies);
            Assert.That(firstMatch.Player.Cells[merge.Source], Is.Null);
            Assert.That(firstMatch.Player.Cells[merge.Target].Stars, Is.EqualTo(oldStars + 1));
            for (int ally = 0; ally < merge.Allies.Length; ++ally)
                Assert.That(firstMatch.Player.Cells[merge.Allies[ally]].Level, Is.EqualTo(oldLevels[ally] + 1));

            yield return PlayMatch(duel, prepareBoard: true);
            Assert.That(firstMatch.Round, Is.GreaterThan(1));
            Assert.That(firstMatch.Winner, Is.EqualTo(0));
            Assert.That(Find<Text>(duel, "Duel result").text, Is.EqualTo("Victory"));

            Click(Find<Button>(duel, "Restart"));
            yield return null;
            Assert.That(duel.Match, Is.Not.SameAs(firstMatch));
            Assert.That(duel.Match.Round, Is.EqualTo(1));
            Assert.That(duel.Match.PlayerLife, Is.EqualTo(duel.Match.Rules.MatchLife));
            Assert.That(duel.Match.Player.Food, Is.EqualTo(initialFood));
            Assert.That(duel.Match.Player.Cells.All(cell => cell == null), Is.True);

            yield return PlayMatch(duel, prepareBoard: false);
            Assert.That(duel.Match.Winner, Is.EqualTo(1));
            Assert.That(Find<Text>(duel, "Duel result").text, Is.EqualTo("Defeat"));

            var host = duel.Host;
            Click(Find<Button>(duel, "Return to Showcase"));
            yield return Await(ShowcasePlayerSmoke.Returned(hub, ShowcaseRoute.TrunkDuel));
            Assert.That(host.State, Is.EqualTo(GameHostState.Stopped));
            Assert.That(scene.isLoaded, Is.False);
            Assert.That(duel == null, Is.True);

            Click(card);
            yield return Await(ShowcasePlayerSmoke.Playing(hub));
            duel = ShowcaseHub.FindInScene<TrunkDuelView>(SceneManager.GetActiveScene());
            Assert.That(duel.Match.Round, Is.EqualTo(1));
            Assert.That(duel.Host.Id, Is.Not.EqualTo(host.Id));
            Click(Find<Button>(duel, "Return to Showcase"));
            yield return Await(ShowcasePlayerSmoke.Returned(hub, ShowcaseRoute.TrunkDuel));

            Click(hub.View.Cards[(int)ShowcaseRoute.Effects]);
            yield return Await(ShowcasePlayerSmoke.Playing(hub));
            Click(hub.View.Back);
            yield return Await(ShowcasePlayerSmoke.Returned(hub, ShowcaseRoute.Effects));
            yield return Await(hub.ShutdownAsync());
            yield return SceneManager.LoadSceneAsync("SampleScene");
        }

        [UnityTest]
        public IEnumerator PreparationControlsSellASelectedHeroAndChooseOneBlessing()
        {
            yield return SceneManager.LoadSceneAsync(ShowcaseHub.ScenePath);
            var startup = ShowcasePlayerSmoke.ReadyAsync();
            yield return Await(startup);
            var hub = startup.Result;
            Click(hub.View.Cards[(int)ShowcaseRoute.TrunkDuel]);
            yield return Await(ShowcasePlayerSmoke.Playing(hub));
            var duel = ShowcaseHub.FindInScene<TrunkDuelView>(SceneManager.GetActiveScene());
            var match = duel.Match;
            var summon = Find<Button>(duel, "Summon");
            var sell = Find<Button>(duel, "Sell Hero");
            Assert.That(sell.IsInteractable(), Is.False);
            for (int index = 0; index < 6; ++index) Click(summon);

            var merge = FindMerge(match.Player);
            Click(Find<Button>(duel, $"Your cell {merge.Source}"));
            Assert.That(Caption(sell), Is.EqualTo("Sell (+1 food)"));
            Assert.That(match.Player.Cells[merge.Source], Is.Not.Null);
            DragMerge(duel, merge.Source, merge.Target, merge.Allies);
            Assert.That(sell.IsInteractable(), Is.False);
            Assert.That(match.Player.Cells[merge.Target].Stars, Is.EqualTo(2));

            int freeCells = match.Player.Cells.Count(piece => piece == null);
            match.Player.GrantFood((freeCells + 1) * match.Rules.SummonCost);
            for (int index = 0; index < freeCells; ++index) Click(summon);
            Assert.That(match.Player.Cells.All(piece => piece != null), Is.True);

            var mergedHero = Find<Button>(duel, $"Your cell {merge.Target}");
            Assert.That(ExecuteEvents.Execute(mergedHero.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler), Is.True);
            Assert.That(Caption(sell), Is.EqualTo("Sell (+2 food)"));
            int foodBefore = match.Player.Food;
            Click(sell);
            Assert.That(match.Player.Cells[merge.Target], Is.Null);
            Assert.That(match.Player.Food, Is.EqualTo(foodBefore + 2));
            Assert.That(sell.IsInteractable(), Is.False);
            Assert.That(Find<Text>(duel, "Selected Hero").text, Is.Empty);
            Click(summon);
            Assert.That(match.Player.Cells[merge.Target], Is.Not.Null);
            Assert.That(match.Player.Food, Is.EqualTo(foodBefore + 2 - match.Rules.SummonCost));

            int occupied = Enumerable.Range(0, match.Player.Cells.Count).First(slot => match.Player.Cells[slot] != null);
            Click(Find<Button>(duel, $"Your cell {occupied}"));
            Click(Find<Button>(duel, "Ready"));
            Assert.That(sell.IsInteractable(), Is.False);
            int ticks = match.Rules.BattleTicks + DuelSession.TicksPerSecond * 3;
            for (int tick = 0; tick < ticks && match.Phase != DuelPhase.Preparing; ++tick)
                duel.Host.Tick(1d / DuelSession.TicksPerSecond);
            Assert.That(match.Round, Is.EqualTo(match.Rules.BlessingRound));
            var first = Find<Button>(duel, "Blessing Option 1");
            var second = Find<Button>(duel, "Blessing Option 2");
            var offers = match.Capture().Seats[0].BlessingOffers;
            Assert.That(Caption(first), Does.Contain(offers[0].Name));
            Assert.That(Caption(second), Does.Contain(offers[1].Name));
            Click(second);
            Assert.That(match.Player.Blessing.Id, Is.EqualTo(offers[1].Id));
            Assert.That(Find<Text>(duel, "Active Blessing").text, Does.Contain(offers[1].Name));
            Assert.That(first.gameObject.activeSelf || second.gameObject.activeSelf, Is.False);

            Click(Find<Button>(duel, "Return to Showcase"));
            yield return Await(ShowcasePlayerSmoke.Returned(hub, ShowcaseRoute.TrunkDuel));
            yield return Await(hub.ShutdownAsync());
            yield return SceneManager.LoadSceneAsync("SampleScene");
        }

        [UnityTest]
        public IEnumerator TrialsShowStarsAndUnlockASecondBoardAfterReopen()
        {
            string trialData = Path.Combine(Path.GetTempPath(), "m001-unity-trials-" + Guid.NewGuid().ToString("N"));
            yield return SceneManager.LoadSceneAsync(ShowcaseHub.ScenePath);
            var startup = ShowcasePlayerSmoke.ReadyAsync();
            yield return Await(startup);
            var hub = startup.Result;
            var card = hub.View.Cards[(int)ShowcaseRoute.TrunkDuel];
            try
            {
                Click(card);
                yield return Await(ShowcasePlayerSmoke.Playing(hub));
                var duel = ShowcaseHub.FindInScene<TrunkDuelView>(SceneManager.GetActiveScene());
                duel.TrialDataDirectory = trialData;
                Click(Find<Button>(duel, "M001 Trials"));
                yield return Await(WaitForControl<Button>(duel, "M001 Trial 2"));
                var first = Find<Button>(duel, "M001 Trial 1");
                var second = Find<Button>(duel, "M001 Trial 2");
                Assert.That(Caption(first), Is.EqualTo("Lantern Gate  |  0 / 3 stars"));
                Assert.That(Caption(second), Is.EqualTo("Ember Rampart  |  Locked"));
                Assert.That(second.IsInteractable(), Is.False);
                const string missingTheme = "TrunkDuel/TrialThemes/Missing";
                Assert.That(duel.TryLoadTrialTheme(missingTheme, out _), Is.False);
                Assert.That(Find<Text>(duel, "Progression status").text, Does.Contain(missingTheme));

                var practice = duel.Match;
                Click(first);
                Assert.That(duel.Match, Is.Not.SameAs(practice));
                Assert.That(Find<Text>(duel, "M001 Duel").text, Is.EqualTo("Lantern Gate"));
                Assert.That((Color32)Find<Image>(duel, "Backdrop").color, Is.EqualTo(new Color32(20, 39, 40, 255)));
                Assert.That(duel.Match.OpponentLife, Is.EqualTo(2));
                Assert.That(duel.Match.Opponent.Cells[4].HeroId, Is.EqualTo(2));
                yield return PlayMatch(duel, prepareBoard: true, skipFirstRound: true);
                yield return Await(ShowcasePlayerSmoke.WaitAsync(() => Find<Text>(duel, "Action feedback").text.Contains("Best: 2 / 3"),
                    "Lantern Gate star award saved"));

                Click(Find<Button>(duel, "Return to Showcase"));
                yield return Await(ShowcasePlayerSmoke.Returned(hub, ShowcaseRoute.TrunkDuel));
                Click(card);
                yield return Await(ShowcasePlayerSmoke.Playing(hub));
                duel = ShowcaseHub.FindInScene<TrunkDuelView>(SceneManager.GetActiveScene());
                duel.TrialDataDirectory = trialData;
                Click(Find<Button>(duel, "M001 Trials"));
                yield return Await(WaitForControl<Button>(duel, "M001 Trial 2"));
                Assert.That(Caption(Find<Button>(duel, "M001 Trial 1")), Is.EqualTo("Lantern Gate  |  2 / 3 stars"));
                second = Find<Button>(duel, "M001 Trial 2");
                Assert.That(Caption(second), Is.EqualTo("Ember Rampart  |  0 / 3 stars"));
                Click(second);
                Assert.That(Find<Text>(duel, "M001 Duel").text, Is.EqualTo("Ember Rampart"));
                Assert.That((Color32)Find<Image>(duel, "Backdrop").color, Is.EqualTo(new Color32(45, 28, 32, 255)));
                Assert.That(duel.Match.OpponentLife, Is.EqualTo(3));
                Assert.That(duel.Match.Opponent.Cells[10].HeroId, Is.EqualTo(3));
                Click(Find<Button>(duel, "M001 Trials"));
                yield return Await(WaitForControl<Button>(duel, "M001 Solo"));
                Click(Find<Button>(duel, "M001 Solo"));
                Assert.That(Find<Text>(duel, "M001 Duel").text, Is.EqualTo("M001 Duel"));

                Click(Find<Button>(duel, "Return to Showcase"));
                yield return Await(ShowcasePlayerSmoke.Returned(hub, ShowcaseRoute.TrunkDuel));
                yield return Await(hub.ShutdownAsync());
                yield return SceneManager.LoadSceneAsync("SampleScene");
            }
            finally
            {
                if (Directory.Exists(trialData)) Directory.Delete(trialData, recursive: true);
            }
        }

        [UnityTest]
        public IEnumerator FirstMatchReopensTheSecondLessonAndEntersPractice()
        {
            tutorialData = Path.Combine(Path.GetTempPath(), "m098-unity-" + Guid.NewGuid().ToString("N"));
            yield return SceneManager.LoadSceneAsync(ShowcaseHub.ScenePath);
            var startup = ShowcasePlayerSmoke.ReadyAsync();
            yield return Await(startup);
            var hub = tutorialHub = startup.Result;
            hub.TutorialDataDirectory = tutorialData;
            Click(hub.View.Tutorial);
            yield return Await(ShowcasePlayerSmoke.Playing(hub));
            var duel = ShowcaseHub.FindInScene<TrunkDuelView>(SceneManager.GetActiveScene());
            yield return Await(ShowcasePlayerSmoke.WaitAsync(() => duel.TutorialStep == DuelTutorialStep.FirstSummon, "First Match opening"));
            var ready = Find<Button>(duel, "Ready");
            Assert.That(ready.IsInteractable(), Is.False);
            var summon = Find<Button>(duel, "Summon");
            Click(summon);
            Click(summon);
            Assert.That(summon.IsInteractable(), Is.False);
            int columnCount = duel.Match.Rules.Columns;
            DragMerge(duel, 0, 1, new[] { columnCount + 1 });
            Click(ready);
            yield return Await(StepTutorialUntil(duel, DuelTutorialStep.SecondSell));
            Click(Find<Button>(duel, "Return to Showcase"));
            yield return Await(ShowcasePlayerSmoke.Returned(hub, ShowcaseRoute.TrunkDuel));

            Click(hub.View.Tutorial);
            yield return Await(ShowcasePlayerSmoke.Playing(hub));
            duel = ShowcaseHub.FindInScene<TrunkDuelView>(SceneManager.GetActiveScene());
            yield return Await(ShowcasePlayerSmoke.WaitAsync(() => duel.TutorialStep == DuelTutorialStep.SecondSell, "M098 checkpoint"));
            Assert.That(duel.Match.Round, Is.EqualTo(2));
            Click(Find<Button>(duel, "Your cell 0"));
            Click(Find<Button>(duel, "Sell Hero"));
            Click(Find<Button>(duel, "Summon"));
            Click(Find<Button>(duel, "Blessing Option 1"));
            Click(Find<Button>(duel, "Ready"));
            yield return Await(StepTutorialUntil(duel, DuelTutorialStep.Completed));
            yield return Await(ShowcasePlayerSmoke.WaitAsync(() => Find<Button>(duel, "M098 Practice").IsInteractable(), "Saved First Match"));
            Click(Find<Button>(duel, "M098 Practice"));
            Assert.That(duel.TutorialStep, Is.Null);
            Assert.That(duel.Match.Player.Cells.All(cell => cell == null), Is.True);
            Click(Find<Button>(duel, "Return to Showcase"));
            yield return Await(ShowcasePlayerSmoke.Returned(hub, ShowcaseRoute.TrunkDuel));
        }

        [UnityTearDown]
        public IEnumerator CloseTutorialFixture()
        {
            if (tutorialData == null) yield break;
            if (tutorialHub != null) yield return Await(tutorialHub.ShutdownAsync());
            yield return SceneManager.LoadSceneAsync("SampleScene");
            if (Directory.Exists(tutorialData)) Directory.Delete(tutorialData, recursive: true);
            tutorialData = null;
            tutorialHub = null;
        }

        private static Task StepTutorialUntil(TrunkDuelView duel, DuelTutorialStep step) =>
            ShowcasePlayerSmoke.WaitAsync(() =>
            {
                if (duel.TutorialStep == step) return true;
                duel.Host.Tick(.1);
                return duel.TutorialStep == step;
            }, step.ToString());

        private static IEnumerator PlayMatch(TrunkDuelView duel, bool prepareBoard, bool skipFirstRound = false)
        {
            var match = duel.Match;
            var summon = Find<Button>(duel, "Summon");
            var ready = Find<Button>(duel, "Ready");
            for (int round = 0; round < match.Rules.MaxRounds && match.Phase != DuelPhase.Finished; ++round)
            {
                Assert.That(match.Phase, Is.EqualTo(DuelPhase.Preparing));
                if (prepareBoard && (!skipFirstRound || round > 0))
                {
                    for (int action = 0; action < match.Player.Cells.Count * 2; ++action)
                    {
                        if (CanSummon(match)) Click(summon);
                        else
                        {
                            var merge = FindMerge(match.Player);
                            if (merge.Source < 0) break;
                            DragMerge(duel, merge.Source, merge.Target, merge.Allies);
                        }
                        yield return null;
                    }
                }

                Click(ready);
                int maxTicks = match.Rules.BattleTicks + DuelSession.TicksPerSecond * 3;
                for (int tick = 0; tick < maxTicks && (match.Phase == DuelPhase.Fighting || match.Phase == DuelPhase.RoundResult); ++tick)
                    duel.Host.Tick(1d / DuelSession.TicksPerSecond);
                yield return null;
            }
            Assert.That(match.Phase, Is.EqualTo(DuelPhase.Finished));
        }

        private static string Caption(Button button) => button.GetComponentInChildren<Text>().text;

        private static Task WaitForControl<T>(TrunkDuelView duel, string name) where T : Behaviour => ShowcasePlayerSmoke.WaitAsync(
            () => duel.gameObject.scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<T>()).Any(item => item.name == name && item.isActiveAndEnabled), name);

        private static bool CanSummon(DuelSession match) =>
            match.Player.Food >= match.Rules.SummonCost && match.Player.Cells.Any(cell => cell == null);

        private static (int Source, int Target, int[] Allies) FindMerge(DuelBoard board)
        {
            var best = (Source: -1, Target: -1, Allies: Array.Empty<int>());
            for (int source = 0; source < board.Cells.Count; ++source)
            for (int target = 0; target < board.Cells.Count; ++target)
            {
                if (!board.CanMerge(source, target)) continue;
                int[] allies = board.PreviewMerge(source, target).ToArray();
                if (best.Source < 0 || allies.Length > best.Allies.Length) best = (source, target, allies);
            }
            return best;
        }

        private static void DragMerge(TrunkDuelView duel, int source, int target, int[] expected)
        {
            Canvas.ForceUpdateCanvases();
            var from = Find<RectTransform>(duel, $"Your cell {source}");
            var to = Find<RectTransform>(duel, $"Your cell {target}");
            var pointer = new PointerEventData(EventSystem.current)
            {
                button = PointerEventData.InputButton.Left,
                position = RectTransformUtility.WorldToScreenPoint(null, from.TransformPoint(from.rect.center))
            };
            Assert.That(ExecuteEvents.Execute(from.gameObject, pointer, ExecuteEvents.beginDragHandler), Is.True);
            pointer.position = RectTransformUtility.WorldToScreenPoint(null, to.TransformPoint(to.rect.center));
            ExecuteEvents.Execute(to.gameObject, pointer, ExecuteEvents.pointerEnterHandler);
            Assert.That(ExecuteEvents.Execute(from.gameObject, pointer, ExecuteEvents.dragHandler), Is.True);
            Assert.That(duel.PreviewedCells, Is.EquivalentTo(expected));
            Assert.That(ExecuteEvents.Execute(from.gameObject, pointer, ExecuteEvents.endDragHandler), Is.True);
            Assert.That(duel.PreviewedCells, Is.Empty);
        }

        private static T Find<T>(TrunkDuelView duel, string name) where T : Component => duel.gameObject.scene
            .GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>()).Single(item => item.name == name);

        private static void Click(Button button)
        {
            Assert.That(button.isActiveAndEnabled && button.IsInteractable(), Is.True, button.name);
            var pointer = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
            Assert.That(ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerClickHandler), Is.True);
        }

        private static IEnumerator Await(Task task)
        {
            while (!task.IsCompleted) yield return null;
            task.GetAwaiter().GetResult();
        }
    }
}
