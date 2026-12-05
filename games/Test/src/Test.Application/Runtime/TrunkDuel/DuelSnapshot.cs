using System;
using System.Collections.Generic;
using System.Linq;
using Test.Domain.TrunkDuel;

namespace Test.Application.TrunkDuel
{
    public enum DuelCommandKind { Summon = 1, Merge, Ready, Sell, ChooseBlessing }

    public readonly struct DuelCommand
    {
        public DuelCommand(DuelCommandKind kind, int source = -1, int target = -1)
        {
            Kind = kind;
            Source = source;
            Target = target;
        }

        public DuelCommandKind Kind { get; }
        public int Source { get; }
        public int Target { get; }
    }

    public sealed class DuelSeatSnapshot
    {
        public DuelSeatSnapshot(int food, int life, bool ready, IReadOnlyList<DuelPiece> cells,
            IReadOnlyList<DuelBlessing> blessingOffers = null, DuelBlessing blessing = null)
        {
            Food = food;
            Life = life;
            Ready = ready;
            Cells = Array.AsReadOnly(cells.ToArray());
            BlessingOffers = blessingOffers == null || blessingOffers.Count == 0
                ? Array.Empty<DuelBlessing>() : Array.AsReadOnly(blessingOffers.ToArray());
            Blessing = blessing;
        }

        public int Food { get; }
        public int Life { get; }
        public bool Ready { get; }
        public IReadOnlyList<DuelPiece> Cells { get; }
        public IReadOnlyList<DuelBlessing> BlessingOffers { get; }
        public DuelBlessing Blessing { get; }
    }

    public sealed class DuelFighterSnapshot
    {
        public DuelFighterSnapshot(int id, int seat, int heroId, int x, int y, int health, int maxHealth,
            int stars, int lastAttackTick, int lastSkillTick, int targetId)
        {
            Id = id;
            Seat = seat;
            HeroId = heroId;
            X = x;
            Y = y;
            Health = health;
            MaxHealth = maxHealth;
            Stars = stars;
            LastAttackTick = lastAttackTick;
            LastSkillTick = lastSkillTick;
            TargetId = targetId;
        }

        internal DuelFighterSnapshot(DuelFighter fighter) : this(fighter.Id, fighter.Seat, fighter.HeroId,
            fighter.X, fighter.Y, fighter.Health, fighter.MaxHealth, fighter.Stars, fighter.LastAttackTick,
            fighter.LastSkillTick, fighter.TargetId) { }

        public int Id { get; }
        public int Seat { get; }
        public int HeroId { get; }
        public int X { get; }
        public int Y { get; }
        public int Health { get; }
        public int MaxHealth { get; }
        public int Stars { get; }
        public int LastAttackTick { get; }
        public int LastSkillTick { get; }
        public int TargetId { get; }
    }

    public sealed class DuelSnapshot
    {
        public DuelSnapshot(DuelPhase phase, int round, int remainingTicks, int roundWinner, int winner,
            int forfeitedSeat, int fightTick, IReadOnlyList<DuelSeatSnapshot> seats,
            IReadOnlyList<DuelFighterSnapshot> fighters)
        {
            if (seats == null || seats.Count != 2 || seats[0] == null || seats[1] == null)
                throw new ArgumentException("Two seat snapshots are required.", nameof(seats));
            Phase = phase;
            Round = round;
            RemainingTicks = remainingTicks;
            RoundWinner = roundWinner;
            Winner = winner;
            ForfeitedSeat = forfeitedSeat;
            FightTick = fightTick;
            Seats = Array.AsReadOnly(seats.ToArray());
            Fighters = Array.AsReadOnly(fighters.ToArray());
        }

        public DuelPhase Phase { get; }
        public int Round { get; }
        public int RemainingTicks { get; }
        public int RoundWinner { get; }
        public int Winner { get; }
        public int ForfeitedSeat { get; }
        public int FightTick { get; }
        public IReadOnlyList<DuelSeatSnapshot> Seats { get; }
        public IReadOnlyList<DuelFighterSnapshot> Fighters { get; }
    }
}
