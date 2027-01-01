using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using AwithGameFrame.Extensions.GameSave;
using AwithGameFrame.Foundation.DataPersistence;
using NUnit.Framework;
using Test.Application.Expedition;
using Test.Domain.Expedition;

namespace Test.Application.Tests
{
    [TestFixture]
    public sealed class ExpeditionSaveCompatibilityTests
    {
        private string root;
        private string saveDir;
        private string replayDir;
        private string Primary => Path.Combine(saveDir, "slot-0.save");
        private string Backup => Primary + ".bak";

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), "ExpeditionSaveCompat-" + Guid.NewGuid().ToString("N"));
            saveDir = Path.Combine(root, "save");
            replayDir = Path.Combine(root, "replays");
            Directory.CreateDirectory(saveDir);
            Directory.CreateDirectory(replayDir);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }

        [Test]
        public async Task HistoricalV1SaveMigratesOncePreservesOldContentReferenceAndResumesCheckpoint()
        {
            var v1Writer = new VersionedSaveService<Dictionary<string, object>>(saveDir, new JsonSerializer(), 1);
            await v1Writer.SaveAsync(0, LegacyV1Profile(marks: 2, route: "salt-causeway", version: "v1", fingerprint: "salt-v1-legacy-fp", firstTicks: 245), "legacy v1 expedition");
            byte[] originalV1 = File.ReadAllBytes(Primary);
            SaveMetadata before = await v1Writer.TryReadMetadataAsync(0);

            using (var session = new CoopExpeditionSession(saveDir, replayDir))
            {
                await session.OpenAsync();
                Assert.Multiple(() =>
                {
                    Assert.That(session.WasMigrated, Is.True);
                    Assert.That(session.RecoveredFromBackup, Is.False);
                    Assert.That(session.Phase, Is.EqualTo(CoopExpeditionPhase.Rest));
                    Assert.That(session.Route, Is.EqualTo("salt-causeway"));
                    Assert.That(session.Version, Is.EqualTo("v1"));
                    Assert.That(session.Fingerprint, Is.EqualTo("salt-v1-legacy-fp"));
                    Assert.That(session.Supply, Is.EqualTo(ExpeditionRules.PostureSupply));
                    Assert.That(session.Checkpoint.FirstTicks, Is.EqualTo(245));
                    Assert.That(session.Checkpoint.CoopFirstLeg.SwordHealth, Is.EqualTo(84));
                    Assert.That(File.ReadAllBytes(Backup), Is.EqualTo(originalV1));
                });

                // Old content reference is enforced: newer mismatched content fingerprint is rejected, retained v1 resumes cleanly.
                Assert.That(() => session.ResumeFinalLeg("salt-v2-newer-fp"), Throws.TypeOf<IOException>());
                var resumed = session.ResumeFinalLeg("salt-v1-legacy-fp");
                Assert.That(resumed.IsFinalLeg, Is.True);
                Assert.That(session.Phase, Is.EqualTo(CoopExpeditionPhase.FinalLeg));
            }

            // Reopening after migration must not re-migrate and must retain original timestamp/description.
            byte[] migratedPrimary = File.ReadAllBytes(Primary);
            var rawSession = new ExpeditionSession(saveDir, replayDir);
            SaveMetadata after = await rawSession.TryReadMetadataAsync();
            await rawSession.OpenAsync();
            Assert.Multiple(() =>
            {
                Assert.That(after.SchemaVersion, Is.EqualTo(ExpeditionSession.CurrentSchemaVersion));
                Assert.That(after.SavedAtUtc, Is.EqualTo(before.SavedAtUtc));
                Assert.That(after.Description, Is.EqualTo(before.Description));
                Assert.That(rawSession.WasMigrated, Is.False);
                Assert.That(rawSession.Marks, Is.EqualTo(2));
                Assert.That(rawSession.Owns("guard"), Is.True);
                Assert.That(File.ReadAllBytes(Primary), Is.EqualTo(migratedPrimary));
                Assert.That(File.ReadAllBytes(Backup), Is.EqualTo(originalV1));
            });
        }

        [Test]
        public async Task DamagedPrimaryRecoversHistoricalV1BackupAndMigratesWithoutTouchingBackup()
        {
            var v1Writer = new VersionedSaveService<Dictionary<string, object>>(saveDir, new JsonSerializer(), 1);
            await v1Writer.SaveAsync(0, LegacyV1Profile(marks: 1, route: "salt-causeway", version: "v1", fingerprint: "salt-v1-backup-fp", firstTicks: 190), "backup v1");
            await v1Writer.SaveAsync(0, LegacyV1Profile(marks: 3, route: "ember-foundry", version: "v1", fingerprint: "ember-v1-fp", firstTicks: 310), "latest v1");
            byte[] healthyBackup = File.ReadAllBytes(Backup);
            byte[] latest = File.ReadAllBytes(Primary);
            File.WriteAllBytes(Primary, latest[..^1]);

            using var session = new CoopExpeditionSession(saveDir, replayDir);
            await session.OpenAsync();

            Assert.Multiple(() =>
            {
                Assert.That(session.RecoveredFromBackup, Is.True);
                Assert.That(session.WasMigrated, Is.True);
                Assert.That(session.Phase, Is.EqualTo(CoopExpeditionPhase.Rest));
                Assert.That(session.Route, Is.EqualTo("salt-causeway"));
                Assert.That(session.Fingerprint, Is.EqualTo("salt-v1-backup-fp"));
                Assert.That(File.ReadAllBytes(Backup), Is.EqualTo(healthyBackup));
            });
            var peeked = await new ExpeditionSession(saveDir, replayDir).TryReadMetadataAsync();
            Assert.That(peeked.SchemaVersion, Is.EqualTo(ExpeditionSession.CurrentSchemaVersion));
        }

        [Test]
        public async Task UnrecoverableSavesFutureSchemaAndInvalidV1MigrationLeaveFilesIntact()
        {
            var v1Writer = new VersionedSaveService<Dictionary<string, object>>(saveDir, new JsonSerializer(), 1);
            await v1Writer.SaveAsync(0, LegacyV1Profile(marks: 1, route: "salt-causeway", version: "v1", fingerprint: "fp1", firstTicks: 150), "ok1");
            await v1Writer.SaveAsync(0, LegacyV1Profile(marks: 2, route: "salt-causeway", version: "v1", fingerprint: "fp2", firstTicks: 160), "ok2");
            byte[] corruptPrimary = File.ReadAllBytes(Primary)[..^1];
            byte[] corruptBackup = File.ReadAllBytes(Backup)[..^1];
            File.WriteAllBytes(Primary, corruptPrimary);
            File.WriteAllBytes(Backup, corruptBackup);

            var corrupted = new ExpeditionSession(saveDir, replayDir);
            Assert.ThrowsAsync<SaveCorruptedException>(async () => await corrupted.OpenAsync());
            Assert.That(File.ReadAllBytes(Primary), Is.EqualTo(corruptPrimary));
            Assert.That(File.ReadAllBytes(Backup), Is.EqualTo(corruptBackup));

            // Future schema v3 fails with SaveVersionException while TryReadMetadataAsync safely peeks version 3.
            int futureVersion = ExpeditionSession.CurrentSchemaVersion + 1;
            var futureWriter = new VersionedSaveService<Dictionary<string, object>>(saveDir, new JsonSerializer(), futureVersion);
            await futureWriter.SaveAsync(0, LegacyV1Profile(marks: 5, route: "salt-causeway", version: "v1", fingerprint: "fp3", firstTicks: 120), "future v3");
            byte[] futureBytes = File.ReadAllBytes(Primary);

            var reader = new ExpeditionSession(saveDir, replayDir);
            SaveMetadata peekedFuture = await reader.TryReadMetadataAsync();
            Assert.That(peekedFuture.SchemaVersion, Is.EqualTo(futureVersion));
            var versionError = Assert.ThrowsAsync<SaveVersionException>(async () => await reader.OpenAsync());
            Assert.That(versionError.StoredVersion, Is.EqualTo(futureVersion));
            Assert.That(versionError.CurrentVersion, Is.EqualTo(ExpeditionSession.CurrentSchemaVersion));
            Assert.That(File.ReadAllBytes(Primary), Is.EqualTo(futureBytes));

            // Invalid v1 payload (negative Marks) fails migration without rewriting disk.
            File.Delete(Primary);
            File.Delete(Backup);
            await v1Writer.SaveAsync(0, new Dictionary<string, object>
            {
                ["Marks"] = -5,
                ["Gear"] = "standard",
                ["Owned"] = new[] { "standard" },
                ["Results"] = Array.Empty<object>()
            }, "invalid v1");
            byte[] invalidV1 = File.ReadAllBytes(Primary);

            var migrator = new ExpeditionSession(saveDir, replayDir);
            var migrationError = Assert.ThrowsAsync<SaveVersionException>(async () => await migrator.OpenAsync());
            Assert.That(migrationError.InnerException, Is.TypeOf<InvalidDataException>());
            Assert.That(File.ReadAllBytes(Primary), Is.EqualTo(invalidV1));
        }

        private static Dictionary<string, object> LegacyV1Profile(int marks, string route, string version, string fingerprint, int firstTicks) =>
            new Dictionary<string, object>
            {
                ["Marks"] = marks,
                ["Gear"] = "guard",
                ["Owned"] = new[] { "standard", "guard" },
                ["Checkpoint"] = new Dictionary<string, object>
                {
                    ["Id"] = Guid.NewGuid().ToString("N"),
                    ["Version"] = version,
                    ["Route"] = route,
                    ["Gear"] = "guard",
                    ["Fingerprint"] = fingerprint,
                    ["Supply"] = ExpeditionRules.PostureSupply,
                    ["FirstTicks"] = firstTicks,
                    ["Arrows"] = 3,
                    ["Posture"] = 20,
                    ["Capacity"] = 6,
                    ["PostureLimit"] = 125,
                    ["RecoveryBonus"] = 0,
                    ["RewardAmount"] = 1,
                    ["CoopFirstLeg"] = new Dictionary<string, object>
                    {
                        ["SwordHealth"] = 84,
                        ["BowHealth"] = 76,
                        ["Arrows"] = 3,
                        ["SwordPosture"] = 18,
                        ["BowPosture"] = 12,
                        ["RescueUsed"] = false
                    }
                },
                ["Results"] = Array.Empty<object>()
            };
    }
}
