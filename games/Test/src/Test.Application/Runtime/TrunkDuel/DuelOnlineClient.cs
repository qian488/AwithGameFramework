using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Networking;
using Newtonsoft.Json;

namespace Test.Application.TrunkDuel
{
    public sealed class DuelOnlineState
    {
        public string RoomCode { get; set; }
        public string SeatToken { get; set; }
        public int Seat { get; set; }
        public long Sequence { get; set; }
        public bool CommandAccepted { get; set; }
        public bool Paused { get; set; }
        public DuelSnapshot Match { get; set; }
    }

    public sealed class DuelOnlineException : IOException
    {
        internal DuelOnlineException(HttpStatusCode statusCode, string message, Exception inner = null)
            : base(message, inner) => StatusCode = statusCode;

        public HttpStatusCode StatusCode { get; }
    }

    public sealed class DuelOnlineClient : IDisposable
    {
        public const int DefaultPort = 17850;
        private readonly HttpClientTransport transport = new HttpClientTransport(
            new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false }, 64 * 1024);
        private readonly Uri address;

        public DuelOnlineClient(int port = DefaultPort)
        {
            if (port < 1 || port > 65535) throw new ArgumentOutOfRangeException(nameof(port));
            address = new Uri($"http://127.0.0.1:{port}/trunk-duel/");
        }

        public Task<DuelOnlineState> CreateAsync(CancellationToken token = default) => ReadAsync("create", new { }, token);

        public Task<DuelOnlineState> CreateAsync(string profile, CancellationToken token = default) =>
            ReadAsync("create", new { profile }, token);

        public Task<DuelOnlineState> JoinAsync(string roomCode, CancellationToken token = default) =>
            ReadAsync("join", new { roomCode }, token);

        public Task<DuelOnlineState> JoinAsync(string roomCode, string profile, CancellationToken token = default) =>
            ReadAsync("join", new { roomCode, profile }, token);

        public Task<DuelProfile> ProfileAsync(string profile, CancellationToken token = default) =>
            DecodeAsync<DuelProfile>("profile", new { profile }, token);

        public Task<DuelProfile> SaveCandidatesAsync(string profile, int[] candidates, CancellationToken token = default) =>
            DecodeAsync<DuelProfile>("roster", new { profile, candidates }, token);

        public Task<DuelProfile> UpgradeAsync(string profile, int heroId, CancellationToken token = default) =>
            DecodeAsync<DuelProfile>("upgrade", new { profile, heroId }, token);

        public Task<DuelProfile> ClaimWelcomeMailAsync(string profile, CancellationToken token = default) =>
            DecodeAsync<DuelProfile>("claim-mail", new { profile }, token);

        public Task<DuelProfile> ClaimActivityAsync(string profile, CancellationToken token = default) =>
            DecodeAsync<DuelProfile>("claim-activity", new { profile }, token);

        public Task<DuelProfileReceipt> SettleAsync(string roomCode, string seatToken, CancellationToken token = default) =>
            DecodeAsync<DuelProfileReceipt>("settle", new { roomCode, seatToken }, token);

        public Task<DuelOnlineState> StateAsync(string roomCode, string seatToken, CancellationToken token = default) =>
            ReadAsync("state", new { roomCode, seatToken }, token);

        public Task<DuelOnlineState> CommandAsync(string roomCode, string seatToken, long sequence, string kind,
            int source = 0, int target = 0, CancellationToken token = default) =>
            ReadAsync("command", new { roomCode, seatToken, sequence, kind, source, target }, token);

        public async Task LeaveAsync(string roomCode, string seatToken, CancellationToken token = default) =>
            await SendAsync("leave", new { roomCode, seatToken }, token).ConfigureAwait(false);

        private async Task<DuelOnlineState> ReadAsync(string route, object payload, CancellationToken token)
        {
            var state = await DecodeAsync<DuelOnlineState>(route, payload, token).ConfigureAwait(false);
            if (state.Match != null && state.Seat is 0 or 1 && !string.IsNullOrEmpty(state.RoomCode) &&
                !string.IsNullOrEmpty(state.SeatToken) && state.Sequence >= 0) return state;
            throw new DuelOnlineException(0, "Invalid M001 match state.");
        }

        private async Task<T> DecodeAsync<T>(string route, object payload, CancellationToken token) where T : class
        {
            var response = await SendAsync(route, payload, token).ConfigureAwait(false);
            try
            {
                return JsonConvert.DeserializeObject<T>(Encoding.UTF8.GetString(response.Body))
                    ?? throw new JsonSerializationException("Missing M001 response body.");
            }
            catch (Exception error) when (error is JsonException or ArgumentException)
            {
                throw new DuelOnlineException(0, "Invalid M001 server response.", error);
            }
        }

        private async Task<TransportResponse> SendAsync(string route, object payload, CancellationToken token)
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(TimeSpan.FromSeconds(2));
            var request = new TransportRequest(new Uri(address, route), HttpMethod.Post,
                Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(payload)), "application/json");
            try
            {
                var response = await transport.SendAsync(request, deadline.Token).ConfigureAwait(false);
                if (response.IsSuccessStatusCode) return response;
                throw new DuelOnlineException((HttpStatusCode)response.StatusCode,
                    $"M001 server returned HTTP {response.StatusCode}.");
            }
            catch (OperationCanceledException error) when (!token.IsCancellationRequested)
            {
                throw new DuelOnlineException(0, "M001 server did not respond.", error);
            }
            catch (HttpRequestException error)
            {
                throw new DuelOnlineException(0, "M001 server is unavailable.", error);
            }
        }

        public void Dispose() => transport.Dispose();
    }
}
