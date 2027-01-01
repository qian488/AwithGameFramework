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
    public sealed class DuelCompetitiveProfileTests
    {
        private readonly DateTimeOffset seasonStart = new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.Zero);
        private string directory;

        [SetUp]
        public void SetUp() => directory = Path.Combine(Path.GetTempPath(), "m001-competitive-profile-" + Guid.NewGuid().ToString("N"));

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }

        [Test]
        public async Task NewProfileCompetitiveStateSettlesOnceAndReopensWithTheSameRating()
        {
            var rules = await DuelCatalog.LoadAsync();
            var store = new DuelProfileStore(directory, rules, () => seasonStart);
            var first = await store.GetAsync("pilot");
            Assert.That((first.Competitive.Rating, first.Competitive.CompletedMatches), Is.EqualTo((1000, 0)));

            Guid match = Guid.NewGuid();
            var settled = await store.SettleAsync("pilot", match, DuelProfileOutcome.Win, completedAt: seasonStart.AddHours(1),
                competitive: true);
            var repeated = await store.SettleAsync("pilot", match, DuelProfileOutcome.Win, completedAt: seasonStart.AddHours(2),
                competitive: true);
            Assert.That((settled.Competitive.RatingBefore, settled.Competitive.RatingAfter, settled.Competitive.Wins),
                Is.EqualTo((1000, 1025, 1)));
            Assert.That((repeated.Competitive.RatingAfter, repeated.Competitive.CompletedMatches), Is.EqualTo((1025, 1)));

            var reopened = await new DuelProfileStore(directory, rules, () => seasonStart).GetAsync("PILOT");
            Assert.That((reopened.Competitive.Rating, reopened.Competitive.Wins, reopened.Competitive.CompletedMatches),
                Is.EqualTo((1025, 1, 1)));
            Assert.That((reopened.Gold, reopened.Shards, (await store.HistoryAsync("pilot")).Matches.Count),
                Is.EqualTo((3, 1, 1)));
        }

        [Test]
        public async Task VersionTwoProfileMigratesToDefaultCompetitiveState()
        {
            var rules = await DuelCatalog.LoadAsync();
            string location = Path.Combine(directory, "profile-v2");
            var old = new VersionedSaveService<VersionTwoFixture>(location, new JsonSerializer(), 2, maxSlots: 1);
            await old.SaveAsync(0, new VersionTwoFixture
            {
                Gold = 7,
                Shards = 2,
                Candidates = new[] { 1, 2, 3 },
                Levels = new Dictionary<int, int>(),
                Receipts = new Dictionary<Guid, VersionTwoReceiptFixture>(),
                ClaimedActivities = new HashSet<DateTimeOffset>()
            });

            var store = new DuelProfileStore(directory, rules, () => seasonStart);
            var migrated = await store.GetAsync("v2");
            Assert.That((migrated.Gold, migrated.Shards), Is.EqualTo((7, 2)));
            Assert.That((migrated.Competitive.Rating, migrated.Competitive.CompletedMatches), Is.EqualTo((1000, 0)));
            Assert.That(migrated.Competitive.PreviousSeason, Is.Null);
            Assert.That((await new DuelProfileStore(directory, rules, () => seasonStart).GetAsync("v2")).Competitive.Rating,
                Is.EqualTo(1000));
        }

        [Test]
        public async Task SeasonRolloverNormalizesAndPersistsPreviousSnapshotAndTaskClaims()
        {
            DateTimeOffset now = seasonStart;
            var rules = await DuelCatalog.LoadAsync();
            var store = new DuelProfileStore(directory, rules, () => now);
            for (int index = 0; index < 3; index++)
                await store.SettleAsync("pilot", Guid.NewGuid(), index == 0 ? DuelProfileOutcome.Win : DuelProfileOutcome.Loss,
                    completedAt: seasonStart.AddHours(index + 1), competitive: true);
            var season = DuelCompetitiveRules.SeasonAt(seasonStart);
            var claimed = await store.ClaimCompetitiveTaskAsync("pilot", DuelCompetitiveTask.CompleteThreeMatches, season.Id);
            Assert.That(claimed.Gold, Is.EqualTo(10));
            Assert.That(claimed.Competitive.MatchesTaskClaimed, Is.True);
            var repeated = await store.ClaimCompetitiveTaskAsync("pilot", DuelCompetitiveTask.CompleteThreeMatches, season.Id);
            Assert.That(repeated.Gold, Is.EqualTo(10));
            Assert.That(repeated.Competitive.MatchesTaskClaimed, Is.True);

            now = season.End;
            var rolled = await store.GetAsync("pilot");
            Assert.That((rolled.Competitive.Rating, rolled.Competitive.CompletedMatches), Is.EqualTo((1000, 0)));
            Assert.That((rolled.Competitive.PreviousSeason.Rating, rolled.Competitive.PreviousSeason.CompletedMatches),
                Is.EqualTo((995, 3)));
            Assert.That(rolled.Competitive.PreviousSeason.MatchesTaskClaimed, Is.True);
            Assert.That(rolled.Gold, Is.EqualTo(10));
            Assert.ThrowsAsync<InvalidOperationException>(() =>
                store.ClaimCompetitiveTaskAsync("pilot", DuelCompetitiveTask.CompleteThreeMatches, season.Id));
            Assert.That((await new DuelProfileStore(directory, rules, () => now).GetAsync("pilot")).Competitive.Rating,
                Is.EqualTo(1000));
        }

        [Test]
        public async Task DelayedSettlementUpdatesPreviousSeasonAndPreservesCurrentRating()
        {
            var rules = await DuelCatalog.LoadAsync();
            var season = DuelCompetitiveRules.SeasonAt(seasonStart);
            var store = new DuelProfileStore(directory, rules, () => season.End);
            await store.SettleAsync("pilot", Guid.NewGuid(), DuelProfileOutcome.Win, competitive: true);
            Guid delayed = Guid.NewGuid();
            var receipt = await store.SettleAsync("pilot", delayed, DuelProfileOutcome.Loss,
                completedAt: season.End.AddSeconds(-1), competitive: true);
            Assert.That((receipt.Competitive.SeasonId, receipt.Competitive.RatingAfter), Is.EqualTo((season.Id, 985)));
            var reopened = new DuelProfileStore(directory, rules, () => season.End);
            await reopened.SettleAsync("pilot", delayed, DuelProfileOutcome.Loss, competitive: true);
            var profile = await reopened.GetAsync("pilot");
            Assert.That((profile.Competitive.Rating, profile.Competitive.CompletedMatches), Is.EqualTo((1025, 1)));
            Assert.That((profile.Competitive.PreviousSeason.Rating, profile.Competitive.PreviousSeason.CompletedMatches),
                Is.EqualTo((985, 1)));
            Assert.That(profile.Gold, Is.EqualTo(4));
        }

        private sealed class VersionTwoFixture
        {
            public int Gold { get; set; }
            public int Shards { get; set; }
            public int[] Candidates { get; set; }
            public Dictionary<int, int> Levels { get; set; }
            public Dictionary<Guid, VersionTwoReceiptFixture> Receipts { get; set; }
            public bool WelcomeMailClaimed { get; set; }
            public HashSet<DateTimeOffset> ClaimedActivities { get; set; }
        }

        private sealed class VersionTwoReceiptFixture
        {
            public DuelProfileOutcome Outcome { get; set; }
            public int Gold { get; set; }
            public int Shards { get; set; }
            public DateTimeOffset? CompletedAt { get; set; }
            public string Opponent { get; set; }
        }
    }
}
