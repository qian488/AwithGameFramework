using System;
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
        public async Task TournamentStartsAfterRecoveringACorruptPrimarySave()
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            using var directory = new TournamentTestDirectory();
            string room = "corrupt-primary";
            var store = new VersionedSaveService<SavedTournament>(
                Path.Combine(directory.Path, room), new SaveSerializer(), 1, maxSlots: 1);
            await store.SaveAsync(0, Save(room, 2), cancellationToken: deadline.Token);
            await store.SaveAsync(0, Save(room, 3), cancellationToken: deadline.Token);
            string primary = store.GetFilePath(0);
            File.WriteAllText(primary, "broken primary");

            await using var server = await ServerProcess.StartAsync(deadline.Token, tournamentDirectory: directory.Path);
            await using var player = new RecoveryTournamentPlayer(server.Session);
            var joined = await player.JoinAsync(room, "alpha", deadline.Token, "alpha-token");

            Assert.That(joined.Accepted, Is.True, joined.Reason);
            await Until(() => player.State != null, deadline.Token);
            Assert.That(player.State.TournamentId, Is.EqualTo(room));
            Assert.That(File.ReadAllText(primary), Is.Not.EqualTo("broken primary"));
            var reader = new VersionedSaveService<SavedTournament>(
                Path.Combine(directory.Path, room), new SaveSerializer(), 2, maxSlots: 1);
            var loaded = await reader.LoadAsync(0, deadline.Token);
            Assert.That(loaded.Metadata.SchemaVersion, Is.EqualTo(2));
            Assert.That(loaded.Data.Tournament.Version, Is.EqualTo(2));
        }

        [Test]
        public async Task RoomsRemainIsolatedWhenOnePlayerDisconnects()
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(25));
            await using var server = await ServerProcess.StartAsync(deadline.Token);
            var players = Enumerable.Range(0, 4)
                .SelectMany(room => new[] { new RecoveryPlayer(server.Session), new RecoveryPlayer(server.Session) })
                .ToArray();
            try
            {
                for (int room = 0; room < 4; room++)
                {
                    var first = players[room * 2];
                    var second = players[room * 2 + 1];
                    var firstJoin = await first.Session.JoinAsync($"isolated-{room}", $"p{room}-a", "rain-pass", deadline.Token);
                    var secondJoin = await second.Session.JoinAsync($"isolated-{room}", $"p{room}-b", "rain-pass", deadline.Token);
                    Assert.That(firstJoin.MatchId, Is.EqualTo(secondJoin.MatchId));
                    Assert.That(firstJoin.PlayerSlot, Is.Zero);
                    Assert.That(secondJoin.PlayerSlot, Is.EqualTo(1));
                }

                await Until(() => players.All(player => player.View.Current?.PeerConnected == true), deadline.Token);
                await players[3].Session.DisposeAsync();
                await Until(() => players[2].View.Current?.PeerConnected == false, deadline.Token);

                for (int room = 0; room < 4; room++)
                {
                    var first = players[room * 2];
                    var second = players[room * 2 + 1];
                    Assert.That(first.View.Current?.MatchId, Is.EqualTo(second.View.Current?.MatchId));
                    if (room != 1)
                    {
                        Assert.That(first.View.Current?.PeerConnected, Is.True);
                        Assert.That(second.View.Current?.PeerConnected, Is.True);
                    }
                }
            }
            finally
            {
                foreach (var player in players) await player.DisposeAsync();
            }
        }

        [Test]
        public async Task BothTournamentSaveCopiesBeingCorruptAreReportedAsStorageFailure()
        {
            using var directory = new TournamentTestDirectory();
            string room = "corrupt-both";
            var store = new VersionedSaveService<SavedTournament>(
                Path.Combine(directory.Path, room), new SaveSerializer(), 1, maxSlots: 1);
            await store.SaveAsync(0, Save(room, 2));
            await store.SaveAsync(0, Save(room, 3));
            File.WriteAllText(store.GetFilePath(0), "broken primary");
            File.WriteAllText(store.GetFilePath(0) + ".bak", "broken backup");

            Assert.That(async () => await store.LoadAsync(0), Throws.TypeOf<SaveCorruptedException>());
        }

        private static SavedTournament Save(string id, int version) => new SavedTournament
        {
            Tournament = new PvpTournament { Id = id, Version = version },
            Seats = new[]
            {
                new TournamentSeat { Id = "alpha", Token = "alpha-token" },
                new TournamentSeat { Id = "beta", Token = "beta-token" }
            }
        };

        private sealed class RecoveryPlayer : IAsyncDisposable
        {
            internal readonly PvpClientSession Session;
            internal readonly RecoveryView View;

            internal RecoveryPlayer(Uri uri)
            {
                Session = new PvpClientSession(uri);
                View = new RecoveryView();
                Session.SnapshotReceived += snapshot => View.Current = snapshot;
                Session.RoomChanged += room => View.PeerConnected = room.PlayerCount == 2;
            }

            public ValueTask DisposeAsync() => Session.DisposeAsync();
        }

        private sealed class RecoveryView
        {
            internal PvpSnapshotMessage Current;
            internal bool PeerConnected;
        }

        private sealed class RecoveryTournamentPlayer : IAsyncDisposable
        {
            private PvpTournamentState state;
            private readonly PvpClientSession session;

            internal RecoveryTournamentPlayer(Uri uri)
            {
                session = new PvpClientSession(uri);
                session.TournamentChanged += value => Volatile.Write(ref state, value);
            }

            internal PvpTournamentState State => Volatile.Read(ref state);

            internal Task<PvpJoinResponse> JoinAsync(string room, string player, CancellationToken token, string resumeToken) =>
                JoinCoreAsync(room, player, token, resumeToken);

            private async Task<PvpJoinResponse> JoinCoreAsync(string room, string player, CancellationToken token, string resumeToken)
            {
                var result = await session.JoinAsync(room, player, PvpTournamentRules.Tournament, token, resumeToken);
                return result;
            }

            public ValueTask DisposeAsync() => session.DisposeAsync();
        }
    }
}
