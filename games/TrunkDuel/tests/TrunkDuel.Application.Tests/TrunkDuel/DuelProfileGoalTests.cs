using System;
using System.IO;
using System.Threading.Tasks;
using NUnit.Framework;
using TrunkDuel.Application.TrunkDuel;

namespace TrunkDuel.Application.Tests.TrunkDuel
{
    [TestFixture]
    public sealed class DuelProfileGoalTests
    {
        private static readonly DateTimeOffset WeekStart = new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.Zero);
        private string directory;

        [SetUp]
        public void SetUp() => directory = Path.Combine(Path.GetTempPath(), "m001-profile-goals-" + Guid.NewGuid().ToString("N"));

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }

        [Test]
        public async Task FirstSettledMatchCompletesWelcomeTaskAndMailCreditsOnlyOnce()
        {
            var rules = await DuelCatalog.LoadAsync();
            var store = new DuelProfileStore(directory, rules, () => WeekStart);
            Assert.ThrowsAsync<InvalidOperationException>(() => store.ClaimWelcomeMailAsync("pilot"));

            var match = Guid.NewGuid();
            await store.SettleAsync("pilot", match, DuelProfileOutcome.Loss);
            await store.SettleAsync("pilot", match, DuelProfileOutcome.Loss);
            var afterMatch = await store.GetAsync("pilot");
            Assert.That(afterMatch.Goals.CompletedMatches, Is.EqualTo(1));
            Assert.That(afterMatch.Goals.WelcomeMailClaimed, Is.False);

            var reopened = new DuelProfileStore(directory, rules, () => WeekStart);
            DuelProfile[] claimed = await Task.WhenAll(store.ClaimWelcomeMailAsync("pilot"), reopened.ClaimWelcomeMailAsync("PILOT"));
            Assert.That(claimed[0].Gold, Is.EqualTo(3));
            Assert.That(claimed[1].Gold, Is.EqualTo(3));
            Assert.That((await reopened.GetAsync("pilot")).Goals.WelcomeMailClaimed, Is.True);
        }

        [Test]
        public async Task ScheduledActivityCountsUniqueMatchesInsideTheOpenIntervalAndResetsNextWeek()
        {
            var rules = await DuelCatalog.LoadAsync();
            DateTimeOffset now = WeekStart;
            var store = new DuelProfileStore(directory, rules, () => now);
            var first = Guid.NewGuid();
            await store.SettleAsync("pilot", first, DuelProfileOutcome.Loss);
            await store.SettleAsync("pilot", first, DuelProfileOutcome.Loss);
            Assert.ThrowsAsync<InvalidOperationException>(() => store.ClaimActivityAsync("pilot"));

            now = WeekStart.AddDays(6).AddTicks(-1);
            await store.SettleAsync("pilot", Guid.NewGuid(), DuelProfileOutcome.Loss);
            var beforeClose = await store.GetAsync("pilot");
            Assert.That(beforeClose.Goals.ActivityOpen, Is.True);
            Assert.That(beforeClose.Goals.ActivityStart, Is.EqualTo(WeekStart));
            Assert.That(beforeClose.Goals.ActivityEnd, Is.EqualTo(WeekStart.AddDays(6)));
            Assert.That(beforeClose.Goals.ActivityMatches, Is.EqualTo(2));
            Assert.That((await store.ClaimActivityAsync("pilot")).Gold, Is.EqualTo(5));
            Assert.That((await store.ClaimActivityAsync("pilot")).Gold, Is.EqualTo(5));

            now = WeekStart.AddDays(6);
            await store.SettleAsync("pilot", Guid.NewGuid(), DuelProfileOutcome.Loss);
            var closed = await store.GetAsync("pilot");
            Assert.That(closed.Goals.ActivityOpen, Is.False);
            Assert.That(closed.Goals.ActivityClaimed, Is.True);
            Assert.That(closed.Goals.LatestClaimedWeek, Is.EqualTo(WeekStart));
            Assert.That(closed.Goals.ActivityMatches, Is.EqualTo(2));
            Assert.ThrowsAsync<InvalidOperationException>(() => store.ClaimActivityAsync("pilot"));

            now = WeekStart.AddDays(7);
            var reopened = new DuelProfileStore(directory, rules, () => now);
            var next = await reopened.GetAsync("pilot");
            Assert.That(next.Goals.ActivityOpen, Is.True);
            Assert.That(next.Goals.ActivityStart, Is.EqualTo(now));
            Assert.That(next.Goals.ActivityClaimed, Is.False);
            Assert.That(next.Goals.LatestClaimedWeek, Is.EqualTo(WeekStart));
            Assert.That(next.Goals.ActivityMatches, Is.Zero);
            Assert.That(next.Goals.CompletedMatches, Is.EqualTo(3));
            Assert.That(next.Gold, Is.EqualTo(6));

            await reopened.SettleAsync("pilot", first, DuelProfileOutcome.Loss);
            Assert.That((await reopened.GetAsync("pilot")).Goals.ActivityMatches, Is.Zero);
            await reopened.SettleAsync("pilot", Guid.NewGuid(), DuelProfileOutcome.Loss);
            await reopened.SettleAsync("pilot", Guid.NewGuid(), DuelProfileOutcome.Loss);
            var claimed = await reopened.ClaimActivityAsync("pilot");
            Assert.That(claimed.Gold, Is.EqualTo(11));
            Assert.That(claimed.Goals.LatestClaimedWeek, Is.EqualTo(now));
        }
    }
}
