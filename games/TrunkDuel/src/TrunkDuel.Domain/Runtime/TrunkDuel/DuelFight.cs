using System;
using System.Collections.Generic;

namespace TrunkDuel.Domain.TrunkDuel
{
    public readonly struct DuelCombatEvent
    {
        public DuelCombatEvent(int tick, int attackerId, int targetId, int damage, bool isCrit, bool isSkill, bool isKill)
        {
            Tick = tick;
            AttackerId = attackerId;
            TargetId = targetId;
            Damage = damage;
            IsCrit = isCrit;
            IsSkill = isSkill;
            IsKill = isKill;
        }

        public int Tick { get; }
        public int AttackerId { get; }
        public int TargetId { get; }
        public int Damage { get; }
        public bool IsCrit { get; }
        public bool IsSkill { get; }
        public bool IsKill { get; }
    }

    public sealed class DuelFighterStats
    {
        public DuelFighterStats(DuelHero hero, int attackIntervalTicks, int armor, int criticalChancePercent)
        {
            Hero = hero ?? throw new ArgumentNullException(nameof(hero));
            if (attackIntervalTicks <= 0) throw new ArgumentOutOfRangeException(nameof(attackIntervalTicks));
            if (armor < 0) throw new ArgumentOutOfRangeException(nameof(armor));
            if ((uint)criticalChancePercent > 100) throw new ArgumentOutOfRangeException(nameof(criticalChancePercent));
            AttackIntervalTicks = attackIntervalTicks;
            Armor = armor;
            CriticalChancePercent = criticalChancePercent;
        }

        public DuelHero Hero { get; }
        public int AttackIntervalTicks { get; }
        public int Armor { get; }
        public int CriticalChancePercent { get; }

        public int HealthFor(DuelPiece piece) => DuelFighter.Scale(Hero.Health, piece.Stars, piece.Level, 3, 0);
        public int DamageFor(DuelPiece piece) => DuelFighter.Scale(Hero.Damage, piece.Stars, piece.Level, 2, 0);
    }

    public sealed class DuelFighter
    {
        private readonly int level;
        private readonly DuelBlessing blessing;
        private DuelHero hero;
        private DuelFighterStats combatStats;
        private int criticalProgress;

        internal DuelFighter(int id, int seat, int x, int y, DuelPiece piece, DuelHero hero, DuelBlessing blessing,
            DuelFighterStats combatStats)
        {
            Id = id;
            Seat = seat;
            X = x;
            Y = y;
            HeroId = piece.HeroId;
            Stars = piece.Stars;
            level = piece.Level;
            this.blessing = blessing;
            ApplyStats(hero, combatStats);
            Health = MaxHealth;
        }

        public int Id { get; }
        public int Seat { get; }
        public int HeroId { get; }
        public int X { get; internal set; }
        public int Y { get; internal set; }
        public int Health { get; internal set; }
        public int MaxHealth { get; private set; }
        public int Stars { get; }
        public int LastAttackTick { get; internal set; } = -1;
        public int LastSkillTick { get; internal set; } = -1;
        public int TargetId { get; internal set; } = -1;
        public int DamageDealt { get; internal set; }
        public int DamageTaken { get; internal set; }
        public int Kills { get; internal set; }
        public int CritCount { get; internal set; }
        public int SkillCasts { get; internal set; }

        internal int Damage { get; private set; }
        internal int Range => hero.Range;
        internal int SkillBonus => hero.SkillBonus;
        internal int AttackIntervalTicks => combatStats?.AttackIntervalTicks ?? 5;
        internal int AttackCount { get; set; }

        internal void ApplyStats(DuelFighterStats stats) => ApplyStats(stats.Hero, stats);

        private void ApplyStats(DuelHero definition, DuelFighterStats stats)
        {
            if (ReferenceEquals(hero, definition) && ReferenceEquals(combatStats, stats)) return;
            hero = definition;
            combatStats = stats;
            MaxHealth = Scale(hero.Health, Stars, level, 3, blessing?.BonusHealth ?? 0);
            Health = Math.Min(Health, MaxHealth);
            Damage = Scale(hero.Damage, Stars, level, 2, blessing?.BonusDamage ?? 0);
        }

        internal long AttackDamage() => AttackDamage(out _);

        internal long AttackDamage(out bool isCrit)
        {
            criticalProgress += combatStats?.CriticalChancePercent ?? 0;
            if (criticalProgress < 100)
            {
                isCrit = false;
                return Damage;
            }
            criticalProgress -= 100;
            isCrit = true;
            return (long)Damage * 3 / 2;
        }

        internal long Mitigate(long rawDamage)
        {
            if (combatStats == null) return rawDamage;
            long divisor = 100L + combatStats.Armor;
            return rawDamage / divisor * 100 + rawDamage % divisor * 100 / divisor;
        }

        internal static int Scale(int basis, int stars, int level, int stepDivisor, int bonus)
        {
            long progression = (long)stars - 1 + level - 1;
            return (int)Math.Min((long)basis + bonus + basis * progression / stepDivisor, int.MaxValue);
        }
    }

    public sealed class DuelFight
    {
        private const int AttacksPerSkill = 3;
        private readonly DuelRules rules;
        private readonly DuelFighter[] fighters;
        private readonly bool[] occupied;
        private readonly int[] moveClaims;
        private readonly int[] destinations;
        private readonly long[] damage;
        private readonly int[] previousHealth;
        private readonly long[] remainingSimulatedHealth;
        private readonly bool[] killCredited;
        private readonly List<PendingStrike> pendingStrikes = new List<PendingStrike>();
        private readonly List<DuelCombatEvent> lastTickEvents = new List<DuelCombatEvent>();
        private readonly List<DuelCombatEvent> combatEvents = new List<DuelCombatEvent>();
        private readonly int width;
        private readonly bool cooperative;
        private readonly Func<int, int, int, DuelFighterStats> statsAtTick;

        public DuelFight(DuelRules rules, DuelBoard player, DuelBoard opponent) : this(rules, player, opponent, null) { }

        public DuelFight(DuelRules rules, DuelBoard player, DuelBoard opponent, DuelBoard ally)
            : this(rules, player, opponent, ally, null)
        {
        }

        public DuelFight(DuelRules rules, DuelBoard player, DuelBoard opponent, DuelBoard ally,
            Func<int, int, int, DuelFighterStats> statsAtTick)
        {
            this.rules = rules ?? throw new ArgumentNullException(nameof(rules));
            if (player == null) throw new ArgumentNullException(nameof(player));
            if (opponent == null) throw new ArgumentNullException(nameof(opponent));
            if (player.Rules != rules || opponent.Rules != rules || (ally != null && ally.Rules != rules))
                throw new ArgumentException("All boards must use the fight rules.");

            cooperative = ally != null;
            this.statsAtTick = statsAtTick;
            width = checked(rules.Columns * (cooperative ? 3 : 2));
            var lineup = new List<DuelFighter>();
            AddFighters(lineup, player, 0);
            if (cooperative) AddFighters(lineup, ally, 1);
            AddFighters(lineup, opponent, cooperative ? 2 : 1);
            fighters = lineup.ToArray();
            Fighters = Array.AsReadOnly(fighters);
            occupied = new bool[checked(width * rules.Rows)];
            moveClaims = new int[occupied.Length];
            destinations = new int[fighters.Length];
            damage = new long[fighters.Length];
            previousHealth = new int[fighters.Length];
            remainingSimulatedHealth = new long[fighters.Length];
            killCredited = new bool[fighters.Length];
            LastTickEvents = lastTickEvents.AsReadOnly();
            CombatEvents = combatEvents.AsReadOnly();
            ResolveOutcome();
        }

        public IReadOnlyList<DuelFighter> Fighters { get; }
        public IReadOnlyList<DuelCombatEvent> LastTickEvents { get; }
        public IReadOnlyList<DuelCombatEvent> CombatEvents { get; }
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
            Array.Clear(killCredited, 0, killCredited.Length);
            pendingStrikes.Clear();
            lastTickEvents.Clear();
            foreach (DuelFighter fighter in fighters)
            {
                if (fighter.Health <= 0) continue;
                if (statsAtTick != null) fighter.ApplyStats(statsAtTick(fighter.Seat, fighter.HeroId, Tick));
                occupied[ToIndex(fighter.X, fighter.Y)] = true;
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
                    int preferredSeat = Tick % (cooperative ? 3 : 2);
                    if (claim == 0 || (fighter.Seat == preferredSeat && fighters[claim - 1].Seat != preferredSeat))
                        moveClaims[next] = index + 1;
                }
                else if (fighter.LastAttackTick < 0 || Tick - fighter.LastAttackTick >= fighter.AttackIntervalTicks)
                {
                    fighter.LastAttackTick = Tick;
                    fighter.TargetId = target.Id;
                    fighter.AttackCount++;
                    long attackRaw = fighter.AttackDamage(out bool isCrit);
                    long strikeRaw = attackRaw;
                    bool isSkill = false;
                    damage[targetIndex] += attackRaw;
                    if (fighter.SkillBonus > 0 && fighter.AttackCount % AttacksPerSkill == 0)
                    {
                        fighter.LastSkillTick = Tick;
                        damage[targetIndex] += fighter.SkillBonus;
                        strikeRaw += fighter.SkillBonus;
                        isSkill = true;
                        fighter.SkillCasts++;
                    }
                    if (isCrit) fighter.CritCount++;
                    pendingStrikes.Add(new PendingStrike(index, targetIndex, strikeRaw, isCrit, isSkill));
                }
            }

            // Every unit decides from the same grid. Seat priority alternates for contested cells.
            for (int index = 0; index < fighters.Length; index++)
            {
                DuelFighter fighter = fighters[index];
                int before = fighter.Health;
                previousHealth[index] = before;
                remainingSimulatedHealth[index] = before;
                fighter.Health = (int)Math.Max(0, before - fighter.Mitigate(damage[index]));
                int actualLoss = before - fighter.Health;
                if (actualLoss > 0) fighter.DamageTaken = SaturateAdd(fighter.DamageTaken, actualLoss);
                int destination = destinations[index];
                if (fighter.Health > 0 && destination >= 0 && moveClaims[destination] == index + 1)
                {
                    fighter.X = destination % width;
                    fighter.Y = destination / width;
                }
            }
            RecordTickTelemetry();
            ResolveOutcome();
        }

        private void RecordTickTelemetry()
        {
            for (int i = 0; i < pendingStrikes.Count; i++)
            {
                PendingStrike strike = pendingStrikes[i];
                DuelFighter attacker = fighters[strike.AttackerIndex];
                DuelFighter target = fighters[strike.TargetIndex];
                long mitigated = target.Mitigate(strike.RawDamage);
                int dealt = (int)Math.Min(int.MaxValue, Math.Max(0L, mitigated));
                attacker.DamageDealt = SaturateAdd(attacker.DamageDealt, dealt);

                bool isKill = false;
                if (previousHealth[strike.TargetIndex] > 0 && target.Health == 0 && !killCredited[strike.TargetIndex])
                {
                    remainingSimulatedHealth[strike.TargetIndex] -= mitigated;
                    bool lastStrikeOnTarget = true;
                    for (int next = i + 1; next < pendingStrikes.Count; next++)
                    {
                        if (pendingStrikes[next].TargetIndex == strike.TargetIndex)
                        {
                            lastStrikeOnTarget = false;
                            break;
                        }
                    }

                    if (remainingSimulatedHealth[strike.TargetIndex] <= 0 || lastStrikeOnTarget)
                    {
                        isKill = true;
                        killCredited[strike.TargetIndex] = true;
                        attacker.Kills++;
                    }
                }

                var combatEvent = new DuelCombatEvent(Tick, attacker.Id, target.Id, dealt, strike.IsCrit, strike.IsSkill, isKill);
                lastTickEvents.Add(combatEvent);
                combatEvents.Add(combatEvent);
            }
        }

        private static int SaturateAdd(int current, int delta)
        {
            if (delta <= 0) return current;
            long sum = (long)current + delta;
            return sum >= int.MaxValue ? int.MaxValue : (int)sum;
        }

        private readonly struct PendingStrike
        {
            internal PendingStrike(int attackerIndex, int targetIndex, long rawDamage, bool isCrit, bool isSkill)
            {
                AttackerIndex = attackerIndex;
                TargetIndex = targetIndex;
                RawDamage = rawDamage;
                IsCrit = isCrit;
                IsSkill = isSkill;
            }

            internal int AttackerIndex { get; }
            internal int TargetIndex { get; }
            internal long RawDamage { get; }
            internal bool IsCrit { get; }
            internal bool IsSkill { get; }
        }

        private void AddFighters(List<DuelFighter> lineup, DuelBoard board, int seat)
        {
            for (int index = 0; index < board.Cells.Count; index++)
            {
                DuelPiece piece = board.Cells[index];
                if (piece == null) continue;
                int column = index % rules.Columns;
                int x = IsEnemy(seat) ? width - 1 - column :
                    cooperative && seat == 0 ? rules.Columns + column : column;
                int id = seat * board.Cells.Count + index + 1;
                DuelFighterStats stats = statsAtTick?.Invoke(seat, piece.HeroId, 0);
                DuelHero hero = stats?.Hero ?? board.Hero(piece.HeroId);
                lineup.Add(new DuelFighter(id, seat, x, index / rules.Columns, piece, hero, board.Blessing, stats));
            }
        }

        private int FindTarget(DuelFighter fighter, out int distance)
        {
            int target = -1;
            distance = int.MaxValue;
            for (int index = 0; index < fighters.Length; index++)
            {
                DuelFighter candidate = fighters[index];
                if (IsEnemy(candidate.Seat) == IsEnemy(fighter.Seat) || candidate.Health == 0) continue;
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
        private bool IsEnemy(int seat) => seat == (cooperative ? 2 : 1);

        private void ResolveOutcome()
        {
            long firstStars = 0;
            long secondStars = 0;
            long firstHealth = 0;
            long secondHealth = 0;
            foreach (DuelFighter fighter in fighters)
            {
                if (fighter.Health <= 0) continue;
                if (!IsEnemy(fighter.Seat))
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
            if (cooperative)
            {
                Winner = firstHealth > 0 && secondHealth == 0 ? 0 : 2;
                return;
            }

            int result = firstStars.CompareTo(secondStars);
            if (result == 0) result = firstHealth.CompareTo(secondHealth);
            if (result != 0) Winner = result > 0 ? 0 : 1;
        }
    }
}
