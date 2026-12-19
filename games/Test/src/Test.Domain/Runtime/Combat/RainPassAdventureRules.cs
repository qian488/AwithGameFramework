using System;
using System.Collections.Generic;

namespace Test.Domain.Combat
{
    public enum AdventureRegionId
    {
        CedarOutskirts = 0,
        MistwoodBridge = 1,
        SaltCauseway = 2,
        TidalBastion = 3,
        EmberFoundry = 4,
        AshSovereignSanctum = 5
    }

    public enum AdventureBiome
    {
        CedarGrove = 0,
        SaltCauseway = 1,
        EmberFoundry = 2
    }

    public enum BossPhase
    {
        Phase1Opening = 1,
        Phase2Enrage = 2,
        Phase3Desperation = 3
    }

    public enum CharmCategory
    {
        Offense = 0,
        Defense = 1,
        Posture = 2,
        Utility = 3
    }

    public enum AdventureModifierMode
    {
        Flat = 0,
        PercentAdd = 1,
        PercentMultiply = 2
    }

    public enum WeaponStanceKind
    {
        Sword = 0,
        Bow = 1
    }

    public enum ChallengeAffixId
    {
        TempestWind = 0,
        UnforgivingPosture = 1,
        RelentlessFoes = 2,
        IronmanVow = 3
    }

    public static class AdventureStatKey
    {
        public const string MaxHealth = "max_health";
        public const string MaxPosture = "max_posture";
        public const string SwordDamage = "sword_damage";
        public const string BowDamage = "bow_damage";
        public const string DeflectWindowBonus = "deflect_window_bonus";
        public const string QuiverCapacity = "quiver_capacity";
        public const string DodgeStamina = "dodge_stamina";
        public const string PosturePressure = "posture_pressure";
        public const string PostureRecovery = "posture_recovery";
        public const string SealGainMultiplier = "seal_gain_multiplier";
    }

    public static class AdventureStatusId
    {
        public const string ParryFury = "parry_fury";
        public const string BleedEdge = "bleed_edge";
        public const string FocusSurge = "focus_surge";
        public const string GuardBreak = "guard_break";
        public const string IronResolve = "iron_resolve";
        public const string GaleMomentum = "gale_momentum";
    }

    public readonly struct AdventureStatBonus
    {
        public AdventureStatBonus(string statKey, AdventureModifierMode mode, float value)
        {
            if (string.IsNullOrWhiteSpace(statKey))
                throw new ArgumentException("Stat key cannot be empty.", nameof(statKey));
            if (float.IsNaN(value) || float.IsInfinity(value))
                throw new ArgumentOutOfRangeException(nameof(value));

            StatKey = statKey;
            Mode = mode;
            Value = value;
        }

        public string StatKey { get; }
        public AdventureModifierMode Mode { get; }
        public float Value { get; }
    }

    public sealed class AdventureRegionSpec
    {
        public AdventureRegionSpec(
            AdventureRegionId id,
            int chapterNumber,
            string name,
            string subtitle,
            AdventureBiome biome,
            string bossName,
            string shortcutName,
            int recommendedCampfireRank,
            float enemyHealthMultiplier,
            float enemyPostureMultiplier,
            float enemyDamageMultiplier,
            float phase2HealthThreshold,
            float phase3HealthThreshold,
            int firstClearSeals,
            int repeatClearSeals,
            string unlockRewardCharmId,
            string unlockTechniqueId,
            int estimatedMinutes)
        {
            Id = id;
            ChapterNumber = chapterNumber;
            Name = name;
            Subtitle = subtitle;
            Biome = biome;
            BossName = bossName;
            ShortcutName = shortcutName;
            RecommendedCampfireRank = recommendedCampfireRank;
            EnemyHealthMultiplier = enemyHealthMultiplier;
            EnemyPostureMultiplier = enemyPostureMultiplier;
            EnemyDamageMultiplier = enemyDamageMultiplier;
            Phase2HealthThreshold = phase2HealthThreshold;
            Phase3HealthThreshold = phase3HealthThreshold;
            FirstClearSeals = firstClearSeals;
            RepeatClearSeals = repeatClearSeals;
            UnlockRewardCharmId = unlockRewardCharmId;
            UnlockTechniqueId = unlockTechniqueId;
            EstimatedMinutes = estimatedMinutes;
        }

        public AdventureRegionId Id { get; }
        public int ChapterNumber { get; }
        public string Name { get; }
        public string Subtitle { get; }
        public AdventureBiome Biome { get; }
        public string BossName { get; }
        public string ShortcutName { get; }
        public int RecommendedCampfireRank { get; }
        public float EnemyHealthMultiplier { get; }
        public float EnemyPostureMultiplier { get; }
        public float EnemyDamageMultiplier { get; }
        public float Phase2HealthThreshold { get; }
        public float Phase3HealthThreshold { get; }
        public int FirstClearSeals { get; }
        public int RepeatClearSeals { get; }
        public string UnlockRewardCharmId { get; }
        public string UnlockTechniqueId { get; }
        public int EstimatedMinutes { get; }
    }

    public sealed class CharmSpec
    {
        public CharmSpec(
            string id,
            string name,
            string description,
            CharmCategory category,
            int slotCost,
            AdventureRegionId? unlockRegion,
            int sealCost,
            IReadOnlyList<AdventureStatBonus> statBonuses,
            string triggerStatusId = null)
        {
            Id = id;
            Name = name;
            Description = description;
            Category = category;
            SlotCost = slotCost;
            UnlockRegion = unlockRegion;
            SealCost = sealCost;
            StatBonuses = statBonuses ?? Array.Empty<AdventureStatBonus>();
            TriggerStatusId = triggerStatusId;
        }

        public string Id { get; }
        public string Name { get; }
        public string Description { get; }
        public CharmCategory Category { get; }
        public int SlotCost { get; }
        public AdventureRegionId? UnlockRegion { get; }
        public int SealCost { get; }
        public IReadOnlyList<AdventureStatBonus> StatBonuses { get; }
        public string TriggerStatusId { get; }
        public bool IsStarter => !UnlockRegion.HasValue && SealCost == 0;
        public bool IsPurchasable => !UnlockRegion.HasValue && SealCost > 0;
    }

    public sealed class WeaponTechniqueSpec
    {
        public WeaponTechniqueSpec(
            string id,
            string name,
            string description,
            WeaponStanceKind weaponKind,
            AdventureRegionId? unlockRegion,
            double cooldownSeconds,
            float damageMultiplier,
            float postureMultiplier,
            int staminaCost,
            string grantedStatusId)
        {
            Id = id;
            Name = name;
            Description = description;
            WeaponKind = weaponKind;
            UnlockRegion = unlockRegion;
            CooldownSeconds = cooldownSeconds;
            DamageMultiplier = damageMultiplier;
            PostureMultiplier = postureMultiplier;
            StaminaCost = staminaCost;
            GrantedStatusId = grantedStatusId;
        }

        public string Id { get; }
        public string Name { get; }
        public string Description { get; }
        public WeaponStanceKind WeaponKind { get; }
        public AdventureRegionId? UnlockRegion { get; }
        public double CooldownSeconds { get; }
        public float DamageMultiplier { get; }
        public float PostureMultiplier { get; }
        public int StaminaCost { get; }
        public string GrantedStatusId { get; }
        public bool IsStarter => !UnlockRegion.HasValue;
    }

    public sealed class ChallengeAffixSpec
    {
        public ChallengeAffixSpec(
            ChallengeAffixId id,
            string name,
            string description,
            float sealMultiplierBonus,
            float enemyHealthBonus,
            float enemyPostureBonus,
            float enemyDamageBonus,
            float playerHealthMultiplier,
            int deflectWindowDelta)
        {
            Id = id;
            Name = name;
            Description = description;
            SealMultiplierBonus = sealMultiplierBonus;
            EnemyHealthBonus = enemyHealthBonus;
            EnemyPostureBonus = enemyPostureBonus;
            EnemyDamageBonus = enemyDamageBonus;
            PlayerHealthMultiplier = playerHealthMultiplier;
            DeflectWindowDelta = deflectWindowDelta;
        }

        public ChallengeAffixId Id { get; }
        public string Name { get; }
        public string Description { get; }
        public float SealMultiplierBonus { get; }
        public float EnemyHealthBonus { get; }
        public float EnemyPostureBonus { get; }
        public float EnemyDamageBonus { get; }
        public float PlayerHealthMultiplier { get; }
        public int DeflectWindowDelta { get; }
    }

    public readonly struct AdventureEncounterScaling
    {
        public AdventureEncounterScaling(
            float enemyHealthMultiplier,
            float enemyPostureMultiplier,
            float enemyDamageMultiplier,
            float playerHealthMultiplier,
            int deflectWindowDelta,
            float sealRewardMultiplier)
        {
            EnemyHealthMultiplier = enemyHealthMultiplier;
            EnemyPostureMultiplier = enemyPostureMultiplier;
            EnemyDamageMultiplier = enemyDamageMultiplier;
            PlayerHealthMultiplier = playerHealthMultiplier;
            DeflectWindowDelta = deflectWindowDelta;
            SealRewardMultiplier = sealRewardMultiplier;
        }

        public float EnemyHealthMultiplier { get; }
        public float EnemyPostureMultiplier { get; }
        public float EnemyDamageMultiplier { get; }
        public float PlayerHealthMultiplier { get; }
        public int DeflectWindowDelta { get; }
        public float SealRewardMultiplier { get; }
    }

    public readonly struct BossPhaseModifiers
    {
        public BossPhaseModifiers(BossPhase phase, float damageMultiplier, float attackSpeedMultiplier, float posturePressureMultiplier)
        {
            Phase = phase;
            DamageMultiplier = damageMultiplier;
            AttackSpeedMultiplier = attackSpeedMultiplier;
            PosturePressureMultiplier = posturePressureMultiplier;
        }

        public BossPhase Phase { get; }
        public float DamageMultiplier { get; }
        public float AttackSpeedMultiplier { get; }
        public float PosturePressureMultiplier { get; }
    }

    public static class RainPassAdventureRules
    {
        public const int MaxCampfireRank = 10;
        public const int MaxCharmSlotBudget = 4;
        public const int BaseHealingCharges = 3;
        public const string DefaultSwordTechniqueId = "sword_crescent_draw";
        public const string DefaultBowTechniqueId = "bow_steady_loose";

        public static IReadOnlyList<AdventureRegionSpec> Regions { get; } = Array.AsReadOnly(new[]
        {
            new AdventureRegionSpec(
                AdventureRegionId.CedarOutskirts, 1,
                "Cedar Outskirts", "Rain-soaked watch road at the base of the pass.",
                AdventureBiome.CedarGrove, "Grove Outrider", "Mossy Mill Gate",
                recommendedCampfireRank: 0,
                enemyHealthMultiplier: 1.00f, enemyPostureMultiplier: 1.00f, enemyDamageMultiplier: 1.00f,
                phase2HealthThreshold: 0.65f, phase3HealthThreshold: 0.30f,
                firstClearSeals: 120, repeatClearSeals: 45,
                unlockRewardCharmId: "posture_breaker_crest", unlockTechniqueId: "sword_whirlwind_cleave",
                estimatedMinutes: 18),
            new AdventureRegionSpec(
                AdventureRegionId.MistwoodBridge, 2,
                "Mistwood Bridge", "Lantern-lit timber span guarded by twin-blade sentinels.",
                AdventureBiome.CedarGrove, "Twinblade Keeper", "Lantern Drawbridge",
                recommendedCampfireRank: 1,
                enemyHealthMultiplier: 1.22f, enemyPostureMultiplier: 1.18f, enemyDamageMultiplier: 1.12f,
                phase2HealthThreshold: 0.65f, phase3HealthThreshold: 0.30f,
                firstClearSeals: 160, repeatClearSeals: 60,
                unlockRewardCharmId: "gale_step_anklet", unlockTechniqueId: "bow_piercing_volley",
                estimatedMinutes: 20),
            new AdventureRegionSpec(
                AdventureRegionId.SaltCauseway, 3,
                "Salt Causeway", "Wind-scoured stone jetty swept by spear formations.",
                AdventureBiome.SaltCauseway, "Breakwater Marshal", "Sea-Wall Sluice",
                recommendedCampfireRank: 2,
                enemyHealthMultiplier: 1.45f, enemyPostureMultiplier: 1.35f, enemyDamageMultiplier: 1.25f,
                phase2HealthThreshold: 0.65f, phase3HealthThreshold: 0.32f,
                firstClearSeals: 210, repeatClearSeals: 80,
                unlockRewardCharmId: "bloodletting_edge", unlockTechniqueId: "sword_tempest_riposte",
                estimatedMinutes: 22),
            new AdventureRegionSpec(
                AdventureRegionId.TidalBastion, 4,
                "Tidal Bastion", "Flooded cliff fortress echoing with warning bells.",
                AdventureBiome.SaltCauseway, "Tidebreaker Warden", "Bell-Tower Lift",
                recommendedCampfireRank: 3,
                enemyHealthMultiplier: 1.70f, enemyPostureMultiplier: 1.55f, enemyDamageMultiplier: 1.38f,
                phase2HealthThreshold: 0.68f, phase3HealthThreshold: 0.33f,
                firstClearSeals: 270, repeatClearSeals: 105,
                unlockRewardCharmId: "hearthstone_ward", unlockTechniqueId: "bow_rain_of_needles",
                estimatedMinutes: 24),
            new AdventureRegionSpec(
                AdventureRegionId.EmberFoundry, 5,
                "Ember Foundry", "Molten ironworks where armored shield-bearers hold the kiln.",
                AdventureBiome.EmberFoundry, "Cinder Smith", "Slag-Bridge Crane",
                recommendedCampfireRank: 4,
                enemyHealthMultiplier: 2.00f, enemyPostureMultiplier: 1.80f, enemyDamageMultiplier: 1.52f,
                phase2HealthThreshold: 0.70f, phase3HealthThreshold: 0.35f,
                firstClearSeals: 340, repeatClearSeals: 135,
                unlockRewardCharmId: "cinder_anvil_seal", unlockTechniqueId: null,
                estimatedMinutes: 26),
            new AdventureRegionSpec(
                AdventureRegionId.AshSovereignSanctum, 6,
                "Ash Sovereign Sanctum", "Summit kiln overlooking Rain Pass where the Ash Sovereign awaits.",
                AdventureBiome.EmberFoundry, "Ash Sovereign", "Sanctum Kiln Door",
                recommendedCampfireRank: 5,
                enemyHealthMultiplier: 2.35f, enemyPostureMultiplier: 2.10f, enemyDamageMultiplier: 1.70f,
                phase2HealthThreshold: 0.70f, phase3HealthThreshold: 0.35f,
                firstClearSeals: 500, repeatClearSeals: 200,
                unlockRewardCharmId: "sovereign_ember_crown", unlockTechniqueId: null,
                estimatedMinutes: 30)
        });

        public static IReadOnlyList<CharmSpec> Charms { get; } = Array.AsReadOnly(new[]
        {
            new CharmSpec(
                "iron_deflect_seal", "Iron Deflect Seal",
                "Widens deflect timing by +2 ticks, reinforces posture, and ignites Parry Fury.",
                CharmCategory.Defense, slotCost: 1, unlockRegion: null, sealCost: 0,
                new[]
                {
                    new AdventureStatBonus(AdventureStatKey.DeflectWindowBonus, AdventureModifierMode.Flat, 2f),
                    new AdventureStatBonus(AdventureStatKey.MaxPosture, AdventureModifierMode.Flat, 10f)
                },
                AdventureStatusId.ParryFury),
            new CharmSpec(
                "stormdraw_quiver", "Stormdraw Quiver",
                "Adds +4 arrows to the quiver, boosts bow damage +15%, and primes Focus Surge on arrow hits.",
                CharmCategory.Offense, slotCost: 1, unlockRegion: null, sealCost: 0,
                new[]
                {
                    new AdventureStatBonus(AdventureStatKey.QuiverCapacity, AdventureModifierMode.Flat, 4f),
                    new AdventureStatBonus(AdventureStatKey.BowDamage, AdventureModifierMode.PercentAdd, 0.15f)
                },
                AdventureStatusId.FocusSurge),
            new CharmSpec(
                "posture_breaker_crest", "Posture Breaker Crest",
                "Heavy counter-crest granting +22% posture pressure and +8 max posture.",
                CharmCategory.Posture, slotCost: 1, unlockRegion: AdventureRegionId.CedarOutskirts, sealCost: 0,
                new[]
                {
                    new AdventureStatBonus(AdventureStatKey.PosturePressure, AdventureModifierMode.PercentAdd, 0.22f),
                    new AdventureStatBonus(AdventureStatKey.MaxPosture, AdventureModifierMode.Flat, 8f)
                }),
            new CharmSpec(
                "gale_step_anklet", "Gale Step Anklet",
                "Grants +25 dodge stamina, +10% posture recovery, and triggers Gale Momentum on dodges.",
                CharmCategory.Utility, slotCost: 1, unlockRegion: AdventureRegionId.MistwoodBridge, sealCost: 0,
                new[]
                {
                    new AdventureStatBonus(AdventureStatKey.DodgeStamina, AdventureModifierMode.Flat, 25f),
                    new AdventureStatBonus(AdventureStatKey.PostureRecovery, AdventureModifierMode.PercentAdd, 0.10f)
                },
                AdventureStatusId.GaleMomentum),
            new CharmSpec(
                "bloodletting_edge", "Bloodletting Edge",
                "Serrated oilstone granting +20% sword damage, +15% posture pressure, and Bleed Edge procs.",
                CharmCategory.Offense, slotCost: 2, unlockRegion: AdventureRegionId.SaltCauseway, sealCost: 0,
                new[]
                {
                    new AdventureStatBonus(AdventureStatKey.SwordDamage, AdventureModifierMode.PercentAdd, 0.20f),
                    new AdventureStatBonus(AdventureStatKey.PosturePressure, AdventureModifierMode.PercentAdd, 0.15f)
                },
                AdventureStatusId.BleedEdge),
            new CharmSpec(
                "hearthstone_ward", "Hearthstone Ward",
                "Warm bastion relic adding +30 max health, +15 max posture, and Iron Resolve stability.",
                CharmCategory.Defense, slotCost: 2, unlockRegion: AdventureRegionId.TidalBastion, sealCost: 0,
                new[]
                {
                    new AdventureStatBonus(AdventureStatKey.MaxHealth, AdventureModifierMode.Flat, 30f),
                    new AdventureStatBonus(AdventureStatKey.MaxPosture, AdventureModifierMode.Flat, 15f)
                },
                AdventureStatusId.IronResolve),
            new CharmSpec(
                "cinder_anvil_seal", "Cinder Anvil Seal",
                "Forged in the Ember Foundry for +30% posture pressure and +20 max health.",
                CharmCategory.Posture, slotCost: 2, unlockRegion: AdventureRegionId.EmberFoundry, sealCost: 0,
                new[]
                {
                    new AdventureStatBonus(AdventureStatKey.PosturePressure, AdventureModifierMode.PercentAdd, 0.30f),
                    new AdventureStatBonus(AdventureStatKey.MaxHealth, AdventureModifierMode.Flat, 20f)
                }),
            new CharmSpec(
                "sovereign_ember_crown", "Sovereign Ember Crown",
                "Trophy of the Ash Sovereign granting +25% sword and bow damage plus +20% seal rewards.",
                CharmCategory.Offense, slotCost: 2, unlockRegion: AdventureRegionId.AshSovereignSanctum, sealCost: 0,
                new[]
                {
                    new AdventureStatBonus(AdventureStatKey.SwordDamage, AdventureModifierMode.PercentAdd, 0.25f),
                    new AdventureStatBonus(AdventureStatKey.BowDamage, AdventureModifierMode.PercentAdd, 0.25f),
                    new AdventureStatBonus(AdventureStatKey.SealGainMultiplier, AdventureModifierMode.PercentAdd, 0.20f)
                }),
            new CharmSpec(
                "lantern_pilgrim_bell", "Lantern Pilgrim Bell",
                "Campfire merchant charm boosting seal rewards +25% and max health +15.",
                CharmCategory.Utility, slotCost: 1, unlockRegion: null, sealCost: 90,
                new[]
                {
                    new AdventureStatBonus(AdventureStatKey.SealGainMultiplier, AdventureModifierMode.PercentAdd, 0.25f),
                    new AdventureStatBonus(AdventureStatKey.MaxHealth, AdventureModifierMode.Flat, 15f)
                }),
            new CharmSpec(
                "reed_whistle_charm", "Reed Whistle Charm",
                "Calming charm adding +2 arrows, +20% posture recovery, and +15 dodge stamina.",
                CharmCategory.Utility, slotCost: 1, unlockRegion: null, sealCost: 110,
                new[]
                {
                    new AdventureStatBonus(AdventureStatKey.QuiverCapacity, AdventureModifierMode.Flat, 2f),
                    new AdventureStatBonus(AdventureStatKey.PostureRecovery, AdventureModifierMode.PercentAdd, 0.20f),
                    new AdventureStatBonus(AdventureStatKey.DodgeStamina, AdventureModifierMode.Flat, 15f)
                }),
            new CharmSpec(
                "obsidian_counter_plate", "Obsidian Counter Plate",
                "Master deflect plate granting +3 deflect ticks and +25 max posture.",
                CharmCategory.Defense, slotCost: 2, unlockRegion: null, sealCost: 180,
                new[]
                {
                    new AdventureStatBonus(AdventureStatKey.DeflectWindowBonus, AdventureModifierMode.Flat, 3f),
                    new AdventureStatBonus(AdventureStatKey.MaxPosture, AdventureModifierMode.Flat, 25f)
                },
                AdventureStatusId.ParryFury),
            new CharmSpec(
                "quicksilver_fletching", "Quicksilver Fletching",
                "Light shafts delivering +22% bow damage, +15 dodge stamina, and Focus Surge.",
                CharmCategory.Offense, slotCost: 1, unlockRegion: null, sealCost: 150,
                new[]
                {
                    new AdventureStatBonus(AdventureStatKey.BowDamage, AdventureModifierMode.PercentAdd, 0.22f),
                    new AdventureStatBonus(AdventureStatKey.DodgeStamina, AdventureModifierMode.Flat, 15f)
                },
                AdventureStatusId.FocusSurge)
        });

        public static IReadOnlyList<WeaponTechniqueSpec> Techniques { get; } = Array.AsReadOnly(new[]
        {
            new WeaponTechniqueSpec(
                DefaultSwordTechniqueId, "Crescent Draw",
                "Balanced horizontal draw-cut trading modest stamina for steady damage and posture break.",
                WeaponStanceKind.Sword, unlockRegion: null,
                cooldownSeconds: 5.0, damageMultiplier: 1.25f, postureMultiplier: 1.30f, staminaCost: 15,
                grantedStatusId: AdventureStatusId.ParryFury),
            new WeaponTechniqueSpec(
                "sword_whirlwind_cleave", "Whirlwind Cleave",
                "High-velocity sweeping cut favoring health damage and Gale Momentum.",
                WeaponStanceKind.Sword, unlockRegion: AdventureRegionId.CedarOutskirts,
                cooldownSeconds: 8.0, damageMultiplier: 1.45f, postureMultiplier: 1.15f, staminaCost: 22,
                grantedStatusId: AdventureStatusId.GaleMomentum),
            new WeaponTechniqueSpec(
                "sword_tempest_riposte", "Tempest Riposte",
                "Heavy counter-stance lunge built to shatter boss guard bars.",
                WeaponStanceKind.Sword, unlockRegion: AdventureRegionId.SaltCauseway,
                cooldownSeconds: 9.5, damageMultiplier: 1.35f, postureMultiplier: 1.75f, staminaCost: 20,
                grantedStatusId: AdventureStatusId.ParryFury),
            new WeaponTechniqueSpec(
                DefaultBowTechniqueId, "Steady Loose",
                "Measured breath shot that sharpens aim and activates Focus Surge.",
                WeaponStanceKind.Bow, unlockRegion: null,
                cooldownSeconds: 4.5, damageMultiplier: 1.20f, postureMultiplier: 1.20f, staminaCost: 12,
                grantedStatusId: AdventureStatusId.FocusSurge),
            new WeaponTechniqueSpec(
                "bow_piercing_volley", "Piercing Volley",
                "Armor-splitting broadhead draw that inflicts Bleed Edge pressure.",
                WeaponStanceKind.Bow, unlockRegion: AdventureRegionId.MistwoodBridge,
                cooldownSeconds: 8.5, damageMultiplier: 1.50f, postureMultiplier: 1.35f, staminaCost: 20,
                grantedStatusId: AdventureStatusId.BleedEdge),
            new WeaponTechniqueSpec(
                "bow_rain_of_needles", "Rain of Needles",
                "Rapid three-arrow suppression volley for punishing distant foes and boss openings.",
                WeaponStanceKind.Bow, unlockRegion: AdventureRegionId.TidalBastion,
                cooldownSeconds: 11.0, damageMultiplier: 1.65f, postureMultiplier: 1.50f, staminaCost: 26,
                grantedStatusId: AdventureStatusId.FocusSurge)
        });

        public static IReadOnlyList<ChallengeAffixSpec> Affixes { get; } = Array.AsReadOnly(new[]
        {
            new ChallengeAffixSpec(
                ChallengeAffixId.TempestWind, "Tempest Wind",
                "Gale gusts amplify enemy strikes (+18% damage, +15% posture) for +25% seals.",
                sealMultiplierBonus: 0.25f, enemyHealthBonus: 0.0f, enemyPostureBonus: 0.15f, enemyDamageBonus: 0.18f,
                playerHealthMultiplier: 1.00f, deflectWindowDelta: 0),
            new ChallengeAffixSpec(
                ChallengeAffixId.UnforgivingPosture, "Unforgiving Posture",
                "Tightens deflect timing by -2 ticks and bolsters enemy posture (+25%) for +35% seals.",
                sealMultiplierBonus: 0.35f, enemyHealthBonus: 0.0f, enemyPostureBonus: 0.25f, enemyDamageBonus: 0.10f,
                playerHealthMultiplier: 1.00f, deflectWindowDelta: -2),
            new ChallengeAffixSpec(
                ChallengeAffixId.RelentlessFoes, "Relentless Foes",
                "Enemies gain +35% vitality and +25% posture resilience for +30% seals.",
                sealMultiplierBonus: 0.30f, enemyHealthBonus: 0.35f, enemyPostureBonus: 0.25f, enemyDamageBonus: 0.08f,
                playerHealthMultiplier: 1.00f, deflectWindowDelta: 0),
            new ChallengeAffixSpec(
                ChallengeAffixId.IronmanVow, "Ironman Vow",
                "Reduces player max health by 25% and demands clean execution for +50% seals.",
                sealMultiplierBonus: 0.50f, enemyHealthBonus: 0.10f, enemyPostureBonus: 0.10f, enemyDamageBonus: 0.15f,
                playerHealthMultiplier: 0.75f, deflectWindowDelta: -1)
        });

        public static AdventureRegionSpec GetRegion(AdventureRegionId id)
        {
            for (int i = 0; i < Regions.Count; i++)
            {
                if (Regions[i].Id == id) return Regions[i];
            }
            throw new ArgumentOutOfRangeException(nameof(id), "Unknown adventure region.");
        }

        public static bool TryGetNextRegion(AdventureRegionId current, out AdventureRegionId next)
        {
            int index = (int)current + 1;
            if (index >= 0 && index < Regions.Count)
            {
                next = Regions[index].Id;
                return true;
            }
            next = current;
            return false;
        }

        public static CharmSpec FindCharm(string charmId)
        {
            if (string.IsNullOrWhiteSpace(charmId)) return null;
            for (int i = 0; i < Charms.Count; i++)
            {
                if (string.Equals(Charms[i].Id, charmId, StringComparison.Ordinal))
                    return Charms[i];
            }
            return null;
        }

        public static WeaponTechniqueSpec FindTechnique(string techniqueId)
        {
            if (string.IsNullOrWhiteSpace(techniqueId)) return null;
            for (int i = 0; i < Techniques.Count; i++)
            {
                if (string.Equals(Techniques[i].Id, techniqueId, StringComparison.Ordinal))
                    return Techniques[i];
            }
            return null;
        }

        public static ChallengeAffixSpec GetAffix(ChallengeAffixId id)
        {
            for (int i = 0; i < Affixes.Count; i++)
            {
                if (Affixes[i].Id == id) return Affixes[i];
            }
            throw new ArgumentOutOfRangeException(nameof(id), "Unknown challenge affix.");
        }

        public static int GetCharmSlotBudget(int campfireRank)
        {
            if (campfireRank < 0) campfireRank = 0;
            if (campfireRank >= 4) return MaxCharmSlotBudget;
            if (campfireRank >= 2) return 3;
            return 2;
        }

        public static int GetMaxHealingCharges(int campfireRank)
        {
            if (campfireRank < 0) campfireRank = 0;
            return BaseHealingCharges + Math.Min(3, campfireRank / 3);
        }

        public static int GetCampfireUpgradeCost(int currentRank)
        {
            if (currentRank < 0 || currentRank >= MaxCampfireRank)
                throw new ArgumentOutOfRangeException(nameof(currentRank));
            return 80 + currentRank * 60 + currentRank * currentRank * 15;
        }

        public static IReadOnlyList<AdventureStatBonus> GetCampfireRankBonuses(int campfireRank)
        {
            int clamped = campfireRank < 0 ? 0 : campfireRank > MaxCampfireRank ? MaxCampfireRank : campfireRank;
            if (clamped == 0) return Array.Empty<AdventureStatBonus>();
            return Array.AsReadOnly(new[]
            {
                new AdventureStatBonus(AdventureStatKey.MaxHealth, AdventureModifierMode.Flat, clamped * 10f),
                new AdventureStatBonus(AdventureStatKey.MaxPosture, AdventureModifierMode.Flat, clamped * 6f),
                new AdventureStatBonus(AdventureStatKey.SwordDamage, AdventureModifierMode.Flat, clamped * 1.5f),
                new AdventureStatBonus(AdventureStatKey.BowDamage, AdventureModifierMode.Flat, clamped * 1.2f),
                new AdventureStatBonus(AdventureStatKey.DodgeStamina, AdventureModifierMode.Flat, clamped * 4f)
            });
        }

        public static bool ValidateCharmLoadout(
            IReadOnlyList<string> charmIds,
            int campfireRank,
            out int totalCost,
            out int maxBudget)
        {
            maxBudget = GetCharmSlotBudget(campfireRank);
            totalCost = 0;
            if (charmIds == null) return true;

            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < charmIds.Count; i++)
            {
                string id = charmIds[i];
                if (string.IsNullOrWhiteSpace(id) || !seen.Add(id))
                    return false;
                CharmSpec spec = FindCharm(id);
                if (spec == null) return false;
                totalCost += spec.SlotCost;
            }
            return totalCost <= maxBudget;
        }

        public static BossPhase EvaluateBossPhase(AdventureRegionId regionId, int currentHealth, int maxHealth)
        {
            if (maxHealth <= 0) return BossPhase.Phase1Opening;
            AdventureRegionSpec region = GetRegion(regionId);
            float ratio = (float)Math.Max(0, currentHealth) / maxHealth;
            if (ratio <= region.Phase3HealthThreshold) return BossPhase.Phase3Desperation;
            if (ratio <= region.Phase2HealthThreshold) return BossPhase.Phase2Enrage;
            return BossPhase.Phase1Opening;
        }

        public static BossPhaseModifiers GetBossPhaseModifiers(BossPhase phase)
        {
            switch (phase)
            {
                case BossPhase.Phase2Enrage:
                    return new BossPhaseModifiers(phase, damageMultiplier: 1.18f, attackSpeedMultiplier: 1.15f, posturePressureMultiplier: 1.20f);
                case BossPhase.Phase3Desperation:
                    return new BossPhaseModifiers(phase, damageMultiplier: 1.35f, attackSpeedMultiplier: 1.30f, posturePressureMultiplier: 1.40f);
                default:
                    return new BossPhaseModifiers(BossPhase.Phase1Opening, damageMultiplier: 1.00f, attackSpeedMultiplier: 1.00f, posturePressureMultiplier: 1.00f);
            }
        }

        public static AdventureEncounterScaling EvaluateScaling(
            AdventureRegionId regionId,
            int ngPlusTier,
            IReadOnlyCollection<ChallengeAffixId> activeAffixes = null)
        {
            if (ngPlusTier < 0) throw new ArgumentOutOfRangeException(nameof(ngPlusTier));
            AdventureRegionSpec region = GetRegion(regionId);

            float ngHealth = 1f + ngPlusTier * 0.45f;
            float ngPosture = 1f + ngPlusTier * 0.35f;
            float ngDamage = 1f + ngPlusTier * 0.28f;
            float ngSeals = 1f + ngPlusTier * 0.55f;

            float affixHealthBonus = 0f;
            float affixPostureBonus = 0f;
            float affixDamageBonus = 0f;
            float affixSealBonus = 0f;
            float playerHealthMult = 1f;
            int deflectDelta = 0;

            if (activeAffixes != null)
            {
                var seen = new HashSet<ChallengeAffixId>();
                foreach (ChallengeAffixId affixId in activeAffixes)
                {
                    if (!seen.Add(affixId)) continue;
                    ChallengeAffixSpec spec = GetAffix(affixId);
                    affixHealthBonus += spec.EnemyHealthBonus;
                    affixPostureBonus += spec.EnemyPostureBonus;
                    affixDamageBonus += spec.EnemyDamageBonus;
                    affixSealBonus += spec.SealMultiplierBonus;
                    playerHealthMult *= spec.PlayerHealthMultiplier;
                    deflectDelta += spec.DeflectWindowDelta;
                }
            }

            return new AdventureEncounterScaling(
                enemyHealthMultiplier: region.EnemyHealthMultiplier * ngHealth * (1f + affixHealthBonus),
                enemyPostureMultiplier: region.EnemyPostureMultiplier * ngPosture * (1f + affixPostureBonus),
                enemyDamageMultiplier: region.EnemyDamageMultiplier * ngDamage * (1f + affixDamageBonus),
                playerHealthMultiplier: playerHealthMult,
                deflectWindowDelta: deflectDelta,
                sealRewardMultiplier: ngSeals * (1f + affixSealBonus));
        }

        public static int CalculateClearSeals(
            AdventureRegionId regionId,
            bool isFirstClear,
            int ngPlusTier,
            IReadOnlyCollection<ChallengeAffixId> activeAffixes = null,
            float charmSealGainMultiplier = 1f)
        {
            if (float.IsNaN(charmSealGainMultiplier) || float.IsInfinity(charmSealGainMultiplier) || charmSealGainMultiplier <= 0f)
                throw new ArgumentOutOfRangeException(nameof(charmSealGainMultiplier));

            AdventureRegionSpec region = GetRegion(regionId);
            AdventureEncounterScaling scaling = EvaluateScaling(regionId, ngPlusTier, activeAffixes);
            int baseSeals = isFirstClear ? region.FirstClearSeals : region.RepeatClearSeals;
            return Math.Max(1, (int)Math.Round(baseSeals * scaling.SealRewardMultiplier * charmSealGainMultiplier));
        }

        public static int CalculateTotalEstimatedCampaignMinutes()
        {
            int total = 0;
            for (int i = 0; i < Regions.Count; i++)
                total += Regions[i].EstimatedMinutes;
            return total;
        }

        public static string EvaluateCombatRank(int deflects, int finishes, int bowInterrupts, int damageTaken)
        {
            int safeDeflects = Math.Max(0, deflects);
            int safeFinishes = Math.Max(0, finishes);
            int safeInterrupts = Math.Max(0, bowInterrupts);
            int safeDamage = Math.Max(0, damageTaken);

            int score = 60
                + safeDeflects * 15
                + safeFinishes * 20
                + safeInterrupts * 18
                - (int)Math.Round(safeDamage * 0.6);

            if (score >= 95 && safeDamage <= 35) return "S";
            if (score >= 70) return "A";
            if (score >= 40) return "B";
            return "C";
        }
    }
}
