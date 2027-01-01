using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Gameplay.Diagnostics;
using BBads.Application.Pvp;
using Godot;
using HttpClient = System.Net.Http.HttpClient;
using Point = System.Numerics.Vector3;

public partial class PvpView : VBoxContainer
{
    private static readonly JsonSerializerOptions Json = new JsonSerializerOptions(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly HttpClient client = new HttpClient { Timeout = TimeSpan.FromSeconds(4) };
    private readonly SemaphoreSlim requests = new SemaphoreSlim(1, 1);
    private readonly Queue<PvpFrameControls> pending = new Queue<PvpFrameControls>();
    private readonly Button[][] cells = { new Button[8], new Button[8] };
    private readonly Label[] headings = new Label[2];
    private BBadsPvpNetworkMatch local;
    private BBadsPvpBot bot;
    private PvpLaneView lane;
    private Label status;
    private Label notice;
    private OptionButton picker;
    private OptionButton difficulty;
    private LineEdit endpoint;
    private LineEdit room;
    private LineEdit player;
    private Button ready;
    private Button backfill;
    private Button practice;
    private Button joinRoom;
    private Button leaveRoom;
    private string token;
    private string roomId;
    private string playerId;
    private Uri server;
    private int seat;
    private bool roomAction;
    private bool remoteStarted;
    private RemoteState lastSnapshot;
    private double untilPoll;
    private double accumulator;
    private int session;

    public event Action Left;

    public override void _Ready()
    {
        AddChild(new Label { Text = "Backpack Duel · Place one cat and at least one adjacent fish before Ready." });
        var mode = new HBoxContainer();
        AddChild(mode);
        difficulty = new OptionButton();
        foreach (PvpBotDifficulty tier in Enum.GetValues<PvpBotDifficulty>()) difficulty.AddItem(tier.ToString(), (int)tier);
        difficulty.Select((int)PvpBotDifficulty.Normal);
        mode.AddChild(difficulty);
        practice = AddButton(mode, "Practice vs Bot", StartLocal);
        leaveRoom = AddButton(mode, "Back to Shop", () => _ = LeaveAsync());
        var online = new HBoxContainer();
        AddChild(online);
        endpoint = Input(online, "Server", "http://127.0.0.1:17851", 225);
        room = Input(online, "Room code", "", 142);
        player = Input(online, "Player name", "", 155);
        joinRoom = AddButton(online, "Join / Resume", () => _ = JoinAsync());
        backfill = AddButton(online, "Add Bot", () => _ = AddBotAsync());
        status = new Label();
        AddChild(status);
        notice = new Label();
        AddChild(notice);
        lane = new PvpLaneView { CustomMinimumSize = new Vector2(900, 192) };
        AddChild(lane);
        var commands = new HBoxContainer();
        AddChild(commands);
        picker = new OptionButton();
        picker.AddItem("Cat");
        picker.AddItem("Fish");
        picker.AddItem("Reserve Fish");
        commands.AddChild(picker);
        ready = AddButton(commands, "Ready", () => Enqueue((int)PvpButtons.Finish, 0, 0));
        var boards = new HBoxContainer();
        AddChild(boards);
        for (int side = 0; side < 2; side++)
        {
            int slot = side;
            var board = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            boards.AddChild(board);
            headings[slot] = new Label();
            board.AddChild(headings[slot]);
            var grid = new GridContainer { Columns = 4 };
            board.AddChild(grid);
            for (int index = 0; index < 8; index++)
            {
                int x = index % 4;
                int y = 1 - index / 4;
                cells[slot][index] = AddButton(grid, "·", () => Place(x, y));
                cells[slot][index].CustomMinimumSize = new Vector2(88, 48);
            }
        }
        StartLocal();
    }

    private void StartLocal()
    {
        if (roomAction || token != null) return;
        session++;
        pending.Clear();
        seat = 0;
        local = new BBadsPvpNetworkMatch();
        bot = new BBadsPvpBot(1, SelectedDifficulty, 1001);
        accumulator = 0;
        notice.Text = "Cat anchor (1,0), fish on either side. A second adjacent fish charges faster.";
        RefreshRoomActions();
        DrawLocal();
    }

    private PvpBotDifficulty SelectedDifficulty => (PvpBotDifficulty)difficulty.GetSelectedId();

    internal string RunLocalSmoke()
    {
        difficulty.Select((int)PvpBotDifficulty.Easy);
        StartLocal();
        picker.Select(0);
        Place(1, 0);
        picker.Select(1);
        Place(0, 0);
        picker.Select(2);
        Place(3, 0);
        Enqueue((int)PvpButtons.Finish, 0, 0);
        bool sidesPlayed = false;
        for (int i = 0; i < 3600 && local.Snapshot.Result == null; i++)
        {
            _Process(1.0 / BBadsPvpNetworkMatch.StepsPerSecond);
            var units = local.Snapshot.BBadsLane.Units;
            sidesPlayed |= units.Any(unit => unit.Side == 0) && units.Any(unit => unit.Side == 1);
        }
        PvpNetworkSnapshot snapshot = local.Snapshot;
        if (!sidesPlayed || snapshot.Result == null || snapshot.Result.Winner != 0 || snapshot.BBadsLane.BaseHits == 0)
            throw new InvalidOperationException($"BBads practice did not complete: tick={snapshot.Tick} winner={snapshot.Result?.Winner} baseHits={snapshot.BBadsLane.BaseHits}.");
        return $"winner={snapshot.Result.Winner} tick={snapshot.Tick} baseHits={snapshot.BBadsLane.BaseHits}";
    }

    internal async Task<string> RunOnlineSmokeAsync(string address)
    {
        endpoint.Text = address;
        room.Text = "native-" + Guid.NewGuid().ToString("N");
        player.Text = "GodotSmoke";
        await JoinAsync();
        if (token == null) throw new InvalidOperationException(notice.Text);
        string originalToken = token;
        int originalSeat = seat;
        Task polling = UpdateRemoteAsync();
        await JoinAsync();
        await polling;
        if (seat != originalSeat || token != originalToken || !notice.Text.StartsWith("Joined ", StringComparison.Ordinal))
            throw new InvalidOperationException("The original seat did not resume: " + notice.Text);
        difficulty.Select((int)PvpBotDifficulty.Hard);
        polling = UpdateRemoteAsync();
        await AddBotAsync();
        await polling;
        await UpdateRemoteAsync();
        if (!remoteStarted) throw new InvalidOperationException("The online smoke room did not start: " + notice.Text);
        picker.Select(0);
        Place(1, 0);
        picker.Select(1);
        Place(0, 0);
        picker.Select(2);
        Place(3, 0);
        Enqueue((int)PvpButtons.Finish, 0, 0);

        var elapsed = Stopwatch.StartNew();
        while (elapsed.Elapsed < TimeSpan.FromSeconds(30))
        {
            BBadsLaneState state = lastSnapshot?.BBadsLane;
            if (lastSnapshot?.Phase == BBadsPvpPhase.Fighting && state?.Units != null &&
                state.Units.Any(unit => unit.Side == 0) && state.Units.Any(unit => unit.Side == 1))
            {
                string summary = $"seat={seat + 1} tick={lastSnapshot.Tick} units={state.Units.Length} resumed=true";
                await LeaveAsync();
                if (token != null || local == null || practice.Disabled || joinRoom.Disabled || leaveRoom.Disabled)
                    throw new InvalidOperationException("Leaving the room did not restore local play.");
                return summary;
            }
            await Task.Delay(100);
        }
        throw new InvalidOperationException("The online smoke did not observe both sides summon units: " + notice.Text);
    }

    private void Place(int x, int y)
    {
        PvpButtons selection = picker.Selected switch
        {
            1 => PvpButtons.EquipBow,
            2 => PvpButtons.EquipReserveFish,
            _ => PvpButtons.EquipSword
        };
        Enqueue((int)(selection | PvpButtons.AttackPressed), x * 1000, y * 1000);
    }

    private void Enqueue(int buttons, int x, int y)
    {
        if (local == null && !remoteStarted)
        {
            notice.Text = "Waiting for the second player. You can add a bot.";
            return;
        }
        if (pending.Count < 16) pending.Enqueue(new PvpFrameControls { Buttons = buttons, MoveX = x, MoveY = y });
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree()) return;
        if (local != null)
        {
            accumulator += Math.Min(0.15, delta);
            bool advanced = false;
            while (accumulator >= 1.0 / BBadsPvpNetworkMatch.StepsPerSecond && local.Snapshot.Result == null)
            {
                int tick = local.Snapshot.Tick + 1;
                PvpFrameControls controls = pending.Count > 0 ? pending.Dequeue() : null;
                local.Advance(Frame(tick, 0, controls), Frame(tick, 1, bot.NextControls(local.Snapshot, tick)));
                accumulator -= 1.0 / BBadsPvpNetworkMatch.StepsPerSecond;
                advanced = true;
            }
            if (advanced) DrawLocal();
            return;
        }

        if (token == null || roomAction || requests.CurrentCount == 0) return;
        untilPoll -= delta;
        if (pending.Count > 0 || untilPoll <= 0) _ = UpdateRemoteAsync();
    }

    private static PvpInputFrame Frame(int tick, int seat, PvpFrameControls input) => input == null
        ? PvpInputFrame.Neutral(tick, seat)
        : new PvpInputFrame(tick, seat, (PvpButtons)input.Buttons, new Point(input.MoveX / 1000f, 0, input.MoveY / 1000f), Point.Zero);

    private async Task JoinAsync()
    {
        if (roomAction) return;
        if (!Uri.TryCreate(endpoint.Text.Trim().TrimEnd('/') + "/", UriKind.Absolute, out Uri address) ||
            (address.Scheme != Uri.UriSchemeHttp && address.Scheme != Uri.UriSchemeHttps) ||
            string.IsNullOrWhiteSpace(room.Text) || string.IsNullOrWhiteSpace(player.Text))
        {
            notice.Text = "Enter an HTTP server URL, room code and player name.";
            return;
        }
        string requestedRoom = room.Text.Trim();
        string requestedPlayer = player.Text.Trim();
        if (token != null && (server != address || roomId != requestedRoom || playerId != requestedPlayer))
        {
            notice.Text = "Leave the current room before using a different address, room or player name.";
            return;
        }
        await BeginRoomActionAsync();
        try
        {
            using HttpResponseMessage response = await client.PostAsJsonAsync(new Uri(address, "bbads/join"),
                new { roomId = requestedRoom, playerId = requestedPlayer, resumeToken = token });
            JoinReply join = await response.Content.ReadFromJsonAsync<JoinReply>(Json);
            if (join?.Accepted != true || string.IsNullOrEmpty(join.Token))
            {
                notice.Text = join?.Reason ?? $"Could not join (HTTP {(int)response.StatusCode}).";
                return;
            }
            session++;
            local = null;
            server = address;
            roomId = requestedRoom;
            playerId = requestedPlayer;
            token = join.Token;
            seat = join.Seat;
            untilPoll = 0;
            remoteStarted = false;
            lastSnapshot = null;
            pending.Clear();
            notice.Text = $"Joined {roomId}, seat {seat + 1}. Waiting for the room snapshot.";
        }
        catch (Exception error) { notice.Text = error.Message; }
        finally { EndRoomAction(); }
    }

    private async Task UpdateRemoteAsync()
    {
        if (token == null || roomAction || !requests.Wait(0)) return;
        int generation = session;
        try
        {
            if (pending.Count > 0)
            {
                PvpFrameControls input = pending.Dequeue();
                using HttpResponseMessage applied = await client.PostAsJsonAsync(new Uri(server, "bbads/input"), new
                {
                    roomId, token, buttons = input.Buttons, x = input.MoveX, y = input.MoveY
                });
                applied.EnsureSuccessStatusCode();
                ActionReply reply = await applied.Content.ReadFromJsonAsync<ActionReply>(Json);
                if (reply?.Accepted != true) throw new InvalidOperationException(reply?.Reason ?? "The room rejected the input.");
            }
            string route = $"bbads/room/{Uri.EscapeDataString(roomId)}?token={Uri.EscapeDataString(token)}";
            RemoteState snapshot = await client.GetFromJsonAsync<RemoteState>(new Uri(server, route), Json);
            if (generation != session || snapshot == null) return;
            remoteStarted = snapshot.Started;
            lastSnapshot = snapshot;
            DrawState(snapshot.Phase, snapshot.CountdownTicksRemaining, snapshot.Result?.Winner, snapshot.PlayerOne, snapshot.PlayerTwo, snapshot.BBadsLane);
            notice.Text = snapshot.Started ? $"Online room {roomId}  ·  Seat {seat + 1}" : "Waiting for the second player. You can add a bot.";
        }
        catch (Exception error) { if (generation == session) notice.Text = error.Message; }
        finally { untilPoll = 0.15; requests.Release(); }
    }

    private async Task AddBotAsync()
    {
        if (token == null || roomAction) return;
        await BeginRoomActionAsync();
        try
        {
            using HttpResponseMessage response = await client.PostAsJsonAsync(new Uri(server, "bbads/bot"), new { roomId, token, difficulty = SelectedDifficulty.ToString() });
            response.EnsureSuccessStatusCode();
            ActionReply reply = await response.Content.ReadFromJsonAsync<ActionReply>(Json);
            if (reply?.Accepted != true) throw new InvalidOperationException(reply?.Reason ?? "The room declined the bot.");
            untilPoll = 0;
        }
        catch (Exception error) { notice.Text = error.Message; }
        finally { EndRoomAction(); }
    }

    private async Task LeaveAsync()
    {
        if (roomAction) return;
        await BeginRoomActionAsync();
        session++;
        try
        {
            if (token != null)
            {
                using HttpResponseMessage _ = await client.PostAsJsonAsync(new Uri(server, "bbads/leave"), new { roomId, token });
            }
        }
        catch (Exception error) { GD.PushWarning(error.Message); }
        finally
        {
            token = null;
            playerId = null;
            remoteStarted = false;
            lastSnapshot = null;
            pending.Clear();
            EndRoomAction();
            StartLocal();
            Left?.Invoke();
        }
    }

    private Task BeginRoomActionAsync()
    {
        // Stop new polls immediately. A click during a snapshot request waits for that request to finish.
        roomAction = true;
        RefreshRoomActions();
        return requests.WaitAsync();
    }

    private void EndRoomAction()
    {
        requests.Release();
        roomAction = false;
        RefreshRoomActions();
    }

    private void RefreshRoomActions()
    {
        practice.Disabled = roomAction || token != null;
        joinRoom.Disabled = roomAction;
        leaveRoom.Disabled = roomAction;
        backfill.Disabled = roomAction || token == null || remoteStarted || lastSnapshot?.Phase == BBadsPvpPhase.Finished;
    }

    private void DrawLocal()
    {
        PvpNetworkSnapshot snapshot = local.Snapshot;
        DrawState(snapshot.Phase ?? BBadsPvpPhase.Preparing, snapshot.CountdownTicksRemaining, snapshot.Result?.Winner,
            LocalPlayer(snapshot.PlayerOne), LocalPlayer(snapshot.PlayerTwo), snapshot.BBadsLane);
    }

    private static WirePlayer LocalPlayer(PvpNetworkPlayerState player) => new WirePlayer
    {
        Health = player.Health,
        Backpack = new WireBackpack
        {
            Ready = player.Backpack.Ready,
            Placements = player.Backpack.Placements.Select(item => new WirePlacement { Item = item.Item, X = item.X, Z = item.Z }).ToArray()
        }
    };

    private void DrawState(BBadsPvpPhase phase, int countdown, int? winner, WirePlayer one, WirePlayer two, BBadsLaneState state)
    {
        status.Text = phase switch
        {
            BBadsPvpPhase.Countdown => $"Battle in {Math.Ceiling(countdown / 60.0)}…",
            BBadsPvpPhase.Finished => winner == null || winner < 0 ? "Draw" : winner == seat ? "Victory" : "Defeat",
            _ => phase.ToString()
        };
        lane.SetState(one?.Health ?? 0, two?.Health ?? 0, state);
        DrawBoard(0, one, phase);
        DrawBoard(1, two, phase);
        ready.Disabled = phase != BBadsPvpPhase.Preparing || (seat == 0 ? one : two)?.Backpack?.Ready == true;
        RefreshRoomActions();
    }

    private void DrawBoard(int side, WirePlayer state, BBadsPvpPhase phase)
    {
        bool locked = state?.Backpack?.Ready == true;
        headings[side].Text = $"{(side == seat ? "Your bag" : "Opponent bag")}  ·  Base {state?.Health ?? 0:0}  ·  {(locked ? "Ready" : "Preparing")}";
        for (int i = 0; i < 8; i++)
        {
            cells[side][i].Text = "·";
            cells[side][i].Disabled = side != seat || locked || phase != BBadsPvpPhase.Preparing;
        }
        foreach (WirePlacement item in state?.Backpack?.Placements ?? Array.Empty<WirePlacement>())
        {
            Mark(item.X, item.Z);
            if (item.Item == BBadsPvpItem.Cat)
            {
                Mark(item.X + 1, item.Z);
                Mark(item.X + 1, item.Z + 1);
            }
            else Mark(item.X, item.Z + 1);

            void Mark(int x, int y)
            {
                if (0 <= x && x < 4 && 0 <= y && y < 2)
                    cells[side][(1 - y) * 4 + x].Text = item.Item == BBadsPvpItem.Cat ? "Cat" : "Fish";
            }
        }
    }

    private static Button AddButton(Control parent, string text, Action pressed)
    {
        var button = new Button { Text = text };
        button.Pressed += pressed;
        parent.AddChild(button);
        return button;
    }

    private static LineEdit Input(Control parent, string label, string value, float width)
    {
        var input = new LineEdit { PlaceholderText = label, Text = value, CustomMinimumSize = new Vector2(width, 28) };
        parent.AddChild(input);
        return input;
    }

    public override void _ExitTree() => client.Dispose();

    private sealed class JoinReply
    {
        public bool Accepted { get; set; }
        public string Reason { get; set; }
        public string Token { get; set; }
        public int Seat { get; set; }
    }

    private sealed class ActionReply
    {
        public bool Accepted { get; set; }
        public string Reason { get; set; }
    }

    private sealed class RemoteState
    {
        public bool Started { get; set; }
        public int Tick { get; set; }
        public BBadsPvpPhase Phase { get; set; }
        public int CountdownTicksRemaining { get; set; }
        public WireResult Result { get; set; }
        public WirePlayer PlayerOne { get; set; }
        public WirePlayer PlayerTwo { get; set; }
        public BBadsLaneState BBadsLane { get; set; }
    }

    private sealed class WireResult { public int Winner { get; set; } }
    private sealed class WirePlayer
    {
        public float Health { get; set; }
        public WireBackpack Backpack { get; set; }
    }
    private sealed class WireBackpack
    {
        public bool Ready { get; set; }
        public WirePlacement[] Placements { get; set; }
    }
    private sealed class WirePlacement
    {
        public BBadsPvpItem Item { get; set; }
        public int X { get; set; }
        public int Z { get; set; }
    }
}
