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
using TrunkDuel.Application.Realm;
using TrunkDuel.Application.TrunkDuel;

namespace TrunkDuel.Application.Tests.TrunkDuel
{
    [TestFixture]
    public sealed class DuelRealmMigrationTests
    {
        [Test]
        public async Task VersionFiveProfileRetainsItsHistoryAndActivityRewardsWhenRealmIsAdded()
        {
            const string name = "realm-veteran";
            const string periodKey = "competitive-week:2026-11-30";
            var weekStart = new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.Zero);
            var now = weekStart.AddDays(3);
            var season = DuelCompetitiveRules.SeasonAt(now);
            var previousMatch = Guid.NewGuid();
            int[] ordinaryFormation = { 4, 3, 2 };
            int[] newRealmFormation = { 4, 2, 1 };
            string directory = Directory.CreateTempSubdirectory("duel-realm-v5-").FullName;
            try
            {
                string location = Path.Combine(directory, "profile-" + name);
                var serializer = new JsonSerializer();
                var legacy = new VersionedSaveService<JObject>(location, serializer, 5, maxSlots: 1);
                await legacy.SaveAsync(0, JObject.FromObject(new
                {
                    Gold = 24,
                    Shards = 7,
                    Candidates = new[] { 2, 1, 3 },
                    Levels = new Dictionary<int, int> { [4] = 2 },
                    Receipts = new Dictionary<Guid, object>
                    {
                        [previousMatch] = new { Outcome = DuelProfileOutcome.Win, Gold = 3, Shards = 1,
                            CompletedAt = now.AddHours(-1), Opponent = "opponent",
                            Competitive = new DuelCompetitiveMatchResult(season.Id, 1000, 1025, 1, 1) }
                    },
                    WelcomeMailClaimed = true,
                    ClaimedActivities = new[] { weekStart },
                    ClaimedActivityRewards = new[] { periodKey },
                    Competitive = new { State = new DuelCompetitiveState(name, season.Id, 1025, 1, 0, 0, 1, 1,
                        matchesTaskClaimed: false, winTaskClaimed: true, lastCompletedAt: now.AddHours(-1), previousSeason: null) },
                    Collection = new { OwnedHeroIds = new[] { 1, 2, 3, 4 }, Plans = new[] { new[] { 2, 1, 3 }, ordinaryFormation },
                        ActivePlanIndex = 1, TrialCleared = true, CoopCleared = false }
                }));

                var rules = await DuelCatalog.LoadAsync();
                var catalog = await RealmCatalog.LoadAsync(rules);
                var store = new DuelProfileStore(directory, rules, () => now);
                var realm = await store.RealmAsync(name, catalog);
                var migrated = new VersionedSaveService<JObject>(location, serializer, 7, maxSlots: 1);
                var slot = await migrated.LoadAsync(0);
                Assert.Multiple(() =>
                {
                    Assert.That(slot.Metadata.SchemaVersion, Is.EqualTo(7));
                    Assert.That(realm.Formation, Is.EqualTo(new[] { 1, 2, 3 }));
                    Assert.That((realm.Gold, realm.Shards, realm.TotalStars), Is.EqualTo((24, 7, 0)));
                    Assert.That(realm.Stages.Select(stage => stage.Unlocked), Is.EqualTo(new[] { true, false }));
                    Assert.That(realm.Rewards.All(reward => !reward.Claimed), Is.True);
                    Assert.That(((JArray)slot.Data["ClaimedActivityRewards"]).Values<string>(), Is.EqualTo(new[] { periodKey }));
                });

                await store.SaveRealmFormationAsync(name, catalog, newRealmFormation);
                var reopened = new DuelProfileStore(directory, rules, () => now);
                var refreshedRealm = await reopened.RealmAsync(name, catalog);
                var profile = await reopened.GetAsync(name);
                var history = await reopened.HistoryAsync(name);
                var activityCatalog = await DuelActivityCatalog.LoadAsync();
                var activities = await reopened.ActivitiesAsync(name, activityCatalog, coopFirstClear: null);
                Assert.Multiple(() =>
                {
                    Assert.That(refreshedRealm.Formation, Is.EqualTo(newRealmFormation));
                    Assert.That((profile.Gold, profile.Shards), Is.EqualTo((24, 7)));
                    Assert.That(profile.Candidates, Is.EqualTo(new[] { 2, 1, 3 }));
                    Assert.That(profile.Collection.ActiveHeroIds, Is.EqualTo(ordinaryFormation));
                    Assert.That(profile.Collection.TrialCleared, Is.True);
                    Assert.That(profile.Heroes.Single(hero => hero.HeroId == 4).Level, Is.EqualTo(2));
                    Assert.That((profile.Competitive.SeasonId, profile.Competitive.Rating, profile.Competitive.WinTaskClaimed),
                        Is.EqualTo((season.Id, 1025, true)));
                    Assert.That((profile.Goals.ActivityClaimed, profile.Goals.WelcomeMailClaimed), Is.EqualTo((true, true)));
                    Assert.That(history.Matches.Single().MatchId, Is.EqualTo(previousMatch));
                    Assert.That(activities.Activities.Single(item => item.PeriodKey == periodKey).Claimed, Is.True);
                });
            }
            finally { Directory.Delete(directory, recursive: true); }
        }
    }
}
