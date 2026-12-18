using System;
using System.IO;
using System.Threading.Tasks;
using AwithGameFrame.Core.Events;
using NUnit.Framework;
using Test.Application.Combat;
using Test.Application.Expedition;
using Test.Domain.Combat;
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

        [Test]
        public async Task AbandoningFinalLegPreservesRestCheckpointAndResumesWithSeatReconnect()
        {
            using (var firstLeg = await OpenAsync())
            {
                await firstLeg.StartAsync("salt-causeway", "v1", "salt-v1-fingerprint");
                await firstLeg.SaveFirstLegAsync(120, 2, 20, new CoopLegReport { SwordHealth = 82, BowHealth = 68, Arrows = 2, SwordPosture = 30, BowPosture = 25 });
                await firstLeg.SelectSupplyAsync(ExpeditionRules.PostureSupply);
            }

            var content = await RaidContent.LoadAsync();
            using (var resumed = await OpenAsync())
            using (var raid = new RaidSession(content.Balance, Path.Combine(root, "raid"), new EventBus()))
            {
                Assert.That(resumed.Phase, Is.EqualTo(CoopExpeditionPhase.Rest));
                Assert.That(raid.Claim(101), Is.EqualTo(0));
                Assert.That(raid.Claim(202), Is.EqualTo(1));
                Assert.That(raid.ToggleReady(0, startWhenReady: false), Is.True);
                Assert.That(raid.ToggleReady(1, startWhenReady: false), Is.True);

                var battle = resumed.ResumeFinalLeg("salt-v1-fingerprint");
                var initial = resumed.FinalStart(content.Balance, battle.Arrows);
                Assert.That(initial.Sword.Vitality.Health, Is.EqualTo(82));
                Assert.That(initial.Bow.Vitality.Health, Is.EqualTo(68));
                Assert.That(initial.Sword.Vitality.Posture, Is.Zero);
                Assert.That(initial.Bow.Vitality.Posture, Is.Zero);

                raid.Prepare(content.Balance, initial, preserveReadiness: true);
                Assert.That(raid.StartReadyRound(), Is.True);
                raid.Advance(1.0 / 60.0, default, default, neutral: true);
                raid.Advance(1.0 / 60.0, default, default, neutral: true);
                int tickBeforeDisconnect = raid.State.Tick;
                Assert.That(tickBeforeDisconnect, Is.GreaterThan(0));

                raid.LoseDevice(202);
                Assert.That(raid.Phase, Is.EqualTo(RaidPhase.WaitingForDevices));
                raid.Advance(1.0 / 60.0, default, default, neutral: true);
                Assert.That(raid.State.Tick, Is.EqualTo(tickBeforeDisconnect));

                Assert.That(raid.Claim(303), Is.EqualTo(1));
                Assert.That(raid.Device(1), Is.EqualTo(303));
                raid.Advance(1.0 / 60.0, default, default, neutral: true);
                Assert.That(raid.Phase, Is.EqualTo(RaidPhase.Fighting));
                raid.Advance(1.0 / 60.0, default, default, neutral: true);
                Assert.That(raid.State.Tick, Is.GreaterThan(tickBeforeDisconnect));
            }

            // Disposing mid-FinalLeg without CompleteAsync must keep the Rest checkpoint intact for the next entry.
            using (var reopened = await OpenAsync())
            {
                Assert.That(reopened.Phase, Is.EqualTo(CoopExpeditionPhase.Rest));
                Assert.That(reopened.Route, Is.EqualTo("salt-causeway"));
                Assert.That(reopened.Supply, Is.EqualTo(ExpeditionRules.PostureSupply));
                Assert.That(reopened.Checkpoint.CoopFirstLeg.SwordHealth, Is.EqualTo(82));
            }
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
