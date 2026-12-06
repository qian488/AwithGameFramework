using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Test.Application.Realm;
using Test.Application.TrunkDuel;

namespace Test.Server.Tests
{
    public sealed partial class PvpServerIntegrationTests
    {
        [Test]
        public async Task RealmLoopbackVerifiesChallengesAndPersistsOneRewardPerMilestone()
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var token = timeout.Token;
            var directory = Directory.CreateTempSubdirectory("awith-realm-loopback-");
            const string name = "realm-pilot";
            const string other = "realm-guest";
            const int causeway = 1;
            const int observatory = 2;
            int[] starter = { 1, 2, 3 };
            int[] realmFormation = { 2, 3, 1 };
            try
            {
                var catalog = await RealmCatalog.LoadAsync(await DuelCatalog.LoadAsync(token), token);
                await using var server = await ServerProcess.StartAsync(token, duel: true, duelProfiles: directory.FullName);
                using var first = new DuelOnlineClient(server.Session.Port);
                using var second = new DuelOnlineClient(server.Session.Port);
                var initial = await first.RealmAsync(name, token);
                Assert.Multiple(() =>
                {
                    Assert.That(initial.Formation, Is.EqualTo(starter));
                    Assert.That(initial.Stages.Select(stage => (stage.Id, stage.Unlocked)),
                        Is.EqualTo(new[] { (causeway, true), (observatory, false) }));
                    Assert.That(initial.TotalStars, Is.Zero);
                    Assert.That(initial.Rewards.Select(reward => (reward.Stars, reward.Gold, reward.Shards, reward.Claimed)),
                        Is.EqualTo(new[] { (2, 4, 0, false), (5, 0, 2, false) }));
                });

                AssertRealmHttpStatus(HttpStatusCode.Conflict, () => first.StartRealmAsync(name, observatory, catalog.Fingerprint, token));
                AssertRealmHttpStatus(HttpStatusCode.Conflict, () => first.StartRealmAsync(name, causeway, "previous-content", token));
                AssertRealmHttpStatus(HttpStatusCode.Conflict, () => first.ClaimRealmRewardAsync(name, 2, token));
                AssertRealmHttpStatus(HttpStatusCode.BadRequest, () => first.SaveRealmFormationAsync(name, new[] { 1, 1, 3 }, token));
                AssertRealmHttpStatus(HttpStatusCode.Conflict, () => first.SaveRealmFormationAsync(name, new[] { 1, 2, 4 }, token));
                Assert.That((await first.SaveRealmFormationAsync(name, realmFormation, token)).Formation, Is.EqualTo(realmFormation));
                Assert.That((await first.ProfileAsync(name, token)).Collection.ActiveHeroIds, Is.EqualTo(starter));

                var replaced = await first.StartRealmAsync(name, causeway, catalog.Fingerprint, token);
                var attempt = await first.StartRealmAsync(name, causeway, catalog.Fingerprint, token);
                Assert.That(attempt.Id, Is.Not.EqualTo(replaced.Id));
                Assert.That(attempt.Formation, Is.EqualTo(realmFormation));
                Assert.That(attempt.Fingerprint, Is.EqualTo(catalog.Fingerprint));
                await first.SaveRealmFormationAsync(name, starter, token);

                var delayedWin = PlayRealmTestRun(catalog, attempt, firstSummonRound: 3);
                Assert.That(delayedWin.Stars, Is.EqualTo(1));
                Assert.That(delayedWin.Match.Player.Roster.Select(hero => hero.Id), Is.EqualTo(realmFormation));
                AssertRealmHttpStatus(HttpStatusCode.Conflict, () => first.SettleRealmAsync(name, replaced.Id, delayedWin.Commands, token));
                AssertRealmHttpStatus(HttpStatusCode.Conflict, () => second.SettleRealmAsync(other, attempt.Id, delayedWin.Commands, token));
                AssertRealmHttpStatus(HttpStatusCode.BadRequest, () => first.SettleRealmAsync(name, attempt.Id,
                    new[] { new RealmCommand(0, DuelCommandKind.Sell, 0, -1) }, token));
                AssertRealmHttpStatus(HttpStatusCode.BadRequest, () => first.SettleRealmAsync(name, attempt.Id,
                    new[] { new RealmCommand(-1, DuelCommandKind.Ready, -1, -1) }, token));
                Assert.That((await first.RealmAsync(name, token)).TotalStars, Is.Zero);

                var oneStar = await first.SettleRealmAsync(name, attempt.Id, delayedWin.Commands, token);
                Assert.That((oneStar.Round, oneStar.Stars, oneStar.Overview.TotalStars), Is.EqualTo((3, 1, 1)));
                Assert.That(oneStar.Overview.Stages[1].Unlocked, Is.True);
                Assert.That(oneStar.Overview.Formation, Is.EqualTo(starter));

                await first.SaveRealmFormationAsync(name, realmFormation, token);
                var quickAttempt = await first.StartRealmAsync(name, causeway, catalog.Fingerprint, token);
                var quickWin = PlayRealmTestRun(catalog, quickAttempt);
                Assert.That(quickWin.Stars, Is.EqualTo(3));
                Assert.That((await first.SettleRealmAsync(name, quickAttempt.Id, quickWin.Commands, token)).Overview.TotalStars, Is.EqualTo(3));
                AssertRealmHttpStatus(HttpStatusCode.Conflict, () => first.SettleRealmAsync(name, attempt.Id, delayedWin.Commands, token));

                var lossAttempt = await first.StartRealmAsync(name, causeway, catalog.Fingerprint, token);
                var loss = PlayRealmTestRun(catalog, lossAttempt, firstSummonRound: 4);
                var failed = await first.SettleRealmAsync(name, lossAttempt.Id, loss.Commands, token);
                Assert.That((failed.Round, failed.Stars, failed.Overview.TotalStars), Is.EqualTo((3, 0, 3)));
                Assert.That((failed.Overview.Gold, failed.Overview.Shards), Is.EqualTo((0, 0)));

                var secondAttempt = await first.StartRealmAsync(name, observatory, catalog.Fingerprint, token);
                var secondWin = PlayRealmTestRun(catalog, secondAttempt);
                var completed = await first.SettleRealmAsync(name, secondAttempt.Id, secondWin.Commands, token);
                Assert.That((completed.Round, completed.Stars, completed.Overview.TotalStars), Is.EqualTo((1, 3, 6)));
                Assert.That(completed.Overview.Rewards.All(reward => !reward.Claimed), Is.True);

                foreach (int stars in new[] { 2, 5 })
                {
                    var claims = await Task.WhenAll(first.ClaimRealmRewardAsync(name, stars, token),
                        second.ClaimRealmRewardAsync(name.ToUpperInvariant(), stars, token));
                    Assert.That(claims.Select(claim => (claim.Gold, claim.Shards)),
                        Is.All.EqualTo((4, stars == 5 ? 2 : 0)));
                    Assert.That(claims.All(claim => claim.Rewards.Single(reward => reward.Stars == stars).Claimed), Is.True);
                }

                var pending = await first.StartRealmAsync(name, observatory, catalog.Fingerprint, token);
                await server.StopAsync();
                await using var restarted = await ServerProcess.StartAsync(token, server.Session.Port, duel: true, duelProfiles: directory.FullName);
                var reopened = await second.RealmAsync(name, token);
                Assert.That((reopened.Gold, reopened.Shards, reopened.TotalStars), Is.EqualTo((4, 2, 6)));
                Assert.That(reopened.Rewards.All(reward => reward.Claimed), Is.True);
                Assert.That(reopened.Formation, Is.EqualTo(realmFormation));
                var retry = await second.SettleRealmAsync(name, secondAttempt.Id, secondWin.Commands, token);
                Assert.That((retry.Round, retry.Stars, retry.Overview.TotalStars), Is.EqualTo((1, 3, 6)));
                Assert.That((await second.ClaimRealmRewardAsync(name, 5, token)).Shards, Is.EqualTo(2));

                var persistedAttempt = PlayRealmTestRun(catalog, pending);
                Assert.That((await second.SettleRealmAsync(name, pending.Id, persistedAttempt.Commands, token)).Overview.TotalStars,
                    Is.EqualTo(6));
                var normal = await first.ProfileAsync(name, token);
                Assert.That(normal.Collection.ActiveHeroIds, Is.EqualTo(starter));
                Assert.That(normal.Competitive.CompletedMatches, Is.Zero);
                Assert.That((await first.HistoryAsync(name, token)).Matches, Is.Empty);
                Assert.That((await second.RealmAsync(other, token)).TotalStars, Is.Zero);
            }
            finally { directory.Delete(recursive: true); }
        }

        private static RealmRun PlayRealmTestRun(RealmCatalog catalog, RealmAttempt attempt, int firstSummonRound = 1)
        {
            var run = new RealmRun(catalog, attempt.StageId, attempt.Formation);
            var rules = run.Match.Rules;
            int limit = rules.MaxRounds * (rules.PrepareTicks + rules.BattleTicks + 15);
            for (int tick = 0; tick < limit && run.Match.Phase != DuelPhase.Finished; ++tick)
            {
                if (run.Match.Phase == DuelPhase.Preparing)
                {
                    if (run.Match.Round >= firstSummonRound)
                        while (run.Apply(new DuelCommand(DuelCommandKind.Summon))) { }
                    Assert.That(run.Apply(new DuelCommand(DuelCommandKind.Ready)), Is.True);
                }
                run.Step();
            }
            Assert.That(run.Match.Phase, Is.EqualTo(DuelPhase.Finished));
            return run;
        }

        private static void AssertRealmHttpStatus(HttpStatusCode statusCode, AsyncTestDelegate operation) =>
            Assert.That(Assert.ThrowsAsync<DuelOnlineException>(operation)?.StatusCode, Is.EqualTo(statusCode));
    }
}
