using System;
using System.Linq;
using NUnit.Framework;
using TrunkDuel.Application.TrunkDuel;

namespace TrunkDuel.Application.Tests.TrunkDuel
{
    [TestFixture]
    public sealed class DuelCompetitiveTests
    {
        private static readonly DateTimeOffset SeasonStart = new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.Zero);

        [Test]
        public void FixedResultsChangeRatingAndTasksIdempotently()
        {
            var state = DuelCompetitiveRules.Create("pilot", SeasonStart);
            state = DuelCompetitiveRules.Apply(state, DuelProfileOutcome.Win, SeasonStart.AddHours(1));
            state = DuelCompetitiveRules.Apply(state, DuelProfileOutcome.Loss, SeasonStart.AddHours(2));
            state = DuelCompetitiveRules.Apply(state, DuelProfileOutcome.Draw, SeasonStart.AddHours(3));

            Assert.That(state.Rating, Is.EqualTo(1015));
            Assert.That((state.Wins, state.Losses, state.Draws, state.CompletedMatches), Is.EqualTo((1, 1, 1, 3)));
            Assert.That(state.WinTaskProgress, Is.EqualTo(1));
            var matches = DuelCompetitiveRules.Claim(state, DuelCompetitiveTask.CompleteThreeMatches);
            Assert.That((matches.Gold, matches.Shards), Is.EqualTo((5, 0)));
            Assert.That(DuelCompetitiveRules.Claim(matches.State, DuelCompetitiveTask.CompleteThreeMatches).Gold, Is.Zero);
            var win = DuelCompetitiveRules.Claim(matches.State, DuelCompetitiveTask.WinOneMatch);
            Assert.That((win.Gold, win.Shards), Is.EqualTo((0, 2)));
            Assert.That(DuelCompetitiveRules.Claim(win.State, DuelCompetitiveTask.WinOneMatch).Shards, Is.Zero);
        }

        [Test]
        public void RatingNeverFallsBelowZeroAndSeasonBoundaryKeepsPreviousSnapshot()
        {
            var state = DuelCompetitiveRules.Create("pilot", SeasonStart);
            var season = DuelCompetitiveRules.SeasonAt(SeasonStart);
            for (int index = 0; index < 100; index++)
                state = DuelCompetitiveRules.Apply(state, DuelProfileOutcome.Loss, SeasonStart.AddMinutes(index));
            Assert.That(state.Rating, Is.Zero);

            var next = DuelCompetitiveRules.Normalize(state, season.End);
            Assert.That(next.SeasonId, Is.EqualTo(state.SeasonId + 1));
            Assert.That((next.Rating, next.CompletedMatches, next.Wins), Is.EqualTo((1000, 0, 0)));
            Assert.That(next.PreviousSeason.Rating, Is.Zero);
            Assert.That(next.PreviousSeason.CompletedMatches, Is.EqualTo(100));
            Assert.That(DuelCompetitiveRules.SeasonAt(season.End.AddTicks(-1)).Id, Is.EqualTo(state.SeasonId));
            Assert.That(DuelCompetitiveRules.SeasonAt(season.End).Id, Is.EqualTo(state.SeasonId + 1));
        }

        [Test]
        public void LeaderboardSortsTiesAndReturnsOutOfPageRank()
        {
            var alpha = DuelCompetitiveRules.Create("alpha", SeasonStart);
            var beta = DuelCompetitiveRules.Create("beta", SeasonStart);
            var charlie = DuelCompetitiveRules.Create("charlie", SeasonStart);
            alpha = DuelCompetitiveRules.Apply(alpha, DuelProfileOutcome.Win, SeasonStart.AddHours(3));
            beta = DuelCompetitiveRules.Apply(beta, DuelProfileOutcome.Win, SeasonStart.AddHours(2));
            charlie = DuelCompetitiveRules.Apply(charlie, DuelProfileOutcome.Win, SeasonStart.AddHours(1));
            var board = DuelCompetitiveRules.Leaderboard(new[] { alpha, beta, charlie }, "charlie", SeasonStart, 2);

            Assert.That(board.Entries.Select(entry => entry.Name), Is.EqualTo(new[] { "charlie", "beta" }));
            Assert.That(board.Entries.Select(entry => entry.Rank), Is.EqualTo(new[] { 1, 2 }));
            Assert.That(board.QueryRank, Is.EqualTo(1));

            var many = Enumerable.Range(0, 21).Select(index => DuelCompetitiveRules.Create("p" + index.ToString("00"), SeasonStart))
                .Concat(new[] { DuelCompetitiveRules.Create("zz", SeasonStart) }).ToArray();
            var outside = DuelCompetitiveRules.Leaderboard(many, "zz", SeasonStart);
            Assert.That(outside.Entries.Count, Is.EqualTo(20));
            Assert.That(outside.QueryRank, Is.EqualTo(22));
        }

        [Test]
        public void LeaderboardUsesNicknameOrdinalOnlyAfterCompletionTime()
        {
            var zulu = DuelCompetitiveRules.Apply(DuelCompetitiveRules.Create("zulu", SeasonStart),
                DuelProfileOutcome.Win, SeasonStart.AddHours(2));
            var alpha = DuelCompetitiveRules.Apply(DuelCompetitiveRules.Create("alpha", SeasonStart),
                DuelProfileOutcome.Win, SeasonStart.AddHours(2));
            var board = DuelCompetitiveRules.Leaderboard(new[] { zulu, alpha }, null, SeasonStart);
            Assert.That(board.Entries.Select(entry => entry.Name), Is.EqualTo(new[] { "alpha", "zulu" }));
        }
    }
}
