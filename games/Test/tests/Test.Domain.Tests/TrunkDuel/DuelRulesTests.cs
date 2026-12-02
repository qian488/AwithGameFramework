using System.Linq;
using NUnit.Framework;
using Test.Domain.TrunkDuel;

namespace Test.Domain.Tests.TrunkDuel
{
    [TestFixture]
    public sealed class DuelRulesTests
    {
        [Test]
        public void FailedSummonsKeepFoodBoardAndRandomSequence()
        {
            DuelRules rules = CreateRules(columns: 2, rows: 2);
            var board = new DuelBoard(rules, 2);
            Assert.That(board.TrySummon(), Is.False);
            Assert.That(board.Food, Is.Zero);
            Assert.That(board.Cells, Is.All.Null);

            board.GrantFood(15);
            for (int index = 0; index < 4; index++) Assert.That(board.TrySummon(), Is.True);
            Assert.That(board.Cells.Select(piece => piece.HeroId), Is.EqualTo(new[] { 1, 1, 3, 2 }));
            Assert.That(board.TrySummon(), Is.False);
            Assert.That(board.Food, Is.EqualTo(3));

            var sameSeed = Summon(rules, 2, 4);
            Assert.That(sameSeed.TryMerge(0, 1), Is.True);
            sameSeed.GrantFood(3);
            Assert.That(sameSeed.TrySummon(), Is.True);

            Assert.That(board.TryMerge(0, 1), Is.True);
            Assert.That(board.TrySummon(), Is.True);
            Assert.That(board.Cells.Select(piece => piece.HeroId), Is.EqualTo(sameSeed.Cells.Select(piece => piece.HeroId)));
        }

        [Test]
        public void AlternateMergeDestinationsBuffDifferentAlliesAndChangeTheWinner()
        {
            DuelRules rules = CreateRules();
            DuelBoard first = Summon(rules, 2, 4);
            DuelBoard second = Summon(rules, 2, 4);
            DuelBoard opponent = Summon(rules, 2, 3);

            Assert.That(first.PreviewMerge(0, 1), Is.EqualTo(new[] { 2 }));
            Assert.That(second.PreviewMerge(1, 0), Is.EqualTo(new[] { 3 }));
            Assert.That(first.TryMerge(0, 1), Is.True);
            Assert.That(second.TryMerge(1, 0), Is.True);
            Assert.That(first.Cells[0], Is.Null);
            Assert.That(first.Cells[1].Stars, Is.EqualTo(2));
            Assert.That(first.Cells[2].Level, Is.EqualTo(2));
            Assert.That(first.Cells[3].Level, Is.EqualTo(1));
            Assert.That(second.Cells[2].Level, Is.EqualTo(1));
            Assert.That(second.Cells[3].Level, Is.EqualTo(2));

            var firstFight = new DuelFight(rules, first, opponent);
            var secondFight = new DuelFight(rules, second, opponent);
            var replay = new DuelFight(rules, first, opponent);
            Play(firstFight);
            Play(secondFight);
            Play(replay);

            Assert.That(firstFight.Winner, Is.EqualTo(0));
            Assert.That(secondFight.Winner, Is.EqualTo(1));
            Assert.That(replay.Tick, Is.EqualTo(firstFight.Tick));
            Assert.That(replay.Fighters.Select(fighter => (fighter.Id, fighter.X, fighter.Y, fighter.Health)),
                Is.EqualTo(firstFight.Fighters.Select(fighter => (fighter.Id, fighter.X, fighter.Y, fighter.Health))));
            Assert.That(first.Cells[1].Stars, Is.EqualTo(2));
            Assert.That(first.Cells[2].Level, Is.EqualTo(2));
        }

        [Test]
        public void DifferentStarsAndOutOfBoundsMergesLeaveTheBoardUntouched()
        {
            DuelRules rules = CreateRules();
            DuelBoard board = Summon(rules, 3, 4);
            Assert.That(board.TryMerge(0, 2), Is.True);
            DuelPiece[] before = board.Cells.ToArray();

            Assert.That(board.TryMerge(2, 3), Is.False);
            Assert.That(board.TryMerge(2, 1), Is.False);
            Assert.That(board.TryMerge(-1, 0), Is.False);
            Assert.That(board.PreviewMerge(0, board.Cells.Count), Is.Empty);
            Assert.That(board.Cells, Is.EqualTo(before));
        }

        [Test]
        public void FighterProgressesMovesAndUsesSkillsAtFixedTicks()
        {
            DuelRules rules = CreateRules();
            var fight = new DuelFight(rules, Summon(rules, 2, 1), Summon(rules, 2, 1));
            DuelFighter first = fight.Fighters[0];
            DuelFighter opponent = fight.Fighters[1];
            Assert.That(first.X, Is.Zero);
            Assert.That(opponent.X, Is.EqualTo(5));

            fight.Step();
            Assert.That(first.X, Is.EqualTo(1));
            Assert.That(opponent.X, Is.EqualTo(4));

            while (fight.Tick < 13) fight.Step();
            Assert.That(first.LastSkillTick, Is.EqualTo(13));
            Assert.That(first.TargetId, Is.EqualTo(opponent.Id));
            Assert.That(opponent.Health, Is.EqualTo(22));
            Play(fight);
            Assert.That(fight.Winner, Is.EqualTo(-1));
            int finishTick = fight.Tick;
            fight.Step();
            Assert.That(fight.Tick, Is.EqualTo(finishTick));
        }

        [Test]
        public void TimeoutComparesStarsBeforeHealthAndEmptySideEndsImmediately()
        {
            DuelRules rules = CreateRules(battleTicks: 1);
            DuelBoard first = Summon(rules, 2, 2);
            DuelBoard moreStars = Summon(rules, 1, 3);
            Assert.That(first.TryMerge(0, 1), Is.True);
            var fight = new DuelFight(rules, first, moreStars);

            fight.Step();

            Assert.That(fight.IsFinished, Is.True);
            Assert.That(fight.Winner, Is.EqualTo(1));
            var emptyOpponent = new DuelFight(rules, first, new DuelBoard(rules, 2));
            Assert.That(emptyOpponent.IsFinished, Is.True);
            Assert.That(emptyOpponent.Winner, Is.Zero);
            Assert.That(emptyOpponent.Tick, Is.Zero);
        }

        private static DuelRules CreateRules(int columns = 3, int rows = 2, int battleTicks = 120) =>
            new DuelRules(columns, rows, 4, 6, 12, 3, 20, battleTicks, new[]
            {
                new DuelHero(1, "Guard", 50, 8, 1, 4),
                new DuelHero(2, "Scout", 20, 4, 1, 2),
                new DuelHero(3, "Archer", 24, 12, 3, 5)
            });

        private static DuelBoard Summon(DuelRules rules, uint seed, int count)
        {
            var board = new DuelBoard(rules, seed);
            board.GrantFood(rules.SummonCost * count);
            for (int index = 0; index < count; index++) Assert.That(board.TrySummon(), Is.True);
            return board;
        }

        private static void Play(DuelFight fight)
        {
            while (!fight.IsFinished) fight.Step();
        }
    }
}
