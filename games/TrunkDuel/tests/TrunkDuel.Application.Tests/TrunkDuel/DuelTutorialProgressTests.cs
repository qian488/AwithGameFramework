using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using TrunkDuel.Application.TrunkDuel;

namespace TrunkDuel.Application.Tests.TrunkDuel
{
    [TestFixture]
    public sealed class DuelTutorialProgressTests
    {
        [Test]
        public async Task AcceptedCommandsDriveBothLessonsAndCheckpointSurvivesReopening()
        {
            string directory = Path.Combine(Path.GetTempPath(), "m098-" + Guid.NewGuid().ToString("N"));
            try
            {
                var rules = await DuelCatalog.LoadAsync();
                var tutorial = await DuelTutorialSession.LoadAsync(rules, directory);
                int time = tutorial.Match.RemainingTicks;
                int food = tutorial.Match.Player.Food;
                tutorial.Tick();
                Assert.That(tutorial.Match.RemainingTicks, Is.EqualTo(time));
                Assert.That(tutorial.Apply(new DuelCommand(DuelCommandKind.Ready)), Is.False);
                Assert.That(tutorial.Apply(new DuelCommand(DuelCommandKind.Summon)), Is.True);
                Assert.That(tutorial.Step, Is.EqualTo(DuelTutorialStep.FirstSummon));
                Assert.That(tutorial.SummonsRemaining, Is.EqualTo(1));
                Assert.That(tutorial.Apply(new DuelCommand(DuelCommandKind.Summon)), Is.True);
                Assert.That(tutorial.Apply(new DuelCommand(DuelCommandKind.Summon)), Is.False);
                Assert.That(tutorial.Match.Player.Food, Is.EqualTo(food - 2 * rules.SummonCost));
                Assert.That(tutorial.Apply(new DuelCommand(DuelCommandKind.Merge, 0, rules.Columns)), Is.False);
                Assert.That(tutorial.Match.Player.PreviewMerge(0, 1), Does.Contain(rules.Columns + 1));
                Assert.That(tutorial.Apply(new DuelCommand(DuelCommandKind.Merge, 0, 1)), Is.True);
                Assert.That(tutorial.Match.Player.Cells[rules.Columns + 1].Level, Is.EqualTo(2));
                Assert.That(tutorial.Apply(new DuelCommand(DuelCommandKind.Ready)), Is.True);

                TickUntil(tutorial, DuelTutorialStep.SecondSell);
                Assert.That(tutorial.CanSave, Is.True);
                await tutorial.SaveAsync();
                Assert.That(tutorial.CanSave, Is.False);
                var recovered = await DuelTutorialSession.LoadAsync(rules, directory);
                Assert.That(recovered.Step, Is.EqualTo(DuelTutorialStep.SecondSell));
                Assert.That(recovered.Match.Round, Is.EqualTo(2));
                Assert.That(recovered.Match.Player.Cells.Select(cell => cell?.HeroId),
                    Is.EqualTo(tutorial.Match.Player.Cells.Select(cell => cell?.HeroId)));

                int secondFood = recovered.Match.Player.Food;
                Assert.That(recovered.Apply(new DuelCommand(DuelCommandKind.Sell, 2)), Is.False);
                Assert.That(recovered.Apply(new DuelCommand(DuelCommandKind.Sell, 0)), Is.True);
                Assert.That(recovered.Match.Player.Food, Is.EqualTo(secondFood + 1));
                Assert.That(recovered.Apply(new DuelCommand(DuelCommandKind.Sell, 0)), Is.False);
                Assert.That(recovered.Apply(new DuelCommand(DuelCommandKind.Summon)), Is.True);
                var offers = recovered.Match.Capture().Seats[0].BlessingOffers;
                Assert.That(offers.Count, Is.EqualTo(2));
                Assert.That(recovered.Apply(new DuelCommand(DuelCommandKind.ChooseBlessing, -1)), Is.False);
                Assert.That(recovered.Apply(new DuelCommand(DuelCommandKind.ChooseBlessing, offers[0].Id)), Is.True);
                Assert.That(recovered.Apply(new DuelCommand(DuelCommandKind.ChooseBlessing, offers[1].Id)), Is.False);
                Assert.That(recovered.Apply(new DuelCommand(DuelCommandKind.Ready)), Is.True);
                TickUntil(recovered, DuelTutorialStep.Completed);
                Assert.That(recovered.CanSave, Is.True);
                await recovered.SaveAsync();

                var completed = await DuelTutorialSession.LoadAsync(rules, directory);
                Assert.That(completed.Step, Is.EqualTo(DuelTutorialStep.Completed));
                completed.Replay();
                Assert.That(completed.Step, Is.EqualTo(DuelTutorialStep.FirstSummon));
                Assert.That(completed.Match.Player.Cells[0], Is.Null);
                await completed.SaveAsync();
                Assert.That((await DuelTutorialSession.LoadAsync(rules, directory)).Step, Is.EqualTo(DuelTutorialStep.Completed));
            }
            finally
            {
                if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
            }
        }

        [Test]
        public async Task RestartRestoresTheCurrentAuthoredOpening()
        {
            var rules = await DuelCatalog.LoadAsync();
            var tutorial = await DuelTutorialSession.LoadAsync(rules, Path.Combine(Path.GetTempPath(), "m098-" + Guid.NewGuid().ToString("N")));
            tutorial.Apply(new DuelCommand(DuelCommandKind.Summon));
            tutorial.RestartRound();
            Assert.That(tutorial.SummonsRemaining, Is.EqualTo(2));
            Assert.That(tutorial.Match.Player.Cells.Take(2), Is.All.Null);
            Assert.That(tutorial.Match.Player.Cells[rules.Columns].HeroId, Is.EqualTo(2));
        }

        private static void TickUntil(DuelTutorialSession tutorial, DuelTutorialStep expected)
        {
            for (int i = 0; i < 1000 && tutorial.Step != expected; ++i) tutorial.Tick();
            Assert.That(tutorial.Step, Is.EqualTo(expected));
        }
    }
}
