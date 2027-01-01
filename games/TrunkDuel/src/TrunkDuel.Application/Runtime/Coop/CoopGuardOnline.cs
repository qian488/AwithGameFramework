using System.Threading;
using System.Threading.Tasks;
using TrunkDuel.Application.Coop;
using TrunkDuel.Domain.TrunkDuel;

namespace TrunkDuel.Application.Coop
{
    public sealed class CoopGuardOnlineState
    {
        public string RoomCode { get; set; }
        public string SeatToken { get; set; }
        public int Seat { get; set; }
        public long Sequence { get; set; }
        public bool Accepted { get; set; }
        public bool Paused { get; set; }
        public bool ClearSaved { get; set; }
        public CoopGuardSnapshot Match { get; set; }
    }
}

namespace TrunkDuel.Application.TrunkDuel
{
    public sealed partial class DuelOnlineClient
    {
        public Task<CoopGuardOnlineState> CreateCoopAsync(string profile, string stage, CancellationToken token = default) =>
            ReadCoopAsync("create", new { profile, stage }, token);

        public Task<CoopGuardOnlineState> JoinCoopAsync(string profile, string roomCode, CancellationToken token = default) =>
            ReadCoopAsync("join", new { profile, roomCode }, token);

        public Task<CoopGuardOnlineState> CoopStateAsync(string roomCode, string seatToken, CancellationToken token = default) =>
            ReadCoopAsync("state", new { roomCode, seatToken }, token);

        public Task<CoopGuardOnlineState> CoopCommandAsync(string roomCode, string seatToken, long sequence,
            DuelCommandKind kind, int source = -1, int target = -1, CancellationToken token = default) =>
            ReadCoopAsync("command", new { roomCode, seatToken, sequence, kind, source, target }, token);

        public Task<CoopGuardProgress> CoopProgressAsync(string profile, CancellationToken token = default) =>
            DecodeAsync<CoopGuardProgress>("coop/progress", new { profile }, token);

        public async Task LeaveCoopAsync(string roomCode, string seatToken, CancellationToken token = default) =>
            await SendAsync("coop/leave", new { roomCode, seatToken }, token);

        private async Task<CoopGuardOnlineState> ReadCoopAsync(string route, object request, CancellationToken token)
        {
            var state = await DecodeAsync<CoopGuardOnlineState>("coop/" + route, request, token);
            if (state.Match?.Seats?.Count == 3 && state.Seat is 0 or 1 && state.Sequence >= 0 &&
                !string.IsNullOrEmpty(state.RoomCode) && !string.IsNullOrEmpty(state.SeatToken)) return state;
            throw new DuelOnlineException(0, "Invalid co-op room state.");
        }
    }
}
