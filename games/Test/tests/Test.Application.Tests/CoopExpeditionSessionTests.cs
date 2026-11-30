using System;
using System.IO;
using System.Threading.Tasks;
using NUnit.Framework;
using Test.Application.Expedition;
using Test.Domain.Expedition;

namespace Test.Application.Tests
{
    public sealed class CoopExpeditionSessionTests
    {
        private string root;

        [SetUp]
        public void SetUp() => root = Path.Combine(Path.GetTempPath(), "RainPassCoopExpedition-" + Guid.NewGuid().ToString("N"));

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }

        [Test]
        public async Task SavesRestAndResumesTheSameContentVersionAfterRestart()
        {
            using (var expedition = await OpenAsync())
            {
                await expedition.StartAsync("salt-causeway", "v1", "salt-v1-fingerprint");
                Assert.That(expedition.Phase, Is.EqualTo(CoopExpeditionPhase.FirstLeg));
                await expedition.SaveFirstLegAsync(120, 2, 20, Report());
                Assert.That(expedition.Phase, Is.EqualTo(CoopExpeditionPhase.Rest));
                await expedition.SelectSupplyAsync(ExpeditionRules.PostureSupply);
                Assert.That(expedition.Supply, Is.EqualTo(ExpeditionRules.PostureSupply));
            }

            using (var reopened = await OpenAsync())
            {
                Assert.That(reopened.Phase, Is.EqualTo(CoopExpeditionPhase.Rest));
                Assert.That(reopened.Route, Is.EqualTo("salt-causeway"));
                Assert.That(reopened.Version, Is.EqualTo("v1"));
                Assert.That(reopened.Checkpoint.CoopFirstLeg.BowHealth, Is.EqualTo(70));
                Assert.That(() => reopened.ResumeFinalLeg("salt-v2-fingerprint"), Throws.TypeOf<IOException>());
                var final = reopened.ResumeFinalLeg("salt-v1-fingerprint");
                Assert.That(final.IsFinalLeg, Is.True);
                await reopened.CompleteAsync(180, Report());
                Assert.That(reopened.Phase, Is.EqualTo(CoopExpeditionPhase.Result));
                Assert.That(reopened.NextPending.CoopFinalLeg, Is.Not.Null);
            }
        }

        [Test]
        public async Task FoundryUsesTheSelectedCoopEquipment()
        {
            using var expedition = await OpenAsync();
            await expedition.StartAsync("ember-foundry", "v1", "ember-v1-fingerprint", "archer");
            Assert.That(expedition.Phase, Is.EqualTo(CoopExpeditionPhase.FirstLeg));
            Assert.That(expedition.Route, Is.EqualTo("ember-foundry"));
            Assert.That(expedition.Version, Is.EqualTo("v1"));
            Assert.That(expedition.Battle.Capacity, Is.EqualTo(10));
        }

        [Test]
        public async Task CannotStartAnotherRouteWhileACheckpointExists()
        {
            using var expedition = await OpenAsync();
            await expedition.StartAsync("salt-causeway", "v1", "salt-v1-fingerprint");
            await expedition.SaveFirstLegAsync(120, 2, 20, Report());
            Assert.That(() => expedition.StartAsync("ember-foundry", "v1", "ember-v1-fingerprint"),
                Throws.TypeOf<InvalidOperationException>());
        }

        private async Task<CoopExpeditionSession> OpenAsync()
        {
            var expedition = new CoopExpeditionSession(Path.Combine(root, "save"), Path.Combine(root, "replays"));
            await expedition.OpenAsync();
            return expedition;
        }

        private static CoopLegReport Report() => new CoopLegReport { SwordHealth = 80, BowHealth = 70, Arrows = 2 };
    }
}
