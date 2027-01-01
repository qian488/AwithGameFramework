using System;
using System.Collections.Generic;

namespace TrunkDuel.Domain.TrunkDuel
{
    public sealed class DuelPiece
    {
        public DuelPiece(int heroId, int stars, int level)
        {
            HeroId = heroId;
            Stars = stars;
            Level = level;
        }

        public int HeroId { get; }
        public int Stars { get; }
        public int Level { get; }
    }

    public sealed class DuelBoard
    {
        public const int MaxStars = 4;

        private readonly DuelPiece[] cells;
        private readonly IReadOnlyList<DuelHero> roster;
        private readonly Dictionary<int, DuelHero> rosterById;
        private uint random;

        public DuelBoard(DuelRules rules, uint seed) : this(rules, seed, null) { }

        public DuelBoard(DuelRules rules, uint seed, IReadOnlyList<DuelHero> roster)
        {
            Rules = rules ?? throw new ArgumentNullException(nameof(rules));
            cells = new DuelPiece[rules.Columns * rules.Rows];
            Cells = Array.AsReadOnly(cells);
            random = seed == 0 ? 0x6D2B79F5u : seed;
            this.roster = rules.Heroes;
            if (roster == null) return;

            if (roster.Count != rules.Heroes.Count)
                throw new ArgumentException("The roster must contain each configured hero once.", nameof(roster));
            rosterById = new Dictionary<int, DuelHero>(roster.Count);
            var ordered = new DuelHero[roster.Count];
            for (int i = 0; i < ordered.Length; i++)
            {
                DuelHero hero = roster[i];
                if (hero == null || !rules.HasHero(hero.Id) || !rosterById.TryAdd(hero.Id, hero))
                    throw new ArgumentException("The roster must contain each configured hero once.", nameof(roster));
                ordered[i] = hero;
            }
            this.roster = Array.AsReadOnly(ordered);
        }

        private DuelBoard(DuelBoard source)
        {
            Rules = source.Rules;
            cells = (DuelPiece[])source.cells.Clone();
            Cells = Array.AsReadOnly(cells);
            roster = source.roster;
            rosterById = source.rosterById;
            random = source.random;
            Food = source.Food;
            Blessing = source.Blessing;
        }

        internal DuelRules Rules { get; }
        internal DuelHero Hero(int id) =>
            rosterById != null && rosterById.TryGetValue(id, out var hero) ? hero : Rules.Hero(id);
        public IReadOnlyList<DuelHero> Roster => roster;
        public int Food { get; private set; }
        public IReadOnlyList<DuelPiece> Cells { get; }
        public DuelBlessing Blessing { get; private set; }

        public DuelBoard Copy() => new DuelBoard(this);

        public void GrantFood(int amount)
        {
            if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
            Food = (int)Math.Min((long)Food + amount, int.MaxValue);
        }

        public bool TrySummon()
        {
            if (Food < Rules.SummonCost) return false;

            int index = Array.IndexOf(cells, null);
            if (index < 0) return false;

            random ^= random << 13;
            random ^= random >> 17;
            random ^= random << 5;
            int heroIndex = (int)(random % (uint)roster.Count);
            cells[index] = new DuelPiece(roster[heroIndex].Id, 1, 1);
            Food -= Rules.SummonCost;
            return true;
        }

        public bool TryPlaceStartingHero(int slot, int heroId) => TryPlaceStartingHero(slot, heroId, 1);

        public bool TryPlaceStartingHero(int slot, int heroId, int stars)
        {
            if ((uint)slot >= cells.Length || cells[slot] != null || !Rules.HasHero(heroId) ||
                stars < 1 || stars > MaxStars) return false;
            cells[slot] = new DuelPiece(heroId, stars, 1);
            return true;
        }

        public bool TryReposition(int source, int target)
        {
            if ((uint)source >= cells.Length || (uint)target >= cells.Length ||
                source == target || cells[source] == null) return false;
            (cells[source], cells[target]) = (cells[target], cells[source]);
            return true;
        }

        public static int SellFood(DuelPiece piece) => piece?.Stars ?? 0;

        public bool TrySell(int slot)
        {
            if ((uint)slot >= cells.Length || cells[slot] == null) return false;
            GrantFood(SellFood(cells[slot]));
            cells[slot] = null;
            return true;
        }

        public bool TryChooseBlessing(int blessingId)
        {
            if (Blessing != null || !Rules.TryGetBlessing(blessingId, out var blessing)) return false;
            Blessing = blessing;
            return true;
        }

        public bool CanMerge(int source, int target) => CanMerge(Rules, Cells, source, target);

        public static bool CanMerge(DuelRules rules, IReadOnlyList<DuelPiece> cells, int source, int target)
        {
            if (rules == null) throw new ArgumentNullException(nameof(rules));
            if (cells == null) throw new ArgumentNullException(nameof(cells));
            if (cells.Count != rules.Columns * rules.Rows || (uint)source >= cells.Count ||
                (uint)target >= cells.Count || source == target) return false;

            DuelPiece first = cells[source];
            DuelPiece second = cells[target];
            return first != null && second != null && first.HeroId == second.HeroId &&
                   first.Stars == second.Stars && second.Stars < MaxStars;
        }

        public IReadOnlyList<int> PreviewMerge(int source, int target) => PreviewMerge(Rules, Cells, source, target);

        public static IReadOnlyList<int> PreviewMerge(DuelRules rules, IReadOnlyList<DuelPiece> cells, int source, int target)
        {
            return CanMerge(rules, cells, source, target) ? AffectedAllies(rules, cells, source, target) : Array.Empty<int>();
        }

        public IReadOnlyList<int> FindMergeTargets(int source) => FindMergeTargets(Rules, Cells, source);

        public static IReadOnlyList<int> FindMergeTargets(DuelRules rules, IReadOnlyList<DuelPiece> cells, int source)
        {
            if (rules == null) throw new ArgumentNullException(nameof(rules));
            if (cells == null) throw new ArgumentNullException(nameof(cells));
            if (cells.Count != rules.Columns * rules.Rows || (uint)source >= cells.Count || cells[source] == null)
                return Array.Empty<int>();

            var matches = new List<int>();
            for (int target = 0; target < cells.Count; target++)
            {
                if (CanMerge(rules, cells, source, target))
                    matches.Add(target);
            }
            return matches.Count == 0 ? Array.Empty<int>() : matches.AsReadOnly();
        }

        public bool TryMerge(int source, int target)
        {
            if (!CanMerge(source, target)) return false;

            IReadOnlyList<int> allies = AffectedAllies(Rules, Cells, source, target);
            DuelPiece promoted = cells[target];
            cells[source] = null;
            cells[target] = new DuelPiece(promoted.HeroId, promoted.Stars + 1, promoted.Level);
            foreach (int index in allies)
            {
                DuelPiece ally = cells[index];
                cells[index] = new DuelPiece(ally.HeroId, ally.Stars, (int)Math.Min((long)ally.Level + 1, int.MaxValue));
            }
            return true;
        }

        private static IReadOnlyList<int> AffectedAllies(DuelRules rules, IReadOnlyList<DuelPiece> cells, int source, int target)
        {
            int x = target % rules.Columns;
            int y = target / rules.Columns;
            var affected = new List<int>(4);
            if (y > 0) AddOccupied(target - rules.Columns);
            if (x > 0) AddOccupied(target - 1);
            if (x < rules.Columns - 1) AddOccupied(target + 1);
            if (y < rules.Rows - 1) AddOccupied(target + rules.Columns);
            return affected.AsReadOnly();

            void AddOccupied(int index)
            {
                if (index != source && cells[index] != null) affected.Add(index);
            }
        }
    }
}
