using System.Linq;
using System.Text;
using System.Threading.Tasks;
using AwithGameFrame.Data.Configuration;
using NUnit.Framework;
using TrunkDuel.Application.TrunkDuel;
using TrunkDuel.Domain.TrunkDuel;

namespace TrunkDuel.Application.Tests.TrunkDuel
{
    [TestFixture]
    public sealed class DuelSessionTests
    {
        [Test]
        public async Task RoundLossIsAppliedOnceThenPreparationRetainsTheBoard()
        {
            var rules = await DuelCatalog.LoadAsync();
            var session = new DuelSession(rules, 20261201);

            Assert.That(session.Ready(), Is.True);
            Assert.That(session.PlayerLife, Is.EqualTo(3));
            Assert.That(session.Phase, Is.EqualTo(DuelPhase.RoundResult));
            Assert.That(session.Ready(), Is.False);
            Assert.That(session.TrySummon(), Is.False);
            Assert.That(session.TryMerge(0, 1), Is.False);
            var previousFight = session.Fight;
            AdvanceToPreparation(session);
            Assert.That(session.Round, Is.EqualTo(2));
            Assert.That(session.PlayerLife, Is.EqualTo(3));
            Assert.That(session.Player.Food, Is.EqualTo(2 * rules.FoodPerRound));
            Assert.That(session.Fight, Is.Null);

            for (int i = 0; i < 4; ++i) Assert.That(session.TrySummon(), Is.True);
            var roster = session.Player.Cells.ToArray();
            for (int i = 0; i < rules.PrepareTicks; ++i) session.Step();
            Assert.That(session.Phase, Is.EqualTo(DuelPhase.Fighting));
            Assert.That(session.Fight, Is.Not.SameAs(previousFight));
            for (int i = 0; i < rules.BattleTicks; ++i)
            {
                if (session.Phase != DuelPhase.Fighting) break;
                session.Step();
            }
            Assert.That(session.Phase, Is.EqualTo(DuelPhase.RoundResult));
            AdvanceToPreparation(session);
            Assert.That(session.Player.Cells, Is.EqualTo(roster));
        }

        [Test]
        public async Task FourLossesFinishAndAReplacementSessionStartsFresh()
        {
            var rules = await DuelCatalog.LoadAsync();
            const uint seed = 20261201;
            var session = new DuelSession(rules, seed);
            var openingOpponent = session.Opponent.Cells.Select(piece => piece?.HeroId).ToArray();
            for (int loss = 1; loss <= rules.MatchLife; ++loss)
            {
                Assert.That(session.Ready(), Is.True);
                Assert.That(session.PlayerLife, Is.EqualTo(rules.MatchLife - loss));
                AdvanceToPreparation(session);
            }
            Assert.That(session.Phase, Is.EqualTo(DuelPhase.Finished));
            Assert.That(session.Winner, Is.EqualTo(1));
            Assert.That(session.Round, Is.EqualTo(rules.MatchLife));
            session.Step();
            Assert.That(session.PlayerLife, Is.Zero);
            Assert.That(session.Ready(), Is.False);

            var replay = new DuelSession(rules, seed);
            Assert.That(replay.Round, Is.EqualTo(1));
            Assert.That(replay.PlayerLife, Is.EqualTo(rules.MatchLife));
            Assert.That(replay.Opponent.Cells.Select(piece => piece?.HeroId), Is.EqualTo(openingOpponent));
        }

        [Test]
        public void CatalogRejectsInconsistentHeroColumns()
        {
            const string hash = Configuration.TrunkDuel.SchemaHash;
            byte[] input = Encoding.UTF8.GetBytes($@"{{""schemaHash"":""{hash}"",""rows"":[{{""Id"":1,""HeroIds"":[1,2],""HeroNames"":[""Guard""]}}]}}");
            Assert.That(Assert.ThrowsAsync<ConfigurationValidationException>(() => DuelCatalog.LoadAsync(input)).Message,
                Does.Contain("hero columns"));
        }

        private static void AdvanceToPreparation(DuelSession session)
        {
            int delay = session.RemainingTicks;
            for (int i = 0; i < delay && session.Phase == DuelPhase.RoundResult; ++i) session.Step();
        }
    }
}
