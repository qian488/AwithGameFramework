using System;
using System.Collections.Generic;
using TrunkDuel.Domain.TrunkDuel;

namespace TrunkDuel.Application.TrunkDuel
{
    public enum DuelPhase { Preparing, Fighting, RoundResult, Finished, WaitingForOpponent }

    public sealed class DuelSession
    {
        public const int TicksPerSecond = 10;
        internal const int RoundResultTicks = 15;
        private const uint OpponentSeedMask = 0x9e3779b9u;
        private readonly bool versusHuman;
        private readonly bool fixedOpponent;
        private readonly bool grantOpeningFood;
        private readonly uint seed;
        private readonly Func<int, int, int, DuelFighterStats> statsAtTick;
        private readonly bool[] ready = new bool[2];
        private readonly DuelBlessing[][] blessingOffers = { Array.Empty<DuelBlessing>(), Array.Empty<DuelBlessing>() };

        public DuelSession(DuelRules rules, uint seed) : this(rules, seed, false) { }

        public DuelSession(DuelRules rules, uint seed, bool versusHuman) : this(rules, seed, versusHuman, null) { }

        public DuelSession(DuelRules rules, uint seed, IReadOnlyList<DuelHero> playerRoster)
            : this(rules, seed, false, null, playerRoster) { }

        internal DuelSession(DuelRules rules, uint seed, bool versusHuman, DuelTrial trial,
            IReadOnlyList<DuelHero> playerRoster = null)
            : this(rules, seed, versusHuman, new DuelBoard(rules, seed, playerRoster),
                CreateOpponent(rules, seed, trial), trial?.OpponentLife, null, true)
        {
        }

        internal DuelSession(DuelRules rules, uint seed, DuelBoard player, DuelBoard opponent,
            Func<int, int, int, DuelFighterStats> statsAtTick, bool grantOpeningFood = true)
            : this(rules, seed, false, player, opponent, 1, statsAtTick, grantOpeningFood)
        {
        }

        private DuelSession(DuelRules rules, uint seed, bool versusHuman, DuelBoard player,
            DuelBoard opponent, int? opponentLife, Func<int, int, int, DuelFighterStats> statsAtTick,
            bool grantOpeningFood)
        {
            Rules = rules ?? throw new ArgumentNullException(nameof(rules));
            this.versusHuman = versusHuman;
            this.seed = seed;
            this.statsAtTick = statsAtTick;
            this.grantOpeningFood = grantOpeningFood;
            Player = player;
            Opponent = opponent;
            PlayerLife = rules.MatchLife;
            OpponentLife = opponentLife ?? rules.MatchLife;
            fixedOpponent = opponentLife.HasValue;
            Phase = DuelPhase.WaitingForOpponent;
            if (!versusHuman) Start();
        }

        private static DuelBoard CreateOpponent(DuelRules rules, uint seed, DuelTrial trial)
        {
            var board = new DuelBoard(rules, seed ^ OpponentSeedMask);
            if (trial == null) return board;
            for (int i = 0; i < trial.EnemySlots.Count; i++)
                if (!board.TryPlaceStartingHero(trial.EnemySlots[i], trial.EnemyHeroes[i]))
                    throw new ArgumentException("The trial lineup cannot be placed on this board.", nameof(trial));
            return board;
        }

        public DuelRules Rules { get; }
        public DuelBoard Player { get; private set; }
        public DuelBoard Opponent { get; private set; }
        public DuelPhase Phase { get; private set; }
        public int Round { get; private set; }
        public int PlayerLife { get; private set; }
        public int OpponentLife { get; private set; }
        public int RemainingTicks { get; private set; }
        public int RoundWinner { get; private set; } = -1;
        public int Winner { get; private set; } = -1;
        public int ForfeitedSeat { get; private set; } = -1;
        public DuelFight Fight { get; private set; }

        public DuelBoard Board(int seat) => seat switch
        {
            0 => Player,
            1 => Opponent,
            _ => throw new ArgumentOutOfRangeException(nameof(seat))
        };

        public int Life(int seat) => seat switch
        {
            0 => PlayerLife,
            1 => OpponentLife,
            _ => throw new ArgumentOutOfRangeException(nameof(seat))
        };

        public bool IsReady(int seat) => (uint)seat < 2 && ready[seat];

        public bool TrySetRoster(int seat, IReadOnlyList<DuelHero> heroes)
        {
            if (Phase != DuelPhase.WaitingForOpponent || (uint)seat >= 2) return false;
            if (heroes == null) throw new ArgumentNullException(nameof(heroes));
            var board = new DuelBoard(Rules, seat == 0 ? seed : seed ^ OpponentSeedMask, heroes);
            if (seat == 0) Player = board;
            else Opponent = board;
            return true;
        }

        public bool Start()
        {
            if (Phase != DuelPhase.WaitingForOpponent) return false;
            BeginRound();
            return true;
        }

        public bool Apply(int seat, DuelCommand command) => command.Kind switch
        {
            DuelCommandKind.Summon => TrySummon(seat),
            DuelCommandKind.Merge => TryMerge(seat, command.Source, command.Target),
            DuelCommandKind.Ready => Ready(seat),
            DuelCommandKind.Sell => TrySell(seat, command.Source),
            DuelCommandKind.ChooseBlessing => TryChooseBlessing(seat, command.Source),
            _ => false
        };

        public bool TrySummon() => TrySummon(0);
        public bool TrySummon(int seat) => CanPrepare(seat) && Board(seat).TrySummon();

        public bool TryMerge(int source, int target) => TryMerge(0, source, target);
        public bool TryMerge(int seat, int source, int target) => CanPrepare(seat) && Board(seat).TryMerge(source, target);

        public bool TrySell(int slot) => TrySell(0, slot);
        public bool TrySell(int seat, int slot) => CanPrepare(seat) && Board(seat).TrySell(slot);

        public bool TryChooseBlessing(int blessingId) => TryChooseBlessing(0, blessingId);

        public bool TryChooseBlessing(int seat, int blessingId) =>
            CanPrepare(seat) && ApplyOfferedBlessing(seat, blessingId);

        public bool Ready() => Ready(0);

        public bool Ready(int seat)
        {
            if (!CanPrepare(seat)) return false;
            ready[seat] = true;
            if (ready[0] && ready[1]) BeginFight();
            return true;
        }

        public bool Forfeit(int seat)
        {
            if (!versusHuman || (uint)seat >= 2 || Phase == DuelPhase.WaitingForOpponent || Phase == DuelPhase.Finished)
                return false;
            ForfeitedSeat = seat;
            Winner = 1 - seat;
            Phase = DuelPhase.Finished;
            RemainingTicks = 0;
            return true;
        }

        public DuelSnapshot Capture()
        {
            var seats = new[]
            {
                CaptureSeat(0),
                CaptureSeat(1)
            };
            var fighters = new DuelFighterSnapshot[Fight?.Fighters.Count ?? 0];
            for (int i = 0; i < fighters.Length; i++) fighters[i] = new DuelFighterSnapshot(Fight.Fighters[i]);
            return new DuelSnapshot(Phase, Round, RemainingTicks, RoundWinner, Winner, ForfeitedSeat,
                Fight?.Tick ?? 0, seats, fighters, Fight?.LastTickEvents);
        }

        private DuelSeatSnapshot CaptureSeat(int seat)
        {
            DuelBoard board = Board(seat);
            var offers = CanPrepare(seat) && board.Blessing == null ? blessingOffers[seat] : null;
            return new DuelSeatSnapshot(board.Food, Life(seat), ready[seat], board.Cells, offers, board.Blessing);
        }

        private bool CanPrepare(int seat) => Phase == DuelPhase.Preparing && (uint)seat < 2 && !ready[seat];

        private void BeginFight()
        {
            Fight = new DuelFight(Rules, Player, Opponent, null, statsAtTick);
            Phase = DuelPhase.Fighting;
            RemainingTicks = Rules.BattleTicks;
            if (Fight.IsFinished) SettleRound();
        }

        public void Step()
        {
            switch (Phase)
            {
                case DuelPhase.Preparing:
                    if (--RemainingTicks == 0) BeginFight();
                    break;
                case DuelPhase.Fighting:
                    Fight.Step();
                    RemainingTicks = Rules.BattleTicks - Fight.Tick;
                    if (Fight.IsFinished) SettleRound();
                    break;
                case DuelPhase.RoundResult:
                    if (--RemainingTicks == 0) BeginRound();
                    break;
            }
        }

        private void BeginRound()
        {
            ++Round;
            Fight = null;
            RoundWinner = -1;
            blessingOffers[0] = Array.Empty<DuelBlessing>();
            blessingOffers[1] = Array.Empty<DuelBlessing>();
            Phase = DuelPhase.Preparing;
            RemainingTicks = Rules.PrepareTicks;
            if (Round > 1 || grantOpeningFood) Player.GrantFood(Rules.FoodPerRound);
            ready[0] = false;
            ready[1] = !versusHuman;
            if (fixedOpponent) return;
            Opponent.GrantFood(Rules.FoodPerRound);
            if (Round == Rules.BlessingRound)
            {
                blessingOffers[0] = DrawBlessings(0);
                blessingOffers[1] = DrawBlessings(1);
            }
            if (!versusHuman) PrepareOpponent();
        }

        private DuelBlessing[] DrawBlessings(int seat)
        {
            var pool = Rules.Blessings;
            if (pool.Count < 2) return Array.Empty<DuelBlessing>();

            // Keep the offers independent of the board's summon stream.
            uint value = unchecked(seed + OpponentSeedMask * (uint)(seat + 1));
            value ^= value >> 16;
            value = unchecked(value * 0x7feb352du);
            value ^= value >> 15;
            int first = (int)(value % (uint)pool.Count);
            int second = (int)((value / (uint)pool.Count) % (uint)(pool.Count - 1));
            if (second >= first) ++second;
            return new[] { pool[first], pool[second] };
        }

        private bool ApplyOfferedBlessing(int seat, int blessingId)
        {
            foreach (DuelBlessing offer in blessingOffers[seat])
                if (offer.Id == blessingId) return Board(seat).TryChooseBlessing(blessingId);
            return false;
        }

        private void PrepareOpponent()
        {
            if (blessingOffers[1].Length != 0) ApplyOfferedBlessing(1, blessingOffers[1][0].Id);
            int targetCount = Math.Min(2 + Round, Opponent.Cells.Count);
            for (int attempt = 0; attempt < targetCount; ++attempt)
            {
                if (!Opponent.TrySummon()) break;
            }

            int bestSource = -1;
            int bestTarget = -1;
            int bestSpread = -1;
            for (int source = 0; source < Opponent.Cells.Count; ++source)
            {
                for (int target = 0; target < Opponent.Cells.Count; ++target)
                {
                    if (!Opponent.CanMerge(source, target)) continue;
                    int spread = Opponent.PreviewMerge(source, target).Count;
                    if (spread <= bestSpread) continue;
                    bestSource = source;
                    bestTarget = target;
                    bestSpread = spread;
                }
            }
            if (bestSource >= 0)
                Opponent.TryMerge(bestSource, bestTarget);
            else
                RecycleOpponentSlot();
        }

        private void RecycleOpponentSlot()
        {
            int weakest = -1;
            for (int slot = 0; slot < Opponent.Cells.Count; ++slot)
            {
                DuelPiece piece = Opponent.Cells[slot];
                if (piece == null) return;
                if (piece.Stars == 1 && (weakest < 0 || piece.Level < Opponent.Cells[weakest].Level))
                    weakest = slot;
            }
            if (weakest < 0 || (long)Opponent.Food + DuelBoard.SellFood(Opponent.Cells[weakest]) < Rules.SummonCost) return;
            if (Opponent.TrySell(weakest)) Opponent.TrySummon();
        }

        private void SettleRound()
        {
            RoundWinner = Fight.Winner;
            if (RoundWinner == 0) --OpponentLife;
            if (RoundWinner == 1) --PlayerLife;

            if (PlayerLife == 0 || OpponentLife == 0 || Round == Rules.MaxRounds)
            {
                Winner = fixedOpponent ? (OpponentLife == 0 ? 0 : 1) : (PlayerLife > OpponentLife ? 0 : PlayerLife < OpponentLife ? 1 : -1);
                Phase = DuelPhase.Finished;
                RemainingTicks = 0;
                return;
            }

            Phase = DuelPhase.RoundResult;
            RemainingTicks = RoundResultTicks;
        }
    }
}
