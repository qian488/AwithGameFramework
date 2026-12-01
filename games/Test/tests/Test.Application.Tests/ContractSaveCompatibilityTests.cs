using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using AwithGameFrame.Extensions.GameSave;
using AwithGameFrame.Foundation.DataPersistence;
using NUnit.Framework;
using Test.Application.Combat;

namespace Test.Application.Tests
{
    public sealed class ContractSaveCompatibilityTests
    {
        private const int CurrentSchemaVersion = 3;
        private const int Slot = 1;
        private string root;
        private string Primary => Path.Combine(root, "slot-1.save");
        private string Backup => Primary + ".bak";

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), "RainPassContractCompatibility-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
        }

        [TearDown]
        public void TearDown() => Directory.Delete(root, recursive: true);

        [TestCase(1)]
        [TestCase(2)]
        public async Task HistoricalProgressMigratesOnceAndPreservesTheOriginalSave(int version)
        {
            byte[] original = InstallFixture($"v{version}.save", Primary);
            if (version == 2) InstallFixture("v2.previous.save", Backup);
            SaveMetadata before = await ReadMetadataAsync(version);

            var session = new ContractSession(root);
            await session.OpenAsync();

            Assert.That(session.WasMigrated, Is.True);
            AssertProgress(session, version);
            SaveMetadata after = await ReadMetadataAsync(CurrentSchemaVersion);
            Assert.Multiple(() =>
            {
                Assert.That(after.SchemaVersion, Is.EqualTo(CurrentSchemaVersion));
                Assert.That(after.SavedAtUtc, Is.EqualTo(before.SavedAtUtc));
                Assert.That(after.Description, Is.EqualTo(before.Description));
                Assert.That(File.ReadAllBytes(Backup), Is.EqualTo(original));
            });

            byte[] migrated = File.ReadAllBytes(Primary);
            var reopened = new ContractSession(root);
            await reopened.OpenAsync();

            Assert.That(reopened.WasMigrated, Is.False);
            Assert.That(File.ReadAllBytes(Primary), Is.EqualTo(migrated));
            Assert.That(File.ReadAllBytes(Backup), Is.EqualTo(original));
            AssertProgress(reopened, version);
        }

        [Test]
        public async Task DamagedPrimaryRecoversHistoricalBackupAndLeavesItsBytesIntact()
        {
            byte[] latest = InstallFixture("v2.save", Primary);
            byte[] previous = InstallFixture("v2.previous.save", Backup);
            File.WriteAllBytes(Primary, latest[..^1]);

            var session = new ContractSession(root);
            await session.OpenAsync();

            Assert.Multiple(() =>
            {
                Assert.That(session.WasMigrated, Is.True);
                Assert.That(session.Phase, Is.EqualTo(ContractPhase.Camp));
                Assert.That(session.BestTicks("salt-causeway", "v1"), Is.EqualTo(300));
                Assert.That(session.BestTicks("salt-causeway", "v2"), Is.EqualTo(412));
                Assert.That(session.HasCompleted("ember-foundry"), Is.False);
                Assert.That(session.PendingScoreCount, Is.Zero);
                Assert.That(File.ReadAllBytes(Backup), Is.EqualTo(previous));
            });
            Assert.That((await ReadMetadataAsync(CurrentSchemaVersion)).SchemaVersion, Is.EqualTo(CurrentSchemaVersion));
        }

        [Test]
        public void UnrecoverableBytesFailWithoutStartingANewContractOrReplacingFiles()
        {
            byte[] primary = InstallFixture("v2.save", Primary)[..^1];
            byte[] backup = InstallFixture("v2.previous.save", Backup)[..^1];
            File.WriteAllBytes(Primary, primary);
            File.WriteAllBytes(Backup, backup);

            var session = new ContractSession(root);
            var error = Assert.ThrowsAsync<SaveCorruptedException>(async () => await session.OpenAsync());

            Assert.That(error.SlotIndex, Is.EqualTo(Slot));
            AssertRejected(session, primary, backup);
        }

        [Test]
        public async Task FutureSchemaFailsWithTheFoundVersionAndPreservesTheOlderBackup()
        {
            int futureVersion = CurrentSchemaVersion + 1;
            var writer = new VersionedSaveService<object>(root, new JsonSerializer(), futureVersion);
            await writer.SaveAsync(Slot, new Dictionary<string, object>());
            byte[] primary = File.ReadAllBytes(Primary);
            byte[] backup = InstallFixture("v2.save", Backup);

            var session = new ContractSession(root);
            var error = Assert.ThrowsAsync<SaveVersionException>(async () => await session.OpenAsync());

            Assert.Multiple(() =>
            {
                Assert.That(error.StoredVersion, Is.EqualTo(futureVersion));
                Assert.That(error.CurrentVersion, Is.EqualTo(CurrentSchemaVersion));
            });
            AssertRejected(session, primary, backup);
        }

        [Test]
        public async Task InvalidV2CompletionCannotBeCommittedAsMigratedProgress()
        {
            var writer = new VersionedSaveService<object>(root, new JsonSerializer(), 2);
            await writer.SaveAsync(Slot, new Dictionary<string, object>
            {
                ["Contracts"] = new Dictionary<string, object>
                {
                    ["salt-causeway"] = new Dictionary<string, object>
                    {
                        ["FirstCompletedUtc"] = default(DateTime),
                        ["BestTicks"] = new Dictionary<string, int>()
                    }
                }
            });
            byte[] primary = File.ReadAllBytes(Primary);
            byte[] backup = InstallFixture("v2.save", Backup);

            var session = new ContractSession(root);
            var error = Assert.CatchAsync(async () => await session.OpenAsync());

            Assert.Multiple(() =>
            {
                Assert.That(error, Is.TypeOf<SaveVersionException>());
                Assert.That(error?.InnerException, Is.TypeOf<InvalidDataException>());
                AssertRejected(session, primary, backup);
            });
        }

        private static byte[] InstallFixture(string name, string destination)
        {
            string path = Path.Combine(TestContext.CurrentContext.TestDirectory, "Fixtures", "ContractSaves", name);
            byte[] bytes = File.ReadAllBytes(path);
            File.WriteAllBytes(destination, bytes);
            return bytes;
        }

        private async Task<SaveMetadata> ReadMetadataAsync(int schemaVersion)
        {
            var reader = new VersionedSaveService<Dictionary<string, object>>(root, new JsonSerializer(), schemaVersion);
            return (await reader.LoadAsync(Slot)).Metadata;
        }

        private static void AssertProgress(ContractSession session, int version)
        {
            Assert.Multiple(() =>
            {
                Assert.That(session.Phase, Is.EqualTo(ContractPhase.Camp));
                Assert.That(session.PendingScoreCount, Is.Zero);
                Assert.That(session.ScoreCursor, Is.Zero);
                if (version == 1)
                {
                    Assert.That(session.Completed, Is.True);
                    Assert.That(session.BestTicks(ContractSession.CedarId, "built-in"), Is.Null);
                }
                else
                {
                    Assert.That(session.HasCompleted("salt-causeway"), Is.True);
                    Assert.That(session.HasCompleted("ember-foundry"), Is.True);
                    Assert.That(session.BestTicks("salt-causeway", "v1"), Is.EqualTo(300));
                    Assert.That(session.BestTicks("salt-causeway", "v2"), Is.EqualTo(412));
                    Assert.That(session.BestTicks("ember-foundry", "v1"), Is.EqualTo(581));
                }
            });
        }

        private void AssertRejected(ContractSession session, byte[] primary, byte[] backup)
        {
            Assert.Multiple(() =>
            {
                Assert.That(session.Phase, Is.EqualTo(ContractPhase.Opening));
                Assert.That(session.TryAccept(), Is.False);
                Assert.That(File.ReadAllBytes(Primary), Is.EqualTo(primary));
                Assert.That(File.ReadAllBytes(Backup), Is.EqualTo(backup));
            });
        }
    }
}
