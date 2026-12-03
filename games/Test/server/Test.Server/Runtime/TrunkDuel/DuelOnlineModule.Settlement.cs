using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Extensions.GameSave;
using Test.Application.TrunkDuel;
using SaveSerializer = AwithGameFrame.Foundation.DataPersistence.JsonSerializer;

namespace Test.Server.TrunkDuel
{
    internal sealed partial class DuelOnlineModule
    {
        private const string PendingSettlementFolder = "pending-matches";
        private static readonly SaveSerializer SettlementSerializer = new SaveSerializer();

        private string SettlementDirectory => Path.Combine(profileDirectory, PendingSettlementFolder);

        private VersionedSaveService<PendingSettlement> SettlementStore(Guid matchId) => new(
            Path.Combine(SettlementDirectory, matchId.ToString("N")), SettlementSerializer, 1, maxSlots: 1);

        private async Task ReplayPendingSettlementsAsync(CancellationToken token)
        {
            if (!Directory.Exists(SettlementDirectory)) return;
            foreach (string path in Directory.EnumerateDirectories(SettlementDirectory))
            {
                string key = Path.GetFileName(path);
                if (!Guid.TryParseExact(key, "N", out var id) || key != id.ToString("N")) continue;
                var store = SettlementStore(id);
                var saved = await store.LoadAsync(0, token);
                if (saved.Status == SaveLoadStatus.NotFound) continue;

                var intent = saved.Data;
                if (intent == null || intent.MatchId != id || intent.CompletedAt == default || intent.Winner is < -1 or > 1 ||
                    !DuelProfileStore.IsValidName(intent.First) || !DuelProfileStore.IsValidName(intent.Second) ||
                    string.Equals(intent.First, intent.Second, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"Invalid pending M001 settlement {id}.");

                await ApplySettlementAsync(store, intent, token);
            }
        }

        private static DuelAutoSettlement AutoSettlement(Room room)
        {
            if (room.QueueEntries == null || room.Match.Phase != DuelPhase.Finished || room.Match.ForfeitedSeat != -1)
                return DuelAutoSettlement.None;
            return room.Settlement is { IsCompletedSuccessfully: true } && room.Settlement.Result.Saved
                ? DuelAutoSettlement.Saved : DuelAutoSettlement.Pending;
        }

        private void ScheduleSettlement(Room room)
        {
            if (AutoSettlement(room) != DuelAutoSettlement.Pending || room.Settlement is { IsCompleted: false } ||
                clock < room.SettlementRetryAt) return;

            bool hasIntent = room.Settlement is { IsCompletedSuccessfully: true } && room.Settlement.Result.IntentPersisted;
            var intent = CreateIntent(room);
            room.SettlementRetryAt = clock + Rate;
            room.Settlement = Task.Run(() => SaveRoomReceiptsAsync(intent, hasIntent));
        }

        private async Task<SettlementAttempt> SaveRoomReceiptsAsync(PendingSettlement intent, bool hasIntent)
        {
            try
            {
                var store = SettlementStore(intent.MatchId);
                if (!hasIntent) await store.SaveAsync(0, intent, "M001 pending match settlement");
                hasIntent = true;
                await ApplySettlementAsync(store, intent, CancellationToken.None);
                return new SettlementAttempt(Saved: true, IntentPersisted: true);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or OverflowException)
            {
                Console.Error.WriteLine($"M001 automatic settlement for {intent.MatchId} will retry: {error.Message}");
                return new SettlementAttempt(Saved: false, IntentPersisted: hasIntent);
            }
        }

        private async Task ApplySettlementAsync(VersionedSaveService<PendingSettlement> store, PendingSettlement intent,
            CancellationToken token)
        {
            await Task.WhenAll(
                profiles.SettleAsync(intent.First, intent.MatchId, Outcome(intent.Winner, 0), token, intent.CompletedAt, intent.Second),
                profiles.SettleAsync(intent.Second, intent.MatchId, Outcome(intent.Winner, 1), token, intent.CompletedAt, intent.First));
            await store.DeleteAsync(0, token);
            try { Directory.Delete(store.RootDirectory); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private async Task EnsureSettlementIntentAsync(Room room, CancellationToken token)
        {
            var attempt = room.Settlement;
            if (attempt != null && (await attempt.WaitAsync(token)).IntentPersisted) return;

            var intent = CreateIntent(room);
            try
            {
                await SettlementStore(intent.MatchId).SaveAsync(0, intent, "M001 pending match settlement", token);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                throw new IOException($"M001 could not persist settlement {intent.MatchId} before shutdown.", error);
            }
        }

        private static PendingSettlement CreateIntent(Room room) => new(room.MatchId, room.Seats[0].Profile,
            room.Seats[1].Profile, room.Match.Winner, room.CompletedAt.Value);

        private sealed record PendingSettlement(Guid MatchId, string First, string Second, int Winner, DateTimeOffset CompletedAt);
        private sealed record SettlementAttempt(bool Saved, bool IntentPersisted);
    }
}
