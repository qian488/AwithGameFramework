using System;
using System.Collections.Generic;
using System.Globalization;

namespace TrunkDuel.Domain.TrunkDuel
{
    public enum TrunkDuelFaction
    {
        Dawnwatch = 0,
        Ironroot = 1,
        Stormspire = 2,
        Voidlantern = 3
    }

    public enum TrunkDuelHeroClass
    {
        Vanguard = 0,
        Marksman = 1,
        Arcanist = 2,
        Support = 3
    }

    public enum TrunkDuelRelicRarity
    {
        Common = 0,
        Rare = 1,
        Mythic = 2
    }

    public enum TrunkDuelStatModMode
    {
        Flat = 0,
        PercentAdd = 1,
        PercentMultiply = 2,
        Override = 3
    }

    public enum TrunkDuelSynergyScope
    {
        Faction = 0,
        HeroClass = 1
    }

    public static class TrunkDuelStatKeys
    {
        public const string MaxHealth = "max_health";
        public const string AttackDamage = "attack_damage";
        public const string AttackSpeed = "attack_speed";
        public const string AttackRange = "attack_range";
        public const string SkillPower = "skill_power";
        public const string Armor = "armor";
        public const string CritChance = "crit_chance";
    }

    public sealed class TrunkDuelStatBonus
    {
        public TrunkDuelStatBonus(string id, string statKey, TrunkDuelStatModMode mode, float value, string source = null)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                throw new ArgumentException("Modifier id is required.", nameof(id));
            }

            if (string.IsNullOrWhiteSpace(statKey))
            {
                throw new ArgumentException("Stat key is required.", nameof(statKey));
            }

            if (!Enum.IsDefined(typeof(TrunkDuelStatModMode), mode))
            {
                throw new ArgumentOutOfRangeException(nameof(mode));
            }

            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                throw new ArgumentOutOfRangeException(nameof(value));
            }

            Id = id;
            StatKey = statKey;
            Mode = mode;
            Value = value;
            Source = source ?? string.Empty;
        }

        public string Id { get; }
        public string StatKey { get; }
        public TrunkDuelStatModMode Mode { get; }
        public float Value { get; }
        public string Source { get; }
    }

    public sealed class TrunkDuelBattleStatusSpec
    {
        public TrunkDuelBattleStatusSpec(
            string id,
            string displayName,
            double durationSeconds,
            int maxStacks,
            IReadOnlyList<string> tags,
            IReadOnlyList<TrunkDuelStatBonus> modifiersPerStack)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                throw new ArgumentException("Status id is required.", nameof(id));
            }

            if (string.IsNullOrWhiteSpace(displayName))
            {
                throw new ArgumentException("Status display name is required.", nameof(displayName));
            }

            if (double.IsNaN(durationSeconds) || double.IsInfinity(durationSeconds) || durationSeconds < 0d)
            {
                throw new ArgumentOutOfRangeException(nameof(durationSeconds));
            }

            if (maxStacks <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxStacks));
            }

            Id = id;
            DisplayName = displayName;
            DurationSeconds = durationSeconds;
            MaxStacks = maxStacks;
            Tags = tags == null ? Array.Empty<string>() : new List<string>(tags).AsReadOnly();
            ModifiersPerStack = modifiersPerStack == null
                ? Array.Empty<TrunkDuelStatBonus>()
                : new List<TrunkDuelStatBonus>(modifiersPerStack).AsReadOnly();
        }

        public string Id { get; }
        public string DisplayName { get; }
        public double DurationSeconds { get; }
        public int MaxStacks { get; }
        public IReadOnlyList<string> Tags { get; }
        public IReadOnlyList<TrunkDuelStatBonus> ModifiersPerStack { get; }
    }

    public sealed class TrunkDuelActiveSkillSpec
    {
        public TrunkDuelActiveSkillSpec(
            string id,
            string name,
            string description,
            int cooldownTicks,
            float powerRatio,
            TrunkDuelBattleStatusSpec selfBuff = null)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                throw new ArgumentException("Skill id is required.", nameof(id));
            }

            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentException("Skill name is required.", nameof(name));
            }

            if (cooldownTicks <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(cooldownTicks));
            }

            if (float.IsNaN(powerRatio) || float.IsInfinity(powerRatio) || powerRatio <= 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(powerRatio));
            }

            Id = id;
            Name = name;
            Description = description ?? string.Empty;
            CooldownTicks = cooldownTicks;
            PowerRatio = powerRatio;
            SelfBuff = selfBuff;
        }

        public string Id { get; }
        public string Name { get; }
        public string Description { get; }
        public int CooldownTicks { get; }
        public float PowerRatio { get; }
        public TrunkDuelBattleStatusSpec SelfBuff { get; }
    }

    public sealed class TrunkDuelHeroSpec
    {
        public TrunkDuelHeroSpec(
            int id,
            string key,
            string name,
            string monogram,
            TrunkDuelFaction faction,
            TrunkDuelHeroClass heroClass,
            int baseHealth,
            int baseDamage,
            int baseRange,
            float baseAttackSpeed,
            int baseArmor,
            TrunkDuelActiveSkillSpec activeSkill,
            float twoStarMultiplier,
            float threeStarMultiplier,
            bool starterUnlocked,
            int unlockChapterRequirement,
            int unlockStarRequirement,
            int unlockShardCost)
        {
            if (id <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(id));
            }

            if (string.IsNullOrWhiteSpace(key))
            {
                throw new ArgumentException("Hero key is required.", nameof(key));
            }

            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentException("Hero name is required.", nameof(name));
            }

            if (baseHealth <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(baseHealth));
            }

            if (baseDamage <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(baseDamage));
            }

            if (baseRange <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(baseRange));
            }

            if (float.IsNaN(baseAttackSpeed) || float.IsInfinity(baseAttackSpeed) || baseAttackSpeed <= 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(baseAttackSpeed));
            }

            if (twoStarMultiplier <= 1f)
            {
                throw new ArgumentOutOfRangeException(nameof(twoStarMultiplier));
            }

            if (threeStarMultiplier <= twoStarMultiplier)
            {
                throw new ArgumentOutOfRangeException(nameof(threeStarMultiplier));
            }

            Id = id;
            Key = key;
            Name = name;
            Monogram = string.IsNullOrWhiteSpace(monogram) ? name.Substring(0, Math.Min(2, name.Length)).ToUpperInvariant() : monogram;
            PortraitResourceKey = "Art/Generated/Heroes/" + key;
            Faction = faction;
            HeroClass = heroClass;
            BaseHealth = baseHealth;
            BaseDamage = baseDamage;
            BaseRange = baseRange;
            BaseAttackSpeed = baseAttackSpeed;
            BaseArmor = baseArmor;
            ActiveSkill = activeSkill ?? throw new ArgumentNullException(nameof(activeSkill));
            TwoStarMultiplier = twoStarMultiplier;
            ThreeStarMultiplier = threeStarMultiplier;
            StarterUnlocked = starterUnlocked;
            UnlockChapterRequirement = unlockChapterRequirement;
            UnlockStarRequirement = unlockStarRequirement;
            UnlockShardCost = unlockShardCost;
        }

        public int Id { get; }
        public string Key { get; }
        public string Name { get; }
        public string Monogram { get; }
        public string PortraitResourceKey { get; }
        public TrunkDuelFaction Faction { get; }
        public TrunkDuelHeroClass HeroClass { get; }
        public int BaseHealth { get; }
        public int BaseDamage { get; }
        public int BaseRange { get; }
        public float BaseAttackSpeed { get; }
        public int BaseArmor { get; }
        public TrunkDuelActiveSkillSpec ActiveSkill { get; }
        public float TwoStarMultiplier { get; }
        public float ThreeStarMultiplier { get; }
        public bool StarterUnlocked { get; }
        public int UnlockChapterRequirement { get; }
        public int UnlockStarRequirement { get; }
        public int UnlockShardCost { get; }

        public float GetStarMultiplier(int starLevel)
        {
            if (starLevel <= 1)
            {
                return 1f;
            }

            if (starLevel == 2)
            {
                return TwoStarMultiplier;
            }

            return ThreeStarMultiplier;
        }

        public DuelHero ToLegacyDuelHero(int starLevel = 1)
        {
            float scale = GetStarMultiplier(starLevel);
            int hp = Math.Max(1, (int)Math.Round(BaseHealth * scale));
            int dmg = Math.Max(1, (int)Math.Round(BaseDamage * scale));
            int skillBonus = Math.Max(0, (int)Math.Round(dmg * ActiveSkill.PowerRatio));
            return new DuelHero(Id, Name, hp, dmg, BaseRange, skillBonus);
        }
    }

    public sealed class TrunkDuelSynergyTier
    {
        public TrunkDuelSynergyTier(
            int requiredCount,
            string title,
            string summary,
            IReadOnlyList<TrunkDuelStatBonus> statBonuses,
            IReadOnlyList<TrunkDuelBattleStatusSpec> battleStartStatuses)
        {
            if (requiredCount <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(requiredCount));
            }

            if (string.IsNullOrWhiteSpace(title))
            {
                throw new ArgumentException("Synergy tier title is required.", nameof(title));
            }

            RequiredCount = requiredCount;
            Title = title;
            Summary = summary ?? string.Empty;
            StatBonuses = statBonuses == null
                ? Array.Empty<TrunkDuelStatBonus>()
                : new List<TrunkDuelStatBonus>(statBonuses).AsReadOnly();
            BattleStartStatuses = battleStartStatuses == null
                ? Array.Empty<TrunkDuelBattleStatusSpec>()
                : new List<TrunkDuelBattleStatusSpec>(battleStartStatuses).AsReadOnly();
        }

        public int RequiredCount { get; }
        public string Title { get; }
        public string Summary { get; }
        public IReadOnlyList<TrunkDuelStatBonus> StatBonuses { get; }
        public IReadOnlyList<TrunkDuelBattleStatusSpec> BattleStartStatuses { get; }
    }

    public sealed class TrunkDuelSynergyDefinition
    {
        public TrunkDuelSynergyDefinition(
            string id,
            string name,
            TrunkDuelSynergyScope scope,
            TrunkDuelFaction? faction,
            TrunkDuelHeroClass? heroClass,
            IReadOnlyList<TrunkDuelSynergyTier> tiers)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                throw new ArgumentException("Synergy id is required.", nameof(id));
            }

            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentException("Synergy name is required.", nameof(name));
            }

            if (tiers == null || tiers.Count == 0)
            {
                throw new ArgumentException("At least one synergy tier is required.", nameof(tiers));
            }

            Id = id;
            Name = name;
            Scope = scope;
            Faction = faction;
            HeroClass = heroClass;
            Tiers = new List<TrunkDuelSynergyTier>(tiers).AsReadOnly();
        }

        public string Id { get; }
        public string Name { get; }
        public TrunkDuelSynergyScope Scope { get; }
        public TrunkDuelFaction? Faction { get; }
        public TrunkDuelHeroClass? HeroClass { get; }
        public IReadOnlyList<TrunkDuelSynergyTier> Tiers { get; }
    }

    public sealed class TrunkDuelActiveSynergy
    {
        public TrunkDuelActiveSynergy(
            TrunkDuelSynergyDefinition definition,
            int activeUniqueHeroCount,
            TrunkDuelSynergyTier activeTier)
        {
            Definition = definition ?? throw new ArgumentNullException(nameof(definition));
            ActiveUniqueHeroCount = activeUniqueHeroCount;
            ActiveTier = activeTier ?? throw new ArgumentNullException(nameof(activeTier));
        }

        public TrunkDuelSynergyDefinition Definition { get; }
        public int ActiveUniqueHeroCount { get; }
        public TrunkDuelSynergyTier ActiveTier { get; }
    }

    public sealed class TrunkDuelSynergyEvaluation
    {
        public TrunkDuelSynergyEvaluation(
            IReadOnlyList<TrunkDuelActiveSynergy> triggeredSynergies,
            IReadOnlyList<TrunkDuelStatBonus> combinedStatBonuses,
            IReadOnlyList<TrunkDuelBattleStatusSpec> battleStartStatuses,
            IReadOnlyDictionary<TrunkDuelFaction, int> factionCounts,
            IReadOnlyDictionary<TrunkDuelHeroClass, int> classCounts)
        {
            TriggeredSynergies = triggeredSynergies ?? Array.Empty<TrunkDuelActiveSynergy>();
            CombinedStatBonuses = combinedStatBonuses ?? Array.Empty<TrunkDuelStatBonus>();
            BattleStartStatuses = battleStartStatuses ?? Array.Empty<TrunkDuelBattleStatusSpec>();
            FactionCounts = factionCounts;
            ClassCounts = classCounts;
        }

        public IReadOnlyList<TrunkDuelActiveSynergy> TriggeredSynergies { get; }
        public IReadOnlyList<TrunkDuelStatBonus> CombinedStatBonuses { get; }
        public IReadOnlyList<TrunkDuelBattleStatusSpec> BattleStartStatuses { get; }
        public IReadOnlyDictionary<TrunkDuelFaction, int> FactionCounts { get; }
        public IReadOnlyDictionary<TrunkDuelHeroClass, int> ClassCounts { get; }
    }

    public sealed class TrunkDuelRelicSpec
    {
        public TrunkDuelRelicSpec(
            int id,
            string key,
            string name,
            TrunkDuelRelicRarity rarity,
            string description,
            IReadOnlyList<TrunkDuelStatBonus> statBonuses,
            TrunkDuelBattleStatusSpec battleStartStatus = null)
        {
            if (id <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(id));
            }

            if (string.IsNullOrWhiteSpace(key))
            {
                throw new ArgumentException("Relic key is required.", nameof(key));
            }

            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentException("Relic name is required.", nameof(name));
            }

            Id = id;
            Key = key;
            Name = name;
            Rarity = rarity;
            Description = description ?? string.Empty;
            StatBonuses = statBonuses == null
                ? Array.Empty<TrunkDuelStatBonus>()
                : new List<TrunkDuelStatBonus>(statBonuses).AsReadOnly();
            BattleStartStatus = battleStartStatus;
        }

        public int Id { get; }
        public string Key { get; }
        public string Name { get; }
        public TrunkDuelRelicRarity Rarity { get; }
        public string Description { get; }
        public IReadOnlyList<TrunkDuelStatBonus> StatBonuses { get; }
        public TrunkDuelBattleStatusSpec BattleStartStatus { get; }
    }

    public sealed class TrunkDuelChapterSpec
    {
        public TrunkDuelChapterSpec(
            int chapterNumber,
            string id,
            string name,
            string subtitle,
            string themeAccentHex,
            string bossMechanicTitle,
            string bossMechanicSummary)
        {
            if (chapterNumber <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(chapterNumber));
            }

            ChapterNumber = chapterNumber;
            Id = id ?? throw new ArgumentNullException(nameof(id));
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Subtitle = subtitle ?? string.Empty;
            ThemeAccentHex = themeAccentHex ?? "#8CE1BA";
            BossMechanicTitle = bossMechanicTitle ?? string.Empty;
            BossMechanicSummary = bossMechanicSummary ?? string.Empty;
        }

        public int ChapterNumber { get; }
        public string Id { get; }
        public string Name { get; }
        public string Subtitle { get; }
        public string ThemeAccentHex { get; }
        public string BossMechanicTitle { get; }
        public string BossMechanicSummary { get; }
    }

    public sealed class TrunkDuelStageSpec
    {
        public TrunkDuelStageSpec(
            int stageNumber,
            int chapterNumber,
            int stageInChapter,
            string stageCode,
            string name,
            string formationTheme,
            bool isChapterBoss,
            bool isEndless,
            IReadOnlyList<int> enemyHeroIds,
            int enemyStarTier,
            float enemyPowerMultiplier,
            int recommendedPower,
            int firstClearShards,
            int repeatClearShards,
            string bossMechanicName,
            string bossMechanicDescription,
            int twoStarMinRemainingLife,
            int threeStarMinRemainingLife,
            int threeStarMaxDurationSeconds)
        {
            if (stageNumber <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(stageNumber));
            }

            if (enemyHeroIds == null || enemyHeroIds.Count == 0)
            {
                throw new ArgumentException("A stage requires at least one enemy hero.", nameof(enemyHeroIds));
            }

            StageNumber = stageNumber;
            ChapterNumber = chapterNumber;
            StageInChapter = stageInChapter;
            StageCode = stageCode ?? string.Empty;
            Name = name ?? string.Empty;
            FormationTheme = formationTheme ?? string.Empty;
            IsChapterBoss = isChapterBoss;
            IsEndless = isEndless;
            EnemyHeroIds = new List<int>(enemyHeroIds).AsReadOnly();
            EnemyStarTier = enemyStarTier;
            EnemyPowerMultiplier = enemyPowerMultiplier;
            RecommendedPower = recommendedPower;
            FirstClearShards = firstClearShards;
            RepeatClearShards = repeatClearShards;
            BossMechanicName = bossMechanicName ?? string.Empty;
            BossMechanicDescription = bossMechanicDescription ?? string.Empty;
            TwoStarMinRemainingLife = twoStarMinRemainingLife;
            ThreeStarMinRemainingLife = threeStarMinRemainingLife;
            ThreeStarMaxDurationSeconds = threeStarMaxDurationSeconds;
        }

        public int StageNumber { get; }
        public int ChapterNumber { get; }
        public int StageInChapter { get; }
        public string StageCode { get; }
        public string Name { get; }
        public string FormationTheme { get; }
        public bool IsChapterBoss { get; }
        public bool IsEndless { get; }
        public IReadOnlyList<int> EnemyHeroIds { get; }
        public int EnemyStarTier { get; }
        public float EnemyPowerMultiplier { get; }
        public int RecommendedPower { get; }
        public int FirstClearShards { get; }
        public int RepeatClearShards { get; }
        public string BossMechanicName { get; }
        public string BossMechanicDescription { get; }
        public int TwoStarMinRemainingLife { get; }
        public int ThreeStarMinRemainingLife { get; }
        public int ThreeStarMaxDurationSeconds { get; }
    }

    public static class TrunkDuelExtendedCatalog
    {
        public const int CampaignChapterCount = 4;
        public const int StagesPerChapter = 4;
        public const int CampaignStageCount = CampaignChapterCount * StagesPerChapter;
        public const int EndlessStartFloor = CampaignStageCount + 1;
        public const int MaxActiveDeckSize = 6;

        private static readonly IReadOnlyList<TrunkDuelHeroSpec> HeroList = BuildHeroes();
        private static readonly Dictionary<int, TrunkDuelHeroSpec> HeroById = IndexHeroes(HeroList);
        private static readonly IReadOnlyList<TrunkDuelSynergyDefinition> SynergyList = BuildSynergies();
        private static readonly IReadOnlyList<TrunkDuelRelicSpec> RelicList = BuildRelics();
        private static readonly Dictionary<int, TrunkDuelRelicSpec> RelicById = IndexRelics(RelicList);
        private static readonly IReadOnlyList<TrunkDuelChapterSpec> ChapterList = BuildChapters();
        private static readonly IReadOnlyList<TrunkDuelStageSpec> CampaignStageList = BuildCampaignStages();

        public static IReadOnlyList<TrunkDuelHeroSpec> Heroes => HeroList;
        public static IReadOnlyList<TrunkDuelSynergyDefinition> Synergies => SynergyList;
        public static IReadOnlyList<TrunkDuelRelicSpec> Relics => RelicList;
        public static IReadOnlyList<TrunkDuelChapterSpec> Chapters => ChapterList;
        public static IReadOnlyList<TrunkDuelStageSpec> CampaignStages => CampaignStageList;

        public static IReadOnlyList<int> GetStarterHeroIds()
        {
            var starters = new List<int>(6);
            for (int i = 0; i < HeroList.Count; i++)
            {
                if (HeroList[i].StarterUnlocked)
                {
                    starters.Add(HeroList[i].Id);
                }
            }

            return starters.AsReadOnly();
        }

        public static bool TryGetHero(int heroId, out TrunkDuelHeroSpec hero)
        {
            return HeroById.TryGetValue(heroId, out hero);
        }

        public static TrunkDuelHeroSpec GetHero(int heroId)
        {
            if (!HeroById.TryGetValue(heroId, out TrunkDuelHeroSpec hero))
            {
                throw new KeyNotFoundException("Unknown TrunkDuel hero ID: " + heroId.ToString(CultureInfo.InvariantCulture));
            }

            return hero;
        }

        public static bool TryGetRelic(int relicId, out TrunkDuelRelicSpec relic)
        {
            return RelicById.TryGetValue(relicId, out relic);
        }

        public static TrunkDuelRelicSpec GetRelic(int relicId)
        {
            if (!RelicById.TryGetValue(relicId, out TrunkDuelRelicSpec relic))
            {
                throw new KeyNotFoundException("Unknown TrunkDuel relic ID: " + relicId.ToString(CultureInfo.InvariantCulture));
            }

            return relic;
        }

        public static string GetRelicIconResourceKey(TrunkDuelRelicSpec relic)
        {
            if (relic == null)
            {
                return "Art/Generated/Charms/hearthstone_ward";
            }

            string primaryStat = null;
            if (relic.StatBonuses.Count > 0)
            {
                primaryStat = relic.StatBonuses[0].StatKey;
            }
            else if (relic.BattleStartStatus != null && relic.BattleStartStatus.ModifiersPerStack.Count > 0)
            {
                primaryStat = relic.BattleStartStatus.ModifiersPerStack[0].StatKey;
            }

            switch (primaryStat)
            {
                case TrunkDuelStatKeys.MaxHealth:
                    return "Art/Generated/Charms/hearthstone_ward";
                case TrunkDuelStatKeys.Armor:
                    return "Art/Generated/Charms/iron_deflect_seal";
                case TrunkDuelStatKeys.AttackDamage:
                case TrunkDuelStatKeys.CritChance:
                    return "Art/Generated/Charms/posture_breaker_crest";
                case TrunkDuelStatKeys.AttackSpeed:
                case TrunkDuelStatKeys.SkillPower:
                case TrunkDuelStatKeys.AttackRange:
                    return "Art/Generated/Charms/stormdraw_quiver";
                default:
                    return "Art/Generated/Charms/hearthstone_ward";
            }
        }

        public static TrunkDuelStageSpec GetStage(int stageNumber)
        {
            if (stageNumber <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(stageNumber));
            }

            if (stageNumber <= CampaignStageList.Count)
            {
                return CampaignStageList[stageNumber - 1];
            }

            return CreateEndlessStage(stageNumber);
        }

        public static IReadOnlyList<TrunkDuelStageSpec> GetStagesInChapter(int chapterNumber)
        {
            if (chapterNumber < 1 || chapterNumber > CampaignChapterCount)
            {
                throw new ArgumentOutOfRangeException(nameof(chapterNumber));
            }

            int start = (chapterNumber - 1) * StagesPerChapter;
            var stages = new List<TrunkDuelStageSpec>(StagesPerChapter);
            for (int i = 0; i < StagesPerChapter; i++)
            {
                stages.Add(CampaignStageList[start + i]);
            }

            return stages.AsReadOnly();
        }

        public static string GetStageCounterHint(TrunkDuelStageSpec stage)
        {
            if (stage == null)
            {
                return string.Empty;
            }

            int themeChapter = stage.IsEndless
                ? ((Math.Max(1, stage.StageInChapter) - 1) % CampaignChapterCount) + 1
                : stage.ChapterNumber;

            if (stage.IsChapterBoss)
            {
                switch (themeChapter)
                {
                    case 1:
                        return "Counter Solar Bulwark: stack Arcanist skill burst or crit Marksmen to pierce 8s armor shields.";
                    case 2:
                        return "Counter Heartwood Regen: stack Marksman/Voidlantern DPS & crit relics to out-burst heavy HP pools.";
                    case 3:
                        return "Counter Overcharge Surge: bolster Vanguard armor & Dawnwatch wards to survive rapid chain crits.";
                    default:
                        return "Counter Rift Cataclysm: pair Dawnwatch/Ironroot HP & armor with fast backline burst before skills spike.";
                }
            }

            switch (themeChapter)
            {
                case 1:
                    return "Counter Dawnwatch lines: anchor Vanguards forward and focus backline Marksmen early.";
                case 2:
                    return "Counter Ironroot sustain: concentrate ranged fire on one lane to break bulky frontlines.";
                case 3:
                    return "Counter Stormspire speed: shield your rear row with armored Vanguards before storm cadence builds.";
                default:
                    return "Counter Voidlantern burst: keep fragile carries behind Vanguards and spread threat across rows.";
            }
        }

        public static TrunkDuelSynergyEvaluation EvaluateSynergies(IReadOnlyList<int> boardHeroIds)
        {
            var factionCounts = new Dictionary<TrunkDuelFaction, int>
            {
                { TrunkDuelFaction.Dawnwatch, 0 },
                { TrunkDuelFaction.Ironroot, 0 },
                { TrunkDuelFaction.Stormspire, 0 },
                { TrunkDuelFaction.Voidlantern, 0 }
            };

            var classCounts = new Dictionary<TrunkDuelHeroClass, int>
            {
                { TrunkDuelHeroClass.Vanguard, 0 },
                { TrunkDuelHeroClass.Marksman, 0 },
                { TrunkDuelHeroClass.Arcanist, 0 },
                { TrunkDuelHeroClass.Support, 0 }
            };

            var seen = new HashSet<int>();
            if (boardHeroIds != null)
            {
                for (int i = 0; i < boardHeroIds.Count; i++)
                {
                    int heroId = boardHeroIds[i];
                    if (seen.Add(heroId) && HeroById.TryGetValue(heroId, out TrunkDuelHeroSpec hero))
                    {
                        factionCounts[hero.Faction] = factionCounts[hero.Faction] + 1;
                        classCounts[hero.HeroClass] = classCounts[hero.HeroClass] + 1;
                    }
                }
            }

            var triggered = new List<TrunkDuelActiveSynergy>();
            var bonuses = new List<TrunkDuelStatBonus>();
            var statuses = new List<TrunkDuelBattleStatusSpec>();

            for (int i = 0; i < SynergyList.Count; i++)
            {
                TrunkDuelSynergyDefinition def = SynergyList[i];
                int count = def.Scope == TrunkDuelSynergyScope.Faction
                    ? factionCounts[def.Faction.Value]
                    : classCounts[def.HeroClass.Value];

                TrunkDuelSynergyTier highest = null;
                for (int t = 0; t < def.Tiers.Count; t++)
                {
                    TrunkDuelSynergyTier tier = def.Tiers[t];
                    if (count >= tier.RequiredCount)
                    {
                        highest = tier;
                    }
                }

                if (highest == null)
                {
                    continue;
                }

                triggered.Add(new TrunkDuelActiveSynergy(def, count, highest));
                for (int b = 0; b < highest.StatBonuses.Count; b++)
                {
                    bonuses.Add(highest.StatBonuses[b]);
                }

                for (int s = 0; s < highest.BattleStartStatuses.Count; s++)
                {
                    statuses.Add(highest.BattleStartStatuses[s]);
                }
            }

            return new TrunkDuelSynergyEvaluation(
                triggered.AsReadOnly(),
                bonuses.AsReadOnly(),
                statuses.AsReadOnly(),
                factionCounts,
                classCounts);
        }

        public static IReadOnlyList<TrunkDuelRelicSpec> DraftRelics(
            uint seed,
            int draftRound,
            IReadOnlyCollection<int> ownedRelicIds = null,
            int count = 3)
        {
            if (draftRound < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(draftRound));
            }

            if (count <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(count));
            }

            var excluded = ownedRelicIds == null ? new HashSet<int>() : new HashSet<int>(ownedRelicIds);
            var available = new List<TrunkDuelRelicSpec>(RelicList.Count);
            for (int i = 0; i < RelicList.Count; i++)
            {
                if (!excluded.Contains(RelicList[i].Id))
                {
                    available.Add(RelicList[i]);
                }
            }

            if (available.Count == 0)
            {
                available.AddRange(RelicList);
            }

            int take = Math.Min(count, available.Count);
            var picks = new List<TrunkDuelRelicSpec>(take);
            uint state = MixSeed(seed, (uint)draftRound);

            for (int slot = 0; slot < take; slot++)
            {
                int totalWeight = 0;
                for (int i = 0; i < available.Count; i++)
                {
                    totalWeight += GetRelicDraftWeight(available[i].Rarity, draftRound);
                }

                state = NextUInt32(state);
                int roll = (int)(state % (uint)totalWeight);
                int chosenIndex = 0;
                int cursor = 0;
                for (int i = 0; i < available.Count; i++)
                {
                    cursor += GetRelicDraftWeight(available[i].Rarity, draftRound);
                    if (roll < cursor)
                    {
                        chosenIndex = i;
                        break;
                    }
                }

                picks.Add(available[chosenIndex]);
                available.RemoveAt(chosenIndex);
            }

            return picks.AsReadOnly();
        }

        public static int EvaluateStarRating(
            TrunkDuelStageSpec stage,
            bool victory,
            int remainingLife,
            int battleDurationSeconds)
        {
            if (stage == null)
            {
                throw new ArgumentNullException(nameof(stage));
            }

            if (!victory)
            {
                return 0;
            }

            if (remainingLife >= stage.ThreeStarMinRemainingLife &&
                battleDurationSeconds <= stage.ThreeStarMaxDurationSeconds)
            {
                return 3;
            }

            if (remainingLife >= stage.TwoStarMinRemainingLife)
            {
                return 2;
            }

            return 1;
        }

        public static TrunkDuelStageSpec CreateEndlessStage(int floorNumber)
        {
            if (floorNumber < EndlessStartFloor)
            {
                throw new ArgumentOutOfRangeException(nameof(floorNumber), "Endless Tower starts at floor 17.");
            }

            int endlessDepth = floorNumber - CampaignStageCount;
            int themeIndex = (endlessDepth - 1) % CampaignChapterCount;
            TrunkDuelChapterSpec themeChapter = ChapterList[themeIndex];
            bool isAscensionBoss = endlessDepth % 5 == 0;

            int factionBaseId = 101 + (themeIndex * 4);
            int crossFactionBaseId = 101 + (((themeIndex + 1) % CampaignChapterCount) * 4);
            var enemies = new[]
            {
                factionBaseId,
                factionBaseId + 1,
                factionBaseId + 2,
                factionBaseId + 3,
                crossFactionBaseId,
                crossFactionBaseId + 2
            };

            int starTier = endlessDepth >= 10 ? 3 : 2;
            float powerMultiplier = 1.65f + (endlessDepth * 0.14f) + (isAscensionBoss ? 0.20f : 0f);
            int recommendedPower = 1350 + (endlessDepth * 140) + (isAscensionBoss ? 180 : 0);
            int firstShards = 22 + (endlessDepth * 2) + (isAscensionBoss ? 12 : 0);
            int repeatShards = 8 + (endlessDepth / 2);

            string stageCode = "E-" + floorNumber.ToString(CultureInfo.InvariantCulture);
            string title = isAscensionBoss
                ? "Endless Floor " + floorNumber.ToString(CultureInfo.InvariantCulture) + " · " + themeChapter.Name + " Sovereign"
                : "Endless Floor " + floorNumber.ToString(CultureInfo.InvariantCulture) + " · " + themeChapter.Name + " Echo";

            return new TrunkDuelStageSpec(
                stageNumber: floorNumber,
                chapterNumber: CampaignChapterCount + 1,
                stageInChapter: endlessDepth,
                stageCode: stageCode,
                name: title,
                formationTheme: themeChapter.Name + " Ascension",
                isChapterBoss: isAscensionBoss,
                isEndless: true,
                enemyHeroIds: enemies,
                enemyStarTier: starTier,
                enemyPowerMultiplier: powerMultiplier,
                recommendedPower: recommendedPower,
                firstClearShards: firstShards,
                repeatClearShards: repeatShards,
                bossMechanicName: themeChapter.BossMechanicTitle,
                bossMechanicDescription: themeChapter.BossMechanicSummary,
                twoStarMinRemainingLife: 2,
                threeStarMinRemainingLife: 3,
                threeStarMaxDurationSeconds: 45);
        }

        private static int GetRelicDraftWeight(TrunkDuelRelicRarity rarity, int draftRound)
        {
            if (rarity == TrunkDuelRelicRarity.Common)
            {
                return draftRound >= 6 ? 40 : 60;
            }

            if (rarity == TrunkDuelRelicRarity.Rare)
            {
                return draftRound >= 3 ? 38 : 30;
            }

            return draftRound >= 6 ? 22 : draftRound >= 3 ? 14 : 10;
        }

        private static uint MixSeed(uint seed, uint round)
        {
            uint value = seed ^ ((round + 1u) * 0x9E3779B9u);
            value ^= value >> 16;
            value *= 0x85EBCA6Bu;
            value ^= value >> 13;
            value *= 0xC2B2AE35u;
            value ^= value >> 16;
            return value == 0u ? 0xA5A5A5A5u : value;
        }

        private static uint NextUInt32(uint state)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return state == 0u ? 0x6D2B79F5u : state;
        }

        private static Dictionary<int, TrunkDuelHeroSpec> IndexHeroes(IReadOnlyList<TrunkDuelHeroSpec> list)
        {
            var map = new Dictionary<int, TrunkDuelHeroSpec>(list.Count);
            for (int i = 0; i < list.Count; i++)
            {
                map.Add(list[i].Id, list[i]);
            }

            return map;
        }

        private static Dictionary<int, TrunkDuelRelicSpec> IndexRelics(IReadOnlyList<TrunkDuelRelicSpec> list)
        {
            var map = new Dictionary<int, TrunkDuelRelicSpec>(list.Count);
            for (int i = 0; i < list.Count; i++)
            {
                map.Add(list[i].Id, list[i]);
            }

            return map;
        }

        private static IReadOnlyList<TrunkDuelHeroSpec> BuildHeroes()
        {
            var list = new List<TrunkDuelHeroSpec>(16)
            {
                // Dawnwatch (101..104)
                new TrunkDuelHeroSpec(
                    101, "dawnwatch_paladin", "Solen Aegis", "SA",
                    TrunkDuelFaction.Dawnwatch, TrunkDuelHeroClass.Vanguard,
                    baseHealth: 420, baseDamage: 34, baseRange: 1, baseAttackSpeed: 0.90f, baseArmor: 24,
                    activeSkill: new TrunkDuelActiveSkillSpec(
                        "skill_solar_bulwark", "Solar Bulwark",
                        "Raises a radiant wall that bolsters armor and reflects frontline strikes.",
                        cooldownTicks: 14, powerRatio: 1.45f,
                        selfBuff: new TrunkDuelBattleStatusSpec(
                            "buff_solar_bulwark", "Solar Bulwark", 6.0d, 1,
                            new[] { "buff", "shield" },
                            new[] { new TrunkDuelStatBonus("solar_bulwark_armor", TrunkDuelStatKeys.Armor, TrunkDuelStatModMode.Flat, 18f, "skill_solar_bulwark") })),
                    twoStarMultiplier: 1.65f, threeStarMultiplier: 2.50f,
                    starterUnlocked: true, unlockChapterRequirement: 0, unlockStarRequirement: 0, unlockShardCost: 0),

                new TrunkDuelHeroSpec(
                    102, "dawnwatch_archer", "Lyra Sunbow", "LS",
                    TrunkDuelFaction.Dawnwatch, TrunkDuelHeroClass.Marksman,
                    baseHealth: 265, baseDamage: 46, baseRange: 4, baseAttackSpeed: 1.15f, baseArmor: 8,
                    activeSkill: new TrunkDuelActiveSkillSpec(
                        "skill_sunpierce_volley", "Sunpierce Volley",
                        "Fires twin solar arrows that deal critical burst down a lane.",
                        cooldownTicks: 12, powerRatio: 1.75f),
                    twoStarMultiplier: 1.65f, threeStarMultiplier: 2.55f,
                    starterUnlocked: true, unlockChapterRequirement: 0, unlockStarRequirement: 0, unlockShardCost: 0),

                new TrunkDuelHeroSpec(
                    103, "dawnwatch_priest", "Caelum Dawnweaver", "CD",
                    TrunkDuelFaction.Dawnwatch, TrunkDuelHeroClass.Support,
                    baseHealth: 295, baseDamage: 28, baseRange: 3, baseAttackSpeed: 0.95f, baseArmor: 12,
                    activeSkill: new TrunkDuelActiveSkillSpec(
                        "skill_dawn_benediction", "Dawn Benediction",
                        "Restores wounded allies and imbues them with radiant fervor.",
                        cooldownTicks: 13, powerRatio: 1.50f,
                        selfBuff: new TrunkDuelBattleStatusSpec(
                            "buff_dawn_fervor", "Dawn Fervor", 5.0d, 2,
                            new[] { "buff", "radiant" },
                            new[] { new TrunkDuelStatBonus("dawn_fervor_sp", TrunkDuelStatKeys.SkillPower, TrunkDuelStatModMode.PercentAdd, 0.15f, "skill_dawn_benediction") })),
                    twoStarMultiplier: 1.60f, threeStarMultiplier: 2.45f,
                    starterUnlocked: false, unlockChapterRequirement: 1, unlockStarRequirement: 6, unlockShardCost: 15),

                new TrunkDuelHeroSpec(
                    104, "dawnwatch_solaris", "Aurelia Flare", "AF",
                    TrunkDuelFaction.Dawnwatch, TrunkDuelHeroClass.Arcanist,
                    baseHealth: 255, baseDamage: 52, baseRange: 3, baseAttackSpeed: 1.00f, baseArmor: 9,
                    activeSkill: new TrunkDuelActiveSkillSpec(
                        "skill_corona_lance", "Corona Lance",
                        "Calls down a searing solar beam that melts frontline armor.",
                        cooldownTicks: 13, powerRatio: 2.05f),
                    twoStarMultiplier: 1.70f, threeStarMultiplier: 2.60f,
                    starterUnlocked: false, unlockChapterRequirement: 2, unlockStarRequirement: 16, unlockShardCost: 30),

                // Ironroot (105..108)
                new TrunkDuelHeroSpec(
                    105, "ironroot_warden", "Bram Oakshield", "BO",
                    TrunkDuelFaction.Ironroot, TrunkDuelHeroClass.Vanguard,
                    baseHealth: 455, baseDamage: 32, baseRange: 1, baseAttackSpeed: 0.82f, baseArmor: 28,
                    activeSkill: new TrunkDuelActiveSkillSpec(
                        "skill_barkskin_slam", "Barkskin Slam",
                        "Roots nearby foes while thickening heartwood plating.",
                        cooldownTicks: 15, powerRatio: 1.40f,
                        selfBuff: new TrunkDuelBattleStatusSpec(
                            "buff_heartwood_plate", "Heartwood Plate", 6.5d, 1,
                            new[] { "buff", "defense" },
                            new[] { new TrunkDuelStatBonus("heartwood_hp", TrunkDuelStatKeys.MaxHealth, TrunkDuelStatModMode.PercentAdd, 0.18f, "skill_barkskin_slam") })),
                    twoStarMultiplier: 1.68f, threeStarMultiplier: 2.55f,
                    starterUnlocked: true, unlockChapterRequirement: 0, unlockStarRequirement: 0, unlockShardCost: 0),

                new TrunkDuelHeroSpec(
                    106, "ironroot_ranger", "Thorn Vale", "TV",
                    TrunkDuelFaction.Ironroot, TrunkDuelHeroClass.Marksman,
                    baseHealth: 280, baseDamage: 44, baseRange: 4, baseAttackSpeed: 1.12f, baseArmor: 10,
                    activeSkill: new TrunkDuelActiveSkillSpec(
                        "skill_briar_barrage", "Briar Barrage",
                        "Launches barbed bolts that splinter across adjacent enemies.",
                        cooldownTicks: 12, powerRatio: 1.70f),
                    twoStarMultiplier: 1.65f, threeStarMultiplier: 2.50f,
                    starterUnlocked: true, unlockChapterRequirement: 0, unlockStarRequirement: 0, unlockShardCost: 0),

                new TrunkDuelHeroSpec(
                    107, "ironroot_druid", "Sylva Mossheart", "SM",
                    TrunkDuelFaction.Ironroot, TrunkDuelHeroClass.Support,
                    baseHealth: 315, baseDamage: 26, baseRange: 3, baseAttackSpeed: 0.92f, baseArmor: 14,
                    activeSkill: new TrunkDuelActiveSkillSpec(
                        "skill_grove_renewal", "Grove Renewal",
                        "Weaves living moss over allies, steadily restoring vitality.",
                        cooldownTicks: 14, powerRatio: 1.55f),
                    twoStarMultiplier: 1.62f, threeStarMultiplier: 2.48f,
                    starterUnlocked: false, unlockChapterRequirement: 1, unlockStarRequirement: 9, unlockShardCost: 18),

                new TrunkDuelHeroSpec(
                    108, "ironroot_geomancer", "Garrick Stonebark", "GS",
                    TrunkDuelFaction.Ironroot, TrunkDuelHeroClass.Arcanist,
                    baseHealth: 300, baseDamage: 48, baseRange: 3, baseAttackSpeed: 0.94f, baseArmor: 16,
                    activeSkill: new TrunkDuelActiveSkillSpec(
                        "skill_tectonic_bloom", "Tectonic Bloom",
                        "Shatters the battlefield lane with obsidian roots.",
                        cooldownTicks: 14, powerRatio: 1.95f),
                    twoStarMultiplier: 1.68f, threeStarMultiplier: 2.58f,
                    starterUnlocked: false, unlockChapterRequirement: 3, unlockStarRequirement: 26, unlockShardCost: 40),

                // Stormspire (109..112)
                new TrunkDuelHeroSpec(
                    109, "stormspire_voltknight", "Kael Voltguard", "KV",
                    TrunkDuelFaction.Stormspire, TrunkDuelHeroClass.Vanguard,
                    baseHealth: 390, baseDamage: 38, baseRange: 1, baseAttackSpeed: 1.05f, baseArmor: 20,
                    activeSkill: new TrunkDuelActiveSkillSpec(
                        "skill_arc_aegis", "Arc Aegis",
                        "Charges gauntlets with storm arcs, accelerating strikes.",
                        cooldownTicks: 12, powerRatio: 1.55f,
                        selfBuff: new TrunkDuelBattleStatusSpec(
                            "buff_arc_haste", "Arc Haste", 5.0d, 2,
                            new[] { "buff", "haste" },
                            new[] { new TrunkDuelStatBonus("arc_haste_aspd", TrunkDuelStatKeys.AttackSpeed, TrunkDuelStatModMode.PercentAdd, 0.20f, "skill_arc_aegis") })),
                    twoStarMultiplier: 1.66f, threeStarMultiplier: 2.52f,
                    starterUnlocked: false, unlockChapterRequirement: 1, unlockStarRequirement: 10, unlockShardCost: 20),

                new TrunkDuelHeroSpec(
                    110, "stormspire_sniper", "Vex Railshot", "VR",
                    TrunkDuelFaction.Stormspire, TrunkDuelHeroClass.Marksman,
                    baseHealth: 250, baseDamage: 50, baseRange: 5, baseAttackSpeed: 1.22f, baseArmor: 7,
                    activeSkill: new TrunkDuelActiveSkillSpec(
                        "skill_capacitor_snipe", "Capacitor Snipe",
                        "Fires a high-velocity rail slug targeting the highest-threat enemy.",
                        cooldownTicks: 11, powerRatio: 1.90f),
                    twoStarMultiplier: 1.68f, threeStarMultiplier: 2.60f,
                    starterUnlocked: false, unlockChapterRequirement: 2, unlockStarRequirement: 18, unlockShardCost: 25),

                new TrunkDuelHeroSpec(
                    111, "stormspire_mage", "Zephira Arc", "ZA",
                    TrunkDuelFaction.Stormspire, TrunkDuelHeroClass.Arcanist,
                    baseHealth: 245, baseDamage: 54, baseRange: 3, baseAttackSpeed: 1.08f, baseArmor: 8,
                    activeSkill: new TrunkDuelActiveSkillSpec(
                        "skill_chain_tempest", "Chain Tempest",
                        "Unleashes forked lightning that bounces across up to 3 enemies.",
                        cooldownTicks: 11, powerRatio: 2.00f),
                    twoStarMultiplier: 1.70f, threeStarMultiplier: 2.62f,
                    starterUnlocked: true, unlockChapterRequirement: 0, unlockStarRequirement: 0, unlockShardCost: 0),

                new TrunkDuelHeroSpec(
                    112, "stormspire_conduit", "Orin Tempest", "OT",
                    TrunkDuelFaction.Stormspire, TrunkDuelHeroClass.Support,
                    baseHealth: 285, baseDamage: 30, baseRange: 3, baseAttackSpeed: 1.05f, baseArmor: 11,
                    activeSkill: new TrunkDuelActiveSkillSpec(
                        "skill_tailwind_coil", "Tailwind Coil",
                        "Supercharges squad attack cadence and refreshes cooldown momentum.",
                        cooldownTicks: 13, powerRatio: 1.45f),
                    twoStarMultiplier: 1.64f, threeStarMultiplier: 2.48f,
                    starterUnlocked: false, unlockChapterRequirement: 3, unlockStarRequirement: 28, unlockShardCost: 35),

                // Voidlantern (113..116)
                new TrunkDuelHeroSpec(
                    113, "voidlantern_sentinel", "Nyx Duskwarden", "ND",
                    TrunkDuelFaction.Voidlantern, TrunkDuelHeroClass.Vanguard,
                    baseHealth: 405, baseDamage: 39, baseRange: 1, baseAttackSpeed: 0.96f, baseArmor: 22,
                    activeSkill: new TrunkDuelActiveSkillSpec(
                        "skill_eclipse_ward", "Eclipse Ward",
                        "Drains enemy resolve into a void veil that amplifies retaliation.",
                        cooldownTicks: 13, powerRatio: 1.60f),
                    twoStarMultiplier: 1.68f, threeStarMultiplier: 2.55f,
                    starterUnlocked: false, unlockChapterRequirement: 2, unlockStarRequirement: 20, unlockShardCost: 30),

                new TrunkDuelHeroSpec(
                    114, "voidlantern_stalker", "Sable Nightbolt", "SN",
                    TrunkDuelFaction.Voidlantern, TrunkDuelHeroClass.Marksman,
                    baseHealth: 260, baseDamage: 53, baseRange: 4, baseAttackSpeed: 1.20f, baseArmor: 9,
                    activeSkill: new TrunkDuelActiveSkillSpec(
                        "skill_phantom_mark", "Phantom Mark",
                        "Marks a backline target for devastating critical execution.",
                        cooldownTicks: 11, powerRatio: 1.95f),
                    twoStarMultiplier: 1.70f, threeStarMultiplier: 2.62f,
                    starterUnlocked: false, unlockChapterRequirement: 3, unlockStarRequirement: 30, unlockShardCost: 40),

                new TrunkDuelHeroSpec(
                    115, "voidlantern_warlock", "Malakor Rift", "MR",
                    TrunkDuelFaction.Voidlantern, TrunkDuelHeroClass.Arcanist,
                    baseHealth: 260, baseDamage: 58, baseRange: 3, baseAttackSpeed: 1.02f, baseArmor: 10,
                    activeSkill: new TrunkDuelActiveSkillSpec(
                        "skill_singularity_collapse", "Singularity Collapse",
                        "Tears open a void lantern rift that detonates with amplified skill power.",
                        cooldownTicks: 12, powerRatio: 2.25f),
                    twoStarMultiplier: 1.72f, threeStarMultiplier: 2.68f,
                    starterUnlocked: false, unlockChapterRequirement: 4, unlockStarRequirement: 38, unlockShardCost: 50),

                new TrunkDuelHeroSpec(
                    116, "voidlantern_oracle", "Vespera Shroud", "VS",
                    TrunkDuelFaction.Voidlantern, TrunkDuelHeroClass.Support,
                    baseHealth: 290, baseDamage: 32, baseRange: 3, baseAttackSpeed: 1.00f, baseArmor: 12,
                    activeSkill: new TrunkDuelActiveSkillSpec(
                        "skill_twilight_omen", "Twilight Omen",
                        "Cloaks allies in twilight mist, raising crit chance and skill potency.",
                        cooldownTicks: 12, powerRatio: 1.60f,
                        selfBuff: new TrunkDuelBattleStatusSpec(
                            "buff_twilight_omen", "Twilight Omen", 6.0d, 1,
                            new[] { "buff", "void" },
                            new[] { new TrunkDuelStatBonus("twilight_omen_crit", TrunkDuelStatKeys.CritChance, TrunkDuelStatModMode.Flat, 0.12f, "skill_twilight_omen") })),
                    twoStarMultiplier: 1.64f, threeStarMultiplier: 2.50f,
                    starterUnlocked: true, unlockChapterRequirement: 0, unlockStarRequirement: 0, unlockShardCost: 0)
            };

            return list.AsReadOnly();
        }

        private static IReadOnlyList<TrunkDuelSynergyDefinition> BuildSynergies()
        {
            var list = new List<TrunkDuelSynergyDefinition>(8)
            {
                // 4 Factions
                new TrunkDuelSynergyDefinition(
                    "syn_faction_dawnwatch", "Dawnwatch", TrunkDuelSynergyScope.Faction, TrunkDuelFaction.Dawnwatch, null,
                    new[]
                    {
                        new TrunkDuelSynergyTier(
                            2, "Dawnwatch (2)", "+12% Max HP, +8 Armor, and Radiant Opening Ward (8s).",
                            new[]
                            {
                                new TrunkDuelStatBonus("syn_dawn_2_hp", TrunkDuelStatKeys.MaxHealth, TrunkDuelStatModMode.PercentAdd, 0.12f, "syn_faction_dawnwatch"),
                                new TrunkDuelStatBonus("syn_dawn_2_armor", TrunkDuelStatKeys.Armor, TrunkDuelStatModMode.Flat, 8f, "syn_faction_dawnwatch")
                            },
                            new[]
                            {
                                new TrunkDuelBattleStatusSpec("status_dawnwatch_ward", "Dawnwatch Ward", 8.0d, 1, new[] { "synergy", "buff", "dawnwatch" },
                                    new[] { new TrunkDuelStatBonus("ward_armor", TrunkDuelStatKeys.Armor, TrunkDuelStatModMode.Flat, 10f, "status_dawnwatch_ward") })
                            }),
                        new TrunkDuelSynergyTier(
                            4, "Dawnwatch (4)", "+28% Max HP, +20 Armor, +15% Attack Damage, and Solar Bastion (12s).",
                            new[]
                            {
                                new TrunkDuelStatBonus("syn_dawn_4_hp", TrunkDuelStatKeys.MaxHealth, TrunkDuelStatModMode.PercentAdd, 0.28f, "syn_faction_dawnwatch"),
                                new TrunkDuelStatBonus("syn_dawn_4_armor", TrunkDuelStatKeys.Armor, TrunkDuelStatModMode.Flat, 20f, "syn_faction_dawnwatch"),
                                new TrunkDuelStatBonus("syn_dawn_4_dmg", TrunkDuelStatKeys.AttackDamage, TrunkDuelStatModMode.PercentAdd, 0.15f, "syn_faction_dawnwatch")
                            },
                            new[]
                            {
                                new TrunkDuelBattleStatusSpec("status_dawnwatch_bastion", "Solar Bastion", 12.0d, 1, new[] { "synergy", "buff", "dawnwatch" },
                                    new[]
                                    {
                                        new TrunkDuelStatBonus("bastion_armor", TrunkDuelStatKeys.Armor, TrunkDuelStatModMode.Flat, 22f, "status_dawnwatch_bastion"),
                                        new TrunkDuelStatBonus("bastion_dmg", TrunkDuelStatKeys.AttackDamage, TrunkDuelStatModMode.PercentAdd, 0.12f, "status_dawnwatch_bastion")
                                    })
                            })
                    }),

                new TrunkDuelSynergyDefinition(
                    "syn_faction_ironroot", "Ironroot", TrunkDuelSynergyScope.Faction, TrunkDuelFaction.Ironroot, null,
                    new[]
                    {
                        new TrunkDuelSynergyTier(
                            2, "Ironroot (2)", "+18% Max HP and Deepwood Vitality (10s).",
                            new[]
                            {
                                new TrunkDuelStatBonus("syn_iron_2_hp", TrunkDuelStatKeys.MaxHealth, TrunkDuelStatModMode.PercentAdd, 0.18f, "syn_faction_ironroot")
                            },
                            new[]
                            {
                                new TrunkDuelBattleStatusSpec("status_ironroot_vitality", "Deepwood Vitality", 10.0d, 1, new[] { "synergy", "buff", "ironroot" },
                                    new[] { new TrunkDuelStatBonus("vitality_hp", TrunkDuelStatKeys.MaxHealth, TrunkDuelStatModMode.Flat, 45f, "status_ironroot_vitality") })
                            }),
                        new TrunkDuelSynergyTier(
                            4, "Ironroot (4)", "+40% Max HP, +16 Armor, and Ancient Canopy (permanent).",
                            new[]
                            {
                                new TrunkDuelStatBonus("syn_iron_4_hp", TrunkDuelStatKeys.MaxHealth, TrunkDuelStatModMode.PercentAdd, 0.40f, "syn_faction_ironroot"),
                                new TrunkDuelStatBonus("syn_iron_4_armor", TrunkDuelStatKeys.Armor, TrunkDuelStatModMode.Flat, 16f, "syn_faction_ironroot")
                            },
                            new[]
                            {
                                new TrunkDuelBattleStatusSpec("status_ironroot_canopy", "Ancient Canopy", 0.0d, 1, new[] { "synergy", "buff", "ironroot" },
                                    new[]
                                    {
                                        new TrunkDuelStatBonus("canopy_hp", TrunkDuelStatKeys.MaxHealth, TrunkDuelStatModMode.Flat, 110f, "status_ironroot_canopy"),
                                        new TrunkDuelStatBonus("canopy_dmg", TrunkDuelStatKeys.AttackDamage, TrunkDuelStatModMode.PercentAdd, 0.12f, "status_ironroot_canopy")
                                    })
                            })
                    }),

                new TrunkDuelSynergyDefinition(
                    "syn_faction_stormspire", "Stormspire", TrunkDuelSynergyScope.Faction, TrunkDuelFaction.Stormspire, null,
                    new[]
                    {
                        new TrunkDuelSynergyTier(
                            2, "Stormspire (2)", "+18% Attack Speed and Static Surge (8s).",
                            new[]
                            {
                                new TrunkDuelStatBonus("syn_storm_2_aspd", TrunkDuelStatKeys.AttackSpeed, TrunkDuelStatModMode.PercentAdd, 0.18f, "syn_faction_stormspire")
                            },
                            new[]
                            {
                                new TrunkDuelBattleStatusSpec("status_stormspire_surge", "Static Surge", 8.0d, 1, new[] { "synergy", "buff", "stormspire" },
                                    new[] { new TrunkDuelStatBonus("surge_aspd", TrunkDuelStatKeys.AttackSpeed, TrunkDuelStatModMode.PercentAdd, 0.12f, "status_stormspire_surge") })
                            }),
                        new TrunkDuelSynergyTier(
                            4, "Stormspire (4)", "+38% Attack Speed, +20% Skill Power, and Tempest Overdrive (12s).",
                            new[]
                            {
                                new TrunkDuelStatBonus("syn_storm_4_aspd", TrunkDuelStatKeys.AttackSpeed, TrunkDuelStatModMode.PercentAdd, 0.38f, "syn_faction_stormspire"),
                                new TrunkDuelStatBonus("syn_storm_4_sp", TrunkDuelStatKeys.SkillPower, TrunkDuelStatModMode.PercentAdd, 0.20f, "syn_faction_stormspire")
                            },
                            new[]
                            {
                                new TrunkDuelBattleStatusSpec("status_stormspire_overdrive", "Tempest Overdrive", 12.0d, 1, new[] { "synergy", "buff", "stormspire" },
                                    new[]
                                    {
                                        new TrunkDuelStatBonus("overdrive_aspd", TrunkDuelStatKeys.AttackSpeed, TrunkDuelStatModMode.PercentAdd, 0.25f, "status_stormspire_overdrive"),
                                        new TrunkDuelStatBonus("overdrive_crit", TrunkDuelStatKeys.CritChance, TrunkDuelStatModMode.Flat, 0.10f, "status_stormspire_overdrive")
                                    })
                            })
                    }),

                new TrunkDuelSynergyDefinition(
                    "syn_faction_voidlantern", "Voidlantern", TrunkDuelSynergyScope.Faction, TrunkDuelFaction.Voidlantern, null,
                    new[]
                    {
                        new TrunkDuelSynergyTier(
                            2, "Voidlantern (2)", "+16% Attack Damage, +10% Crit Chance, and Rift Ambush (8s).",
                            new[]
                            {
                                new TrunkDuelStatBonus("syn_void_2_dmg", TrunkDuelStatKeys.AttackDamage, TrunkDuelStatModMode.PercentAdd, 0.16f, "syn_faction_voidlantern"),
                                new TrunkDuelStatBonus("syn_void_2_crit", TrunkDuelStatKeys.CritChance, TrunkDuelStatModMode.Flat, 0.10f, "syn_faction_voidlantern")
                            },
                            new[]
                            {
                                new TrunkDuelBattleStatusSpec("status_void_ambush", "Rift Ambush", 8.0d, 1, new[] { "synergy", "buff", "voidlantern" },
                                    new[] { new TrunkDuelStatBonus("ambush_dmg", TrunkDuelStatKeys.AttackDamage, TrunkDuelStatModMode.PercentAdd, 0.12f, "status_void_ambush") })
                            }),
                        new TrunkDuelSynergyTier(
                            4, "Voidlantern (4)", "+36% Attack Damage, +22% Crit Chance, +25% Skill Power, and Eclipse Dominion.",
                            new[]
                            {
                                new TrunkDuelStatBonus("syn_void_4_dmg", TrunkDuelStatKeys.AttackDamage, TrunkDuelStatModMode.PercentAdd, 0.36f, "syn_faction_voidlantern"),
                                new TrunkDuelStatBonus("syn_void_4_crit", TrunkDuelStatKeys.CritChance, TrunkDuelStatModMode.Flat, 0.22f, "syn_faction_voidlantern"),
                                new TrunkDuelStatBonus("syn_void_4_sp", TrunkDuelStatKeys.SkillPower, TrunkDuelStatModMode.PercentAdd, 0.25f, "syn_faction_voidlantern")
                            },
                            new[]
                            {
                                new TrunkDuelBattleStatusSpec("status_void_dominion", "Eclipse Dominion", 12.0d, 1, new[] { "synergy", "buff", "voidlantern" },
                                    new[] { new TrunkDuelStatBonus("dominion_sp", TrunkDuelStatKeys.SkillPower, TrunkDuelStatModMode.PercentAdd, 0.25f, "status_void_dominion") })
                            })
                    }),

                // 4 Classes
                new TrunkDuelSynergyDefinition(
                    "syn_class_vanguard", "Vanguard", TrunkDuelSynergyScope.HeroClass, null, TrunkDuelHeroClass.Vanguard,
                    new[]
                    {
                        new TrunkDuelSynergyTier(
                            2, "Vanguard (2)", "+14 Armor and +10% Max HP to squad.",
                            new[]
                            {
                                new TrunkDuelStatBonus("syn_vgd_2_armor", TrunkDuelStatKeys.Armor, TrunkDuelStatModMode.Flat, 14f, "syn_class_vanguard"),
                                new TrunkDuelStatBonus("syn_vgd_2_hp", TrunkDuelStatKeys.MaxHealth, TrunkDuelStatModMode.PercentAdd, 0.10f, "syn_class_vanguard")
                            },
                            Array.Empty<TrunkDuelBattleStatusSpec>()),
                        new TrunkDuelSynergyTier(
                            4, "Vanguard (4)", "+32 Armor, +24% Max HP, and Unbreakable Line (12s).",
                            new[]
                            {
                                new TrunkDuelStatBonus("syn_vgd_4_armor", TrunkDuelStatKeys.Armor, TrunkDuelStatModMode.Flat, 32f, "syn_class_vanguard"),
                                new TrunkDuelStatBonus("syn_vgd_4_hp", TrunkDuelStatKeys.MaxHealth, TrunkDuelStatModMode.PercentAdd, 0.24f, "syn_class_vanguard")
                            },
                            new[]
                            {
                                new TrunkDuelBattleStatusSpec("status_vanguard_line", "Unbreakable Line", 12.0d, 1, new[] { "synergy", "buff", "vanguard" },
                                    new[] { new TrunkDuelStatBonus("line_armor", TrunkDuelStatKeys.Armor, TrunkDuelStatModMode.Flat, 20f, "status_vanguard_line") })
                            })
                    }),

                new TrunkDuelSynergyDefinition(
                    "syn_class_marksman", "Marksman", TrunkDuelSynergyScope.HeroClass, null, TrunkDuelHeroClass.Marksman,
                    new[]
                    {
                        new TrunkDuelSynergyTier(
                            2, "Marksman (2)", "+14% Attack Damage and +12% Crit Chance.",
                            new[]
                            {
                                new TrunkDuelStatBonus("syn_mrk_2_dmg", TrunkDuelStatKeys.AttackDamage, TrunkDuelStatModMode.PercentAdd, 0.14f, "syn_class_marksman"),
                                new TrunkDuelStatBonus("syn_mrk_2_crit", TrunkDuelStatKeys.CritChance, TrunkDuelStatModMode.Flat, 0.12f, "syn_class_marksman")
                            },
                            Array.Empty<TrunkDuelBattleStatusSpec>()),
                        new TrunkDuelSynergyTier(
                            4, "Marksman (4)", "+30% Attack Damage, +25% Crit Chance, +1 Range, and Deadeye Focus (10s).",
                            new[]
                            {
                                new TrunkDuelStatBonus("syn_mrk_4_dmg", TrunkDuelStatKeys.AttackDamage, TrunkDuelStatModMode.PercentAdd, 0.30f, "syn_class_marksman"),
                                new TrunkDuelStatBonus("syn_mrk_4_crit", TrunkDuelStatKeys.CritChance, TrunkDuelStatModMode.Flat, 0.25f, "syn_class_marksman"),
                                new TrunkDuelStatBonus("syn_mrk_4_rng", TrunkDuelStatKeys.AttackRange, TrunkDuelStatModMode.Flat, 1f, "syn_class_marksman")
                            },
                            new[]
                            {
                                new TrunkDuelBattleStatusSpec("status_marksman_deadeye", "Deadeye Focus", 10.0d, 1, new[] { "synergy", "buff", "marksman" },
                                    new[] { new TrunkDuelStatBonus("deadeye_aspd", TrunkDuelStatKeys.AttackSpeed, TrunkDuelStatModMode.PercentAdd, 0.20f, "status_marksman_deadeye") })
                            })
                    }),

                new TrunkDuelSynergyDefinition(
                    "syn_class_arcanist", "Arcanist", TrunkDuelSynergyScope.HeroClass, null, TrunkDuelHeroClass.Arcanist,
                    new[]
                    {
                        new TrunkDuelSynergyTier(
                            2, "Arcanist (2)", "+25% Skill Power and Arcane Resonance (10s).",
                            new[]
                            {
                                new TrunkDuelStatBonus("syn_arc_2_sp", TrunkDuelStatKeys.SkillPower, TrunkDuelStatModMode.PercentAdd, 0.25f, "syn_class_arcanist")
                            },
                            new[]
                            {
                                new TrunkDuelBattleStatusSpec("status_arcanist_resonance", "Arcane Resonance", 10.0d, 1, new[] { "synergy", "buff", "arcanist" },
                                    new[] { new TrunkDuelStatBonus("resonance_sp", TrunkDuelStatKeys.SkillPower, TrunkDuelStatModMode.PercentAdd, 0.15f, "status_arcanist_resonance") })
                            }),
                        new TrunkDuelSynergyTier(
                            4, "Arcanist (4)", "+60% Skill Power, +15% Attack Damage, and Astral Conduit (permanent).",
                            new[]
                            {
                                new TrunkDuelStatBonus("syn_arc_4_sp", TrunkDuelStatKeys.SkillPower, TrunkDuelStatModMode.PercentAdd, 0.60f, "syn_class_arcanist"),
                                new TrunkDuelStatBonus("syn_arc_4_dmg", TrunkDuelStatKeys.AttackDamage, TrunkDuelStatModMode.PercentAdd, 0.15f, "syn_class_arcanist")
                            },
                            new[]
                            {
                                new TrunkDuelBattleStatusSpec("status_arcanist_conduit", "Astral Conduit", 0.0d, 1, new[] { "synergy", "buff", "arcanist" },
                                    new[] { new TrunkDuelStatBonus("conduit_sp", TrunkDuelStatKeys.SkillPower, TrunkDuelStatModMode.PercentAdd, 0.30f, "status_arcanist_conduit") })
                            })
                    }),

                new TrunkDuelSynergyDefinition(
                    "syn_class_support", "Support", TrunkDuelSynergyScope.HeroClass, null, TrunkDuelHeroClass.Support,
                    new[]
                    {
                        new TrunkDuelSynergyTier(
                            2, "Support (2)", "+10% Max HP, +12% Attack Speed, and Rallying Aura (10s).",
                            new[]
                            {
                                new TrunkDuelStatBonus("syn_sup_2_hp", TrunkDuelStatKeys.MaxHealth, TrunkDuelStatModMode.PercentAdd, 0.10f, "syn_class_support"),
                                new TrunkDuelStatBonus("syn_sup_2_aspd", TrunkDuelStatKeys.AttackSpeed, TrunkDuelStatModMode.PercentAdd, 0.12f, "syn_class_support")
                            },
                            new[]
                            {
                                new TrunkDuelBattleStatusSpec("status_support_rally", "Rallying Aura", 10.0d, 1, new[] { "synergy", "buff", "support" },
                                    new[] { new TrunkDuelStatBonus("rally_dmg", TrunkDuelStatKeys.AttackDamage, TrunkDuelStatModMode.PercentAdd, 0.08f, "status_support_rally") })
                            }),
                        new TrunkDuelSynergyTier(
                            4, "Support (4)", "+24% Max HP, +25% Attack Speed, +25% Skill Power, and Sanctuary Hymn.",
                            new[]
                            {
                                new TrunkDuelStatBonus("syn_sup_4_hp", TrunkDuelStatKeys.MaxHealth, TrunkDuelStatModMode.PercentAdd, 0.24f, "syn_class_support"),
                                new TrunkDuelStatBonus("syn_sup_4_aspd", TrunkDuelStatKeys.AttackSpeed, TrunkDuelStatModMode.PercentAdd, 0.25f, "syn_class_support"),
                                new TrunkDuelStatBonus("syn_sup_4_sp", TrunkDuelStatKeys.SkillPower, TrunkDuelStatModMode.PercentAdd, 0.25f, "syn_class_support")
                            },
                            new[]
                            {
                                new TrunkDuelBattleStatusSpec("status_support_hymn", "Sanctuary Hymn", 0.0d, 1, new[] { "synergy", "buff", "support" },
                                    new[] { new TrunkDuelStatBonus("hymn_armor", TrunkDuelStatKeys.Armor, TrunkDuelStatModMode.Flat, 18f, "status_support_hymn") })
                            })
                    })
            };

            return list.AsReadOnly();
        }

        private static IReadOnlyList<TrunkDuelRelicSpec> BuildRelics()
        {
            var list = new List<TrunkDuelRelicSpec>(24)
            {
                // 10 Common Relics (201..210)
                new TrunkDuelRelicSpec(201, "relic_whetstone", "Causeway Whetstone", TrunkDuelRelicRarity.Common,
                    "+6 flat Attack Damage for all squad heroes.",
                    new[] { new TrunkDuelStatBonus("relic_201_dmg", TrunkDuelStatKeys.AttackDamage, TrunkDuelStatModMode.Flat, 6f, "relic_201") }),

                new TrunkDuelRelicSpec(202, "relic_oak_charm", "Oakbark Charm", TrunkDuelRelicRarity.Common,
                    "+45 flat Max HP for all squad heroes.",
                    new[] { new TrunkDuelStatBonus("relic_202_hp", TrunkDuelStatKeys.MaxHealth, TrunkDuelStatModMode.Flat, 45f, "relic_202") }),

                new TrunkDuelRelicSpec(203, "relic_iron_rivets", "Ironclad Rivets", TrunkDuelRelicRarity.Common,
                    "+8 Armor for all squad heroes.",
                    new[] { new TrunkDuelStatBonus("relic_203_armor", TrunkDuelStatKeys.Armor, TrunkDuelStatModMode.Flat, 8f, "relic_203") }),

                new TrunkDuelRelicSpec(204, "relic_feather_pin", "Gale Feather Pin", TrunkDuelRelicRarity.Common,
                    "+10% Attack Speed for all squad heroes.",
                    new[] { new TrunkDuelStatBonus("relic_204_aspd", TrunkDuelStatKeys.AttackSpeed, TrunkDuelStatModMode.PercentAdd, 0.10f, "relic_204") }),

                new TrunkDuelRelicSpec(205, "relic_amber_lens", "Amber Focus Lens", TrunkDuelRelicRarity.Common,
                    "+8% Crit Chance for all squad heroes.",
                    new[] { new TrunkDuelStatBonus("relic_205_crit", TrunkDuelStatKeys.CritChance, TrunkDuelStatModMode.Flat, 0.08f, "relic_205") }),

                new TrunkDuelRelicSpec(206, "relic_rune_chalk", "Runic Chalk", TrunkDuelRelicRarity.Common,
                    "+15% Skill Power for all squad heroes.",
                    new[] { new TrunkDuelStatBonus("relic_206_sp", TrunkDuelStatKeys.SkillPower, TrunkDuelStatModMode.PercentAdd, 0.15f, "relic_206") }),

                new TrunkDuelRelicSpec(207, "relic_sun_ration", "Sunlit Rations", TrunkDuelRelicRarity.Common,
                    "+8% Max HP and +4 Armor.",
                    new[]
                    {
                        new TrunkDuelStatBonus("relic_207_hp", TrunkDuelStatKeys.MaxHealth, TrunkDuelStatModMode.PercentAdd, 0.08f, "relic_207"),
                        new TrunkDuelStatBonus("relic_207_armor", TrunkDuelStatKeys.Armor, TrunkDuelStatModMode.Flat, 4f, "relic_207")
                    }),

                new TrunkDuelRelicSpec(208, "relic_spark_flint", "Stormspire Flint", TrunkDuelRelicRarity.Common,
                    "+8% Attack Damage and +5% Attack Speed.",
                    new[]
                    {
                        new TrunkDuelStatBonus("relic_208_dmg", TrunkDuelStatKeys.AttackDamage, TrunkDuelStatModMode.PercentAdd, 0.08f, "relic_208"),
                        new TrunkDuelStatBonus("relic_208_aspd", TrunkDuelStatKeys.AttackSpeed, TrunkDuelStatModMode.PercentAdd, 0.05f, "relic_208")
                    }),

                new TrunkDuelRelicSpec(209, "relic_lantern_oil", "Dusk Lantern Oil", TrunkDuelRelicRarity.Common,
                    "+10% Skill Power and +5% Crit Chance.",
                    new[]
                    {
                        new TrunkDuelStatBonus("relic_209_sp", TrunkDuelStatKeys.SkillPower, TrunkDuelStatModMode.PercentAdd, 0.10f, "relic_209"),
                        new TrunkDuelStatBonus("relic_209_crit", TrunkDuelStatKeys.CritChance, TrunkDuelStatModMode.Flat, 0.05f, "relic_209")
                    }),

                new TrunkDuelRelicSpec(210, "relic_field_banner", "Watchtower Pennant", TrunkDuelRelicRarity.Common,
                    "Battle start: Rally (+10% Attack Damage for 8s).",
                    Array.Empty<TrunkDuelStatBonus>(),
                    new TrunkDuelBattleStatusSpec("status_relic_210", "Pennant Rally", 8.0d, 1, new[] { "relic", "buff" },
                        new[] { new TrunkDuelStatBonus("relic_210_buff_dmg", TrunkDuelStatKeys.AttackDamage, TrunkDuelStatModMode.PercentAdd, 0.10f, "status_relic_210") })),

                // 8 Rare Relics (211..218)
                new TrunkDuelRelicSpec(211, "relic_sunsteel_edge", "Sunsteel Warblade", TrunkDuelRelicRarity.Rare,
                    "+16% Attack Damage and +8% Crit Chance.",
                    new[]
                    {
                        new TrunkDuelStatBonus("relic_211_dmg", TrunkDuelStatKeys.AttackDamage, TrunkDuelStatModMode.PercentAdd, 0.16f, "relic_211"),
                        new TrunkDuelStatBonus("relic_211_crit", TrunkDuelStatKeys.CritChance, TrunkDuelStatModMode.Flat, 0.08f, "relic_211")
                    }),

                new TrunkDuelRelicSpec(212, "relic_heartwood_core", "Heartwood Core", TrunkDuelRelicRarity.Rare,
                    "+22% Max HP and +10 Armor.",
                    new[]
                    {
                        new TrunkDuelStatBonus("relic_212_hp", TrunkDuelStatKeys.MaxHealth, TrunkDuelStatModMode.PercentAdd, 0.22f, "relic_212"),
                        new TrunkDuelStatBonus("relic_212_armor", TrunkDuelStatKeys.Armor, TrunkDuelStatModMode.Flat, 10f, "relic_212")
                    }),

                new TrunkDuelRelicSpec(213, "relic_voltaic_coil", "Voltaic Metronome", TrunkDuelRelicRarity.Rare,
                    "+22% Attack Speed and +12% Skill Power.",
                    new[]
                    {
                        new TrunkDuelStatBonus("relic_213_aspd", TrunkDuelStatKeys.AttackSpeed, TrunkDuelStatModMode.PercentAdd, 0.22f, "relic_213"),
                        new TrunkDuelStatBonus("relic_213_sp", TrunkDuelStatKeys.SkillPower, TrunkDuelStatModMode.PercentAdd, 0.12f, "relic_213")
                    }),

                new TrunkDuelRelicSpec(214, "relic_eclipse_prism", "Eclipse Prism", TrunkDuelRelicRarity.Rare,
                    "+30% Skill Power and +10% Crit Chance.",
                    new[]
                    {
                        new TrunkDuelStatBonus("relic_214_sp", TrunkDuelStatKeys.SkillPower, TrunkDuelStatModMode.PercentAdd, 0.30f, "relic_214"),
                        new TrunkDuelStatBonus("relic_214_crit", TrunkDuelStatKeys.CritChance, TrunkDuelStatModMode.Flat, 0.10f, "relic_214")
                    }),

                new TrunkDuelRelicSpec(215, "relic_longsight_scope", "Observatory Scope", TrunkDuelRelicRarity.Rare,
                    "+1 Attack Range and +12% Attack Damage.",
                    new[]
                    {
                        new TrunkDuelStatBonus("relic_215_rng", TrunkDuelStatKeys.AttackRange, TrunkDuelStatModMode.Flat, 1f, "relic_215"),
                        new TrunkDuelStatBonus("relic_215_dmg", TrunkDuelStatKeys.AttackDamage, TrunkDuelStatModMode.PercentAdd, 0.12f, "relic_215")
                    }),

                new TrunkDuelRelicSpec(216, "relic_bulwark_crest", "Bulwark Crest", TrunkDuelRelicRarity.Rare,
                    "+18 Armor and Battle Start Fortify (+80 HP for 12s).",
                    new[] { new TrunkDuelStatBonus("relic_216_armor", TrunkDuelStatKeys.Armor, TrunkDuelStatModMode.Flat, 18f, "relic_216") },
                    new TrunkDuelBattleStatusSpec("status_relic_216", "Bulwark Fortify", 12.0d, 1, new[] { "relic", "buff", "shield" },
                        new[] { new TrunkDuelStatBonus("relic_216_buff_hp", TrunkDuelStatKeys.MaxHealth, TrunkDuelStatModMode.Flat, 80f, "status_relic_216") })),

                new TrunkDuelRelicSpec(217, "relic_storm_drum", "Thunderhead Drum", TrunkDuelRelicRarity.Rare,
                    "Battle Start: Surge (+28% Attack Speed for 10s) and +10% Attack Damage.",
                    new[] { new TrunkDuelStatBonus("relic_217_dmg", TrunkDuelStatKeys.AttackDamage, TrunkDuelStatModMode.PercentAdd, 0.10f, "relic_217") },
                    new TrunkDuelBattleStatusSpec("status_relic_217", "Thunderhead Tempo", 10.0d, 1, new[] { "relic", "buff", "haste" },
                        new[] { new TrunkDuelStatBonus("relic_217_buff_aspd", TrunkDuelStatKeys.AttackSpeed, TrunkDuelStatModMode.PercentAdd, 0.28f, "status_relic_217") })),

                new TrunkDuelRelicSpec(218, "relic_thorn_mantle", "Bramble Aegis Mantle", TrunkDuelRelicRarity.Rare,
                    "+15% Max HP, +12 Armor, and +10% Attack Damage.",
                    new[]
                    {
                        new TrunkDuelStatBonus("relic_218_hp", TrunkDuelStatKeys.MaxHealth, TrunkDuelStatModMode.PercentAdd, 0.15f, "relic_218"),
                        new TrunkDuelStatBonus("relic_218_armor", TrunkDuelStatKeys.Armor, TrunkDuelStatModMode.Flat, 12f, "relic_218"),
                        new TrunkDuelStatBonus("relic_218_dmg", TrunkDuelStatKeys.AttackDamage, TrunkDuelStatModMode.PercentAdd, 0.10f, "relic_218")
                    }),

                // 6 Mythic Relics (219..224)
                new TrunkDuelRelicSpec(219, "relic_crown_dawn", "Crown of First Dawn", TrunkDuelRelicRarity.Mythic,
                    "x1.22 Max HP, +22 Armor, and Dawn Ascendancy (+20% Attack Damage for 14s).",
                    new[]
                    {
                        new TrunkDuelStatBonus("relic_219_hp", TrunkDuelStatKeys.MaxHealth, TrunkDuelStatModMode.PercentMultiply, 0.22f, "relic_219"),
                        new TrunkDuelStatBonus("relic_219_armor", TrunkDuelStatKeys.Armor, TrunkDuelStatModMode.Flat, 22f, "relic_219")
                    },
                    new TrunkDuelBattleStatusSpec("status_relic_219", "Dawn Ascendancy", 14.0d, 1, new[] { "relic", "mythic", "buff" },
                        new[] { new TrunkDuelStatBonus("relic_219_buff_dmg", TrunkDuelStatKeys.AttackDamage, TrunkDuelStatModMode.PercentAdd, 0.20f, "status_relic_219") })),

                new TrunkDuelRelicSpec(220, "relic_worldtree_seed", "Worldtree Seed", TrunkDuelRelicRarity.Mythic,
                    "x1.30 Max HP and Permanent Worldtree Blessing (+120 HP, +16 Armor).",
                    new[] { new TrunkDuelStatBonus("relic_220_hp", TrunkDuelStatKeys.MaxHealth, TrunkDuelStatModMode.PercentMultiply, 0.30f, "relic_220") },
                    new TrunkDuelBattleStatusSpec("status_relic_220", "Worldtree Blessing", 0.0d, 1, new[] { "relic", "mythic", "buff" },
                        new[]
                        {
                            new TrunkDuelStatBonus("relic_220_buff_hp", TrunkDuelStatKeys.MaxHealth, TrunkDuelStatModMode.Flat, 120f, "status_relic_220"),
                            new TrunkDuelStatBonus("relic_220_buff_armor", TrunkDuelStatKeys.Armor, TrunkDuelStatModMode.Flat, 16f, "status_relic_220")
                        })),

                new TrunkDuelRelicSpec(221, "relic_spire_dynamo", "Stormspire Sovereign Dynamo", TrunkDuelRelicRarity.Mythic,
                    "x1.28 Attack Speed, +25% Skill Power, and +12% Crit Chance.",
                    new[]
                    {
                        new TrunkDuelStatBonus("relic_221_aspd", TrunkDuelStatKeys.AttackSpeed, TrunkDuelStatModMode.PercentMultiply, 0.28f, "relic_221"),
                        new TrunkDuelStatBonus("relic_221_sp", TrunkDuelStatKeys.SkillPower, TrunkDuelStatModMode.PercentAdd, 0.25f, "relic_221"),
                        new TrunkDuelStatBonus("relic_221_crit", TrunkDuelStatKeys.CritChance, TrunkDuelStatModMode.Flat, 0.12f, "relic_221")
                    }),

                new TrunkDuelRelicSpec(222, "relic_void_lantern_heart", "Heart of the Voidlantern", TrunkDuelRelicRarity.Mythic,
                    "x1.26 Attack Damage, +22% Crit Chance, and +40% Skill Power.",
                    new[]
                    {
                        new TrunkDuelStatBonus("relic_222_dmg", TrunkDuelStatKeys.AttackDamage, TrunkDuelStatModMode.PercentMultiply, 0.26f, "relic_222"),
                        new TrunkDuelStatBonus("relic_222_crit", TrunkDuelStatKeys.CritChance, TrunkDuelStatModMode.Flat, 0.22f, "relic_222"),
                        new TrunkDuelStatBonus("relic_222_sp", TrunkDuelStatKeys.SkillPower, TrunkDuelStatModMode.PercentAdd, 0.40f, "relic_222")
                    }),

                new TrunkDuelRelicSpec(223, "relic_sovereign_banner", "Grand Tactician's Standard", TrunkDuelRelicRarity.Mythic,
                    "+18% Max HP, +18% Attack Damage, +18% Attack Speed, and +25% Skill Power.",
                    new[]
                    {
                        new TrunkDuelStatBonus("relic_223_hp", TrunkDuelStatKeys.MaxHealth, TrunkDuelStatModMode.PercentAdd, 0.18f, "relic_223"),
                        new TrunkDuelStatBonus("relic_223_dmg", TrunkDuelStatKeys.AttackDamage, TrunkDuelStatModMode.PercentAdd, 0.18f, "relic_223"),
                        new TrunkDuelStatBonus("relic_223_aspd", TrunkDuelStatKeys.AttackSpeed, TrunkDuelStatModMode.PercentAdd, 0.18f, "relic_223"),
                        new TrunkDuelStatBonus("relic_223_sp", TrunkDuelStatKeys.SkillPower, TrunkDuelStatModMode.PercentAdd, 0.25f, "relic_223")
                    }),

                new TrunkDuelRelicSpec(224, "relic_astral_hourglass", "Astral Hourglass", TrunkDuelRelicRarity.Mythic,
                    "+50% Skill Power, +1 Range, and Temporal Clarity (+20% Attack Speed for 15s).",
                    new[]
                    {
                        new TrunkDuelStatBonus("relic_224_sp", TrunkDuelStatKeys.SkillPower, TrunkDuelStatModMode.PercentAdd, 0.50f, "relic_224"),
                        new TrunkDuelStatBonus("relic_224_rng", TrunkDuelStatKeys.AttackRange, TrunkDuelStatModMode.Flat, 1f, "relic_224")
                    },
                    new TrunkDuelBattleStatusSpec("status_relic_224", "Temporal Clarity", 15.0d, 1, new[] { "relic", "mythic", "buff" },
                        new[] { new TrunkDuelStatBonus("relic_224_buff_aspd", TrunkDuelStatKeys.AttackSpeed, TrunkDuelStatModMode.PercentAdd, 0.20f, "status_relic_224") }))
            };

            return list.AsReadOnly();
        }

        private static IReadOnlyList<TrunkDuelChapterSpec> BuildChapters()
        {
            var list = new List<TrunkDuelChapterSpec>(CampaignChapterCount)
            {
                new TrunkDuelChapterSpec(
                    1, "ch1_sunlit_causeway", "Sunlit Causeway", "Dawnwatch Border Garrison",
                    "#F2D278", "Solar Bulwark",
                    "Boss squad activates a radiant shield wall every 8s, increasing frontline armor."),
                new TrunkDuelChapterSpec(
                    2, "ch2_verdant_bastion", "Verdant Bastion", "Ironroot Heartwood Citadel",
                    "#8CE1BA", "Heartwood Regeneration",
                    "Boss squad draws deepwood vitality, boosting maximum health and enduring long engagements."),
                new TrunkDuelChapterSpec(
                    3, "ch3_thunder_spire", "Thunder Spire", "Stormspire High Conduits",
                    "#7AB8F5", "Overcharge Surge",
                    "Boss squad stacks storm cadence, rapidly accelerating attack speed and chain lightning bursts."),
                new TrunkDuelChapterSpec(
                    4, "ch4_eclipse_sanctum", "Eclipse Sanctum", "Voidlantern Abyssal Observatory",
                    "#D28BF5", "Rift Cataclysm",
                    "Boss squad amplifies skill power and critical execution under the eclipse veil.")
            };

            return list.AsReadOnly();
        }

        private static IReadOnlyList<TrunkDuelStageSpec> BuildCampaignStages()
        {
            var list = new List<TrunkDuelStageSpec>(CampaignStageCount)
            {
                // Chapter 1: Sunlit Causeway (1..4)
                new TrunkDuelStageSpec(1, 1, 1, "1-1", "Outpost Scouts", "Dawnwatch Patrol", false, false,
                    new[] { 101, 102, 105 }, 1, 0.80f, 320, 12, 4, "", "", 2, 3, 55),
                new TrunkDuelStageSpec(2, 1, 2, "1-2", "Bridge Phalanx", "Shield & Volley", false, false,
                    new[] { 101, 102, 103, 105 }, 1, 0.90f, 410, 14, 5, "", "", 2, 3, 52),
                new TrunkDuelStageSpec(3, 1, 3, "1-3", "Sunbeam Battery", "Radiant Firing Line", false, false,
                    new[] { 101, 102, 103, 104 }, 1, 1.00f, 500, 16, 6, "", "", 2, 3, 50),
                new TrunkDuelStageSpec(4, 1, 4, "1-4", "Warden of the Gate", "Dawnwatch 4-Piece Boss", true, false,
                    new[] { 101, 102, 103, 104, 105 }, 2, 1.12f, 620, 26, 8,
                    "Solar Bulwark", "Boss squad activates a radiant shield wall every 8s, increasing frontline armor.", 2, 3, 48),

                // Chapter 2: Verdant Bastion (5..8)
                new TrunkDuelStageSpec(5, 2, 1, "2-1", "Bramble Ambush", "Ironroot Skirmishers", false, false,
                    new[] { 105, 106, 107, 102 }, 1, 1.15f, 680, 16, 6, "", "", 2, 3, 52),
                new TrunkDuelStageSpec(6, 2, 2, "2-2", "Mossbound Rampart", "Living Wall", false, false,
                    new[] { 105, 106, 107, 101, 103 }, 2, 1.22f, 760, 18, 6, "", "", 2, 3, 50),
                new TrunkDuelStageSpec(7, 2, 3, "2-3", "Stonebark Grove", "Geomancer Quake", false, false,
                    new[] { 105, 106, 107, 108, 101 }, 2, 1.30f, 840, 20, 7, "", "", 2, 3, 48),
                new TrunkDuelStageSpec(8, 2, 4, "2-4", "Heartwood Sovereign", "Ironroot 4-Piece Boss", true, false,
                    new[] { 105, 106, 107, 108, 101, 103 }, 2, 1.40f, 940, 32, 10,
                    "Heartwood Regeneration", "Boss squad draws deepwood vitality, boosting maximum health and enduring long engagements.", 2, 3, 46),

                // Chapter 3: Thunder Spire (9..12)
                new TrunkDuelStageSpec(9, 3, 1, "3-1", "Relay Pylons", "Stormspire Strikers", false, false,
                    new[] { 109, 110, 111, 105 }, 2, 1.42f, 990, 20, 7, "", "", 2, 3, 50),
                new TrunkDuelStageSpec(10, 3, 2, "3-2", "Railshot Gallery", "High-Voltage Marksmen", false, false,
                    new[] { 109, 110, 111, 112, 106 }, 2, 1.48f, 1060, 22, 8, "", "", 2, 3, 48),
                new TrunkDuelStageSpec(11, 3, 3, "3-3", "Tempest Choir", "Overclocked Arcanists", false, false,
                    new[] { 109, 110, 111, 112, 104 }, 2, 1.68f, 1140, 24, 8, "", "", 2, 3, 46),
                new TrunkDuelStageSpec(12, 3, 4, "3-4", "Archon of the Spire", "Stormspire 4-Piece Boss", true, false,
                    new[] { 109, 110, 111, 112, 101, 104 }, 3, 1.80f, 1250, 38, 12,
                    "Overcharge Surge", "Boss squad stacks storm cadence, rapidly accelerating attack speed and chain lightning bursts.", 2, 3, 45),

                // Chapter 4: Eclipse Sanctum (13..16)
                new TrunkDuelStageSpec(13, 4, 1, "4-1", "Dusk Cloister", "Voidlantern Stalkers", false, false,
                    new[] { 113, 114, 116, 109, 111 }, 2, 1.84f, 1310, 24, 9, "", "", 2, 3, 48),
                new TrunkDuelStageSpec(14, 4, 2, "4-2", "Umbral Nave", "Rift & Thunder", false, false,
                    new[] { 113, 114, 115, 116, 110 }, 3, 1.94f, 1390, 26, 9, "", "", 2, 3, 46),
                new TrunkDuelStageSpec(15, 4, 3, "4-3", "Lantern Conclave", "Quad Arcanist Surge", false, false,
                    new[] { 113, 114, 115, 116, 104, 111 }, 3, 2.04f, 1480, 28, 10, "", "", 2, 3, 45),
                new TrunkDuelStageSpec(16, 4, 4, "4-4", "Sovereign of Eclipse", "Voidlantern 4-Piece Final Boss", true, false,
                    new[] { 113, 114, 115, 116, 101, 111 }, 3, 2.19f, 1600, 50, 15,
                    "Rift Cataclysm", "Boss squad amplifies skill power and critical execution under the eclipse veil.", 2, 3, 44)
            };

            return list.AsReadOnly();
        }
    }
}
