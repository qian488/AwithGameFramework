using System;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using AwithGameFrame.Data.Configuration;
using Newtonsoft.Json;
using NUnit.Framework;
using TrunkDuel.Application.Activities;
using TrunkDuel.Application.Configuration;
using SaveSerializer = AwithGameFrame.Foundation.DataPersistence.JsonSerializer;

namespace TrunkDuel.Application.Tests.Activities
{
    public sealed class DuelActivityCatalogTests
    {
        [TestCase("2026-11-29T23:59:59Z", DuelActivityPhase.Upcoming, 0, "2026-11-30")]
        [TestCase("2026-11-30T00:00:00Z", DuelActivityPhase.Open, 1, "2026-11-30")]
        [TestCase("2026-12-04T23:59:59Z", DuelActivityPhase.Open, 2, "2026-11-30")]
        [TestCase("2026-12-05T00:00:00Z", DuelActivityPhase.ClaimOnly, 2, "2026-11-30")]
        [TestCase("2026-12-06T00:00:00Z", DuelActivityPhase.Closed, 2, "2026-11-30")]
        [TestCase("2026-12-07T00:00:00Z", DuelActivityPhase.Open, 1, "2026-12-07")]
        public async Task CompetitiveWindowUsesUtcAndResetsAtEveryPeriod(string time, DuelActivityPhase phase,
            int expectedProgress, string expectedPeriod)
        {
            var catalog = await DuelActivityCatalog.LoadAsync();
            var observedAt = Utc(time).ToOffset(TimeSpan.FromHours(8));
            var completions = new[]
            {
                Utc("2026-11-29T23:59:59Z"), Utc("2026-11-30T00:00:00Z"), Utc("2026-12-02T15:00:00Z"),
                Utc("2026-12-04T23:59:59Z"), Utc("2026-12-05T00:00:00Z"), Utc("2026-12-07T00:00:00Z")
            };
            var view = catalog.BuildView(observedAt, completions, null, Array.Empty<string>(), 13, 2);
            var item = view.Activities.Single(activity => activity.Id == "competitive-week");
            Assert.That(view.ServerTime.Offset, Is.EqualTo(TimeSpan.Zero));
            Assert.That(view.ServerTime, Is.EqualTo(observedAt));
            Assert.That(item.Phase, Is.EqualTo(phase));
            Assert.That(item.PeriodKey, Is.EqualTo("competitive-week:" + expectedPeriod));
            Assert.That(item.Progress, Is.EqualTo(expectedProgress));
            Assert.That(item.CanClaim, Is.EqualTo(expectedProgress == item.Target && phase != DuelActivityPhase.Closed));
        }

        [Test]
        public async Task CompletionAtTheDeadlineOrAfterServerTimeDoesNotCount()
        {
            var catalog = await DuelActivityCatalog.LoadAsync();
            var completions = new[] { Utc("2026-12-04T12:00:00Z"), Utc("2026-12-05T00:00:00Z") };
            var fresh = catalog.BuildView(Utc("2026-12-03T00:00:00Z"), completions, null, Array.Empty<string>(), 0, 0);
            Assert.That(fresh.Activities[0].Progress, Is.Zero);
            var claimOnly = catalog.BuildView(Utc("2026-12-05T00:00:00Z"), completions, null, Array.Empty<string>(), 0, 0);
            Assert.That(claimOnly.Activities[0].Progress, Is.EqualTo(1));
            Assert.That(claimOnly.Activities[0].CanClaim, Is.False);
        }

        [Test]
        public async Task CoopAcceptsOnlyTheFirstClearInsideTheWindowAndRemembersThePeriodClaim()
        {
            var catalog = await DuelActivityCatalog.LoadAsync();
            var now = Utc("2027-01-01T00:00:00Z");
            var clears = Array.Empty<DateTimeOffset>();
            var unclaimed = Array.Empty<string>();
            var start = Utc("2026-12-01T00:00:00Z");
            var earned = catalog.BuildView(now, clears, start, unclaimed, 4, 2).Activities.Single(x => x.Id == "coop-first-clear");
            var before = catalog.BuildView(now, clears, start.AddTicks(-1), unclaimed, 4, 2).Activities[1];
            var after = catalog.BuildView(now, clears, now, unclaimed, 4, 2).Activities[1];
            var expired = catalog.BuildView(Utc("2027-01-03T00:00:00Z"), clears, start, unclaimed, 4, 2).Activities[1];
            var claimed = catalog.BuildView(now, clears, start, new[] { earned.PeriodKey }, 4, 4).Activities[1];

            Assert.That(earned.Phase, Is.EqualTo(DuelActivityPhase.ClaimOnly));
            Assert.That(earned.CanClaim, Is.True);
            Assert.That(earned.RewardShards, Is.EqualTo(2));
            Assert.That(before.Progress, Is.Zero);
            Assert.That(after.Progress, Is.Zero);
            Assert.That(expired.Phase, Is.EqualTo(DuelActivityPhase.Closed));
            Assert.That(expired.CanClaim, Is.False);
            Assert.That(claimed.Claimed, Is.True);
            Assert.That(claimed.CanClaim, Is.False);
        }

        [Test]
        public async Task OldCompetitiveClaimDoesNotCarryOverToTheNextPeriodOrAnotherActivity()
        {
            var catalog = await DuelActivityCatalog.LoadAsync();
            var nextSunday = Utc("2026-12-13T00:00:00Z");
            var completions = new[] { Utc("2026-12-07T00:00:00Z"), Utc("2026-12-08T00:00:00Z") };
            var priorClaim = new[] { "competitive-week:2026-11-30" };
            var view = catalog.BuildView(nextSunday.AddDays(-2), completions, Utc("2026-12-10T00:00:00Z"), priorClaim, 4, 0);
            Assert.That(view.Activities.All(activity => activity.CanClaim && !activity.Claimed), Is.True);
        }

        [Test]
        public async Task OverviewRoundTripsThroughTheServerAndClientJsonCodecs()
        {
            var catalog = await DuelActivityCatalog.LoadAsync();
            var now = Utc("2026-12-04T00:00:00Z");
            var view = catalog.BuildView(now, Array.Empty<DateTimeOffset>(), now, Array.Empty<string>(), 7, 9);
            string json = System.Text.Json.JsonSerializer.Serialize(view, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            var restored = JsonConvert.DeserializeObject<DuelActivityOverview>(json);
            Assert.That(restored.ServerTime, Is.EqualTo(now));
            Assert.That((restored.Gold, restored.Shards), Is.EqualTo((7, 9)));
            Assert.That(restored.Activities[1].PeriodKey, Is.EqualTo("coop-first-clear:2026-12-01"));
            Assert.That(restored.Activities[1].CanClaim, Is.True);
        }

        [Test]
        public async Task ConfiguredPeriodsCannotOverlap()
        {
            var serializer = new SaveSerializer();
            var document = new ConfigTableDocument<DuelActivity>
            {
                SchemaHash = DuelActivity.SchemaHash,
                Rows = new()
                {
                    new DuelActivity
                    {
                        Id = 1, Key = "broken-week", Title = "Test", Description = "Test",
                        ProgressSource = "CompetitiveMatch", FirstStartUtc = "2026-11-30", OpenDays = 5,
                        ClaimDays = 3, RepeatDays = 7, Target = 2, RewardGold = 4
                    }
                }
            };
            var bytes = await serializer.SerializeAsync(document);
            Assert.That(Assert.ThrowsAsync<ConfigurationValidationException>(() => DuelActivityCatalog.LoadAsync(bytes))?.Message,
                Does.Contain("DuelActivity ID 1").And.Contain("invalid activity window or repeat interval"));
        }

        private static DateTimeOffset Utc(string value) =>
            DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal);
    }
}
