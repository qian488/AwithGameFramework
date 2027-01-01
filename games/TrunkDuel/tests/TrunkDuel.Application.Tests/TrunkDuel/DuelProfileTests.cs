using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AwithGameFrame.Extensions.GameSave;
using AwithGameFrame.Foundation.DataPersistence;
using NUnit.Framework;
using TrunkDuel.Application.TrunkDuel;

namespace TrunkDuel.Application.Tests.TrunkDuel
{
    [TestFixture]
    public sealed class DuelProfileTests
    {
        private string directory;

        [SetUp]
        public void SetUp() => directory = Path.Combine(Path.GetTempPath(), "test-trunk-duel-profile-" + Guid.NewGuid().ToString("N"));

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }

        [Test]
        public async Task ConcurrentAndRepeatedSettlementCreditsOnceAndPreservesReceiptOnDisk()
        {
            var rules = await DuelCatalog.LoadAsync();
            var store = new DuelProfileStore(directory, rules);
            var secondStore = new DuelProfileStore(directory, rules);
            Guid match = Guid.NewGuid();
            DuelProfileReceipt[] receipts = await Task.WhenAll(store.SettleAsync("Pilot", match, DuelProfileOutcome.Win),
                secondStore.SettleAsync("pilot", match, DuelProfileOutcome.Win));
            Assert.That(receipts.All(receipt => receipt.MatchId == match && receipt.Gold == 3 && receipt.Shards == 1), Is.True);

            string file = Path.Combine(directory, "profile-pilot", "slot-0.save");
            byte[] saved = File.ReadAllBytes(file);
            var reopened = new DuelProfileStore(directory, rules);
            var receipt = await reopened.SettleAsync("PILOT", match, DuelProfileOutcome.Win);
            Assert.That(receipt.Outcome, Is.EqualTo(DuelProfileOutcome.Win));
            Assert.That(Assert.ThrowsAsync<InvalidOperationException>(() => reopened.SettleAsync("pilot", match, DuelProfileOutcome.Loss))?.Message,
                Does.Contain("different"));
            Assert.That(File.ReadAllBytes(file), Is.EqualTo(saved));

            DuelProfile profile = await reopened.GetAsync("pilot");
            Assert.That(profile.Gold, Is.EqualTo(3));
            Assert.That(profile.Shards, Is.EqualTo(1));
            Assert.That((await reopened.GetAsync("separate_player")).Gold, Is.Zero);
        }

        [Test]
        public async Task UpgradeAndReorderedRosterChangeOnlyTheNextSeatSnapshot()
        {
            var rules = await DuelCatalog.LoadAsync();
            var store = new DuelProfileStore(directory, rules);
            Assert.That(Assert.ThrowsAsync<InvalidOperationException>(() => store.UpgradeAsync("pilot", 3))?.Message,
                Does.Contain("Insufficient"));
            Assert.ThrowsAsync<ArgumentException>(async () => await store.SaveCandidatesAsync("pilot", new[] { 1, 1, 3 }));

            var previousMatch = new DuelSession(rules, 2, versusHuman: true);
            Assert.That(previousMatch.TrySetRoster(0, (await store.GetAsync("pilot")).CreateRoster(rules)), Is.True);
            Assert.That(previousMatch.Start(), Is.True);
            await store.SettleAsync("pilot", Guid.NewGuid(), DuelProfileOutcome.Win);
            int[] reordered = { 3, 1, 2 };
            await store.SaveCandidatesAsync("pilot", reordered);
            reordered[0] = 1;
            DuelProfile upgraded = await store.UpgradeAsync("pilot", 3);
            Assert.That(upgraded.Gold, Is.Zero);
            Assert.That(upgraded.Shards, Is.Zero);
            Assert.That(upgraded.Heroes.Single(hero => hero.HeroId == 3).Level, Is.EqualTo(2));
            Assert.That(Assert.ThrowsAsync<InvalidOperationException>(() => store.UpgradeAsync("pilot", 3))?.Message,
                Does.Contain("upgrade limit"));
            DuelProfile persisted = await new DuelProfileStore(directory, rules).GetAsync("pilot");
            Assert.That(persisted.Candidates, Is.EqualTo(new[] { 3, 1, 2 }));

            var roster = persisted.CreateRoster(rules);
            Assert.That(previousMatch.TrySetRoster(0, roster), Is.False);
            Assert.That(previousMatch.TrySummon(0), Is.True);
            Assert.That(previousMatch.Player.Cells[0].HeroId, Is.EqualTo(1));

            var next = new DuelSession(rules, 2, versusHuman: true);
            Assert.That(next.TrySetRoster(0, roster), Is.True);
            Assert.That(next.Start(), Is.True);
            Assert.That(next.TrySummon(0), Is.True);
            Assert.That(next.TrySummon(1), Is.True);
            Assert.That(next.Ready(0), Is.True);
            Assert.That(next.Ready(1), Is.True);
            Assert.That(next.Capture().Seats[0].Cells[0].HeroId, Is.EqualTo(3));
            var fighter = next.Capture().Fighters.Single(unit => unit.Seat == 0);
            Assert.That(fighter.MaxHealth, Is.EqualTo(rules.Heroes.Single(hero => hero.Id == 3).Health + 8));
            Assert.That(next.Capture().Seats[0].Cells[0].Level, Is.EqualTo(1));
        }

        [Test]
        public async Task VersionOneEnvelopeMigratesBeforeUpgradingOrRewarding()
        {
            var rules = await DuelCatalog.LoadAsync();
            string location = Path.Combine(directory, "profile-veteran");
            var oldStore = new VersionedSaveService<LegacyProfileFixture>(location, new JsonSerializer(), 1, maxSlots: 1);
            await oldStore.SaveAsync(0, new LegacyProfileFixture
            {
                Gold = 11,
                Candidates = new[] { 3, 1, 2 },
                Levels = new Dictionary<int, int> { [2] = 2 }
            });

            var store = new DuelProfileStore(directory, rules);
            DuelProfile migrated = await store.GetAsync("Veteran");
            Assert.That(migrated.Gold, Is.EqualTo(11));
            Assert.That(migrated.Shards, Is.Zero);
            Assert.That(migrated.Candidates, Is.EqualTo(new[] { 3, 1, 2 }));
            Assert.That(migrated.Heroes.Select(hero => hero.Level), Is.EqualTo(new[] { 1, 2, 1 }));
            Assert.ThrowsAsync<SaveVersionException>(() => oldStore.LoadAsync(0));

            await store.SettleAsync("veteran", Guid.NewGuid(), DuelProfileOutcome.Win);
            await new DuelProfileStore(directory, rules).UpgradeAsync("veteran", 1);
            DuelProfile updated = await store.GetAsync("veteran");
            Assert.That(updated.Gold, Is.EqualTo(11));
            Assert.That(updated.Shards, Is.Zero);
            Assert.That(updated.Heroes.Select(hero => hero.Level), Is.EqualTo(new[] { 2, 2, 1 }));
        }

        private sealed class LegacyProfileFixture
        {
            public int Gold { get; set; }
            public int[] Candidates { get; set; }
            public Dictionary<int, int> Levels { get; set; }
        }
    }
}
