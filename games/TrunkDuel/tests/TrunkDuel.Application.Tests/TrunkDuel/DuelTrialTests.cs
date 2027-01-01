using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using AwithGameFrame.Data.Configuration;
using NUnit.Framework;
using TrunkDuel.Application.TrunkDuel;

namespace TrunkDuel.Application.Tests.TrunkDuel
{
    [TestFixture]
    public sealed class DuelTrialTests
    {
        private string directory;

        [SetUp]
        public void SetUp() => directory = Path.Combine(Path.GetTempPath(), "m001-trials-" + Guid.NewGuid().ToString("N"));

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }

        [Test]
        public async Task AuthoredTrialsUnlockAndRetainTheBestResultAcrossReopen()
        {
            var catalog = await DuelTrialCatalog.LoadAsync(await DuelCatalog.LoadAsync());
            var session = await DuelTrialSession.LoadAsync(catalog, directory);
            Assert.That(catalog.Trials.Select(trial => trial.Name), Is.EqualTo(new[] { "Lantern Gate", "Ember Rampart" }));
            Assert.That(session.IsUnlocked(1), Is.True);
            Assert.That(session.TryStart(2), Is.False);
            Assert.That(session.TryStart(1), Is.True);
            Assert.That(session.Match.OpponentLife, Is.EqualTo(2));
            Assert.That(session.Match.Opponent.Cells[0].HeroId, Is.EqualTo(1));
            Assert.That(session.Match.Opponent.Cells[4].HeroId, Is.EqualTo(2));
            Assert.ThrowsAsync<InvalidOperationException>(() => session.SettleAsync());

            Play(session.Match, skipFirstRound: true);
            Assert.That(session.TryStart(1), Is.False);
            var first = await session.SettleAsync();
            Assert.That(first.Stars, Is.EqualTo(2));
            Assert.That(first.Round, Is.EqualTo(3));
            Assert.That(await session.SettleAsync(), Is.SameAs(first));
            Assert.That(session.IsUnlocked(2), Is.True);

            session = await DuelTrialSession.LoadAsync(catalog, directory);
            Assert.That(session.BestStars(1), Is.EqualTo(2));
            Assert.That(session.TryStart(2), Is.True);
            Assert.That(session.Match.OpponentLife, Is.EqualTo(3));
            Assert.That(session.Match.Opponent.Cells[1].HeroId, Is.EqualTo(1));
            Assert.That(session.Match.Opponent.Cells[10].HeroId, Is.EqualTo(3));
            Play(session.Match, skipFirstRound: false);
            var second = await session.SettleAsync();
            Assert.That(second.Stars, Is.InRange(1, 3));

            Assert.That(session.TryStart(1), Is.True);
            while (session.Match.Phase != DuelPhase.Finished)
            {
                if (session.Match.Phase == DuelPhase.Preparing) session.Match.Ready();
                else session.Match.Step();
            }
            var loss = await session.SettleAsync();
            Assert.That(loss.Stars, Is.Zero);
            Assert.That(loss.BestStars, Is.EqualTo(2));
            var reopened = await DuelTrialSession.LoadAsync(catalog, directory);
            Assert.That(reopened.BestStars(1), Is.EqualTo(2));
            Assert.That(reopened.BestStars(2), Is.EqualTo(second.Stars));
        }

        [TestCase(0, 0, 1)]
        [TestCase(0, 99, 1)]
        [TestCase(3, 4, 1)]
        [TestCase(0, 4, 99)]
        public async Task InvalidTrialSlotsReferencesAndHeroesFailDuringLoad(int prerequisite, int slot, int hero)
        {
            var rules = await DuelCatalog.LoadAsync();
            const string hash = Configuration.TrunkDuelTrial.SchemaHash;
            string row = $@"{{""Id"":1,""Name"":""Invalid trial"",""ThemeKey"":""TrunkDuel/TrialThemes/LanternGate"",""RequiredTrialId"":{prerequisite},""ThreeStarRound"":2,
                ""TwoStarRound"":3,""OneStarRound"":4,""OpponentLife"":2,""Seed"":4101,
                ""EnemySlots"":[0,{slot}],""EnemyHeroes"":[1,{hero}]}}";
            byte[] data = Encoding.UTF8.GetBytes($@"{{""schemaHash"":""{hash}"",""rows"":[{row}]}}");
            Assert.ThrowsAsync<ConfigurationValidationException>(() => DuelTrialCatalog.LoadAsync(rules, data));
        }

        private static void Play(DuelSession match, bool skipFirstRound)
        {
            while (match.Phase != DuelPhase.Finished)
            {
                if (match.Phase != DuelPhase.Preparing)
                {
                    match.Step();
                    continue;
                }
                if (match.Round > 1 || !skipFirstRound)
                {
                    while (match.TrySummon()) { }
                }
                match.Ready();
            }
        }
    }
}
