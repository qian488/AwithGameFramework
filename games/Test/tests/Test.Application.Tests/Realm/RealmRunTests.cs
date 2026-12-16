using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AwithGameFrame.Data.Configuration;
using NUnit.Framework;
using Test.Application.Configuration;
using Test.Application.Realm;
using Test.Application.TrunkDuel;
using Test.Domain.TrunkDuel;
using SaveSerializer = AwithGameFrame.Foundation.DataPersistence.JsonSerializer;

namespace Test.Application.Tests.Realm
{
    public sealed class RealmRunTests
    {
        private static readonly int[] StarterRoster = { 2, 3, 1 };

        [TestCase(1, 1, 3)]
        [TestCase(1, 2, 2)]
        [TestCase(1, 3, 1)]
        [TestCase(1, 0, 0)]
        [TestCase(2, 1, 3)]
        public async Task FixedChapterReplaysLegalCommandsAndGradesTheWinningRound(int chapterId, int winRound, int stars)
        {
            var catalog = await RealmCatalog.LoadAsync(await DuelCatalog.LoadAsync());
            var play = new RealmRun(catalog, chapterId, StarterRoster);
            while (play.Match.Phase != DuelPhase.Finished)
            {
                if (play.Match.Phase == DuelPhase.Preparing)
                {
                    if (play.Match.Round >= winRound && winRound > 0)
                    {
                        while (play.Apply(new DuelCommand(DuelCommandKind.Summon))) { }
                    }
                    Assert.That(play.Apply(new DuelCommand(DuelCommandKind.Ready)), Is.True);
                }
                play.Step();
            }

            var result = RealmRun.Verify(catalog, chapterId, StarterRoster, play.Commands);
            Assert.That(result.Round, Is.EqualTo(winRound == 0 ? 3 : winRound));
            Assert.That(result.Stars, Is.EqualTo(stars));
            Assert.That(play.Stars, Is.EqualTo(result.Stars));
        }

        [Test]
        public async Task DrawnRoundsDoNotGrantStarsAtTheChapterLimit()
        {
            var guard = new DuelHero(1, "Guard", 55, 7, 1, 0);
            var rules = new DuelRules(4, 3, 4, 3, 3, 3, 100, 1, new[] { guard });
            var configuration = new ConfigTableDocument<RealmChapter>
            {
                SchemaHash = RealmChapter.SchemaHash,
                Rows = new()
                {
                    new RealmChapter
                    {
                        Id = 1, Name = "Drawn chapter", ThemeKey = "draw", EnemySlots = new[] { 0 },
                        EnemyHeroes = new[] { guard.Id }, Seed = 1, OpponentLife = 1
                    }
                }
            };
            var formation = new[] { guard.Id };
            var catalog = await RealmCatalog.LoadAsync(rules, await new SaveSerializer().SerializeAsync(configuration));
            var play = new RealmRun(catalog, 1, formation);
            Assert.That(play.Apply(new DuelCommand(DuelCommandKind.Summon)), Is.True);
            var result = DuelPhase.Preparing;
            for (int round = 1; round <= 3; round++)
            {
                Assert.That(play.Apply(new DuelCommand(DuelCommandKind.Ready)), Is.True);
                while (play.Match.Phase == DuelPhase.Fighting) play.Step();
                Assert.That(play.Match.RoundWinner, Is.EqualTo(-1));
                result = play.Match.Phase;
                while (play.Match.Phase == DuelPhase.RoundResult) play.Step();
            }

            Assert.That(result, Is.EqualTo(DuelPhase.Finished));
            Assert.That(play.Match.OpponentLife, Is.EqualTo(1));
            var verified = RealmRun.Verify(catalog, 1, formation, play.Commands);
            Assert.That((verified.Round, verified.Stars), Is.EqualTo((3, 0)));
        }

        [Test]
        public async Task RejectedCommandsDoNotEnterTheRecordAndInvalidRecordsCannotSettle()
        {
            var catalog = await RealmCatalog.LoadAsync(await DuelCatalog.LoadAsync());
            var play = new RealmRun(catalog, 1, StarterRoster);
            Assert.That(play.Apply(new DuelCommand(DuelCommandKind.Merge, 0, 1)), Is.False);
            Assert.That(play.Commands, Is.Empty);
            Assert.That(play.Apply(new DuelCommand(DuelCommandKind.Summon)), Is.True);
            Assert.That(play.Apply(new DuelCommand(DuelCommandKind.Ready)), Is.True);
            Assert.That(play.Commands.Select(command => command.Tick), Is.EqualTo(new[] { 0, 0 }));

            Assert.That(() => RealmRun.Verify(catalog, 1, StarterRoster, new[] { new RealmCommand(0, DuelCommandKind.Sell, 0, -1) }),
                Throws.ArgumentException.With.Message.Contains("command at tick 0"));
            Assert.That(() => RealmRun.Verify(catalog, 1, StarterRoster, new[]
            {
                new RealmCommand(1, DuelCommandKind.Summon, -1, -1), new RealmCommand(0, DuelCommandKind.Ready, -1, -1)
            }), Throws.ArgumentException.With.Message.Contains("command tick"));
            Assert.That(() => RealmRun.Verify(catalog, 1, StarterRoster, new[] { new RealmCommand(int.MaxValue, DuelCommandKind.Ready, -1, -1) }),
                Throws.ArgumentException.With.Message.Contains("command tick"));
            Assert.That(() => RealmRun.Verify(catalog, 1, StarterRoster, new RealmCommand[RealmRun.MaxCommands + 1]),
                Throws.ArgumentException.With.Message.Contains("command count"));
            Assert.That(() => new RealmRun(catalog, 1, new[] { 1, 2, 999 }), Throws.ArgumentException.With.Message.Contains("hero 999"));
        }

        [Test]
        public async Task SyncedUnityConfigurationMatchesTheEmbeddedServerConfiguration()
        {
            using var manifestStream = typeof(RealmRunTests).Assembly.GetManifestResourceStream("Test.GameManifest.json");
            using var manifestReader = new StreamReader(manifestStream);
            string manifestJson = await manifestReader.ReadToEndAsync();
            Assert.That(manifestJson, Does.Contain("\"TrunkDuelRealm\": \"src/Test.Application/Runtime/Generated/Realm/RealmChapter.json\""),
                "game.json should bind TrunkDuelRealm directly to the generated RealmChapter.json output.");

            using var server = typeof(RealmCatalog).Assembly.GetManifestResourceStream("Test.TrunkDuel.Realm.json");
            using var client = typeof(RealmRunTests).Assembly.GetManifestResourceStream("Test.TrunkDuel.Realm.Client.json");
            using var serverBytes = new MemoryStream();
            using var clientBytes = new MemoryStream();
            await server.CopyToAsync(serverBytes);
            await client.CopyToAsync(clientBytes);

            Assert.That(clientBytes.ToArray(), Is.EqualTo(serverBytes.ToArray()),
                "Generated RealmChapter.json must match the embedded server configuration.");
            var rules = await DuelCatalog.LoadAsync();
            var copyCatalog = await RealmCatalog.LoadAsync(rules, clientBytes.ToArray());
            Assert.That(copyCatalog.Fingerprint, Is.EqualTo((await RealmCatalog.LoadAsync(rules)).Fingerprint));
        }

        [Test]
        public async Task ChaptersAndMilestonesLoadFromTheirOwnConfiguration()
        {
            var rules = await DuelCatalog.LoadAsync();
            var catalog = await RealmCatalog.LoadAsync(rules);
            Assert.That(catalog.Stages.Select(stage => stage.Id), Is.EqualTo(new[] { 1, 2 }));
            Assert.That(catalog.Stages.Select(stage => stage.RequiredStageId), Is.EqualTo(new[] { 0, 1 }));
            Assert.That(catalog.Rewards.Select(reward => (reward.Stars, reward.Gold, reward.Shards)),
                Is.EqualTo(new[] { (2, 4, 0), (5, 0, 2) }));
            Assert.That((await RealmCatalog.LoadAsync(rules)).Fingerprint, Is.EqualTo(catalog.Fingerprint));

            var serializer = new SaveSerializer();
            var document = new ConfigTableDocument<RealmChapter>
            {
                SchemaHash = RealmChapter.SchemaHash,
                Rows = new()
                {
                    new RealmChapter
                    {
                        Id = 1, Name = "Broken chapter", ThemeKey = "broken", EnemySlots = new[] { 0 },
                        EnemyHeroes = new[] { 999 }, Seed = 1, OpponentLife = 1
                    }
                }
            };
            var bytes = await serializer.SerializeAsync(document);
            Assert.That(Assert.ThrowsAsync<ConfigurationValidationException>(() => RealmCatalog.LoadAsync(rules, bytes))?.Message,
                Does.Contain("RealmChapter ID 1").And.Contain("invalid enemy hero or board slot"));
            document.Rows[0].EnemyHeroes[0] = 1;
            var edited = await RealmCatalog.LoadAsync(rules, await serializer.SerializeAsync(document));
            Assert.That(edited.Fingerprint, Is.Not.EqualTo(catalog.Fingerprint));
        }
    }
}
