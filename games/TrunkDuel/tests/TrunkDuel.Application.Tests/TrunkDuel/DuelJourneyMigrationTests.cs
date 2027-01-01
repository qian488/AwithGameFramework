using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AwithGameFrame.Data.Configuration;
using AwithGameFrame.Extensions.GameSave;
using AwithGameFrame.Foundation.DataPersistence;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using TrunkDuel.Application.Activities;
using TrunkDuel.Application.Journey;
using TrunkDuel.Application.Realm;
using TrunkDuel.Application.TrunkDuel;
using ChapterRow = TrunkDuel.Application.Configuration.JourneyChapter;

namespace TrunkDuel.Application.Tests.TrunkDuel
{
    [TestFixture]
    public sealed class DuelJourneyMigrationTests
    {
        [Test]
        public async Task VersionSixProfileRetainsItsProgressAndDeliveredMailFreezesItsAttachment()
        {
            const string name = "journey-veteran";
            const string periodKey = "competitive-week:2026-11-30";
            var weekStart = new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.Zero);
            var now = weekStart.AddDays(3);
            var season = DuelCompetitiveRules.SeasonAt(now);
            var matchId = Guid.NewGuid();
            int[] normalFormation = { 4, 3, 2 };
            int[] realmFormation = { 4, 2, 1 };
            string directory = Directory.CreateTempSubdirectory("duel-journey-v6-").FullName;
            try
            {
                string location = Path.Combine(directory, "profile-" + name);
                var serializer = new JsonSerializer();
                var legacy = new VersionedSaveService<JObject>(location, serializer, 6, maxSlots: 1);
                await legacy.SaveAsync(0, JObject.FromObject(new
                {
                    Gold = 24,
                    Shards = 7,
                    Candidates = new[] { 2, 1, 3 },
                    Levels = new Dictionary<int, int> { [4] = 2 },
                    Receipts = new Dictionary<Guid, object>
                    {
                        [matchId] = new { Outcome = DuelProfileOutcome.Win, Gold = 3, Shards = 1,
                            CompletedAt = now.AddHours(-1), Opponent = "opponent",
                            Competitive = new DuelCompetitiveMatchResult(season.Id, 1000, 1025, 1, 1) }
                    },
                    WelcomeMailClaimed = true,
                    ClaimedActivities = new[] { weekStart },
                    ClaimedActivityRewards = new[] { periodKey },
                    Competitive = new { State = new DuelCompetitiveState(name, season.Id, 1025, 1, 0, 0, 1, 1,
                        matchesTaskClaimed: false, winTaskClaimed: true, lastCompletedAt: now.AddHours(-1), previousSeason: null) },
                    Collection = new { OwnedHeroIds = new[] { 1, 2, 3, 4 }, Plans = new[] { new[] { 2, 1, 3 }, normalFormation },
                        ActivePlanIndex = 1, TrialCleared = true, CoopCleared = false },
                    Realm = new { Formation = realmFormation, BestStars = new Dictionary<int, int> { [1] = 3 },
                        ClaimedRewards = new[] { 2 }, LastResult = new { Id = Guid.NewGuid(), Round = 1, Stars = 3 } }
                }));

                var rules = await DuelCatalog.LoadAsync();
                var realm = await RealmCatalog.LoadAsync(rules);
                var journey = await JourneyCatalog.LoadAsync();
                var store = new DuelProfileStore(directory, rules, () => now);
                var overview = await store.JourneyAsync(name, journey, realm, coopFirstClear: false);
                var migrated = new VersionedSaveService<JObject>(location, serializer, 7, maxSlots: 1);
                var slot = await migrated.LoadAsync(0);
                Assert.That(slot.Metadata.SchemaVersion, Is.EqualTo(7));
                Assert.That(((JObject)slot.Data["JourneyMail"]).Count, Is.Zero);
                Assert.That((overview.Gold, overview.Shards, overview.UnreadCount), Is.EqualTo((24, 7, 0)));
                Assert.That(overview.Chapters.Select(chapter => (chapter.Progress, chapter.Unlocked)),
                    Is.EqualTo(new[] { (1, true), (0, false), (3, false) }));

                await store.CompleteJourneyChapterAsync(name, journey, realm, coopFirstClear: false, chapterId: 1);
                var replacementTable = new ConfigTableDocument<ChapterRow>
                {
                    SchemaHash = ChapterRow.SchemaHash,
                    Rows = journey.Chapters.Select(chapter => new ChapterRow
                    {
                        Id = chapter.Id, Title = chapter.Title, Objective = chapter.Objective, Source = chapter.Source.ToString(),
                        Target = chapter.Target, Gold = chapter.Id == 1 ? 40 : chapter.Gold, Shards = chapter.Shards
                    }).ToList()
                };
                var rebalanced = await JourneyCatalog.LoadAsync(await serializer.SerializeAsync(replacementTable));
                var reopened = new DuelProfileStore(directory, rules, () => now);
                var claim = await reopened.ClaimJourneyMailAsync(name, rebalanced, realm, coopFirstClear: false, chapterId: 1);
                var profile = await reopened.GetAsync(name);
                var history = await reopened.HistoryAsync(name);
                var activities = await reopened.ActivitiesAsync(name, await DuelActivityCatalog.LoadAsync(), coopFirstClear: null);
                var currentRealm = await reopened.RealmAsync(name, realm);
                Assert.Multiple(() =>
                {
                    Assert.That((claim.Mail.Single().Gold, claim.Mail.Single().Read, claim.Mail.Single().Claimed), Is.EqualTo((4, true, true)));
                    Assert.That((profile.Gold, profile.Shards), Is.EqualTo((28, 7)));
                    Assert.That(profile.Collection.ActiveHeroIds, Is.EqualTo(normalFormation));
                    Assert.That(profile.Heroes.Single(hero => hero.HeroId == 4).Level, Is.EqualTo(2));
                    Assert.That((profile.Competitive.Rating, profile.Competitive.WinTaskClaimed), Is.EqualTo((1025, true)));
                    Assert.That(history.Matches.Single().MatchId, Is.EqualTo(matchId));
                    Assert.That(activities.Activities.Single(item => item.PeriodKey == periodKey).Claimed, Is.True);
                    Assert.That(currentRealm.Formation, Is.EqualTo(realmFormation));
                    Assert.That(currentRealm.TotalStars, Is.EqualTo(3));
                    Assert.That(currentRealm.Rewards.Single(reward => reward.Stars == 2).Claimed, Is.True);
                });
            }
            finally { Directory.Delete(directory, recursive: true); }
        }
    }
}
