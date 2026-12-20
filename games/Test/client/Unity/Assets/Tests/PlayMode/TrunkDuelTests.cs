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
        private string campaignData;
        private ShowcaseHub campaignHub;

        [UnityTest]
        public IEnumerator CampaignComparesTwoUnlockedSquadsWhenNoRelicDraftIsPending()
        {
            campaignData = Path.Combine(Path.GetTempPath(), "trunk-squad-comparison-" + Guid.NewGuid().ToString("N"));
            yield return Await(SeedChapterTwoBossReadyAsync(campaignData));
            var seed = TrunkDuelCampaignSession.LoadOrCreateAsync(campaignData);
            yield return Await(seed);
            Assert.That(seed.Result.TryUnlockHero(109, out _), Is.True);
            Assert.That(seed.Result.TryUnlockHero(110, out _), Is.True);
            yield return Await(seed.Result.SaveAsync());

            yield return SceneManager.LoadSceneAsync(ShowcaseHub.ScenePath);
            var startup = ShowcasePlayerSmoke.ReadyAsync();
            yield return Await(startup);
            campaignHub = startup.Result;
            Click(campaignHub.View.Cards[(int)ShowcaseRoute.TrunkDuel]);
            yield return Await(ShowcasePlayerSmoke.Playing(campaignHub));
            var duel = ShowcaseHub.FindInScene<TrunkDuelView>(SceneManager.GetActiveScene());
            duel.CampaignDataDirectory = campaignData;
            Click(Find<Button>(duel, "M001 Campaign Roster Toggle"));
            yield return Await(WaitForControl<Button>(duel, "Challenge 1-1"));
            Click(Find<Button>(duel, "Chapter 2"));
            yield return Await(WaitForControl<Button>(duel, "Challenge 2-4"));
            Click(Find<Button>(duel, "Challenge 2-4"));
            Click(Find<Button>(duel, "Summon"));
            Click(Find<Button>(duel, "Summon"));
            var lost = duel.Match;
            yield return PlayMatch(duel, prepareBoard: false);
            Assert.That(Find<Text>(duel, "Duel result").text, Is.EqualTo("Defeat"));

            Button compare = Find<Button>(duel, "M001 Compare Squad");
            Click(compare);
            yield return Await(WaitForControl<Button>(duel, "M001 Squad Option 2"));
            Assert.That(Find<Text>(duel, "M001 Squad Comparison Context").text, Does.Contain("Projected defeat"));
            StringAssert.Contains("Vex Railshot (Marksman)", Caption(Find<Button>(duel, "M001 Squad Option 1")));
            StringAssert.Contains("50% squad HP", Caption(Find<Button>(duel, "M001 Squad Option 1")));
            Button vanguard = Find<Button>(duel, "M001 Squad Option 2");
            StringAssert.Contains("Kael Voltguard (Vanguard)", Caption(vanguard));
            StringAssert.Contains("47% squad HP", Caption(vanguard));
            Assert.That(duel.Match, Is.SameAs(lost));
            Click(vanguard);
            Assert.That(duel.Match, Is.Not.SameAs(lost));
            Assert.That(duel.Match.Player.Food, Is.Zero);
            Assert.That(duel.Match.Player.Cells.Any(piece => piece?.HeroId == 109), Is.True);
            yield return PlayMatch(duel, prepareBoard: false);
            Assert.That(Find<Text>(duel, "Duel result").text, Is.EqualTo("Victory"));
            Assert.That(Find<Text>(duel, "M001 Competitive Result").text, Does.Contain("47% squad HP"));

            Click(Find<Button>(duel, "Return to Showcase"));
            Click(Find<Button>(duel, "Close Campaign"));
            Click(Find<Button>(duel, "Return to Showcase"));
            yield return Await(ShowcasePlayerSmoke.Returned(campaignHub, ShowcaseRoute.TrunkDuel));
            var reopened = TrunkDuelCampaignSession.LoadOrCreateAsync(campaignData);
            yield return Await(reopened);
            Assert.That(reopened.Result.ActiveDeckHeroIds, Contains.Item(109));
            Assert.That(reopened.Result.ActiveDeckHeroIds.Contains(116), Is.False);
            Assert.That(reopened.Result.HighestClearedStage, Is.EqualTo(8));
        }

        [UnityTest]
        public IEnumerator CampaignComparesPendingRelicsAndDraftsOneForTheEclipseRetry()
        {
            campaignData = Path.Combine(Path.GetTempPath(), "trunk-relic-comparison-" + Guid.NewGuid().ToString("N"));
            yield return Await(SeedEclipseReadyAsync(campaignData));
            yield return SceneManager.LoadSceneAsync(ShowcaseHub.ScenePath);
            var startup = ShowcasePlayerSmoke.ReadyAsync();
            yield return Await(startup);
            campaignHub = startup.Result;
            Click(campaignHub.View.Cards[(int)ShowcaseRoute.TrunkDuel]);
            yield return Await(ShowcasePlayerSmoke.Playing(campaignHub));
            var duel = ShowcaseHub.FindInScene<TrunkDuelView>(SceneManager.GetActiveScene());
            duel.CampaignDataDirectory = campaignData;

            Click(Find<Button>(duel, "M001 Campaign Roster Toggle"));
            yield return Await(WaitForControl<Button>(duel, "Challenge 1-1"));
            Click(Find<Button>(duel, "Tab Relics"));
            yield return Await(WaitForControl<Button>(duel, "RollDraft"));
            Click(Find<Button>(duel, "RollDraft"));
            yield return Await(WaitForControl<Button>(duel, "Pick_relic_sovereign_banner"));
            Click(Find<Button>(duel, "Tab Campaign"));
            yield return Await(WaitForControl<Button>(duel, "Chapter 4"));
            Click(Find<Button>(duel, "Chapter 4"));
            yield return Await(WaitForControl<Button>(duel, "Challenge 4-4"));
            Click(Find<Button>(duel, "Challenge 4-4"));
            Click(Find<Button>(duel, "Summon"));
            Click(Find<Button>(duel, "Summon"));
            DuelSession lost = duel.Match;
            var formation = lost.Player.Cells.ToArray();
            int food = lost.Player.Food;
            yield return PlayMatch(duel, prepareBoard: false);
            Assert.That(Find<Text>(duel, "Duel result").text, Is.EqualTo("Defeat"));

            Click(Find<Button>(duel, "M001 Compare Relics"));
            yield return Await(WaitForControl<Button>(duel, "Pick_relic_sovereign_banner"));
            string Projection(string id) => Find<RectTransform>(duel, "Draft_" + id)
                .GetComponentsInChildren<Text>().Single(label => label.name == "PowerDelta").text;
            Assert.That(Projection("relic_amber_lens"), Does.Contain("Projected defeat"));
            Assert.That(Projection("relic_sovereign_banner"), Is.EqualTo("Projected victory · 10% squad HP"));
            Assert.That(Projection("relic_feather_pin"), Does.Contain("Projected defeat"));
            Assert.That(Find<Button>(duel, "ClearRunRelics").interactable, Is.False);

            var equipped = TrunkDuelCampaignSession.LoadOrCreateAsync(campaignData);
            yield return Await(equipped);
            Assert.That(equipped.Result.EquippedRelicIds, Is.EqualTo(new[] { 206, 217 }));
            Button relic = Find<Button>(duel, "Pick_relic_sovereign_banner");
            Assert.That(Caption(relic), Is.EqualTo("Draft & Retry"));
            Click(relic);
            Assert.That(duel.Match, Is.Not.SameAs(lost));
            Assert.That(duel.Match.Phase, Is.EqualTo(DuelPhase.Preparing));
            Assert.That(duel.Match.Player.Cells, Is.EqualTo(formation));
            Assert.That(duel.Match.Player.Food, Is.EqualTo(food));
            yield return PlayMatch(duel, prepareBoard: false);
            Assert.That(Find<Text>(duel, "Duel result").text, Is.EqualTo("Victory"));
            Assert.That(Find<Text>(duel, "M001 Competitive Result").text, Does.Contain("10% squad HP"));

            Click(Find<Button>(duel, "Return to Showcase"));
            Click(Find<Button>(duel, "Close Campaign"));
            Click(Find<Button>(duel, "Return to Showcase"));
            yield return Await(ShowcasePlayerSmoke.Returned(campaignHub, ShowcaseRoute.TrunkDuel));
            var reopened = TrunkDuelCampaignSession.LoadOrCreateAsync(campaignData);
            yield return Await(reopened);
            Assert.That(reopened.Result.EquippedRelicIds, Is.EqualTo(new[] { 206, 217, 223 }));
            Assert.That(reopened.Result.DraftRound, Is.EqualTo(3));
            Assert.That(reopened.Result.HighestClearedStage, Is.EqualTo(16));
        }

        [UnityTest]
        public IEnumerator CampaignDefeatOffersAProjectedMoveThatCanWinTheRetry()
        {
            campaignData = Path.Combine(Path.GetTempPath(), "trunk-formation-advice-" + Guid.NewGuid().ToString("N"));
            yield return Await(SeedChapterTwoBossReadyAsync(campaignData));
            yield return SceneManager.LoadSceneAsync(ShowcaseHub.ScenePath);
            var startup = ShowcasePlayerSmoke.ReadyAsync();
            yield return Await(startup);
            campaignHub = startup.Result;
            Click(campaignHub.View.Cards[(int)ShowcaseRoute.TrunkDuel]);
            yield return Await(ShowcasePlayerSmoke.Playing(campaignHub));
            var duel = ShowcaseHub.FindInScene<TrunkDuelView>(SceneManager.GetActiveScene());
            duel.CampaignDataDirectory = campaignData;

            Click(Find<Button>(duel, "M001 Campaign Roster Toggle"));
            yield return Await(WaitForControl<Button>(duel, "Challenge 1-1"));
            Click(Find<Button>(duel, "Chapter 2"));
            yield return Await(WaitForControl<Button>(duel, "Challenge 2-4"));
            Click(Find<Button>(duel, "Challenge 2-4"));
            Click(Find<Button>(duel, "Summon"));
            Click(Find<Button>(duel, "Summon"));
            var original = duel.Match.Player.Cells.ToArray();
            int food = duel.Match.Player.Food;
            yield return PlayMatch(duel, prepareBoard: false);
            Assert.That(Find<Text>(duel, "Duel result").text, Is.EqualTo("Defeat"));

            Click(Find<Button>(duel, "Restart"));
            Assert.That(duel.Match.Player.Cells, Is.EqualTo(original));
            Button advice = Find<Button>(duel, "M001 Formation Advice");
            Assert.That(EventSystem.current.currentSelectedGameObject, Is.SameAs(advice.gameObject));
            Click(advice);
            yield return Await(ShowcasePlayerSmoke.WaitAsync(() => Caption(advice) == "Apply Suggested Move", "projected formation move"));
            Assert.That(Find<Text>(duel, "Action feedback").text, Does.Contain("Projected victory"));
            Assert.That(Find<RectTransform>(duel, "M001 Move From").gameObject.activeInHierarchy, Is.True);
            Assert.That(Find<RectTransform>(duel, "M001 Move To").gameObject.activeInHierarchy, Is.True);
            Assert.That(duel.Match.Player.Cells, Is.EqualTo(original));

            int source = Enumerable.Range(0, original.Length).First(i => original[i] != null);
            int empty = Array.FindIndex(original, piece => piece == null);
            DragMerge(duel, source, empty, Array.Empty<int>());
            Assert.That(Caption(advice), Is.EqualTo("Suggest Move"));
            Assert.That(duel.gameObject.scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<RectTransform>())
                .Any(rect => rect.name == "M001 Move To"), Is.False);
            DragMerge(duel, empty, source, Array.Empty<int>());
            Assert.That(duel.Match.Player.Cells, Is.EqualTo(original));

            Click(advice);
            yield return Await(ShowcasePlayerSmoke.WaitAsync(() => Caption(advice) == "Apply Suggested Move", "recalculated formation move"));
            Click(advice);
            var updated = duel.Match.Player.Cells;
            Assert.That(updated.Where(piece => piece != null), Is.EquivalentTo(original.Where(piece => piece != null)));
            int changed = Enumerable.Range(0, original.Length).Count(i => !ReferenceEquals(updated[i], original[i]));
            Assert.That(changed, Is.EqualTo(2));
            Assert.That(duel.Match.Player.Food, Is.EqualTo(food));

            yield return PlayMatch(duel, prepareBoard: false);
            Assert.That(Find<Text>(duel, "Duel result").text, Is.EqualTo("Victory"));
        }

        [UnityTest]
        public IEnumerator CampaignDeploysOnTheLiveBoardAndSavesAfterVictory()
        {
            campaignData = Path.Combine(Path.GetTempPath(), "trunk-campaign-" + Guid.NewGuid().ToString("N"));
            yield return SceneManager.LoadSceneAsync(ShowcaseHub.ScenePath);
            var startup = ShowcasePlayerSmoke.ReadyAsync();
            yield return Await(startup);
            campaignHub = startup.Result;
            Click(campaignHub.View.Cards[(int)ShowcaseRoute.TrunkDuel]);
            yield return Await(ShowcasePlayerSmoke.Playing(campaignHub));
            var duel = ShowcaseHub.FindInScene<TrunkDuelView>(SceneManager.GetActiveScene());
            duel.CampaignDataDirectory = campaignData;
            DuelSession practice = duel.Match;

            Click(Find<Button>(duel, "M001 Campaign Roster Toggle"));
            yield return Await(WaitForControl<Button>(duel, "Challenge 1-1"));
            Assert.That(Find<Button>(duel, "Challenge 1-2").interactable, Is.False);
            Click(Find<Button>(duel, "Challenge 1-1"));
            var battle = duel.Match;
            Assert.That(battle, Is.Not.SameAs(practice));
            Assert.That(battle.Phase, Is.EqualTo(DuelPhase.Preparing));
            Assert.That(battle.Opponent.Cells.Count(cell => cell != null), Is.EqualTo(3));
            int enemySlot = Enumerable.Range(0, battle.Opponent.Cells.Count).First(i => battle.Opponent.Cells[i] != null);
            int anotherEnemySlot = Enumerable.Range(enemySlot + 1, battle.Opponent.Cells.Count - enemySlot - 1)
                .First(i => battle.Opponent.Cells[i] != null);
            Click(Find<Button>(duel, $"Rival cell {enemySlot}"));
            var scoutedHero = TrunkDuelExtendedCatalog.GetHero(battle.Opponent.Cells[enemySlot].HeroId);
            Assert.That(Find<Text>(duel, "M001 Competitive Result").text, Does.Contain(scoutedHero.Name));
            Assert.That(Find<Text>(duel, "M001 Competitive Result Progress").text, Does.Contain($"{scoutedHero.BaseRange} range"));
            var otherEnemy = Find<Button>(duel, $"Rival cell {anotherEnemySlot}");
            EventSystem.current.SetSelectedGameObject(otherEnemy.gameObject);
            Assert.That(ExecuteEvents.Execute(otherEnemy.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler), Is.True);
            var secondHero = TrunkDuelExtendedCatalog.GetHero(battle.Opponent.Cells[anotherEnemySlot].HeroId);
            Assert.That(Find<Text>(duel, "M001 Competitive Result").text, Does.Contain(secondHero.Name));

            int source = Enumerable.Range(0, battle.Player.Cells.Count).First(i => battle.Player.Cells[i] != null);
            int target = Enumerable.Range(0, battle.Player.Cells.Count).First(i => battle.Player.Cells[i] == null);
            DuelPiece moved = battle.Player.Cells[source];
            DragMerge(duel, source, target, Array.Empty<int>());
            Assert.That(battle.Player.Cells[target], Is.SameAs(moved));
            Assert.That(battle.Player.Cells[source], Is.Null);

            yield return PlayMatch(duel, prepareBoard: false);
            Assert.That(battle.Fight.Tick, Is.GreaterThan(0));
            Assert.That(Find<Text>(duel, "Duel result").text, Is.EqualTo("Victory"));
            Assert.That(Find<Text>(duel, "M001 Competitive Result").text, Does.Contain("squad HP"));
            Assert.That(Caption(Find<Button>(duel, "Return to Showcase")), Is.EqualTo("Back to Campaign"));
            Assert.That(otherEnemy.interactable, Is.False);
            Click(Find<Button>(duel, "Restart"));
            Assert.That(duel.Match.Player.Cells[target], Is.SameAs(moved));
            Assert.That(duel.Match.Player.Food, Is.EqualTo(battle.Player.Food));
            Assert.That(Find<Text>(duel, "M001 Competitive Result").text, Does.Contain(secondHero.Name));
            Click(Find<Button>(duel, "Restart"));
            Assert.That(duel.Match.Player.Cells[target], Is.Null);
            Assert.That(duel.Match.Player.Cells[source].HeroId, Is.EqualTo(moved.HeroId));
            Click(Find<Button>(duel, "Return to Showcase"));
            yield return null;
            Assert.That(duel.Match, Is.SameAs(practice));
            Assert.That(Find<Text>(duel, "BattleSummaryHeading").text, Does.Contain("VICTORY · 1-1"));
            Assert.That(Find<Button>(duel, "Challenge 1-2").interactable, Is.True);

            Click(Find<Button>(duel, "Challenge 1-2"));
            Click(Find<Button>(duel, "Return to Showcase"));
            yield return null;
            Assert.That(Find<Button>(duel, "Challenge 1-3").interactable, Is.False);
            Click(Find<Button>(duel, "Close Campaign"));
            Click(Find<Button>(duel, "Return to Showcase"));
            yield return Await(ShowcasePlayerSmoke.Returned(campaignHub, ShowcaseRoute.TrunkDuel));

            Click(campaignHub.View.Cards[(int)ShowcaseRoute.TrunkDuel]);
            yield return Await(ShowcasePlayerSmoke.Playing(campaignHub));
            duel = ShowcaseHub.FindInScene<TrunkDuelView>(SceneManager.GetActiveScene());
            duel.CampaignDataDirectory = campaignData;
            Click(Find<Button>(duel, "M001 Campaign Roster Toggle"));
            yield return Await(WaitForControl<Button>(duel, "Challenge 1-1"));
            Assert.That(Caption(Find<Button>(duel, "Challenge 1-1")), Is.EqualTo("Prepare Rematch"));
            Assert.That(Find<Button>(duel, "Challenge 1-2").interactable, Is.True);
            Assert.That(Find<Button>(duel, "Challenge 1-3").interactable, Is.False);
        }

        [UnityTearDown]
        public IEnumerator CleanupCampaign()
        {
            if (campaignData == null) yield break;
            if (campaignHub != null) yield return Await(campaignHub.ShutdownAsync());
            yield return SceneManager.LoadSceneAsync("SampleScene");
            if (Directory.Exists(campaignData)) Directory.Delete(campaignData, recursive: true);
            campaignData = null;
            campaignHub = null;
        }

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
            // 2★ hero requires two-step confirmation so players cannot accidentally sell high-star units.
            Click(sell);
            Assert.That(match.Player.Cells[merge.Target], Is.Not.Null);
            Assert.That(match.Player.Food, Is.EqualTo(foodBefore));
            Assert.That(Caption(sell), Is.EqualTo("Confirm Sell (+2)"));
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
        public IEnumerator BoutiquePolishVerifiesSpeedToggleNonOverlappingLayoutFourStarBadgeAndZeroAudioLeaks()
        {
            Assert.That(DuelBoardUi.FormatStarBadge(1), Is.EqualTo("★"));
            Assert.That(DuelBoardUi.FormatStarBadge(2), Is.EqualTo("★★"));
            Assert.That(DuelBoardUi.FormatStarBadge(3), Is.EqualTo("★★★"));
            Assert.That(DuelBoardUi.FormatStarBadge(4), Is.EqualTo("★★★★"));

            yield return SceneManager.LoadSceneAsync(ShowcaseHub.ScenePath);
            var startup = ShowcasePlayerSmoke.ReadyAsync();
            yield return Await(startup);
            var hub = startup.Result;
            Click(hub.View.Cards[(int)ShowcaseRoute.TrunkDuel]);
            yield return Await(ShowcasePlayerSmoke.Playing(hub));

            var duel = ShowcaseHub.FindInScene<TrunkDuelView>(SceneManager.GetActiveScene());
            Canvas.ForceUpdateCanvases();

            // 1. Verify 1x / 2x / 3x battle speed toggle
            var speedButton = Find<Button>(duel, "Battle Speed");
            Assert.That(duel.BattleSpeedMultiplier, Is.EqualTo(1));
            Assert.That(Caption(speedButton), Is.EqualTo("1x"));
            Click(speedButton);
            Assert.That(duel.BattleSpeedMultiplier, Is.EqualTo(2));
            Assert.That(Caption(speedButton), Is.EqualTo("2x"));
            Click(speedButton);
            Assert.That(duel.BattleSpeedMultiplier, Is.EqualTo(3));
            Assert.That(Caption(speedButton), Is.EqualTo("3x"));
            Click(speedButton);
            Assert.That(duel.BattleSpeedMultiplier, Is.EqualTo(1));
            Assert.That(Caption(speedButton), Is.EqualTo("1x"));

            // 2. Verify non-overlapping bottom-bar UI rects and header vs Campaign toggle
            Rect sellRect = ScreenRectOf(Find<RectTransform>(duel, "Sell Hero"));
            Rect suppliesRect = ScreenRectOf(Find<RectTransform>(duel, "Food counter"));
            Rect selectedRect = ScreenRectOf(Find<RectTransform>(duel, "Selected Hero"));
            Rect hintRect = ScreenRectOf(Find<RectTransform>(duel, "Action feedback"));
            Rect headerRect = ScreenRectOf(Find<RectTransform>(duel, "Match header"));
            Rect campaignToggleRect = ScreenRectOf(Find<RectTransform>(duel, "M001 Campaign Roster Toggle"));

            Assert.That(sellRect.Overlaps(suppliesRect), Is.False, "SellButton must not overlap Food counter.");
            Assert.That(sellRect.Overlaps(selectedRect), Is.False, "SellButton must not overlap Selected Hero.");
            Assert.That(suppliesRect.Overlaps(selectedRect), Is.False, "Food counter must not overlap Selected Hero.");
            Assert.That(sellRect.Overlaps(hintRect), Is.False, "SellButton must not overlap Action feedback.");
            Assert.That(campaignToggleRect.Overlaps(headerRect), Is.False, "Campaign toggle must not overlap Match header.");

            // 3. Trigger UI audio & overlay, then return to Showcase and verify zero AudioSource leaks
            Click(Find<Button>(duel, "Summon"));
            Click(Find<Button>(duel, "M001 Campaign Roster Toggle"));
            yield return null;
            Click(Find<Button>(duel, "Close Campaign"));
            Click(Find<Button>(duel, "Return to Showcase"));
            yield return Await(ShowcasePlayerSmoke.Returned(hub, ShowcaseRoute.TrunkDuel));
            Assert.That(UnityEngine.Object.FindObjectsOfType<AudioSource>().Length, Is.Zero,
                "Returning from TrunkDuel must leave zero AudioSource instances.");

            yield return Await(hub.ShutdownAsync());
            yield return SceneManager.LoadSceneAsync("SampleScene");
        }

        [UnityTest]
        public IEnumerator CampaignAutoArrangeButtonRepositionsFormationWithoutOverlapAndZeroAudioLeaks()
        {
            campaignData = Path.Combine(Path.GetTempPath(), "trunk-autoarrange-" + Guid.NewGuid().ToString("N"));
            yield return SceneManager.LoadSceneAsync(ShowcaseHub.ScenePath);
            var startup = ShowcasePlayerSmoke.ReadyAsync();
            yield return Await(startup);
            campaignHub = startup.Result;
            Click(campaignHub.View.Cards[(int)ShowcaseRoute.TrunkDuel]);
            yield return Await(ShowcasePlayerSmoke.Playing(campaignHub));
            var duel = ShowcaseHub.FindInScene<TrunkDuelView>(SceneManager.GetActiveScene());
            duel.CampaignDataDirectory = campaignData;

            // Auto Arrange must stay hidden outside Campaign preparation.
            Assert.That(duel.gameObject.scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<Button>())
                .Any(btn => btn.name == "Auto Arrange"), Is.False);

            // Verify Campaign overlay counter-hint, Roster live synergy advice, and Endless milestone progress bar.
            Click(Find<Button>(duel, "M001 Campaign Roster Toggle"));
            yield return Await(WaitForControl<Button>(duel, "Challenge 1-1"));
            Assert.That(Find<Text>(duel, "BannerText").text, Does.Contain("Solar Bulwark"));

            Click(Find<Button>(duel, "Tab Roster"));
            yield return null;
            Assert.That(Find<Text>(duel, "SynergyAdviceText").text, Is.Not.Empty);

            Click(Find<Button>(duel, "Tab Campaign"));
            yield return null;
            Click(Find<Button>(duel, "Chapter Endless"));
            yield return null;
            Assert.That(Find<Text>(duel, "BannerText").text, Does.Contain("Next Milestone:"));
            Assert.That(Find<RectTransform>(duel, "EndlessMilestoneTrack"), Is.Not.Null);

            Click(Find<Button>(duel, "Chapter 1"));
            yield return null;
            Click(Find<Button>(duel, "Challenge 1-1"));
            yield return null;
            Canvas.ForceUpdateCanvases();

            var battle = duel.Match;
            Assert.That(battle.Phase, Is.EqualTo(DuelPhase.Preparing));

            var autoArrange = Find<Button>(duel, "Auto Arrange");
            Assert.That(autoArrange.isActiveAndEnabled && autoArrange.IsInteractable(), Is.True);

            // Verify Auto Arrange does not overlap bottom-bar controls or Campaign Context label.
            Rect autoArrangeRect = ScreenRectOf(autoArrange.GetComponent<RectTransform>());
            string[] neighborControls =
            {
                "Sell Hero", "Summon", "Ready", "Battle Speed", "Restart",
                "Return to Showcase", "Food counter", "Selected Hero",
                "Action feedback", "M001 Campaign Context"
            };
            foreach (string controlName in neighborControls)
            {
                Rect otherRect = ScreenRectOf(Find<RectTransform>(duel, controlName));
                Assert.That(autoArrangeRect.Overlaps(otherRect), Is.False,
                    $"Auto Arrange must not overlap {controlName}.");
            }

            // Scramble a Vanguard to column 0 and a ranged hero to the frontmost column.
            int columns = battle.Rules.Columns;
            int vanguardSlot = Enumerable.Range(0, battle.Player.Cells.Count)
                .First(i => battle.Player.Cells[i] != null &&
                            TrunkDuelExtendedCatalog.GetHero(battle.Player.Cells[i].HeroId).HeroClass == TrunkDuelHeroClass.Vanguard);
            int rangedSlot = Enumerable.Range(0, battle.Player.Cells.Count)
                .First(i => battle.Player.Cells[i] != null &&
                            TrunkDuelExtendedCatalog.GetHero(battle.Player.Cells[i].HeroId).HeroClass != TrunkDuelHeroClass.Vanguard);
            if (vanguardSlot != 0)
            {
                battle.Player.TryReposition(vanguardSlot, 0);
                if (rangedSlot == 0) rangedSlot = vanguardSlot;
            }
            if (rangedSlot != columns - 1)
            {
                battle.Player.TryReposition(rangedSlot, columns - 1);
            }

            int piecesBefore = battle.Player.Cells.Count(p => p != null);
            Click(autoArrange);
            yield return null;

            Assert.That(battle.Player.Cells.Count(p => p != null), Is.EqualTo(piecesBefore));
            string hintText = Find<Text>(duel, "Action feedback").text;
            Assert.That(hintText, Does.Contain("Auto-arranged"));
            Assert.That(hintText, Does.Contain("(Frontline / Backline)"));

            for (int slot = 0; slot < battle.Player.Cells.Count; slot++)
            {
                DuelPiece piece = battle.Player.Cells[slot];
                if (piece == null) continue;
                int x = slot % columns;
                if (TrunkDuelExtendedCatalog.GetHero(piece.HeroId).HeroClass == TrunkDuelHeroClass.Vanguard)
                {
                    Assert.That(x, Is.EqualTo(columns - 1), "Vanguards must move to frontmost column.");
                }
                else
                {
                    Assert.That(x, Is.LessThan(columns - 1), "Ranged units must move to rear columns.");
                }
            }

            // Auto Arrange must hide once Ready transitions out of Preparing phase.
            Click(Find<Button>(duel, "Ready"));
            yield return null;
            Assert.That(autoArrange.gameObject.activeInHierarchy, Is.False);

            // Exit cleanly to Showcase and verify zero AudioSource leaks.
            Click(Find<Button>(duel, "Return to Showcase"));
            yield return null;
            Click(Find<Button>(duel, "Close Campaign"));
            Click(Find<Button>(duel, "Return to Showcase"));
            yield return Await(ShowcasePlayerSmoke.Returned(campaignHub, ShowcaseRoute.TrunkDuel));
            Assert.That(UnityEngine.Object.FindObjectsOfType<AudioSource>().Length, Is.Zero,
                "Exiting TrunkDuel after Campaign Auto Arrange must leave zero AudioSource instances.");
        }

        [UnityTest]
        public IEnumerator RosterAutoBuildBestSquadUpdatesDeckWithoutOverlapAndZeroAudioLeaks()
        {
            campaignData = Path.Combine(Path.GetTempPath(), "trunk-autobuild-" + Guid.NewGuid().ToString("N"));
            yield return SceneManager.LoadSceneAsync(ShowcaseHub.ScenePath);
            var startup = ShowcasePlayerSmoke.ReadyAsync();
            yield return Await(startup);
            campaignHub = startup.Result;
            Click(campaignHub.View.Cards[(int)ShowcaseRoute.TrunkDuel]);
            yield return Await(ShowcasePlayerSmoke.Playing(campaignHub));
            var duel = ShowcaseHub.FindInScene<TrunkDuelView>(SceneManager.GetActiveScene());
            duel.CampaignDataDirectory = campaignData;

            Click(Find<Button>(duel, "M001 Campaign Roster Toggle"));
            yield return Await(WaitForControl<Button>(duel, "Challenge 1-1"));
            Click(Find<Button>(duel, "Tab Roster"));
            yield return null;
            Canvas.ForceUpdateCanvases();

            var autoBuild = Find<Button>(duel, "M001 Auto Build Squad");
            Assert.That(autoBuild.isActiveAndEnabled && autoBuild.IsInteractable(), Is.True);

            // Verify zero UI overlap and full containment inside SynergySidebar.
            Rect autoBuildRect = ScreenRectOf(autoBuild.GetComponent<RectTransform>());
            Rect sidebarRect = ScreenRectOf(Find<RectTransform>(duel, "SynergySidebar"));
            Assert.That(autoBuildRect.xMin, Is.GreaterThanOrEqualTo(sidebarRect.xMin - 1f));
            Assert.That(autoBuildRect.xMax, Is.LessThanOrEqualTo(sidebarRect.xMax + 1f));
            Assert.That(autoBuildRect.yMin, Is.GreaterThanOrEqualTo(sidebarRect.yMin - 1f));
            Assert.That(autoBuildRect.yMax, Is.LessThanOrEqualTo(sidebarRect.yMax + 1f));

            string[] rosterNeighbors =
            {
                "DeckHeader", "SynergyAdviceBox", "SynergyScroll",
                "SynergyDetailBox", "InspectedHero", "PromoteHero", "HeroGridHost"
            };
            foreach (string controlName in rosterNeighbors)
            {
                Rect otherRect = ScreenRectOf(Find<RectTransform>(duel, controlName));
                Assert.That(autoBuildRect.Overlaps(otherRect), Is.False,
                    $"M001 Auto Build Squad must not overlap {controlName}.");
            }

            Rect promoteRect = ScreenRectOf(Find<RectTransform>(duel, "PromoteHero"));
            Assert.That(promoteRect.yMin, Is.GreaterThanOrEqualTo(sidebarRect.yMin - 1f),
                "PromoteHero must not be clipped below SynergySidebar.");

            // Remove one starter hero to drop active deck to 5/6, then click M001 Auto Build Squad.
            Click(Find<Button>(duel, "Hero_dawnwatch_paladin"));
            yield return null;
            Assert.That(Find<Text>(duel, "DeckHeader").text, Does.Contain("Active Deck (5/6)"));

            Click(Find<Button>(duel, "M001 Auto Build Squad"));
            yield return null;
            Assert.That(Find<Text>(duel, "DeckHeader").text, Does.Contain("Active Deck (6/6)"));
            Assert.That(Find<Text>(duel, "Footer Text").text, Does.Contain("Applied 6-hero squad"));
            Assert.That(Find<RectTransform>(duel, "M001 Campaign Toast").gameObject.activeInHierarchy, Is.True);

            // Finish Stage 1-1 and verify post-battle 3-star checklist renders in the combat report card.
            Click(Find<Button>(duel, "Tab Campaign"));
            yield return null;
            Click(Find<Button>(duel, "Challenge 1-1"));
            yield return PlayMatch(duel, prepareBoard: false);
            Text checklistText = Find<Text>(duel, "ReportStarChecklist");
            Assert.That(checklistText.text, Does.Contain("[OK] Victory"));
            Assert.That(checklistText.text, Does.Contain("Squad HP >="));

            // Exit cleanly to Showcase and verify zero AudioSource leaks.
            Click(Find<Button>(duel, "Return to Showcase"));
            yield return null;
            Click(Find<Button>(duel, "Close Campaign"));
            Click(Find<Button>(duel, "Return to Showcase"));
            yield return Await(ShowcasePlayerSmoke.Returned(campaignHub, ShowcaseRoute.TrunkDuel));
            Assert.That(UnityEngine.Object.FindObjectsOfType<AudioSource>().Length, Is.Zero,
                "Exiting TrunkDuel after M001 Auto Build Squad must leave zero AudioSource instances.");
        }

        [UnityTest]
        public IEnumerator CampaignNextStageChainingAndBoardTraitBadgesRunWithoutOverlapOrAudioLeaks()
        {
            campaignData = Path.Combine(Path.GetTempPath(), "trunk-nextstage-" + Guid.NewGuid().ToString("N"));
            yield return SceneManager.LoadSceneAsync(ShowcaseHub.ScenePath);
            var startup = ShowcasePlayerSmoke.ReadyAsync();
            yield return Await(startup);
            campaignHub = startup.Result;
            Click(campaignHub.View.Cards[(int)ShowcaseRoute.TrunkDuel]);
            yield return Await(ShowcasePlayerSmoke.Playing(campaignHub));
            var duel = ShowcaseHub.FindInScene<TrunkDuelView>(SceneManager.GetActiveScene());
            duel.CampaignDataDirectory = campaignData;

            Click(Find<Button>(duel, "M001 Campaign Roster Toggle"));
            yield return Await(WaitForControl<Button>(duel, "Challenge 1-1"));
            Click(Find<Button>(duel, "Challenge 1-1"));
            yield return null;
            Canvas.ForceUpdateCanvases();

            var battle1 = duel.Match;
            Assert.That(battle1.Phase, Is.EqualTo(DuelPhase.Preparing));

            // Next Stage button must stay hidden during preparation.
            Assert.That(duel.gameObject.scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<Button>())
                .Any(btn => btn.name == "M001 Next Stage"), Is.False);

            // Verify occupied player and rival cells display Faction/Class Trait badges & pips, while empty cells stay clear.
            int playerSlot = Enumerable.Range(0, battle1.Player.Cells.Count).First(i => battle1.Player.Cells[i] != null);
            int emptyPlayerSlot = Enumerable.Range(0, battle1.Player.Cells.Count).First(i => battle1.Player.Cells[i] == null);
            int enemySlot = Enumerable.Range(0, battle1.Opponent.Cells.Count).First(i => battle1.Opponent.Cells[i] != null);

            TrunkDuelHeroSpec playerHero = TrunkDuelExtendedCatalog.GetHero(battle1.Player.Cells[playerSlot].HeroId);
            TrunkDuelHeroSpec enemyHero = TrunkDuelExtendedCatalog.GetHero(battle1.Opponent.Cells[enemySlot].HeroId);

            Transform playerTraitBadge = Find<RectTransform>(duel, $"Your cell {playerSlot}").Find("Hero token/Trait badge");
            Assert.That(playerTraitBadge, Is.Not.Null);
            Assert.That(playerTraitBadge.gameObject.activeInHierarchy, Is.True);
            Assert.That(playerTraitBadge.Find("Trait tag").GetComponent<Text>().text,
                Is.EqualTo(DuelBoardUi.FormatUnitTraitTag(playerHero)));
            Assert.That(playerTraitBadge.Find("Faction pip").GetComponent<Image>().enabled, Is.True);

            Transform enemyTraitBadge = Find<RectTransform>(duel, $"Rival cell {enemySlot}").Find("Hero token/Trait badge");
            Assert.That(enemyTraitBadge, Is.Not.Null);
            Assert.That(enemyTraitBadge.gameObject.activeInHierarchy, Is.True);
            Assert.That(enemyTraitBadge.Find("Trait tag").GetComponent<Text>().text,
                Is.EqualTo(DuelBoardUi.FormatUnitTraitTag(enemyHero)));

            Assert.That(Find<RectTransform>(duel, $"Your cell {emptyPlayerSlot}").Find("Hero token").gameObject.activeSelf, Is.False);

            // Verify hover scouting on rival cell displays Faction & Class.
            GameObject enemyCellGo = Find<RectTransform>(duel, $"Rival cell {enemySlot}").gameObject;
            var hoverPointer = new PointerEventData(EventSystem.current);
            Assert.That(ExecuteEvents.Execute(enemyCellGo, hoverPointer, ExecuteEvents.pointerEnterHandler), Is.True);
            string scoutHeading = Find<Text>(duel, "M001 Competitive Result").text;
            Assert.That(scoutHeading, Does.Contain(enemyHero.Name));
            Assert.That(scoutHeading, Does.Contain(enemyHero.Faction.ToString()));
            Assert.That(scoutHeading, Does.Contain(enemyHero.HeroClass.ToString()));
            ExecuteEvents.Execute(enemyCellGo, hoverPointer, ExecuteEvents.pointerExitHandler);

            // Win Stage 1-1 and verify M001 Next Stage activates with dynamic label and zero layout overlap.
            yield return PlayMatch(duel, prepareBoard: false);
            Canvas.ForceUpdateCanvases();

            var nextStageButton = Find<Button>(duel, "M001 Next Stage");
            Assert.That(nextStageButton.isActiveAndEnabled && nextStageButton.IsInteractable(), Is.True);
            Assert.That(Caption(nextStageButton), Is.EqualTo("Next: Ch.1-2"));

            Rect nextStageRect = ScreenRectOf(nextStageButton.GetComponent<RectTransform>());
            string[] neighborControls =
            {
                "M001 Campaign Context", "Post Battle Report", "Battlefield",
                "Sell Hero", "Summon", "Ready", "Battle Speed", "Restart",
                "Return to Showcase", "Food counter", "Selected Hero", "Action feedback"
            };
            foreach (string controlName in neighborControls)
            {
                Rect otherRect = ScreenRectOf(Find<RectTransform>(duel, controlName));
                Assert.That(nextStageRect.Overlaps(otherRect), Is.False,
                    $"M001 Next Stage must not overlap {controlName}.");
            }

            // Click M001 Next Stage and verify Stage 1-2 launches directly without reopening Campaign modal.
            Click(nextStageButton);
            yield return null;
            Assert.That(duel.Match, Is.Not.SameAs(battle1));
            Assert.That(duel.Match.Phase, Is.EqualTo(DuelPhase.Preparing));
            Assert.That(Find<Text>(duel, "M001 Duel").text, Does.StartWith("1-2 ·"));
            Assert.That(duel.gameObject.scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<RectTransform>())
                .Any(rect => rect.name == "M001 Campaign Scrim"), Is.False,
                "One-click Next Stage must advance directly without reopening the Campaign modal.");

            // Exit cleanly to Showcase and verify zero AudioSource leaks.
            Click(Find<Button>(duel, "Return to Showcase"));
            yield return null;
            Click(Find<Button>(duel, "Close Campaign"));
            Click(Find<Button>(duel, "Return to Showcase"));
            yield return Await(ShowcasePlayerSmoke.Returned(campaignHub, ShowcaseRoute.TrunkDuel));
            Assert.That(UnityEngine.Object.FindObjectsOfType<AudioSource>().Length, Is.Zero,
                "Exiting TrunkDuel after M001 Next Stage chaining must leave zero AudioSource instances.");
        }

        [UnityTest]
        public IEnumerator EndlessAscensionBossFloorTwentyDisplaysAmberRulePillAndBossScoutingWithoutLeaks()
        {
            campaignData = Path.Combine(Path.GetTempPath(), "trunk-endless-f20-" + Guid.NewGuid().ToString("N"));
            var seedTask = SeedEndlessFloorTwentyAsync(campaignData);
            yield return Await(seedTask);

            yield return SceneManager.LoadSceneAsync(ShowcaseHub.ScenePath);
            var startup = ShowcasePlayerSmoke.ReadyAsync();
            yield return Await(startup);
            campaignHub = startup.Result;
            Click(campaignHub.View.Cards[(int)ShowcaseRoute.TrunkDuel]);
            yield return Await(ShowcasePlayerSmoke.Playing(campaignHub));
            var duel = ShowcaseHub.FindInScene<TrunkDuelView>(SceneManager.GetActiveScene());
            duel.CampaignDataDirectory = campaignData;

            Click(Find<Button>(duel, "M001 Campaign Roster Toggle"));
            yield return Await(WaitForControl<Button>(duel, "Challenge 1-1"));
            Click(Find<Button>(duel, "Chapter Endless"));
            yield return Await(WaitForControl<Button>(duel, "Challenge E-20"));

            RectTransform floor20Card = Find<RectTransform>(duel, "Stage E-20");
            Assert.That(floor20Card.Find("StageTitle").GetComponent<Text>().text, Does.Contain("[ASCENSION BOSS]"));
            Assert.That(floor20Card.Find("StagePower").GetComponent<Text>().text, Does.Contain("+50 Gold"));

            Click(Find<Button>(duel, "Challenge E-20"));
            yield return null;
            Canvas.ForceUpdateCanvases();

            Assert.That(duel.Match.Phase, Is.EqualTo(DuelPhase.Preparing));
            Assert.That(Find<Text>(duel, "M001 Duel").text, Does.StartWith("E-20 ·"));
            Assert.That(Find<Image>(duel, "M001 Boss Rule Pill").gameObject.activeInHierarchy, Is.True);
            Assert.That(Find<Text>(duel, "M001 Campaign Context").text, Does.Contain("ASCENSION BOSS RULE"));

            int enemySlot = Enumerable.Range(0, duel.Match.Opponent.Cells.Count)
                .First(i => duel.Match.Opponent.Cells[i] != null);
            TrunkDuelHeroSpec bossEnemy = TrunkDuelExtendedCatalog.GetHero(duel.Match.Opponent.Cells[enemySlot].HeroId);
            GameObject enemyCellGo = Find<RectTransform>(duel, $"Rival cell {enemySlot}").gameObject;
            Assert.That(
                ExecuteEvents.Execute(enemyCellGo, new PointerEventData(EventSystem.current), ExecuteEvents.pointerEnterHandler),
                Is.True);
            string scoutText = Find<Text>(duel, "M001 Competitive Result").text;
            Assert.That(scoutText, Does.Contain(bossEnemy.Name));
            Assert.That(scoutText, Does.Contain(bossEnemy.Faction.ToString()));
            Assert.That(scoutText, Does.Contain(bossEnemy.HeroClass.ToString()));
            Assert.That(scoutText, Does.Contain("Ascension Boss"));

            // Exit cleanly to Showcase and verify zero AudioSource leaks.
            Click(Find<Button>(duel, "Return to Showcase"));
            yield return null;
            Click(Find<Button>(duel, "Close Campaign"));
            Click(Find<Button>(duel, "Return to Showcase"));
            yield return Await(ShowcasePlayerSmoke.Returned(campaignHub, ShowcaseRoute.TrunkDuel));
            Assert.That(UnityEngine.Object.FindObjectsOfType<AudioSource>().Length, Is.Zero,
                "Exiting TrunkDuel after Endless Ascension Boss battle must leave zero AudioSource instances.");
        }

        [UnityTest]
        public IEnumerator CampaignIterationFiveDraftRelicShortcutSynergyHighlightAndRosterFilterChips()
        {
            campaignData = Path.Combine(Path.GetTempPath(), "trunk-iter5-" + Guid.NewGuid().ToString("N"));
            var seedTask = SeedChapterOneBossReadyAsync(campaignData);
            yield return Await(seedTask);

            yield return SceneManager.LoadSceneAsync(ShowcaseHub.ScenePath);
            var startup = ShowcasePlayerSmoke.ReadyAsync();
            yield return Await(startup);
            campaignHub = startup.Result;
            Click(campaignHub.View.Cards[(int)ShowcaseRoute.TrunkDuel]);
            yield return Await(ShowcasePlayerSmoke.Playing(campaignHub));
            var duel = ShowcaseHub.FindInScene<TrunkDuelView>(SceneManager.GetActiveScene());
            duel.CampaignDataDirectory = campaignData;

            Click(Find<Button>(duel, "M001 Campaign Roster Toggle"));
            yield return Await(ShowcasePlayerSmoke.WaitAsync(() =>
            {
                Button bossBtn = duel.gameObject.scene.GetRootGameObjects()
                    .SelectMany(root => root.GetComponentsInChildren<Button>())
                    .FirstOrDefault(item => item.name == "Challenge 1-4");
                return bossBtn != null && bossBtn.isActiveAndEnabled && bossBtn.interactable;
            }, "Challenge 1-4 unlocked"));

            // 1. Verify Roster faction filter chips & non-overlapping layout
            Click(Find<Button>(duel, "Tab Roster"));
            yield return null;
            Canvas.ForceUpdateCanvases();

            string[] filterNames =
            {
                "M001 Filter All",
                "M001 Filter Dawnwatch",
                "M001 Filter Ironroot",
                "M001 Filter Stormspire",
                "M001 Filter Voidlantern"
            };
            var filterRects = new Rect[filterNames.Length];
            for (int i = 0; i < filterNames.Length; i++)
            {
                Button chip = Find<Button>(duel, filterNames[i]);
                Assert.That(chip.isActiveAndEnabled && chip.IsInteractable(), Is.True, filterNames[i]);
                filterRects[i] = ScreenRectOf(chip.GetComponent<RectTransform>());
            }

            for (int a = 0; a < filterRects.Length; a++)
            {
                for (int b = a + 1; b < filterRects.Length; b++)
                {
                    Assert.That(filterRects[a].Overlaps(filterRects[b]), Is.False,
                        $"{filterNames[a]} must not overlap {filterNames[b]}.");
                }
            }

            Rect filterBarRect = ScreenRectOf(Find<RectTransform>(duel, "M001 Roster Filter Bar"));
            Rect gridHostRect = ScreenRectOf(Find<RectTransform>(duel, "HeroGridHost"));
            Rect sidebarRect = ScreenRectOf(Find<RectTransform>(duel, "SynergySidebar"));
            Rect autoBuildRect = ScreenRectOf(Find<RectTransform>(duel, "M001 Auto Build Squad"));
            Rect windowRect = ScreenRectOf(Find<RectTransform>(duel, "M001 Campaign Window"));

            Assert.That(filterBarRect.Overlaps(gridHostRect), Is.False, "Filter bar must not overlap HeroGridHost.");
            Assert.That(filterBarRect.Overlaps(sidebarRect), Is.False, "Filter bar must not overlap SynergySidebar.");
            Assert.That(filterBarRect.Overlaps(autoBuildRect), Is.False, "Filter bar must not overlap M001 Auto Build Squad.");

            RectTransform heroGridHost = Find<RectTransform>(duel, "HeroGridHost");
            Button[] allHeroCards = heroGridHost.GetComponentsInChildren<Button>()
                .Where(b => b.name.StartsWith("Hero_", StringComparison.Ordinal))
                .ToArray();
            Assert.That(allHeroCards.Length, Is.EqualTo(16));
            for (int i = 0; i < allHeroCards.Length; i++)
            {
                Rect cardRect = ScreenRectOf(allHeroCards[i].GetComponent<RectTransform>());
                Assert.That(cardRect.Overlaps(filterBarRect), Is.False, $"{allHeroCards[i].name} must not overlap filter bar.");
                Assert.That(cardRect.Overlaps(sidebarRect), Is.False, $"{allHeroCards[i].name} must not overlap sidebar.");
                Assert.That(cardRect.yMin, Is.GreaterThanOrEqualTo(windowRect.yMin - 1f),
                    $"{allHeroCards[i].name} must not clip below Campaign window.");
            }

            (string ButtonName, string KeyPrefix)[] factionFilters =
            {
                ("M001 Filter Dawnwatch", "Hero_dawnwatch_"),
                ("M001 Filter Ironroot", "Hero_ironroot_"),
                ("M001 Filter Stormspire", "Hero_stormspire_"),
                ("M001 Filter Voidlantern", "Hero_voidlantern_")
            };
            for (int f = 0; f < factionFilters.Length; f++)
            {
                Click(Find<Button>(duel, factionFilters[f].ButtonName));
                yield return null;
                Canvas.ForceUpdateCanvases();
                RectTransform filteredGrid = Find<RectTransform>(duel, "HeroGridHost");
                Button[] filteredCards = filteredGrid.GetComponentsInChildren<Button>()
                    .Where(b => b.name.StartsWith("Hero_", StringComparison.Ordinal))
                    .ToArray();
                Assert.That(filteredCards.Length, Is.EqualTo(4), factionFilters[f].ButtonName);
                for (int c = 0; c < filteredCards.Length; c++)
                {
                    Assert.That(filteredCards[c].name, Does.StartWith(factionFilters[f].KeyPrefix));
                }
            }

            Click(Find<Button>(duel, "M001 Filter All"));
            yield return null;
            Assert.That(
                Find<RectTransform>(duel, "HeroGridHost").GetComponentsInChildren<Button>()
                    .Count(b => b.name.StartsWith("Hero_", StringComparison.Ordinal)),
                Is.EqualTo(16));

            // 2. Launch Chapter 1 Boss (1-4) and verify Synergy-chip hover & click board highlights
            Click(Find<Button>(duel, "Tab Campaign"));
            yield return null;
            Click(Find<Button>(duel, "Challenge 1-4"));
            yield return null;
            Canvas.ForceUpdateCanvases();

            Assert.That(duel.Match.Phase, Is.EqualTo(DuelPhase.Preparing));
            Assert.That(duel.gameObject.scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<Button>())
                .Any(btn => btn.name == "M001 Draft Relic"), Is.False,
                "M001 Draft Relic must stay hidden during preparation.");

            RectTransform synergyRail = Find<RectTransform>(duel, "Live Synergy Rail");
            RectTransform dawnwatchChip = FindSynergyChipByName(synergyRail, "Dawnwatch");
            RectTransform vanguardChip = FindSynergyChipByName(synergyRail, "Vanguard");
            Assert.That(dawnwatchChip, Is.Not.Null);
            Assert.That(vanguardChip, Is.Not.Null);

            var hoverPointer = new PointerEventData(EventSystem.current);
            Assert.That(ExecuteEvents.Execute(dawnwatchChip.gameObject, hoverPointer, ExecuteEvents.pointerEnterHandler), Is.True);
            int dawnwatchHighlighted = 0;
            for (int slot = 0; slot < duel.Match.Player.Cells.Count; slot++)
            {
                DuelPiece piece = duel.Match.Player.Cells[slot];
                Image glow = Find<RectTransform>(duel, $"Your cell {slot}").Find("Synergy highlight").GetComponent<Image>();
                bool expected = piece != null &&
                                TrunkDuelExtendedCatalog.GetHero(piece.HeroId).Faction == TrunkDuelFaction.Dawnwatch;
                Assert.That(glow.enabled, Is.EqualTo(expected), $"Dawnwatch hover highlight mismatch on cell {slot}.");
                if (expected) dawnwatchHighlighted++;
            }
            Assert.That(dawnwatchHighlighted, Is.EqualTo(2));

            Assert.That(ExecuteEvents.Execute(dawnwatchChip.gameObject, hoverPointer, ExecuteEvents.pointerExitHandler), Is.True);
            for (int slot = 0; slot < duel.Match.Player.Cells.Count; slot++)
            {
                Image glow = Find<RectTransform>(duel, $"Your cell {slot}").Find("Synergy highlight").GetComponent<Image>();
                Assert.That(glow.enabled, Is.False, $"Synergy highlight must clear after pointer exit on cell {slot}.");
            }

            Click(vanguardChip.GetComponent<Button>());
            int vanguardHighlighted = 0;
            for (int slot = 0; slot < duel.Match.Player.Cells.Count; slot++)
            {
                DuelPiece piece = duel.Match.Player.Cells[slot];
                Image glow = Find<RectTransform>(duel, $"Your cell {slot}").Find("Synergy highlight").GetComponent<Image>();
                bool expected = piece != null &&
                                TrunkDuelExtendedCatalog.GetHero(piece.HeroId).HeroClass == TrunkDuelHeroClass.Vanguard;
                Assert.That(glow.enabled, Is.EqualTo(expected), $"Vanguard click highlight mismatch on cell {slot}.");
                if (expected) vanguardHighlighted++;
            }
            Assert.That(vanguardHighlighted, Is.EqualTo(2));

            // Click again to deselect and verify highlights clear cleanly.
            Click(vanguardChip.GetComponent<Button>());
            for (int slot = 0; slot < duel.Match.Player.Cells.Count; slot++)
            {
                Image glow = Find<RectTransform>(duel, $"Your cell {slot}").Find("Synergy highlight").GetComponent<Image>();
                Assert.That(glow.enabled, Is.False, $"Synergy highlight must clear after deselect on cell {slot}.");
            }

            // 3. Win Boss Stage 1-4 and verify gleaming gold M001 Draft Relic button + zero overlap + jump to Relic Draft tab
            Button summonButton = Find<Button>(duel, "Summon");
            Click(summonButton);
            Click(summonButton);
            yield return PlayMatch(duel, prepareBoard: false);
            Canvas.ForceUpdateCanvases();

            Assert.That(Find<Text>(duel, "Duel result").text, Is.EqualTo("Victory"));

            Button draftRelicButton = Find<Button>(duel, "M001 Draft Relic");
            Button nextStageButton = Find<Button>(duel, "M001 Next Stage");
            Assert.That(draftRelicButton.isActiveAndEnabled && draftRelicButton.IsInteractable(), Is.True);
            Assert.That(Caption(draftRelicButton), Is.EqualTo("Draft Relic (3)"));
            Assert.That(nextStageButton.isActiveAndEnabled && nextStageButton.IsInteractable(), Is.True);

            Rect draftRelicRect = ScreenRectOf(draftRelicButton.GetComponent<RectTransform>());
            string[] draftNeighbors =
            {
                "M001 Next Stage", "M001 Campaign Context", "Post Battle Report", "Battlefield",
                "Sell Hero", "Summon", "Ready", "Battle Speed", "Restart",
                "Return to Showcase", "Food counter", "Selected Hero", "Action feedback"
            };
            foreach (string controlName in draftNeighbors)
            {
                Rect otherRect = ScreenRectOf(Find<RectTransform>(duel, controlName));
                Assert.That(draftRelicRect.Overlaps(otherRect), Is.False,
                    $"M001 Draft Relic must not overlap {controlName}.");
            }

            // Click M001 Draft Relic and verify overlay jumps directly to the Relic Draft tab with 3 choices.
            Click(draftRelicButton);
            yield return null;
            Canvas.ForceUpdateCanvases();

            Assert.That(Find<RectTransform>(duel, "M001 Campaign Scrim").gameObject.activeInHierarchy, Is.True);
            Assert.That(Find<RectTransform>(duel, "RelicsRoot").gameObject.activeInHierarchy, Is.True);
            RectTransform draftChoices = Find<RectTransform>(duel, "DraftChoices");
            Button[] pickRelicButtons = draftChoices.GetComponentsInChildren<Button>()
                .Where(b => b.name.StartsWith("Pick_", StringComparison.Ordinal))
                .ToArray();
            Assert.That(pickRelicButtons.Length, Is.EqualTo(3));

            Click(pickRelicButtons[0]);
            yield return null;
            Assert.That(Find<RectTransform>(duel, "NoDraft").gameObject.activeInHierarchy, Is.True);

            // Exit cleanly to Showcase and verify zero AudioSource leaks.
            Click(Find<Button>(duel, "Close Campaign"));
            Click(Find<Button>(duel, "Return to Showcase"));
            yield return Await(ShowcasePlayerSmoke.Returned(campaignHub, ShowcaseRoute.TrunkDuel));
            Assert.That(UnityEngine.Object.FindObjectsOfType<AudioSource>().Length, Is.Zero,
                "Exiting TrunkDuel after Iteration 5 Draft Relic flow must leave zero AudioSource instances.");
        }

        private static RectTransform FindSynergyChipByName(RectTransform synergyRail, string synergyName)
        {
            for (int i = 0; i < synergyRail.childCount; i++)
            {
                Transform child = synergyRail.GetChild(i);
                if (!child.name.StartsWith("SynergyRow_", StringComparison.Ordinal))
                {
                    continue;
                }

                Transform labelTransform = child.Find("Name");
                if (labelTransform == null)
                {
                    continue;
                }

                Text label = labelTransform.GetComponent<Text>();
                if (label != null && string.Equals(label.text, synergyName, StringComparison.Ordinal))
                {
                    return child as RectTransform;
                }
            }

            return null;
        }

        private static async Task SeedChapterOneBossReadyAsync(string saveDirectory)
        {
            TrunkDuelCampaignSession session = await TrunkDuelCampaignSession.LoadOrCreateAsync(saveDirectory);
            for (int stage = 1; stage <= 3; stage++)
            {
                session.RecordStageOutcome(stage, victory: true, remainingLife: 3, battleDurationSeconds: 26);
            }

            await session.SaveAsync();
        }

        private static async Task SeedChapterTwoBossReadyAsync(string saveDirectory)
        {
            TrunkDuelCampaignSession session = await TrunkDuelCampaignSession.LoadOrCreateAsync(saveDirectory);
            for (int stage = 1; stage <= 7; stage++)
            {
                session.RecordStageOutcome(stage, victory: true, remainingLife: 3, battleDurationSeconds: 26);
                if (stage == 4)
                    Assert.That(session.TryPickDraftRelic(206, out _), Is.True, "Runic Chalk");
            }
            await session.SaveAsync();
        }

        private static async Task SeedEclipseReadyAsync(string saveDirectory)
        {
            TrunkDuelCampaignSession session = await TrunkDuelCampaignSession.LoadOrCreateAsync(saveDirectory);
            for (int stage = 1; stage < 16; stage++)
            {
                session.RecordStageOutcome(stage, victory: true, remainingLife: 3, battleDurationSeconds: 10);
                if (stage == 4) Assert.That(session.TryPickDraftRelic(206, out _), Is.True);
                if (stage == 8) Assert.That(session.TryPickDraftRelic(217, out _), Is.True);
            }
            foreach (int heroId in new[] { 101, 102, 105 })
                Assert.That(session.TryPromoteHeroStar(heroId), Is.True);
            await session.SaveAsync();
        }

        private static async Task SeedEndlessFloorTwentyAsync(string saveDirectory)
        {
            TrunkDuelCampaignSession session = await TrunkDuelCampaignSession.LoadOrCreateAsync(saveDirectory);
            for (int stage = 1; stage <= TrunkDuelExtendedCatalog.CampaignStageCount; stage++)
            {
                session.RecordStageOutcome(stage, victory: true, remainingLife: 3, battleDurationSeconds: 28);
            }

            for (int floor = TrunkDuelExtendedCatalog.EndlessStartFloor; floor <= 19; floor++)
            {
                session.RecordStageOutcome(floor, victory: true, remainingLife: 3, battleDurationSeconds: 32);
            }

            await session.SaveAsync();
        }

        private static Rect ScreenRectOf(RectTransform rectTransform)
        {
            var corners = new Vector3[4];
            rectTransform.GetWorldCorners(corners);
            float xMin = corners[0].x;
            float yMin = corners[0].y;
            float xMax = corners[2].x;
            float yMax = corners[2].y;
            return Rect.MinMaxRect(xMin, yMin, xMax, yMax);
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
