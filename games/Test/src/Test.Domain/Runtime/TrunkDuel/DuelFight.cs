using System;
using System.Collections.Generic;

namespace Test.Domain.TrunkDuel
{
    public sealed class DuelFighter
    {
        internal DuelFighter(int id, int seat, int x, int y, DuelPiece piece, DuelHero hero, DuelBlessing blessing)
        {
            Id = id;
            Seat = seat;
            X = x;
            Y = y;
            HeroId = piece.HeroId;
            Stars = piece.Stars;
            MaxHealth = Scale(hero.Health, Stars, piece.Level, 3, blessing?.BonusHealth ?? 0);
            Health = MaxHealth;
            Damage = Scale(hero.Damage, Stars, piece.Level, 2, blessing?.BonusDamage ?? 0);
            Range = hero.Range;
            SkillBonus = hero.SkillBonus;
        }

        public int Id { get; }
        public int Seat { get; }
        public int HeroId { get; }
        public int X { get; internal set; }
        public int Y { get; internal set; }
        public int Health { get; internal set; }
        public int MaxHealth { get; }
        public int Stars { get; }
        public int LastAttackTick { get; internal set; } = -1;
        public int LastSkillTick { get; internal set; } = -1;
        public int TargetId { get; internal set; } = -1;

        internal int Damage { get; }
        internal int Range { get; }
        internal int SkillBonus { get; }
        internal int AttackCount { get; set; }

        private static int Scale(int basis, int stars, int level, int stepDivisor, int bonus)
        {
            long progression = (long)stars - 1 + level - 1;
            return (int)Math.Min((long)basis + bonus + basis * progression / stepDivisor, int.MaxValue);
        }
    }

    public sealed class DuelFight
    {
        private const int AttackIntervalTicks = 5;
        private const int AttacksPerSkill = 3;
        private readonly DuelRules rules;
        private readonly DuelFighter[] fighters;
        private readonly bool[] occupied;
        private readonly int[] moveClaims;
        private readonly int[] destinations;
        private readonly long[] damage;
        private readonly int width;

        public DuelFight(DuelRules rules, DuelBoard player, DuelBoard opponent)
        {
            this.rules = rules ?? throw new ArgumentNullException(nameof(rules));
            if (player == null) throw new ArgumentNullException(nameof(player));
            if (opponent == null) throw new ArgumentNullException(nameof(opponent));
            if (player.Rules != rules || opponent.Rules != rules)
                throw new ArgumentException("The two boards must use the fight rules.");

            width = rules.Columns * 2;
            var lineup = new List<DuelFighter>();
            AddFighters(lineup, player, 0);
            AddFighters(lineup, opponent, 1);
            fighters = lineup.ToArray();
            Fighters = Array.AsReadOnly(fighters);
            occupied = new bool[width * rules.Rows];
            moveClaims = new int[occupied.Length];
            destinations = new int[fighters.Length];
            damage = new long[fighters.Length];
            ResolveOutcome();
        }

        public IReadOnlyList<DuelFighter> Fighters { get; }
        public int Tick { get; private set; }
        public bool IsFinished { get; private set; }
        public int Winner { get; private set; } = -1;

        public void Step()
        {
            if (IsFinished) return;

            Tick++;
            Array.Clear(occupied, 0, occupied.Length);
            Array.Clear(moveClaims, 0, moveClaims.Length);
            Array.Clear(damage, 0, damage.Length);
            foreach (DuelFighter fighter in fighters)
            {
                if (fighter.Health > 0) occupied[ToIndex(fighter.X, fighter.Y)] = true;
            }

            for (int index = 0; index < fighters.Length; index++)
            {
                destinations[index] = -1;
                DuelFighter fighter = fighters[index];
                if (fighter.Health == 0) continue;

                int targetIndex = FindTarget(fighter, out int distance);
                if (targetIndex < 0) continue;
                DuelFighter target = fighters[targetIndex];
                if (distance > fighter.Range)
                {
                    int next = FindStep(fighter, target);
                    if (next < 0) continue;
                    destinations[index] = next;
                    int claim = moveClaims[next];
                    int preferredSeat = Tick % 2;
                    if (claim == 0 || (fighter.Seat == preferredSeat && fighters[claim - 1].Seat != preferredSeat))
                        moveClaims[next] = index + 1;
                }
                else if (fighter.LastAttackTick < 0 || Tick - fighter.LastAttackTick >= AttackIntervalTicks)
                {
                    fighter.LastAttackTick = Tick;
                    fighter.TargetId = target.Id;
                    fighter.AttackCount++;
                    damage[targetIndex] += fighter.Damage;
                    if (fighter.SkillBonus > 0 && fighter.AttackCount % AttacksPerSkill == 0)
                    {
                        fighter.LastSkillTick = Tick;
                        damage[targetIndex] += fighter.SkillBonus;
                    }
                }
            }

            // Every unit decides from the same grid. Seat priority alternates for contested cells.
            for (int index = 0; index < fighters.Length; index++)
            {
                DuelFighter fighter = fighters[index];
                fighter.Health = (int)Math.Max(0, fighter.Health - damage[index]);
                int destination = destinations[index];
                if (fighter.Health > 0 && destination >= 0 && moveClaims[destination] == index + 1)
                {
                    fighter.X = destination % width;
                    fighter.Y = destination / width;
                }
            }
            ResolveOutcome();
        }

        private void AddFighters(List<DuelFighter> lineup, DuelBoard board, int seat)
        {
            for (int index = 0; index < board.Cells.Count; index++)
            {
                DuelPiece piece = board.Cells[index];
                if (piece == null) continue;
                int column = index % rules.Columns;
                int x = seat == 0 ? column : width - 1 - column;
                int id = seat * board.Cells.Count + index + 1;
                lineup.Add(new DuelFighter(id, seat, x, index / rules.Columns, piece, board.Hero(piece.HeroId), board.Blessing));
            }
        }

        private int FindTarget(DuelFighter fighter, out int distance)
        {
            int target = -1;
            distance = int.MaxValue;
            for (int index = 0; index < fighters.Length; index++)
            {
                DuelFighter candidate = fighters[index];
                if (candidate.Seat == fighter.Seat || candidate.Health == 0) continue;
                int candidateDistance = Math.Abs(candidate.X - fighter.X) + Math.Abs(candidate.Y - fighter.Y);
                if (candidateDistance >= distance) continue;
                target = index;
                distance = candidateDistance;
            }
            return target;
        }

        private int FindStep(DuelFighter fighter, DuelFighter target)
        {
            if (target.X != fighter.X)
            {
                int next = ToIndex(fighter.X + Math.Sign(target.X - fighter.X), fighter.Y);
                if (!occupied[next]) return next;
            }

            if (target.Y != fighter.Y)
            {
                int next = ToIndex(fighter.X, fighter.Y + Math.Sign(target.Y - fighter.Y));
                if (!occupied[next]) return next;
            }

            return -1;
        }

        private int ToIndex(int x, int y) => y * width + x;

        private void ResolveOutcome()
        {
            long firstStars = 0;
            long secondStars = 0;
            long firstHealth = 0;
            long secondHealth = 0;
            foreach (DuelFighter fighter in fighters)
            {
                if (fighter.Health <= 0) continue;
                if (fighter.Seat == 0)
                {
                    firstStars += fighter.Stars;
                    firstHealth += fighter.Health;
                }
                else
                {
                    secondStars += fighter.Stars;
                    secondHealth += fighter.Health;
                }
            }

            IsFinished = firstHealth == 0 || secondHealth == 0 || Tick >= rules.BattleTicks;
            if (!IsFinished) return;

            int result = firstStars.CompareTo(secondStars);
            if (result == 0) result = firstHealth.CompareTo(secondHealth);
            if (result != 0) Winner = result > 0 ? 0 : 1;
        }
    }
}
