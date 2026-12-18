using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Extensions.GameSave;
using NUnit.Framework;
using Test.Application.Combat.Pvp;
using Test.Application.Protocol;
using Test.Domain.Combat.Pvp;
using SaveSerializer = AwithGameFrame.Foundation.DataPersistence.JsonSerializer;

namespace Test.Server.Tests
{
    public sealed partial class PvpServerIntegrationTests
    {
        [Test]
        public async Task HistoricalV1TournamentMigratesToV2PreservesRoundContentAndRecoversSession()
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(25));
            using var directory = new TournamentTestDirectory();
            const string room = "legacy-tourney-v1";

            // Run a real deterministic Rain Pass round to completion and persist it using legacy schema v1.
            var match = new RainPassPvpNetworkMatch();
            var frames = new List<PvpSimulationFrame>();
            for (int tick = 1; tick <= 600 && match.Snapshot.Result == null; tick++)
            {
                PvpButtons buttons = tick == 1 ? (PvpButtons.Attack | PvpButtons.Lock) : (tick % 36 == 1 ? PvpButtons.Attack : PvpButtons.None);
                var c0 = new PvpFrameControls { Buttons = (int)buttons, MoveX = 0, AimX = 1000 };
                var c1 = new PvpFrameControls { Buttons = 0, MoveX = 0, AimX = -1000 };
                var step = match.Advance(PvpFrameSync.Decode(tick, 0, c0), PvpFrameSync.Decode(tick, 1, c1));
                frames.Add(new PvpSimulationFrame
                {
                    Tick = tick,
                    StateHash = step.Snapshot.StateHash,
                    Controls = new[] { c0, c1 }
                });
            }
            Assert.That(match.Snapshot.Result, Is.Not.Null, "Expected deterministic Rain Pass round to finish.");

            var roundRecord = PvpTournamentRound.Capture(
                "legacy-rp-match-1",
                PvpTournamentRules.RainPass,
                match.Snapshot.Result.Winner,
                "Victory",
                match.Snapshot,
                frames.ToArray());

            var v1Save = new SavedTournament
            {
                Tournament = new PvpTournament
                {
                    Id = "legacy-tid-01",
                    Version = 4,
                    Rounds = new[] { roundRecord }
                },
                Seats = new[]
                {
                    new TournamentSeat { Id = "alpha", Token = "alpha-v1-token" },
                    new TournamentSeat { Id = "beta", Token = "beta-v1-token" }
                }
            };

            string roomDir = Path.Combine(directory.Path, room);
            var v1Writer = new VersionedSaveService<SavedTournament>(roomDir, new SaveSerializer(), 1, maxSlots: 1);
            await v1Writer.SaveAsync(0, v1Save, "legacy v1 tournament", deadline.Token);
            byte[] originalV1Bytes = File.ReadAllBytes(v1Writer.GetFilePath(0));

            await using var server = await ServerProcess.StartAsync(deadline.Token, tournamentDirectory: directory.Path);
            await using var alpha = new RecoveryTournamentPlayer(server.Session);
            var joined = await alpha.JoinAsync(room, "alpha", deadline.Token, "alpha-v1-token");
            Assert.That(joined.Accepted, Is.True, joined.Reason);
            await Until(() => alpha.State != null, deadline.Token);

            Assert.Multiple(() =>
            {
                Assert.That(alpha.State.TournamentId, Is.EqualTo("legacy-tid-01"));
                Assert.That(alpha.State.FirstScore, Is.EqualTo(1));
                Assert.That(alpha.State.Rounds, Has.Length.EqualTo(1));
                Assert.That(alpha.State.Rounds[0].MatchId, Is.EqualTo("legacy-rp-match-1"));
                Assert.That(alpha.State.Rounds[0].StateHash, Is.EqualTo(match.Snapshot.StateHash));
            });

            // Verify on-disk migration upgraded primary to v2, preserved v1 bytes in .bak, and kept replay verifiable.
            var v2Reader = new VersionedSaveService<SavedTournament>(roomDir, new SaveSerializer(), 2, maxSlots: 1);
            var meta = await v2Reader.TryReadMetadataAsync(0, deadline.Token);
            var loaded = await v2Reader.LoadAsync(0, deadline.Token);
            Assert.Multiple(() =>
            {
                Assert.That(meta.SchemaVersion, Is.EqualTo(2));
                Assert.That(meta.Description, Is.EqualTo("legacy v1 tournament"));
                Assert.That(loaded.WasMigrated, Is.False);
                Assert.That(File.ReadAllBytes(v1Writer.GetFilePath(0) + ".bak"), Is.EqualTo(originalV1Bytes));
            });
            loaded.Data.Tournament.Rounds.Single().VerifyRainPass();
        }

        [Test]
        public async Task TournamentStoreRejectsFutureSchemaAndInvalidV1PayloadWithoutModifyingFiles()
        {
            using var directory = new TournamentTestDirectory();
            string roomDir = Path.Combine(directory.Path, "invalid-tourney");
            var v3Writer = new VersionedSaveService<SavedTournament>(roomDir, new SaveSerializer(), 3, maxSlots: 1);
            await v3Writer.SaveAsync(0, Save("future-t", 1), "future v3");
            byte[] futureBytes = File.ReadAllBytes(v3Writer.GetFilePath(0));

            var store = Test.Server.Pvp.PvpRealtimeModule.TournamentStore(directory.Path, "invalid-tourney");
            var peeked = await store.TryReadMetadataAsync(0);
            Assert.That(peeked.SchemaVersion, Is.EqualTo(3));
            var versionEx = Assert.ThrowsAsync<SaveVersionException>(async () => await store.LoadAsync(0));
            Assert.That(versionEx.StoredVersion, Is.EqualTo(3));
            Assert.That(versionEx.CurrentVersion, Is.EqualTo(2));
            Assert.That(File.ReadAllBytes(v3Writer.GetFilePath(0)), Is.EqualTo(futureBytes));

            File.Delete(v3Writer.GetFilePath(0));
            var v1Writer = new VersionedSaveService<SavedTournament>(roomDir, new SaveSerializer(), 1, maxSlots: 1);
            await v1Writer.SaveAsync(0, new SavedTournament { Tournament = new PvpTournament { Id = "" }, Seats = Array.Empty<TournamentSeat>() }, "broken v1");
            byte[] brokenV1 = File.ReadAllBytes(v1Writer.GetFilePath(0));

            var migrationEx = Assert.ThrowsAsync<SaveVersionException>(async () => await store.LoadAsync(0));
            Assert.That(migrationEx.InnerException, Is.TypeOf<InvalidDataException>());
            Assert.That(File.ReadAllBytes(v1Writer.GetFilePath(0)), Is.EqualTo(brokenV1));
        }
    }
}
