using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using TrunkDuel.Application.Coop;
using TrunkDuel.Application.TrunkDuel;

namespace TrunkDuel.Application.Tests.Coop
{
    public sealed class CoopGuardSessionTests
    {
        [Test]
        public async Task BothFriendlySeatsStaySeparateThenClearTheSameTwoWaves()
        {
            var rules = await DuelCatalog.LoadAsync();
            var catalog = await CoopGuardCatalog.LoadAsync(rules);
            Assert.That(catalog.TryGet("lantern-watch", out var stage), Is.True);
            Assert.That(catalog.TryGet("ember-crossing", out var alternative), Is.True);
            var first = new CoopGuardSession(stage, 20261206);
            var replay = new CoopGuardSession(stage, 20261206);
            foreach (var match in new[] { first, replay })
            {
                match.Start();
                Assert.That(match.Capture().Seats[2].Cells.Count(cell => cell != null), Is.EqualTo(1));
                for (int wave = 1; wave <= 2; wave++)
                {
                    Assert.That(match.Wave, Is.EqualTo(wave));
                    Assert.That(match.Apply(0, new DuelCommand(DuelCommandKind.Summon)), Is.True);
                    Assert.That(match.Capture().Seats[1].Food, Is.EqualTo(rules.FoodPerRound));
                    Assert.That(match.Apply(0, new DuelCommand(DuelCommandKind.Sell, 0)), Is.True);
                    for (int seat = 0; seat < 2; seat++)
                        while (match.Apply(seat, new DuelCommand(DuelCommandKind.Summon))) { }
                    Assert.That(match.Apply(0, new DuelCommand(DuelCommandKind.Ready)), Is.True);
                    Assert.That(match.Phase, Is.EqualTo(CoopGuardPhase.Preparing));
                    Assert.That(match.Apply(0, new DuelCommand(DuelCommandKind.Sell, 0)), Is.False);
                    Assert.That(match.Apply(1, new DuelCommand(DuelCommandKind.Ready)), Is.True);
                    while (match.Phase == CoopGuardPhase.Fighting)
                    {
                        match.Step();
                        foreach (var fighter in match.Capture().Fighters.Where(unit => unit.TargetId >= 0))
                        {
                            var target = match.Capture().Fighters.First(unit => unit.Id == fighter.TargetId);
                            Assert.That(fighter.Seat == 2, Is.Not.EqualTo(target.Seat == 2));
                        }
                    }
                }
                Assert.That(match.Outcome, Is.EqualTo(CoopGuardOutcome.Victory));
            }
            Assert.That(first.Capture().Fighters.Select(unit => unit.Health),
                Is.EqualTo(replay.Capture().Fighters.Select(unit => unit.Health)));
            Assert.That(first.Capture().FightTick, Is.EqualTo(replay.Capture().FightTick));

            var secondStage = new CoopGuardSession(alternative, 20261206);
            secondStage.Start();
            Assert.That(secondStage.Capture().Seats[2].Cells.Count(cell => cell != null), Is.EqualTo(2));
            while (secondStage.Phase == CoopGuardPhase.Preparing) secondStage.Step();
            Assert.That(secondStage.Outcome, Is.EqualTo(CoopGuardOutcome.Defeat));
        }

        [Test]
        public async Task ClearWritesBothNamedProfilesAndPreservesTheirFirstEncounter()
        {
            var directory = Directory.CreateTempSubdirectory("awith-coop-progress");
            try
            {
                var writer = new CoopGuardProgressStore(directory.FullName);
                var reader = new CoopGuardProgressStore(directory.FullName);
                var id = Guid.NewGuid();
                var time = DateTimeOffset.Parse("2026-12-06T00:00:00Z", System.Globalization.CultureInfo.InvariantCulture);
                Assert.That((await reader.LoadAsync("alpha")).Cleared, Is.False);
                await writer.RecordAsync("Alpha", "beta", id, time);
                await writer.RecordAsync("Alpha", "beta", Guid.NewGuid(), time.AddDays(1));
                foreach (string player in new[] { "alpha", "BETA" })
                {
                    var progress = await reader.LoadAsync(player);
                    Assert.That(progress.Cleared, Is.True);
                    Assert.That(progress.FirstEncounter, Is.EqualTo(id));
                    Assert.That(progress.FirstClearedAt, Is.EqualTo(time));
                }
            }
            finally { directory.Delete(true); }
        }
    }
}
