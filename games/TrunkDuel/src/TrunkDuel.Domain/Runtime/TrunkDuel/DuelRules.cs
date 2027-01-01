using System;
using System.Collections.Generic;

namespace TrunkDuel.Domain.TrunkDuel
{
    public sealed class DuelHero
    {
        public DuelHero(int id, string name, int health, int damage, int range, int skillBonus)
        {
            if (id <= 0) throw new ArgumentOutOfRangeException(nameof(id));
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("A hero name is required.", nameof(name));
            if (health <= 0) throw new ArgumentOutOfRangeException(nameof(health));
            if (damage <= 0) throw new ArgumentOutOfRangeException(nameof(damage));
            if (range <= 0) throw new ArgumentOutOfRangeException(nameof(range));
            if (skillBonus < 0) throw new ArgumentOutOfRangeException(nameof(skillBonus));
            Id = id;
            Name = name;
            Health = health;
            Damage = damage;
            Range = range;
            SkillBonus = skillBonus;
        }

        public int Id { get; }
        public string Name { get; }
        public int Health { get; }
        public int Damage { get; }
        public int Range { get; }
        public int SkillBonus { get; }
    }

    public sealed class DuelBlessing
    {
        public DuelBlessing(int id, string name, int bonusHealth, int bonusDamage)
        {
            if (id <= 0) throw new ArgumentOutOfRangeException(nameof(id));
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("A blessing name is required.", nameof(name));
            if (bonusHealth < 0) throw new ArgumentOutOfRangeException(nameof(bonusHealth));
            if (bonusDamage < 0 || (bonusHealth == 0 && bonusDamage == 0))
                throw new ArgumentOutOfRangeException(nameof(bonusDamage));
            Id = id;
            Name = name;
            BonusHealth = bonusHealth;
            BonusDamage = bonusDamage;
        }

        public int Id { get; }
        public string Name { get; }
        public int BonusHealth { get; }
        public int BonusDamage { get; }
    }

    public sealed class DuelRules
    {
        private readonly Dictionary<int, DuelHero> heroesById;
        private readonly Dictionary<int, DuelBlessing> blessingsById = new Dictionary<int, DuelBlessing>();

        public DuelRules(int columns, int rows, int matchLife, int maxRounds, int foodPerRound,
            int summonCost, int prepareTicks, int battleTicks, IReadOnlyList<DuelHero> heroes,
            int blessingRound = 0, IReadOnlyList<DuelBlessing> blessings = null,
            IReadOnlyList<DuelHero> additionalHeroes = null)
        {
            if (columns <= 0) throw new ArgumentOutOfRangeException(nameof(columns));
            if (rows <= 0 || (long)columns * rows > int.MaxValue / 2) throw new ArgumentOutOfRangeException(nameof(rows));
            if (matchLife <= 0) throw new ArgumentOutOfRangeException(nameof(matchLife));
            if (maxRounds <= 0) throw new ArgumentOutOfRangeException(nameof(maxRounds));
            if (foodPerRound <= 0) throw new ArgumentOutOfRangeException(nameof(foodPerRound));
            if (summonCost <= 0) throw new ArgumentOutOfRangeException(nameof(summonCost));
            if (prepareTicks <= 0) throw new ArgumentOutOfRangeException(nameof(prepareTicks));
            if (battleTicks <= 0) throw new ArgumentOutOfRangeException(nameof(battleTicks));
            if (heroes == null) throw new ArgumentNullException(nameof(heroes));
            if (heroes.Count == 0) throw new ArgumentException("At least one hero is required.", nameof(heroes));

            heroesById = new Dictionary<int, DuelHero>(heroes.Count);
            var pool = new DuelHero[heroes.Count];
            for (int i = 0; i < pool.Length; i++)
            {
                DuelHero hero = heroes[i];
                if (hero == null || !heroesById.TryAdd(hero.Id, hero))
                    throw new ArgumentException("Hero entries must have unique IDs.", nameof(heroes));
                pool[i] = hero;
            }

            Columns = columns;
            Rows = rows;
            MatchLife = matchLife;
            MaxRounds = maxRounds;
            FoodPerRound = foodPerRound;
            SummonCost = summonCost;
            PrepareTicks = prepareTicks;
            BattleTicks = battleTicks;
            Heroes = Array.AsReadOnly(pool);
            var definitions = new List<DuelHero>(pool);
            if (additionalHeroes != null)
            {
                foreach (var hero in additionalHeroes)
                {
                    if (hero == null || !heroesById.TryAdd(hero.Id, hero))
                        throw new ArgumentException("Hero entries must have unique IDs.", nameof(additionalHeroes));
                    definitions.Add(hero);
                }
            }
            HeroDefinitions = definitions.AsReadOnly();
            blessings ??= Array.Empty<DuelBlessing>();
            if (blessingRound < 0 || blessingRound > maxRounds) throw new ArgumentOutOfRangeException(nameof(blessingRound));
            if (blessingRound == 0 ? blessings.Count != 0 : blessings.Count < 2)
                throw new ArgumentException("An enabled blessing round requires at least two blessings.", nameof(blessings));
            var configuredBlessings = new DuelBlessing[blessings.Count];
            for (int i = 0; i < configuredBlessings.Length; i++)
            {
                var blessing = blessings[i];
                if (blessing == null || !blessingsById.TryAdd(blessing.Id, blessing))
                    throw new ArgumentException("Blessings must have unique IDs.", nameof(blessings));
                configuredBlessings[i] = blessing;
            }
            BlessingRound = blessingRound;
            Blessings = Array.AsReadOnly(configuredBlessings);
        }

        public int Columns { get; }
        public int Rows { get; }
        public int MatchLife { get; }
        public int MaxRounds { get; }
        public int FoodPerRound { get; }
        public int SummonCost { get; }
        public int PrepareTicks { get; }
        public int BattleTicks { get; }
        public IReadOnlyList<DuelHero> Heroes { get; }
        public IReadOnlyList<DuelHero> HeroDefinitions { get; }
        public int BlessingRound { get; }
        public IReadOnlyList<DuelBlessing> Blessings { get; }

        internal bool HasHero(int id) => heroesById.ContainsKey(id);
        internal DuelHero Hero(int id) => heroesById[id];
        internal bool TryGetBlessing(int id, out DuelBlessing blessing) => blessingsById.TryGetValue(id, out blessing);
    }
}
