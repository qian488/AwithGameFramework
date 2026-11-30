using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using AwithGameFrame.Core.Events;
using AwithGameFrame.Extensions.GameSave;
using AwithGameFrame.Foundation.DataPersistence;
using AwithGameFrame.Gameplay.Input;
using Test.Domain.Combat;

namespace Test.Application.Combat
{
    public enum RaidPhase { Lobby, Fighting, Paused, WaitingForDevices, Result }

    public sealed class RaidContent
    {
        private RaidContent(CombatMap map, RaidBalance balance, string configurationHash)
        { Map = map; Balance = balance; ConfigurationHash = configurationHash; }

        public CombatMap Map { get; }
        public RaidBalance Balance { get; }
        public string ConfigurationHash { get; }

        public static async Task<RaidContent> LoadAsync(InstalledContract installed = null, int? playerPosture = null)
        {
            using var stream = typeof(RaidContent).Assembly.GetManifestResourceStream("Test.RainPass.Coop.json") ??
                throw new InvalidDataException("Missing Rain Pass coop configuration.");
            using var bytes = new MemoryStream();
            await stream.CopyToAsync(bytes).ConfigureAwait(false);
            var data = await new JsonSerializer().DeserializeAsync<Configuration>(bytes.ToArray()).ConfigureAwait(false);
            if (data == null) throw new InvalidDataException("Missing Rain Pass coop settings.");
            var map = installed?.Boss.Route;
            string hash = installed?.ConfigurationHash;
            if (map == null)
            {
                var catalog = await MapBossCatalog.LoadAsync().ConfigureAwait(false);
                hash = catalog.ConfigurationHash;
                map = catalog.FirstOrDefault(option => option.Id == data.BossId)?.Route;
                if (map?.Id != CombatMapId.CedarGrove)
                    throw new InvalidDataException("The Cedar Grove co-op boss is unavailable.");
            }
            var boss = map.Boss;
            return new RaidContent(map, new RaidBalance(data.PlayerHealth, playerPosture ?? data.PlayerPosture, boss.Health,
                boss.Posture, boss.Speed, boss.Cooldown, data.RescueWindowTicks, data.RescueHoldTicks,
                data.RescueReach, data.RescuedHealth, boss.Moves(0, boss.Health), boss.Moves(1, boss.Health), boss.Moves(0, 1)), hash);
        }

        private sealed class Configuration
        {
            public int BossId { get; set; }
            public int PlayerHealth { get; set; }
            public int PlayerPosture { get; set; }
            public int RescueWindowTicks { get; set; }
            public int RescueHoldTicks { get; set; }
            public float RescueReach { get; set; }
            public int RescuedHealth { get; set; }
        }
    }

    public sealed class RaidSession : IDisposable
    {
        private static readonly string[] Actions = { "x", "y", "attack", "guard", "dodge", "rescue" };
        private static readonly string[] Seats = { "raid-sword", "raid-bow" };
        private readonly int[] devices = new int[2];
        private readonly bool[] ready = new bool[2];
        private readonly Dictionary<string, float> frame = new Dictionary<string, float>(12);
        private readonly SeatActions[] actions = { new SeatActions(), new SeatActions() };
        private readonly InputService input;
        private readonly IDisposable subscription;
        private readonly VersionedSaveService<Record> saves;
        private RaidBalance rules;
        private RaidState initial;
        private double time;
        private RaidPhase resumePhase;
        private bool focused = true;

        public RaidSession(RaidBalance rules, string saveDirectory, EventBus events)
        {
            this.rules = rules;
            saves = new VersionedSaveService<Record>(saveDirectory, new JsonSerializer(), 1);
            input = new InputService(events);
            subscription = events.Subscribe<InputActionEvent>(Receive);
            foreach (string seat in Seats)
            {
                var context = input.CreateContext(seat);
                foreach (string action in Actions) context.Bind(action, Control(seat, action), deadZone: .15f);
            }
            State = initial = RaidRules.Start(rules);
        }

        public RaidState State { get; private set; }
        public RaidPhase Phase { get; private set; }
        public bool AwaitingNeutral { get; private set; }
        public int? BestTicks { get; private set; }
        public event Action<RaidState> Stepped;
        public int Device(int seat) => devices[seat];
        public bool Ready(int seat) => ready[seat];

        public FighterView View(int actor)
        {
            RaidActor value = actor == 2 ? State.Boss : State.Player(actor);
            var move = value.Move;
            var phase = value.Phase;
            float progress = phase switch
            {
                AttackPhase.Windup => (float)value.Elapsed / move.Windup,
                AttackPhase.Active => (float)(value.Elapsed - move.Windup) / move.Active,
                AttackPhase.Recovery => (float)(value.Elapsed - move.Windup - move.Active) / move.Recovery,
                _ => 0
            };
            return new FighterView(value.Vitality, actor == 2 ? rules.BossHealth : rules.Health,
                actor == 2 ? rules.BossPosture : rules.Posture, new Vector3(value.Facing.X, 0, value.Facing.Y),
                phase, progress, value.Guarding, State.Tick < value.DodgeUntil, value.Moving, 0,
                value.Vitality.Broken(State.Tick), move.Arc);
        }

        public async Task OpenAsync()
        {
            var record = await saves.LoadAsync(1);
            if (record.Status == SaveLoadStatus.NotFound) return;
            if (record.Data == null || record.Data.Ticks <= 0) throw new InvalidDataException("Invalid Rain Pass coop best time.");
            BestTicks = record.Data.Ticks;
        }

        public int Claim(int deviceId)
        {
            if (deviceId <= 0 || Array.IndexOf(devices, deviceId) >= 0) return -1;
            if (Phase != RaidPhase.Lobby && Phase != RaidPhase.WaitingForDevices && Phase != RaidPhase.Result) return -1;
            int seat = Array.IndexOf(devices, 0);
            if (seat < 0) return -1;
            devices[seat] = deviceId;
            return seat;
        }

        public void Prepare(RaidBalance balance, RaidState start, bool preserveReadiness = false)
        {
            if (Phase is not (RaidPhase.Lobby or RaidPhase.Result))
                throw new InvalidOperationException("Finish the current raid before preparing another.");
            rules = balance;
            initial = State = start;
            if (!preserveReadiness) ResetLobby();
        }

        public void ResetLobby()
        {
            Phase = RaidPhase.Lobby;
            Array.Clear(ready, 0, ready.Length);
            ClearInput();
        }

        public bool ToggleReady(int seat, bool startWhenReady = true)
        {
            if (Phase != RaidPhase.Lobby || devices[seat] == 0) return false;
            ready[seat] = !ready[seat];
            if (startWhenReady && ready[0] && ready[1]) StartRound();
            return true;
        }

        public bool StartReadyRound()
        {
            if (Phase != RaidPhase.Lobby || !ready[0] || !ready[1]) return false;
            StartRound();
            return true;
        }

        public bool Release(int seat)
        {
            if (Phase != RaidPhase.Lobby || devices[seat] == 0) return false;
            LoseDevice(devices[seat]);
            return true;
        }

        public void LoseDevice(int deviceId)
        {
            if (deviceId <= 0) return;
            int seat = Array.IndexOf(devices, deviceId);
            if (seat < 0) return;
            devices[seat] = 0;
            ready[seat] = false;
            if (Phase != RaidPhase.Fighting && Phase != RaidPhase.Paused) return;
            resumePhase = Phase;
            Phase = RaidPhase.WaitingForDevices;
            ClearInput();
        }

        public void SetFocus(bool active)
        {
            if (focused == active) return;
            focused = active;
            input.SetFocused(active).ThrowIfFailed();
            if (!active) ClearInput();
        }

        public void TogglePause()
        {
            if (Phase == RaidPhase.Fighting)
            {
                Phase = RaidPhase.Paused;
                ClearInput();
            }
            else if (Phase == RaidPhase.Paused)
            {
                Phase = RaidPhase.Fighting;
                ClearInput();
            }
        }

        public bool Retry()
        {
            if (Phase != RaidPhase.Result || devices[0] == 0 || devices[1] == 0) return false;
            StartRound();
            return true;
        }

        public void Advance(double seconds, RaidInput first, RaidInput second, bool neutral)
        {
            if (!focused || Phase == RaidPhase.Lobby || Phase == RaidPhase.Paused || Phase == RaidPhase.Result) return;
            if (Phase == RaidPhase.WaitingForDevices)
            {
                if (devices[0] == 0 || devices[1] == 0 || !neutral) return;
                Phase = resumePhase;
                if (Phase == RaidPhase.Paused) return;
            }
            if (AwaitingNeutral)
            {
                if (!neutral) return;
                AwaitingNeutral = false;
                return;
            }
            Sample(0, first);
            Sample(1, second);
            input.ProcessFrame(frame).ThrowIfFailed();
            time += Math.Clamp(seconds, 0, .1);
            const double step = 1.0 / RaidRules.StepsPerSecond;
            while (time >= step)
            {
                time -= step;
                State = RaidRules.Step(rules, State, actions[0].Consume(), actions[1].Consume());
                Stepped?.Invoke(State);
                if (State.Outcome == RaidOutcome.Fighting) continue;
                Phase = RaidPhase.Result;
                ClearInput();
                break;
            }
        }

        public async Task SaveVictoryAsync()
        {
            if (State.Outcome != RaidOutcome.Victory || State.Tick >= (BestTicks ?? int.MaxValue)) return;
            var record = new Record { Ticks = State.Tick };
            await saves.SaveAsync(1, record, "Rain Pass coop best time");
            BestTicks = record.Ticks;
        }

        public void Dispose()
        {
            input.Dispose();
            subscription.Dispose();
            Array.Clear(devices, 0, devices.Length);
        }

        private void StartRound()
        {
            State = initial;
            Phase = RaidPhase.Fighting;
            ClearInput();
        }

        private void ClearInput()
        {
            input.SetEnabled(false).ThrowIfFailed();
            input.SetEnabled(true).ThrowIfFailed();
            foreach (SeatActions seat in actions) seat.Reset();
            time = 0;
            AwaitingNeutral = true;
        }

        private void Sample(int seat, RaidInput sample)
        {
            string id = Seats[seat];
            frame[Control(id, "x")] = sample.Move.X;
            frame[Control(id, "y")] = sample.Move.Y;
            frame[Control(id, "attack")] = sample.Attack ? 1 : 0;
            frame[Control(id, "guard")] = sample.Guard ? 1 : 0;
            frame[Control(id, "dodge")] = sample.Dodge ? 1 : 0;
            frame[Control(id, "rescue")] = sample.Rescue ? 1 : 0;
        }

        private void Receive(InputActionEvent action)
        {
            int seat = Array.IndexOf(Seats, action.ContextId);
            if (seat < 0) return;
            var state = actions[seat];
            switch (action.Action)
            {
                case "x": state.X = action.Value; break;
                case "y": state.Y = action.Value; break;
                case "attack": state.Attack |= action.Phase == InputActionPhase.Pressed; break;
                case "guard": state.Guard = action.Value != 0; break;
                case "dodge": state.Dodge |= action.Phase == InputActionPhase.Pressed; break;
                case "rescue": state.Rescue = action.Value != 0; break;
            }
        }

        private static string Control(string seat, string action) => seat + "/" + action;

        private sealed class Record { public int Ticks { get; set; } }

        private sealed class SeatActions
        {
            public float X, Y;
            public bool Attack, Guard, Dodge, Rescue;

            public RaidInput Consume()
            {
                var result = new RaidInput(new Vector2(X, Y), Attack, Guard, Dodge, Rescue);
                Attack = Dodge = false;
                return result;
            }

            public void Reset() { X = Y = 0; Attack = Guard = Dodge = Rescue = false; }
        }
    }
}
