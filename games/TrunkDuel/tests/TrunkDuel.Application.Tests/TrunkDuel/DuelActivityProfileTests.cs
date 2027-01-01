using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AwithGameFrame.Extensions.GameSave;
using AwithGameFrame.Foundation.DataPersistence;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using TrunkDuel.Application.Activities;
using TrunkDuel.Application.TrunkDuel;

namespace TrunkDuel.Application.Tests.TrunkDuel
{
    [TestFixture]
    public sealed class DuelActivityProfileTests
    {
        [Test]
        public async Task VersionFourProfileKeepsProgressAndPersistsIndependentActivityClaims()
        {
            const string name = "veteran";
            var weekStart = new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.Zero);
            var now = weekStart.AddDays(3);
            var matchIds = new[] { Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid() };
            var season = DuelCompetitiveRules.SeasonAt(now);
            string directory = Directory.CreateTempSubdirectory("duel-activity-v4-").FullName;
            try
            {
                string location = Path.Combine(directory, "profile-" + name);
                var serializer = new JsonSerializer();
                var legacy = new VersionedSaveService<JObject>(location, serializer, 4, maxSlots: 1);
                await legacy.SaveAsync(0, JObject.FromObject(new
                {
                    Gold = 16,
                    Shards = 8,
                    Candidates = new[] { 2, 1, 3 },
                    Levels = new Dictionary<int, int> { [4] = 2 },
                    Receipts = new Dictionary<Guid, object>
                    {
                        [matchIds[0]] = new { Outcome = DuelProfileOutcome.Win, Gold = 3, Shards = 1,
                            CompletedAt = now.AddHours(-3), Opponent = "first",
                            Competitive = new DuelCompetitiveMatchResult(season.Id, 1000, 1025, 1, 1) },
                        [matchIds[1]] = new { Outcome = DuelProfileOutcome.Loss, Gold = 1, Shards = 0,
                            CompletedAt = now.AddHours(-2), Opponent = "second",
                            Competitive = new DuelCompetitiveMatchResult(season.Id, 1025, 1010, 2, 1) },
                        [matchIds[2]] = new { Outcome = DuelProfileOutcome.Draw, Gold = 2, Shards = 0,
                            CompletedAt = now.AddHours(-1), Opponent = "room" }
                    },
                    WelcomeMailClaimed = true,
                    ClaimedActivities = new[] { weekStart },
                    Competitive = new { State = new DuelCompetitiveState(name, season.Id, 1010, 1, 1, 0, 2, 1,
                        matchesTaskClaimed: false, winTaskClaimed: true, lastCompletedAt: now.AddHours(-2), previousSeason: null) },
                    Collection = new { OwnedHeroIds = new[] { 1, 2, 3, 4 }, Plans = new[] { new[] { 2, 1, 3 }, new[] { 4, 3, 2 } },
                        ActivePlanIndex = 1, TrialCleared = true, CoopCleared = false }
                }));

                var rules = await DuelCatalog.LoadAsync();
                var catalog = await DuelActivityCatalog.LoadAsync();
                var store = new DuelProfileStore(directory, rules, () => now);
                var overview = await store.ActivitiesAsync(name, catalog, coopFirstClear: null);
                var weekly = overview.Activities.Single(activity => activity.Id == "competitive-week");
                Assert.That((overview.Gold, overview.Shards, weekly.Progress, weekly.Claimed, weekly.CanClaim),
                    Is.EqualTo((16, 8, 2, false, true)));

                var migrated = new VersionedSaveService<JObject>(location, serializer, 7, maxSlots: 1);
                var slot = await migrated.LoadAsync(0);
                Assert.That(slot.Metadata.SchemaVersion, Is.EqualTo(7));
                Assert.That((JArray)slot.Data["ClaimedActivityRewards"], Is.Empty);
                string savePath = migrated.GetFilePath(0);
                byte[] migratedBytes = File.ReadAllBytes(savePath);

                var reopened = new DuelProfileStore(directory, rules, () => now);
                var refreshed = await reopened.ActivitiesAsync(name, catalog, coopFirstClear: null);
                var profile = await reopened.GetAsync(name);
                var history = await reopened.HistoryAsync(name);
                Assert.Multiple(() =>
                {
                    Assert.That((refreshed.Gold, refreshed.Shards), Is.EqualTo((16, 8)));
                    Assert.That(refreshed.Activities.Single(activity => activity.Id == weekly.Id).CanClaim, Is.True);
                    Assert.That(profile.Candidates, Is.EqualTo(new[] { 2, 1, 3 }));
                    Assert.That(profile.Collection.OwnedHeroIds, Is.EqualTo(new[] { 1, 2, 3, 4 }));
                    Assert.That(profile.Collection.Plans[0], Is.EqualTo(new[] { 2, 1, 3 }));
                    Assert.That(profile.Collection.ActiveHeroIds, Is.EqualTo(new[] { 4, 3, 2 }));
                    Assert.That(profile.Collection.TrialCleared, Is.True);
                    Assert.That(profile.Heroes.Single(hero => hero.HeroId == 4).Level, Is.EqualTo(2));
                    Assert.That((profile.Competitive.Rating, profile.Competitive.WinTaskClaimed), Is.EqualTo((1010, true)));
                    Assert.That((profile.Goals.ActivityClaimed, profile.Goals.ActivityMatches, profile.Goals.WelcomeMailClaimed),
                        Is.EqualTo((true, 3, true)));
                    Assert.That(profile.Goals.LatestClaimedWeek, Is.EqualTo(weekStart));
                    Assert.That(history.Matches.Select(match => match.MatchId), Is.EqualTo(matchIds.Reverse()));
                    Assert.That(history.Matches.Select(match => match.Opponent), Is.EqualTo(new[] { "room", "second", "first" }));
                    Assert.That(File.ReadAllBytes(savePath), Is.EqualTo(migratedBytes));
                });

                var repeatedMatch = await reopened.SettleAsync(name, matchIds[0], DuelProfileOutcome.Win);
                Assert.That((repeatedMatch.Gold, repeatedMatch.Shards, repeatedMatch.Competitive.RatingAfter), Is.EqualTo((3, 1, 1025)));
                Assert.That((await reopened.ClaimActivityAsync(name)).Gold, Is.EqualTo(16));
                Assert.That((await reopened.ClaimWelcomeMailAsync(name)).Gold, Is.EqualTo(16));

                var claimed = await reopened.ClaimActivityRewardAsync(name, catalog, null, weekly.Id, weekly.PeriodKey);
                Assert.That((claimed.Gold, claimed.Shards), Is.EqualTo((20, 8)));
                var persisted = await migrated.LoadAsync(0);
                Assert.That(((JArray)persisted.Data["ClaimedActivityRewards"]).Values<string>(), Is.EqualTo(new[] { weekly.PeriodKey }));
                var latest = await new DuelProfileStore(directory, rules, () => now).ActivitiesAsync(name, catalog, coopFirstClear: null);
                Assert.That(latest.Activities.Single(activity => activity.Id == weekly.Id).Claimed, Is.True);
                Assert.That((latest.Gold, latest.Shards), Is.EqualTo((20, 8)));
            }
            finally { Directory.Delete(directory, recursive: true); }
        }
    }
}
