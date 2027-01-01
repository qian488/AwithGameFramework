using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AwithGameFrame.Extensions.GameSave;
using AwithGameFrame.Foundation.DataPersistence;
using NUnit.Framework;
using TrunkDuel.Application.TrunkDuel;

namespace TrunkDuel.Application.Tests.HeroCollection
{
    [TestFixture]
    public sealed class HeroCollectionTests
    {
        private string directory;

        [SetUp]
        public void SetUp() => directory = Path.Combine(Path.GetTempPath(), "test-hero-collection-" + Guid.NewGuid().ToString("N"));

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }

        [Test]
        public async Task TrialAndCoopRequireCompletionAndPlansUseOwnedHeroes()
        {
            var store = await CreateStoreAsync();
            var initial = await store.GetAsync("pilot");
            Assert.That(initial.Collection.OwnedHeroIds, Is.EqualTo(new[] { 1, 2, 3 }));
            Assert.That(initial.Collection.ActiveHeroIds, Is.EqualTo(new[] { 1, 2, 3 }));
            Assert.ThrowsAsync<InvalidOperationException>(() => store.UnlockHeroAsync("pilot", 4));
            Assert.ThrowsAsync<InvalidOperationException>(() => store.UnlockHeroAsync("pilot", 5));
            Assert.ThrowsAsync<InvalidOperationException>(() => store.SaveFormationAsync("pilot", 1, new[] { 1, 2, 4 }));
            Assert.Throws<ArgumentException>(() => store.SaveFormationAsync("pilot", 1, new[] { 1, 1, 2 }));
            await store.RecordCollectionTrialAsync("pilot", 1, 2);
            var unlocked = await store.UnlockHeroAsync("pilot", 4);
            var coop = await store.UnlockHeroAsync("pilot", 5, coopCleared: true);
            Assert.That(unlocked.Collection.OwnedHeroIds, Does.Contain(4));
            Assert.That(coop.Collection.OwnedHeroIds, Does.Contain(5));

            var planned = await store.SaveFormationAsync("pilot", 1, new[] { 4, 5, 3 });
            Assert.That(planned.Collection.Plans[1], Is.EqualTo(new[] { 4, 5, 3 }));
            Assert.That(planned.Collection.ActiveHeroIds, Is.EqualTo(new[] { 1, 2, 3 }));
            await store.ActivateFormationAsync("pilot", 1);
            var reopened = await (await CreateStoreAsync()).GetAsync("pilot");
            Assert.That(reopened.Collection.ActiveHeroIds, Is.EqualTo(new[] { 4, 5, 3 }));
        }

        [Test]
        public async Task ShardUnlockDeductsOnceAndRejectsUnownedPlanEntries()
        {
            var store = await CreateStoreAsync();
            Assert.ThrowsAsync<InvalidOperationException>(() => store.UnlockHeroAsync("pilot", 6));
            await store.SettleAsync("pilot", Guid.NewGuid(), DuelProfileOutcome.Win);
            await store.SettleAsync("pilot", Guid.NewGuid(), DuelProfileOutcome.Win);
            await store.SettleAsync("pilot", Guid.NewGuid(), DuelProfileOutcome.Win);
            var secondStore = await CreateStoreAsync();
            var unlocked = await Task.WhenAll(store.UnlockHeroAsync("pilot", 6), secondStore.UnlockHeroAsync("pilot", 6));
            Assert.That(unlocked.Select(result => result.Shards), Is.EqualTo(new[] { 1, 1 }));
            Assert.That(unlocked[1].Collection.OwnedHeroIds.Count(id => id == 6), Is.EqualTo(1));
            Assert.That(Assert.ThrowsAsync<InvalidOperationException>(() =>
                store.SaveFormationAsync("pilot", 1, new[] { 6, 5, 1 })).Message, Does.Contain("owned"));
        }

        [Test]
        public async Task NextPracticeAndTrialUseNewFormationWhileCurrentAndRankedPoolKeepTheirRoster()
        {
            var rules = await DuelCatalog.LoadAsync();
            var store = new DuelProfileStore(directory, rules);
            var before = await store.GetAsync("pilot");
            var existing = new DuelSession(rules, 2, before.CreateFormationRoster(rules));
            await store.RecordCollectionTrialAsync("pilot", 1, 1);
            await store.UnlockHeroAsync("pilot", 4);
            await store.SaveFormationAsync("pilot", 1, new[] { 4, 2, 3 });
            var profile = await store.ActivateFormationAsync("pilot", 1);
            Assert.That(existing.TrySummon(), Is.True);
            Assert.That(existing.Player.Cells[0].HeroId, Is.EqualTo(1));

            var practice = new DuelSession(rules, 2, profile.CreateFormationRoster(rules));
            Assert.That(practice.TrySummon(), Is.True);
            Assert.That(practice.Player.Cells[0].HeroId, Is.EqualTo(4));
            Assert.That(profile.CreateRoster(rules).Select(hero => hero.Id), Is.EqualTo(new[] { 1, 2, 3 }));
            var trials = await DuelTrialSession.LoadAsync(await DuelTrialCatalog.LoadAsync(rules), Path.Combine(directory, "trials"));
            Assert.That(trials.TryStart(1, profile.CreateFormationRoster(rules)), Is.True);
            Assert.That(trials.Match.Player.Roster[0].Id, Is.EqualTo(4));
        }

        [Test]
        public async Task MigratesOriginalCandidateOrderAndProgressIntoBothPlans()
        {
            var rules = await DuelCatalog.LoadAsync();
            string location = Path.Combine(directory, "profile-veteran");
            var old = new VersionedSaveService<LegacyProfile>(location, new JsonSerializer(), 1, maxSlots: 1);
            await old.SaveAsync(0, new LegacyProfile
            {
                Gold = 13,
                Candidates = new[] { 3, 1, 2 },
                Levels = new Dictionary<int, int> { [2] = 2 }
            });
            var profile = await new DuelProfileStore(directory, rules).GetAsync("veteran");
            Assert.That(profile.Gold, Is.EqualTo(13));
            Assert.That(profile.Collection.Plans[0], Is.EqualTo(new[] { 3, 1, 2 }));
            Assert.That(profile.Collection.Plans[1], Is.EqualTo(new[] { 3, 1, 2 }));
            Assert.That(profile.Heroes.Single(hero => hero.HeroId == 2).Level, Is.EqualTo(2));
            Assert.That(profile.Competitive.Rating, Is.EqualTo(1000));
        }

        private async Task<DuelProfileStore> CreateStoreAsync() => new DuelProfileStore(directory, await DuelCatalog.LoadAsync());

        private sealed class LegacyProfile
        {
            public int Gold { get; set; }
            public int[] Candidates { get; set; }
            public Dictionary<int, int> Levels { get; set; }
        }
    }
}
