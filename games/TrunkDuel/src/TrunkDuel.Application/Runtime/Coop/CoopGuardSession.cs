using System;
using System.Collections.Generic;
using System.Linq;
using TrunkDuel.Application.TrunkDuel;
using TrunkDuel.Domain.TrunkDuel;

namespace TrunkDuel.Application.Coop
{
    public enum CoopGuardPhase { Waiting, Preparing, Fighting, Finished }
    public enum CoopGuardOutcome { None, Victory, Defeat, Abandoned }

    public sealed class CoopGuardStage
    {
        private readonly int[][] waves;
        public CoopGuardStage(string id, IEnumerable<int[]> enemySlots, DuelRules rules)
        {
            Id = !string.IsNullOrWhiteSpace(id) ? id : throw new ArgumentException("A stage ID is required.", nameof(id));
            Rules = rules ?? throw new ArgumentNullException(nameof(rules));
            if (enemySlots == null) throw new ArgumentNullException(nameof(enemySlots));
            waves = enemySlots.Select(slots =>
            {
                if (slots == null || slots.Length == 0 || slots.Length > rules.Columns * rules.Rows ||
                    !slots.Any(hero => hero > 0) || slots.Any(hero => hero != 0 && !rules.Heroes.Any(entry => entry.Id == hero)))
                    throw new ArgumentException("A wave must specify a nonempty valid enemy board.", nameof(enemySlots));
                return (int[])slots.Clone();
            }).ToArray();
            if (waves.Length != 2) throw new ArgumentException("A stage requires two enemy waves.", nameof(enemySlots));
        }

        public string Id { get; }
        public DuelRules Rules { get; }
        public int WaveCount => waves.Length;

        internal DuelBoard Enemy(int index, uint seed)
        {
            var board = new DuelBoard(Rules, seed);
            for (int slot = 0; slot < waves[index].Length; slot++)
                if (waves[index][slot] != 0) board.TryPlaceStartingHero(slot, waves[index][slot]);
            return board;
        }
    }

    public sealed class CoopGuardSnapshot
    {
        public string Stage { get; set; }
        public CoopGuardPhase Phase { get; set; }
        public CoopGuardOutcome Outcome { get; set; }
        public int Wave { get; set; }
        public int RemainingTicks { get; set; }
        public int FightTick { get; set; }
        public IReadOnlyList<DuelSeatSnapshot> Seats { get; set; }
        public IReadOnlyList<DuelFighterSnapshot> Fighters { get; set; }
    }

    public sealed class CoopGuardSession
    {
        private readonly CoopGuardStage stage;
        private readonly uint seed;
        private readonly DuelBoard[] players;
        private readonly bool[] ready = new bool[2];
        private DuelBoard enemy;
        private DuelFight fight;

        public CoopGuardSession(CoopGuardStage stage, uint seed)
        {
            this.stage = stage ?? throw new ArgumentNullException(nameof(stage));
            this.seed = seed;
            players = new[] { new DuelBoard(stage.Rules, seed), new DuelBoard(stage.Rules, seed ^ 0x9e3779b9u) };
            enemy = stage.Enemy(0, seed);
        }

        public CoopGuardPhase Phase { get; private set; }
        public CoopGuardOutcome Outcome { get; private set; }
        public int Wave { get; private set; }
        public int RemainingTicks { get; private set; }

        public void Start()
        {
            if (Phase != CoopGuardPhase.Waiting) throw new InvalidOperationException("The room has already started.");
            PrepareWave();
        }

        public bool Apply(int seat, DuelCommand command)
        {
            if (Phase != CoopGuardPhase.Preparing || (uint)seat >= players.Length || ready[seat]) return false;
            return command.Kind switch
            {
                DuelCommandKind.Summon => players[seat].TrySummon(),
                DuelCommandKind.Merge => players[seat].TryMerge(command.Source, command.Target),
                DuelCommandKind.Sell => players[seat].TrySell(command.Source),
                DuelCommandKind.Ready => Ready(seat),
                _ => false
            };
        }

        public void Step()
        {
            if (Phase == CoopGuardPhase.Preparing)
            {
                if (--RemainingTicks == 0) Finish(CoopGuardOutcome.Defeat);
                return;
            }
            if (Phase != CoopGuardPhase.Fighting) return;
            fight.Step();
            RemainingTicks = Math.Max(0, stage.Rules.BattleTicks - fight.Tick);
            SettleWave();
        }

        public void Abandon()
        {
            if (Phase != CoopGuardPhase.Finished) Finish(CoopGuardOutcome.Abandoned);
        }

        public CoopGuardSnapshot Capture() => new CoopGuardSnapshot
        {
            Stage = stage.Id,
            Phase = Phase,
            Outcome = Outcome,
            Wave = Wave,
            RemainingTicks = RemainingTicks,
            FightTick = fight?.Tick ?? 0,
            Seats = new[]
            {
                new DuelSeatSnapshot(players[0].Food, 0, ready[0], players[0].Cells),
                new DuelSeatSnapshot(players[1].Food, 0, ready[1], players[1].Cells),
                new DuelSeatSnapshot(0, 0, true, enemy.Cells)
            },
            Fighters = fight?.Fighters.Select(unit => new DuelFighterSnapshot(unit)).ToArray() ?? Array.Empty<DuelFighterSnapshot>()
        };

        private bool Ready(int seat)
        {
            ready[seat] = true;
            if (!ready[0] || !ready[1]) return true;
            Phase = CoopGuardPhase.Fighting;
            RemainingTicks = stage.Rules.BattleTicks;
            fight = new DuelFight(stage.Rules, players[0], enemy, players[1]);
            SettleWave();
            return true;
        }

        private void SettleWave()
        {
            if (!fight.IsFinished) return;
            if (fight.Winner != 0) Finish(CoopGuardOutcome.Defeat);
            else if (Wave == stage.WaveCount) Finish(CoopGuardOutcome.Victory);
            else PrepareWave();
        }

        private void PrepareWave()
        {
            Wave++;
            Phase = CoopGuardPhase.Preparing;
            RemainingTicks = stage.Rules.PrepareTicks;
            enemy = stage.Enemy(Wave - 1, seed);
            fight = null;
            for (int seat = 0; seat < players.Length; seat++)
            {
                players[seat].GrantFood(stage.Rules.FoodPerRound);
                ready[seat] = false;
            }
        }

        private void Finish(CoopGuardOutcome result)
        {
            Outcome = result;
            Phase = CoopGuardPhase.Finished;
            RemainingTicks = 0;
        }
    }
}
