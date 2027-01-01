using System;
using System.Collections.Generic;
using System.Linq;
using TrunkDuel.Application.HeroCollection;
using TrunkDuel.Domain.TrunkDuel;

namespace TrunkDuel.Application.TrunkDuel
{
    public enum DuelProfileOutcome { Loss, Draw, Win }

    public sealed class DuelProfileHero
    {
        public DuelProfileHero(int heroId, int level)
        {
            HeroId = heroId;
            Level = level;
        }

        public int HeroId { get; }
        public int Level { get; }
    }

    public sealed class DuelProfile
    {
        public const int MaxHeroLevel = 2;
        public const int UpgradeGoldCost = 3;
        public const int UpgradeShardCost = 1;

        public DuelProfile(string name, int gold, int shards, IReadOnlyList<int> candidates,
            IReadOnlyList<DuelProfileHero> heroes, DuelProfileGoals goals = null,
            DuelCompetitiveState competitive = null, HeroCollectionState collection = null)
        {
            Name = name;
            Gold = gold;
            Shards = shards;
            Candidates = Array.AsReadOnly(candidates.ToArray());
            Heroes = Array.AsReadOnly(heroes.ToArray());
            Goals = goals;
            Competitive = competitive;
            Collection = collection;
        }

        public string Name { get; }
        public int Gold { get; }
        public int Shards { get; }
        public IReadOnlyList<int> Candidates { get; }
        public IReadOnlyList<DuelProfileHero> Heroes { get; }
        public DuelProfileGoals Goals { get; }
        public DuelCompetitiveState Competitive { get; }
        public HeroCollectionState Collection { get; }

        public IReadOnlyList<DuelHero> CreateRoster(DuelRules rules) => CreateRoster(rules, Candidates);

        public IReadOnlyList<DuelHero> CreateFormationRoster(DuelRules rules) =>
            CreateRoster(rules, Collection?.ActiveHeroIds ?? Candidates);

        private IReadOnlyList<DuelHero> CreateRoster(DuelRules rules, IReadOnlyList<int> heroIds)
        {
            if (rules == null) throw new ArgumentNullException(nameof(rules));
            var definitions = rules.HeroDefinitions.ToDictionary(hero => hero.Id);
            var levels = Heroes.ToDictionary(hero => hero.HeroId, hero => hero.Level);
            if (heroIds.Count != rules.Heroes.Count || heroIds.Distinct().Count() != heroIds.Count ||
                heroIds.Any(id => !definitions.ContainsKey(id) ||
                    !levels.TryGetValue(id, out int level) || level < 1 || level > MaxHeroLevel))
                throw new ArgumentException("Profile heroes must match the configured roster.", nameof(rules));

            var roster = new DuelHero[heroIds.Count];
            for (int index = 0; index < roster.Length; index++)
            {
                DuelHero hero = definitions[heroIds[index]];
                int upgrade = levels[hero.Id] - 1;
                roster[index] = upgrade == 0 ? hero : new DuelHero(hero.Id, hero.Name,
                    (int)Math.Min(int.MaxValue, (long)hero.Health + 8),
                    (int)Math.Min(int.MaxValue, (long)hero.Damage + 2), hero.Range, hero.SkillBonus);
            }
            return Array.AsReadOnly(roster);
        }
    }

    public sealed class DuelProfileReceipt
    {
        public DuelProfileReceipt(Guid matchId, DuelProfileOutcome outcome, int gold, int shards,
            DuelCompetitiveMatchResult competitive = null)
        {
            MatchId = matchId;
            Outcome = outcome;
            Gold = gold;
            Shards = shards;
            Competitive = competitive;
        }

        public Guid MatchId { get; }
        public DuelProfileOutcome Outcome { get; }
        public int Gold { get; }
        public int Shards { get; }
        public DuelCompetitiveMatchResult Competitive { get; }
    }
}
