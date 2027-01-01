using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Extensions.GameSave;
using TrunkDuel.Application.TrunkDuel;
using SaveSerializer = AwithGameFrame.Foundation.DataPersistence.JsonSerializer;

namespace TrunkDuel.Server.TrunkDuel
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
            var pending = new List<PendingSettlement>();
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

                pending.Add(intent);
            }

            foreach (var intent in pending.OrderBy(intent => intent.CompletedAt).ThenBy(intent => intent.MatchId))
                await ApplySettlementAsync(SettlementStore(intent.MatchId), intent, token);
        }

        private static SettlementAttempt CompletedAttempt(Room room) =>
            room.Settlement is { IsCompletedSuccessfully: true } settlement ? settlement.Result : null;

        private static DuelAutoSettlement AutoSettlement(Room room, SettlementAttempt attempt)
        {
            if (room.QueueEntries == null || room.Match.Phase != DuelPhase.Finished || room.Match.ForfeitedSeat != -1)
                return DuelAutoSettlement.None;
            return attempt?.Saved == true
                ? DuelAutoSettlement.Saved : DuelAutoSettlement.Pending;
        }

        private void ScheduleSettlement(Room room)
        {
            var attempt = CompletedAttempt(room);
            if (AutoSettlement(room, attempt) != DuelAutoSettlement.Pending || room.Settlement is { IsCompleted: false } ||
                clock < room.SettlementRetryAt) return;

            bool hasIntent = attempt?.IntentPersisted == true;
            room.SettlementRetrying |= attempt?.Saved == false;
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
                var receipts = await ApplySettlementAsync(store, intent, CancellationToken.None);
                return new SettlementAttempt(IntentPersisted: true, receipts);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or OverflowException)
            {
                Console.Error.WriteLine($"M001 automatic settlement for {intent.MatchId} will retry: {error.Message}");
                return new SettlementAttempt(IntentPersisted: hasIntent);
            }
        }

        private async Task<DuelProfileReceipt[]> ApplySettlementAsync(VersionedSaveService<PendingSettlement> store, PendingSettlement intent,
            CancellationToken token)
        {
            var receipts = await Task.WhenAll(
                profiles.SettleAsync(intent.First, intent.MatchId, Outcome(intent.Winner, 0), token, intent.CompletedAt, intent.Second,
                    competitive: intent.Competitive),
                profiles.SettleAsync(intent.Second, intent.MatchId, Outcome(intent.Winner, 1), token, intent.CompletedAt, intent.First,
                    competitive: intent.Competitive));
            await Task.WhenAll(
                replayArchive.SaveAsync(intent.First, intent.MatchId, intent.ReplayJson, intent.CompletedAt, 0, receipts[0].Competitive, token),
                replayArchive.SaveAsync(intent.Second, intent.MatchId, intent.ReplayJson, intent.CompletedAt, 1, receipts[1].Competitive, token));
            await store.DeleteAsync(0, token);
            try { Directory.Delete(store.RootDirectory); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return receipts;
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

        private PendingSettlement CreateIntent(Room room) => new(room.MatchId, room.Seats[0].Profile,
            room.Seats[1].Profile, room.Match.Winner, room.CompletedAt.Value, Competitive: true, ReplayJson: replayArchive.Serialize(room.MatchId, room.Replay));

        private sealed record PendingSettlement(Guid MatchId, string First, string Second, int Winner, DateTimeOffset CompletedAt,
            bool Competitive = false, string ReplayJson = null);

        private sealed record SettlementAttempt(bool IntentPersisted, DuelProfileReceipt[] Receipts = null)
        {
            internal bool Saved => Receipts != null;
        }
    }
}
