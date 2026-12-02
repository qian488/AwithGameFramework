using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json;
using NUnit.Framework;
using Test.Application.TrunkDuel;
using Test.Domain.TrunkDuel;

namespace Test.Application.Tests.TrunkDuel
{
    [TestFixture]
    public sealed class DuelTwoSeatTests
    {
        [Test]
        public async Task PreparationBeginsAtStartAndEachSeatReadiesIndependently()
        {
            var rules = await DuelCatalog.LoadAsync();
            var session = new DuelSession(rules, 56, versusHuman: true);
            for (int i = 0; i < rules.PrepareTicks * 2; i++) session.Step();

            Assert.That(session.Phase, Is.EqualTo(DuelPhase.WaitingForOpponent));
            Assert.That(session.Round, Is.Zero);
            Assert.That(session.RemainingTicks, Is.Zero);
            Assert.That(session.TrySummon(0), Is.False);
            Assert.That(session.Ready(1), Is.False);
            Assert.That(session.Forfeit(0), Is.False);
            Assert.That(session.Player.Food, Is.Zero);
            Assert.That(session.Opponent.Food, Is.Zero);

            Assert.That(session.Start(), Is.True);
            Assert.That(session.Start(), Is.False);
            Assert.That(session.Round, Is.EqualTo(1));
            Assert.That(session.RemainingTicks, Is.EqualTo(rules.PrepareTicks));
            Assert.That(session.Capture().Seats.Select(seat => seat.Cells.All(cell => cell == null)), Is.All.True);
            Assert.That(session.Apply(1, new DuelCommand(DuelCommandKind.Summon)), Is.True);
            Assert.That(session.Apply(1, new DuelCommand(DuelCommandKind.Ready)), Is.True);
            Assert.That(session.Ready(1), Is.False);
            Assert.That(session.TrySummon(1), Is.False);
            Assert.That(session.TryMerge(1, 0, 1), Is.False);
            Assert.That(session.Phase, Is.EqualTo(DuelPhase.Preparing));
            Assert.That(session.IsReady(1), Is.True);
            Assert.That(session.IsReady(0), Is.False);
            Assert.That(session.Player.Food, Is.EqualTo(rules.FoodPerRound));
            Assert.That(session.Opponent.Food, Is.EqualTo(rules.FoodPerRound - rules.SummonCost));
            Assert.That(session.TrySummon(2), Is.False);
            Assert.That(session.Apply(0, default), Is.False);
            Assert.That(session.TrySummon(0), Is.True);
            Assert.That(session.Ready(0), Is.True);
            Assert.That(session.Phase, Is.EqualTo(DuelPhase.Fighting));
            Assert.That(session.Fight.Fighters.Select(fighter => fighter.Seat), Is.EqualTo(new[] { 0, 1 }));
            Assert.That(session.TrySummon(0), Is.False);
        }

        [Test]
        public async Task FullSnapshotRoundTripsAndRetainsHistoricalBoardAndFighters()
        {
            var rules = await DuelCatalog.LoadAsync();
            var session = new DuelSession(rules, 56, versusHuman: true);
            session.Start();
            session.TrySummon(0);
            var preparation = session.Capture();
            session.TrySummon(1);
            session.TrySummon(1);
            session.Ready(0);
            session.Ready(1);
            var fight = session.Capture();
            for (int i = 0; i < rules.BattleTicks && session.Phase == DuelPhase.Fighting; i++) session.Step();

            Assert.That(preparation.RemainingTicks, Is.EqualTo(rules.PrepareTicks));
            Assert.That(preparation.Seats[1].Food, Is.EqualTo(rules.FoodPerRound));
            Assert.That(preparation.Seats[1].Cells, Is.All.Null);
            Assert.That(preparation.Fighters, Is.Empty);
            Assert.That(fight.FightTick, Is.Zero);
            Assert.That(fight.Fighters.Select(fighter => fighter.Health), Is.EqualTo(fight.Fighters.Select(fighter => fighter.MaxHealth)));

            var after = session.Capture();
            Assert.That(after.FightTick, Is.GreaterThan(fight.FightTick));
            Assert.That(after.Fighters.Any(fighter => fighter.Health < fighter.MaxHealth), Is.True);
            AssertRoundTrip(preparation);
            AssertRoundTrip(fight);
            AssertRoundTrip(after);
        }

        [Test]
        public async Task CountdownUsesBothBoardsAndForfeitPreservesCompletedOutcome()
        {
            var rules = await DuelCatalog.LoadAsync();
            var session = new DuelSession(rules, 56, versusHuman: true);
            session.Start();
            session.TrySummon(0);
            session.TrySummon(1);
            session.Ready(0);
            for (int i = 0; i < rules.PrepareTicks; i++) session.Step();

            Assert.That(session.Phase, Is.EqualTo(DuelPhase.Fighting));
            Assert.That(session.TryMerge(1, 0, 1), Is.False);
            Assert.That(session.Forfeit(0), Is.True);
            Assert.That(session.Forfeit(1), Is.False);
            Assert.That(session.Capture().ForfeitedSeat, Is.Zero);
            Assert.That(session.Capture().Winner, Is.EqualTo(1));
            Assert.That(session.Capture().RemainingTicks, Is.Zero);
            Assert.That(session.Phase, Is.EqualTo(DuelPhase.Finished));
            session.Step();
            Assert.That(session.Winner, Is.EqualTo(1));
            Assert.That(session.Fight.Tick, Is.Zero);
        }

        [Test]
        public async Task BothModesProduceIdenticalCombatForTheSameBoardCommands()
        {
            var table = await DuelCatalog.LoadAsync();
            var rules = new DuelRules(table.Columns, table.Rows, table.MatchLife, table.MaxRounds, table.SummonCost,
                table.SummonCost, table.PrepareTicks, table.BattleTicks, table.Heroes);
            const uint seed = 56;
            var solo = new DuelSession(rules, seed);
            var online = new DuelSession(rules, seed, versusHuman: true);
            Assert.That(online.Start(), Is.True);
            Assert.That(online.TrySummon(1), Is.True);
            Assert.That(online.Ready(1), Is.True);

            Assert.That(solo.TrySummon(), Is.True);
            Assert.That(online.TrySummon(0), Is.True);
            Assert.That(solo.Ready(), Is.True);
            Assert.That(online.Ready(0), Is.True);
            Assert.That(JsonConvert.SerializeObject(solo.Capture()), Is.EqualTo(JsonConvert.SerializeObject(online.Capture())));

            for (int i = 0; i < rules.BattleTicks && solo.Phase == DuelPhase.Fighting; i++)
            {
                solo.Step();
                online.Step();
                Assert.That(JsonConvert.SerializeObject(solo.Capture()), Is.EqualTo(JsonConvert.SerializeObject(online.Capture())));
            }
            Assert.That(solo.Phase, Is.EqualTo(DuelPhase.RoundResult));
        }

        private static void AssertRoundTrip(DuelSnapshot snapshot)
        {
            string json = JsonConvert.SerializeObject(snapshot);
            var decoded = JsonConvert.DeserializeObject<DuelSnapshot>(json);
            Assert.That(JsonConvert.SerializeObject(decoded), Is.EqualTo(json));
        }
    }
}
