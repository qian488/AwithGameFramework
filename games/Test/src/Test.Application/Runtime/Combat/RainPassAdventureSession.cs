using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Extensions.GameSave;
using AwithGameFrame.Extensions.Presentation;
using AwithGameFrame.Foundation.DataPersistence;
using AwithGameFrame.Gameplay.Effects;
using AwithGameFrame.Gameplay.Stats;
using Test.Domain.Combat;

namespace Test.Application.Combat
{
    public sealed class AdventureBossKillRecord
    {
        public int RegionId { get; set; }
        public int ClearCount { get; set; }
        public int BestTicks { get; set; }
        public int HighestNgPlusCleared { get; set; } = -1;
    }

    public sealed class RainPassAdventureSaveData
    {
        public int CurrentRegion { get; set; }
        public bool DefensePracticeComplete { get; set; }
        public int HighestUnlockedRegion { get; set; }
        public int CampfireRank { get; set; }
        public int Seals { get; set; }
        public int TotalSealsEarned { get; set; }
        public int NgPlusTier { get; set; }
        public List<string> UnlockedCharms { get; set; } = new List<string>();
        public List<string> EquippedCharms { get; set; } = new List<string>();
        public List<string> UnlockedTechniques { get; set; } = new List<string>();
        public string EquippedSwordTechnique { get; set; } = RainPassAdventureRules.DefaultSwordTechniqueId;
        public string EquippedBowTechnique { get; set; } = RainPassAdventureRules.DefaultBowTechniqueId;
        public List<int> ActiveAffixes { get; set; } = new List<int>();
        public List<int> UnlockedShortcuts { get; set; } = new List<int>();
        public Dictionary<int, AdventureBossKillRecord> BossKills { get; set; } = new Dictionary<int, AdventureBossKillRecord>();
        public double TotalPlaySeconds { get; set; }
    }

    public readonly struct AdventureCombatBalance
    {
        public AdventureCombatBalance(
            int playerMaxHealth,
            int playerMaxPosture,
            int playerSwordDamage,
            int playerBowDamage,
            int playerQuiverCapacity,
            int playerDeflectTicks,
            int playerPostureRecoveryBonus,
            int playerDodgeStamina,
            int playerPosturePressure,
            float enemyHealthMultiplier,
            float enemyPostureMultiplier,
            float enemyDamageMultiplier,
            float sealRewardMultiplier,
            CombatMapId targetMapId)
        {
            PlayerMaxHealth = playerMaxHealth;
            PlayerMaxPosture = playerMaxPosture;
            PlayerSwordDamage = playerSwordDamage;
            PlayerBowDamage = playerBowDamage;
            PlayerQuiverCapacity = playerQuiverCapacity;
            PlayerDeflectTicks = playerDeflectTicks;
            PlayerPostureRecoveryBonus = playerPostureRecoveryBonus;
            PlayerDodgeStamina = playerDodgeStamina;
            PlayerPosturePressure = playerPosturePressure;
            EnemyHealthMultiplier = enemyHealthMultiplier;
            EnemyPostureMultiplier = enemyPostureMultiplier;
            EnemyDamageMultiplier = enemyDamageMultiplier;
            SealRewardMultiplier = sealRewardMultiplier;
            TargetMapId = targetMapId;
        }

        public int PlayerMaxHealth { get; }
        public int PlayerMaxPosture { get; }
        public int PlayerSwordDamage { get; }
        public int PlayerBowDamage { get; }
        public int PlayerQuiverCapacity { get; }
        public int PlayerDeflectTicks { get; }
        public int PlayerPostureRecoveryBonus { get; }
        public int PlayerDodgeStamina { get; }
        public int PlayerPosturePressure { get; }
        public float EnemyHealthMultiplier { get; }
        public float EnemyPostureMultiplier { get; }
        public float EnemyDamageMultiplier { get; }
        public float SealRewardMultiplier { get; }
        public CombatMapId TargetMapId { get; }
    }

    public sealed class AdventureClearSummary
    {
        public AdventureClearSummary(
            AdventureRegionId regionId,
            bool isFirstClear,
            int sealsAwarded,
            AdventureRegionId? unlockedNextRegion,
            string unlockedCharmId,
            string unlockedTechniqueId,
            string unlockedShortcutName,
            bool canAscendNgPlus)
        {
            RegionId = regionId;
            IsFirstClear = isFirstClear;
            SealsAwarded = sealsAwarded;
            UnlockedNextRegion = unlockedNextRegion;
            UnlockedCharmId = unlockedCharmId;
            UnlockedTechniqueId = unlockedTechniqueId;
            UnlockedShortcutName = unlockedShortcutName;
            CanAscendNgPlus = canAscendNgPlus;
        }

        public AdventureRegionId RegionId { get; }
        public bool IsFirstClear { get; }
        public int SealsAwarded { get; }
        public AdventureRegionId? UnlockedNextRegion { get; }
        public string UnlockedCharmId { get; }
        public string UnlockedTechniqueId { get; }
        public string UnlockedShortcutName { get; }
        public bool CanAscendNgPlus { get; }
    }

    public enum RainPassBuildPresetId
    {
        ParryDuelist = 0,
        ShadowSkirmisher = 1,
        IronWarden = 2
    }

    public sealed class RainPassAdventureSession
    {
        public const int SaveSchemaVersion = 1;
        public const int SaveSlot = 0;
        public const string TonicCooldownKey = "campfire_tonic";
        public const double TonicCooldownSeconds = 8.0;

        private const string CampfireModifierSource = "adventure:campfire";
        private const string CharmModifierSourcePrefix = "adventure:charm:";
        private const string AffixModifierSourcePrefix = "adventure:affix:";

        private static readonly string[] ParryDuelistCharms =
        {
            "obsidian_counter_plate",
            "posture_breaker_crest",
            "iron_deflect_seal",
            "bloodletting_edge",
            "cinder_anvil_seal",
            "sovereign_ember_crown",
            "gale_step_anklet",
            "hearthstone_ward",
            "reed_whistle_charm",
            "lantern_pilgrim_bell",
            "quicksilver_fletching",
            "stormdraw_quiver"
        };

        private static readonly string[] ShadowSkirmisherCharms =
        {
            "gale_step_anklet",
            "quicksilver_fletching",
            "sovereign_ember_crown",
            "stormdraw_quiver",
            "reed_whistle_charm",
            "bloodletting_edge",
            "posture_breaker_crest",
            "lantern_pilgrim_bell",
            "iron_deflect_seal",
            "cinder_anvil_seal",
            "obsidian_counter_plate",
            "hearthstone_ward"
        };

        private static readonly string[] IronWardenCharms =
        {
            "hearthstone_ward",
            "cinder_anvil_seal",
            "obsidian_counter_plate",
            "iron_deflect_seal",
            "lantern_pilgrim_bell",
            "posture_breaker_crest",
            "reed_whistle_charm",
            "gale_step_anklet",
            "bloodletting_edge",
            "sovereign_ember_crown",
            "stormdraw_quiver",
            "quicksilver_fletching"
        };

        private static readonly string[] ParryDuelistSwordTechs =
        {
            "sword_tempest_riposte",
            RainPassAdventureRules.DefaultSwordTechniqueId,
            "sword_whirlwind_cleave"
        };

        private static readonly string[] ParryDuelistBowTechs =
        {
            "bow_piercing_volley",
            "bow_rain_of_needles",
            RainPassAdventureRules.DefaultBowTechniqueId
        };

        private static readonly string[] ShadowSkirmisherSwordTechs =
        {
            "sword_whirlwind_cleave",
            RainPassAdventureRules.DefaultSwordTechniqueId,
            "sword_tempest_riposte"
        };

        private static readonly string[] ShadowSkirmisherBowTechs =
        {
            "bow_rain_of_needles",
            "bow_piercing_volley",
            RainPassAdventureRules.DefaultBowTechniqueId
        };

        private static readonly string[] IronWardenSwordTechs =
        {
            RainPassAdventureRules.DefaultSwordTechniqueId,
            "sword_tempest_riposte",
            "sword_whirlwind_cleave"
        };

        private static readonly string[] IronWardenBowTechs =
        {
            RainPassAdventureRules.DefaultBowTechniqueId,
            "bow_piercing_volley",
            "bow_rain_of_needles"
        };

        private static readonly JsonSerializer Serializer = new JsonSerializer();
        private static readonly Dictionary<string, StatusEffectSpec> StatusCatalog = BuildStatusCatalog();

        private readonly VersionedSaveService<RainPassAdventureSaveData> saves;
        private readonly List<string> unlockedCharms = new List<string>();
        private readonly List<string> equippedCharms = new List<string>();
        private readonly List<string> unlockedTechniques = new List<string>();
        private readonly List<ChallengeAffixId> activeAffixes = new List<ChallengeAffixId>();
        private readonly List<AdventureRegionId> unlockedShortcuts = new List<AdventureRegionId>();
        private readonly Dictionary<AdventureRegionId, AdventureBossKillRecord> bossKills =
            new Dictionary<AdventureRegionId, AdventureBossKillRecord>();

        public RainPassAdventureSession(string saveDirectory = null)
        {
            Stats = new StatCollection();
            StatusEffects = new StatusEffectContainer(Stats);
            Cooldowns = new CooldownTracker();
            Notifications = new NotificationQueue(maxPending: 16);

            if (!string.IsNullOrWhiteSpace(saveDirectory))
                saves = new VersionedSaveService<RainPassAdventureSaveData>(saveDirectory, Serializer, SaveSchemaVersion);

            InitializeDefaultState();
            RebuildStats();
        }

        public StatCollection Stats { get; }
        public StatusEffectContainer StatusEffects { get; }
        public CooldownTracker Cooldowns { get; }
        public NotificationQueue Notifications { get; }

        public bool IsLoaded { get; private set; }
        public bool HasPersistence => saves != null;
        public AdventureRegionId CurrentRegion { get; private set; }
        public bool DefensePracticeComplete { get; private set; }
        public bool ShouldPracticeDefense => CurrentRegion == AdventureRegionId.CedarOutskirts &&
            HighestUnlockedRegion == AdventureRegionId.CedarOutskirts && !DefensePracticeComplete;
        public AdventureRegionId HighestUnlockedRegion { get; private set; }
        public int CampfireRank { get; private set; }
        public int Seals { get; private set; }
        public int TotalSealsEarned { get; private set; }
        public int NgPlusTier { get; private set; }
        public int HealingCharges { get; private set; }
        public int MaxHealingCharges => RainPassAdventureRules.GetMaxHealingCharges(CampfireRank);
        public int CharmSlotBudget => RainPassAdventureRules.GetCharmSlotBudget(CampfireRank);
        public int UsedCharmSlots => ComputeUsedCharmSlots();
        public string EquippedSwordTechnique { get; private set; } = RainPassAdventureRules.DefaultSwordTechniqueId;
        public string EquippedBowTechnique { get; private set; } = RainPassAdventureRules.DefaultBowTechniqueId;
        public BossPhase CurrentBossPhase { get; private set; } = BossPhase.Phase1Opening;
        public double TotalPlaySeconds { get; private set; }

        public IReadOnlyList<string> UnlockedCharms => unlockedCharms.AsReadOnly();
        public IReadOnlyList<string> EquippedCharms => equippedCharms.AsReadOnly();
        public IReadOnlyList<string> UnlockedTechniques => unlockedTechniques.AsReadOnly();
        public IReadOnlyList<ChallengeAffixId> ActiveAffixes => activeAffixes.AsReadOnly();
        public IReadOnlyList<AdventureRegionId> UnlockedShortcuts => unlockedShortcuts.AsReadOnly();

        public bool CanAscendNgPlus
        {
            get
            {
                return bossKills.TryGetValue(AdventureRegionId.AshSovereignSanctum, out var record)
                    && record.HighestNgPlusCleared >= NgPlusTier;
            }
        }

        public static string GetTechniqueCooldownKey(string techniqueId) => "tech:" + techniqueId;

        public static CombatMapId MapBiomeToCombatMapId(AdventureBiome biome)
        {
            switch (biome)
            {
                case AdventureBiome.SaltCauseway:
                    return CombatMapId.SaltCauseway;
                case AdventureBiome.EmberFoundry:
                    return CombatMapId.EmberFoundry;
                default:
                    return CombatMapId.CedarGrove;
            }
        }

        public static StatusEffectSpec GetStatusSpec(string statusId)
        {
            if (string.IsNullOrWhiteSpace(statusId)) return null;
            return StatusCatalog.TryGetValue(statusId, out var spec) ? spec : null;
        }

        public static string EvaluateCombatRank(
            int deflects,
            int finishes,
            int bowInterrupts,
            int damageTaken,
            int perfectDodges = 0)
        {
            int safePerfectDodges = Math.Max(0, perfectDodges);
            if (safePerfectDodges == 0)
            {
                return RainPassAdventureRules.EvaluateCombatRank(deflects, finishes, bowInterrupts, damageTaken);
            }

            int safeDeflects = Math.Max(0, deflects);
            int safeFinishes = Math.Max(0, finishes);
            int safeInterrupts = Math.Max(0, bowInterrupts);
            int safeDamage = Math.Max(0, damageTaken);

            int score = 60
                + safeDeflects * 15
                + safeFinishes * 20
                + safeInterrupts * 18
                + safePerfectDodges * 14
                - (int)Math.Round(safeDamage * 0.6);

            if (score >= 95 && safeDamage <= 35) return "S";
            if (score >= 70) return "A";
            if (score >= 40) return "B";
            return "C";
        }

        public async Task OpenAsync(CancellationToken cancellationToken = default)
        {
            if (saves == null)
            {
                IsLoaded = true;
                return;
            }

            SaveLoadResult<RainPassAdventureSaveData> result =
                await saves.LoadAsync(SaveSlot, cancellationToken).ConfigureAwait(false);
            if (result.Status != SaveLoadStatus.NotFound && result.Data != null)
            {
                ApplySaveData(result.Data);
            }
            else
            {
                InitializeDefaultState();
            }

            RebuildStats();
            HealingCharges = MaxHealingCharges;
            IsLoaded = true;
        }

        public async Task SaveAsync(CancellationToken cancellationToken = default)
        {
            if (saves == null) return;
            RainPassAdventureSaveData snapshot = CaptureSaveData();
            string description = $"Rain Pass NG+{NgPlusTier} Ch.{RainPassAdventureRules.GetRegion(CurrentRegion).ChapterNumber} Rank {CampfireRank}";
            await saves.SaveAsync(SaveSlot, snapshot, description, cancellationToken).ConfigureAwait(false);
        }

        public void Tick(double deltaSeconds)
        {
            if (double.IsNaN(deltaSeconds) || double.IsInfinity(deltaSeconds) || deltaSeconds < 0)
                throw new ArgumentOutOfRangeException(nameof(deltaSeconds));
            if (deltaSeconds <= 0) return;

            TotalPlaySeconds += deltaSeconds;
            StatusEffects.Tick(deltaSeconds);
            Cooldowns.Tick(deltaSeconds);
            Notifications.Tick(deltaSeconds);
        }

        public void RestAtCampfire()
        {
            HealingCharges = MaxHealingCharges;
            StatusEffects.DispelByTag("debuff");
            Cooldowns.Clear();
            CurrentBossPhase = BossPhase.Phase1Opening;
            Notifications.Enqueue(new NotificationMessage(
                "Campfire Rested",
                $"Tonics restored ({HealingCharges}/{MaxHealingCharges}). Cooldowns refreshed.",
                NotificationSeverity.Info,
                2.4,
                "campfire-rest"));
        }

        public void ResetEncounterRuntime()
        {
            StatusEffects.Clear();
            Cooldowns.Clear();
            HealingCharges = MaxHealingCharges;
            CurrentBossPhase = BossPhase.Phase1Opening;
        }

        public void CompleteDefensePractice() => DefensePracticeComplete = true;

        public bool IsRegionUnlocked(AdventureRegionId region) => (int)region <= (int)HighestUnlockedRegion;
        public bool HasShortcut(AdventureRegionId region) => unlockedShortcuts.Contains(region);
        public bool IsCharmUnlocked(string charmId) => !string.IsNullOrWhiteSpace(charmId) && unlockedCharms.Contains(charmId);
        public bool IsCharmEquipped(string charmId) => !string.IsNullOrWhiteSpace(charmId) && equippedCharms.Contains(charmId);
        public bool IsTechniqueUnlocked(string techniqueId) => !string.IsNullOrWhiteSpace(techniqueId) && unlockedTechniques.Contains(techniqueId);
        public bool IsAffixActive(ChallengeAffixId affix) => activeAffixes.Contains(affix);

        public AdventureBossKillRecord GetBossKillRecord(AdventureRegionId region)
        {
            return bossKills.TryGetValue(region, out var record) ? record : null;
        }

        public bool IsFirstClearPending(AdventureRegionId region) =>
            CurrentRegion == region && GetBossKillRecord(region) == null;

        public WeaponTechniqueSpec GetEquippedTechnique(PlayerWeapon weapon)
        {
            string id = weapon == PlayerWeapon.Bow ? EquippedBowTechnique : EquippedSwordTechnique;
            return RainPassAdventureRules.FindTechnique(id);
        }

        public bool TrySelectRegion(AdventureRegionId region)
        {
            if (!IsRegionUnlocked(region))
            {
                AdventureRegionSpec lockedSpec = RainPassAdventureRules.GetRegion(region);
                Notifications.Enqueue(new NotificationMessage(
                    "Region Locked",
                    $"Clear earlier chapters to unlock {lockedSpec.Name}.",
                    NotificationSeverity.Warning,
                    2.4,
                    "region-locked:" + region));
                return false;
            }

            CurrentRegion = region;
            CurrentBossPhase = BossPhase.Phase1Opening;
            RebuildStats();
            return true;
        }

        public bool TryUnlockCharm(string charmId)
        {
            CharmSpec spec = RainPassAdventureRules.FindCharm(charmId);
            if (spec == null || IsCharmUnlocked(charmId) || !spec.IsPurchasable) return false;
            if (Seals < spec.SealCost)
            {
                Notifications.Enqueue(new NotificationMessage(
                    "Insufficient Seals",
                    $"{spec.Name} requires {spec.SealCost} Seals (have {Seals}).",
                    NotificationSeverity.Warning,
                    2.4,
                    "insufficient-seals:" + charmId));
                return false;
            }

            Seals -= spec.SealCost;
            unlockedCharms.Add(spec.Id);
            Notifications.Enqueue(new NotificationMessage(
                "Charm Acquired",
                $"{spec.Name} unlocked ({spec.SlotCost} slot{(spec.SlotCost > 1 ? "s" : "")}).",
                NotificationSeverity.Success,
                2.8,
                "charm-unlock:" + spec.Id));
            return true;
        }

        public bool TryEquipCharm(string charmId)
        {
            if (!IsCharmUnlocked(charmId) || IsCharmEquipped(charmId)) return false;
            CharmSpec spec = RainPassAdventureRules.FindCharm(charmId);
            if (spec == null) return false;

            var candidate = new List<string>(equippedCharms) { charmId };
            if (!RainPassAdventureRules.ValidateCharmLoadout(candidate, CampfireRank, out int totalCost, out int maxBudget))
            {
                Notifications.Enqueue(new NotificationMessage(
                    "Charm Slots Full",
                    $"{spec.Name} needs {spec.SlotCost} slot(s) ({UsedCharmSlots}/{maxBudget} used, total {totalCost}).",
                    NotificationSeverity.Warning,
                    2.4,
                    "charm-budget:" + charmId));
                return false;
            }

            equippedCharms.Add(charmId);
            RebuildStats();
            Notifications.Enqueue(new NotificationMessage(
                "Charm Equipped",
                $"{spec.Name} active ({UsedCharmSlots}/{CharmSlotBudget} slots).",
                NotificationSeverity.Info,
                2.0,
                "charm-equip:" + charmId));
            return true;
        }

        public bool TryUnequipCharm(string charmId)
        {
            if (!equippedCharms.Remove(charmId)) return false;
            RebuildStats();
            return true;
        }

        public bool TryToggleCharm(string charmId)
        {
            return IsCharmEquipped(charmId) ? TryUnequipCharm(charmId) : TryEquipCharm(charmId);
        }

        public bool TryEquipTechnique(string techniqueId)
        {
            if (!IsTechniqueUnlocked(techniqueId)) return false;
            WeaponTechniqueSpec spec = RainPassAdventureRules.FindTechnique(techniqueId);
            if (spec == null) return false;

            if (spec.WeaponKind == WeaponStanceKind.Sword)
                EquippedSwordTechnique = spec.Id;
            else
                EquippedBowTechnique = spec.Id;

            Notifications.Enqueue(new NotificationMessage(
                "Technique Ready",
                $"{spec.Name} bound to {spec.WeaponKind}.",
                NotificationSeverity.Info,
                2.2,
                "tech-equip:" + spec.Id));
            return true;
        }

        public bool TryApplyBuildPreset(RainPassBuildPresetId preset, out string summary)
        {
            if (!Enum.IsDefined(typeof(RainPassBuildPresetId), preset))
            {
                summary = string.Empty;
                return false;
            }

            string presetName;
            string[] charmPriority;
            string[] swordPriority;
            string[] bowPriority;

            switch (preset)
            {
                case RainPassBuildPresetId.ShadowSkirmisher:
                    presetName = "Shadow Skirmisher";
                    charmPriority = ShadowSkirmisherCharms;
                    swordPriority = ShadowSkirmisherSwordTechs;
                    bowPriority = ShadowSkirmisherBowTechs;
                    break;
                case RainPassBuildPresetId.IronWarden:
                    presetName = "Iron Warden";
                    charmPriority = IronWardenCharms;
                    swordPriority = IronWardenSwordTechs;
                    bowPriority = IronWardenBowTechs;
                    break;
                default:
                    presetName = "Parry Duelist";
                    charmPriority = ParryDuelistCharms;
                    swordPriority = ParryDuelistSwordTechs;
                    bowPriority = ParryDuelistBowTechs;
                    break;
            }

            int budget = CharmSlotBudget;
            int usedSlots = 0;
            var selectedCharms = new List<string>();
            var selectedNames = new List<string>();

            for (int i = 0; i < charmPriority.Length && usedSlots < budget; i++)
            {
                string charmId = charmPriority[i];
                if (!IsCharmUnlocked(charmId) || selectedCharms.Contains(charmId)) continue;
                CharmSpec spec = RainPassAdventureRules.FindCharm(charmId);
                if (spec == null || usedSlots + spec.SlotCost > budget) continue;

                selectedCharms.Add(spec.Id);
                selectedNames.Add(spec.Name);
                usedSlots += spec.SlotCost;
            }

            for (int i = 0; i < unlockedCharms.Count && usedSlots < budget; i++)
            {
                string charmId = unlockedCharms[i];
                if (selectedCharms.Contains(charmId)) continue;
                CharmSpec spec = RainPassAdventureRules.FindCharm(charmId);
                if (spec == null || usedSlots + spec.SlotCost > budget) continue;

                selectedCharms.Add(spec.Id);
                selectedNames.Add(spec.Name);
                usedSlots += spec.SlotCost;
            }

            equippedCharms.Clear();
            equippedCharms.AddRange(selectedCharms);

            EquippedSwordTechnique = SelectBestUnlockedTechnique(
                swordPriority,
                WeaponStanceKind.Sword,
                RainPassAdventureRules.DefaultSwordTechniqueId);
            EquippedBowTechnique = SelectBestUnlockedTechnique(
                bowPriority,
                WeaponStanceKind.Bow,
                RainPassAdventureRules.DefaultBowTechniqueId);

            RebuildStats();

            WeaponTechniqueSpec swordSpec = RainPassAdventureRules.FindTechnique(EquippedSwordTechnique);
            WeaponTechniqueSpec bowSpec = RainPassAdventureRules.FindTechnique(EquippedBowTechnique);
            string charmsText = selectedNames.Count > 0 ? string.Join(", ", selectedNames) : "No charms";
            string swordName = swordSpec != null ? swordSpec.Name : EquippedSwordTechnique;
            string bowName = bowSpec != null ? bowSpec.Name : EquippedBowTechnique;
            summary = $"{presetName}: {charmsText} · {swordName} / {bowName} ({usedSlots}/{budget} slots)";

            while (Notifications.Active != null &&
                !string.IsNullOrEmpty(Notifications.Active.DedupKey) &&
                Notifications.Active.DedupKey.StartsWith("preset:", StringComparison.Ordinal))
            {
                Notifications.DismissCurrent();
            }

            Notifications.Enqueue(new NotificationMessage(
                $"Preset: {presetName}",
                summary,
                NotificationSeverity.Success,
                2.6,
                "preset:" + preset));
            return true;
        }

        private string SelectBestUnlockedTechnique(string[] priority, WeaponStanceKind kind, string fallbackId)
        {
            for (int i = 0; i < priority.Length; i++)
            {
                string id = priority[i];
                if (!IsTechniqueUnlocked(id)) continue;
                WeaponTechniqueSpec spec = RainPassAdventureRules.FindTechnique(id);
                if (spec != null && spec.WeaponKind == kind) return spec.Id;
            }

            return fallbackId;
        }

        public bool TryUpgradeCampfire()
        {
            if (CampfireRank >= RainPassAdventureRules.MaxCampfireRank) return false;
            int cost = RainPassAdventureRules.GetCampfireUpgradeCost(CampfireRank);
            if (Seals < cost)
            {
                Notifications.Enqueue(new NotificationMessage(
                    "Campfire Upgrade Blocked",
                    $"Need {cost} Seals for Rank {CampfireRank + 1} (have {Seals}).",
                    NotificationSeverity.Warning,
                    2.4,
                    "campfire-insufficient"));
                return false;
            }

            int previousBudget = CharmSlotBudget;
            Seals -= cost;
            CampfireRank++;
            HealingCharges = MaxHealingCharges;
            RebuildStats();

            string extra = CharmSlotBudget > previousBudget
                ? $" Charm slot budget expanded to {CharmSlotBudget}!"
                : $" Max HP {(int)Math.Round(Stats.GetValue(AdventureStatKey.MaxHealth))}, Posture {(int)Math.Round(Stats.GetValue(AdventureStatKey.MaxPosture))}.";
            Notifications.Enqueue(new NotificationMessage(
                $"Campfire Rank {CampfireRank}",
                "Kindled the pass flame." + extra,
                NotificationSeverity.Success,
                3.2,
                "campfire-rank:" + CampfireRank));
            return true;
        }

        public bool TryToggleAffix(ChallengeAffixId affix)
        {
            if (!Enum.IsDefined(typeof(ChallengeAffixId), affix)) return false;
            ChallengeAffixSpec spec = RainPassAdventureRules.GetAffix(affix);
            bool activated;
            if (activeAffixes.Contains(affix))
            {
                activeAffixes.Remove(affix);
                activated = false;
            }
            else
            {
                activeAffixes.Add(affix);
                activated = true;
            }

            RebuildStats();
            Notifications.Enqueue(new NotificationMessage(
                activated ? $"Affix Active: {spec.Name}" : $"Affix Removed: {spec.Name}",
                activated ? $"+{(int)Math.Round(spec.SealMultiplierBonus * 100f)}% Seal rewards." : "Challenge modifier disabled.",
                activated ? NotificationSeverity.Warning : NotificationSeverity.Info,
                2.2,
                "affix:" + affix));
            return true;
        }

        public bool TryAscendNgPlus()
        {
            if (!CanAscendNgPlus) return false;
            NgPlusTier++;
            CurrentRegion = AdventureRegionId.CedarOutskirts;
            CurrentBossPhase = BossPhase.Phase1Opening;
            HealingCharges = MaxHealingCharges;
            StatusEffects.Clear();
            Cooldowns.Clear();
            RebuildStats();

            Notifications.Enqueue(new NotificationMessage(
                $"NG+{NgPlusTier} Ascended",
                "All foes grow deadlier while Seal rewards surge. Your charms and campfire rank endure.",
                NotificationSeverity.Success,
                3.6,
                "ng-plus:" + NgPlusTier));
            return true;
        }

        public bool TryTriggerTechnique(PlayerWeapon weapon)
        {
            WeaponTechniqueSpec spec = GetEquippedTechnique(weapon);
            if (spec == null) return false;

            string cooldownKey = GetTechniqueCooldownKey(spec.Id);
            if (!Cooldowns.IsReady(cooldownKey)) return false;

            Cooldowns.Start(cooldownKey, spec.CooldownSeconds);
            if (!string.IsNullOrEmpty(spec.GrantedStatusId))
                ApplyStatusById(spec.GrantedStatusId, "technique:" + spec.Id);

            Notifications.Enqueue(new NotificationMessage(
                spec.Name,
                $"{spec.WeaponKind} stance unleashed ({spec.CooldownSeconds:0.#}s CD).",
                NotificationSeverity.Info,
                1.8,
                "tech-use:" + spec.Id));
            return true;
        }

        public bool TryUseCampfireTonic()
        {
            if (HealingCharges <= 0 || !Cooldowns.IsReady(TonicCooldownKey)) return false;
            HealingCharges--;
            Cooldowns.Start(TonicCooldownKey, TonicCooldownSeconds);
            StatusEffects.DispelByTag("debuff");
            ApplyStatusById(AdventureStatusId.IronResolve, "tonic");

            Notifications.Enqueue(new NotificationMessage(
                "Campfire Tonic",
                $"Iron Resolve active. {HealingCharges}/{MaxHealingCharges} charges remain.",
                NotificationSeverity.Success,
                2.2,
                "tonic-use"));
            return true;
        }

        public void NotifyCombatCue(CombatCue cue)
        {
            if (cue.Result == ContactResult.Deflect && cue.Target == 0)
            {
                ApplyStatusById(AdventureStatusId.ParryFury, "combat:deflect");
                TriggerEquippedCharmStatus(AdventureStatusId.ParryFury, "charm:deflect");
            }
            else if (cue.Result == ContactResult.Break && cue.Target == 0)
            {
                ApplyStatusById(AdventureStatusId.GuardBreak, "combat:guard-break");
            }
            else if (cue.Result == ContactResult.Dodge && cue.Target == 0)
            {
                TriggerEquippedCharmStatus(AdventureStatusId.GaleMomentum, "charm:dodge");
            }
            else if (cue.Attacker == 0 && cue.Result == ContactResult.Hit)
            {
                if (cue.IsArrow) TriggerEquippedCharmStatus(AdventureStatusId.FocusSurge, "charm:arrow");
                else TriggerEquippedCharmStatus(AdventureStatusId.BleedEdge, "charm:sword");
            }
            else if (cue.Attacker == 0 && (cue.Result == ContactResult.Break || cue.Result == ContactResult.Finish))
            {
                ApplyStatusById(AdventureStatusId.ParryFury, "combat:break");
            }
        }

        public BossPhase UpdateBossHealth(int currentHealth, int maxHealth)
        {
            BossPhase evaluated = RainPassAdventureRules.EvaluateBossPhase(CurrentRegion, currentHealth, maxHealth);
            if (evaluated > CurrentBossPhase)
            {
                CurrentBossPhase = evaluated;
                AdventureRegionSpec region = RainPassAdventureRules.GetRegion(CurrentRegion);
                string title = evaluated == BossPhase.Phase3Desperation
                    ? $"{region.BossName} — Desperation!"
                    : $"{region.BossName} — Enraged!";
                string body = evaluated == BossPhase.Phase3Desperation
                    ? "Phase III: Relentless combos and heightened posture pressure."
                    : "Phase II: Faster strikes and deadlier follow-ups.";
                Notifications.Enqueue(new NotificationMessage(
                    title,
                    body,
                    NotificationSeverity.Warning,
                    3.0,
                    $"boss-phase:{CurrentRegion}:{(int)evaluated}"));
            }
            return CurrentBossPhase;
        }

        public AdventureClearSummary RecordRegionVictory(AdventureRegionId regionId, int elapsedTicks)
        {
            if (elapsedTicks < 0) elapsedTicks = 0;
            AdventureRegionSpec region = RainPassAdventureRules.GetRegion(regionId);
            bool isFirstClear = !bossKills.TryGetValue(regionId, out AdventureBossKillRecord record);
            if (isFirstClear)
            {
                record = new AdventureBossKillRecord
                {
                    RegionId = (int)regionId,
                    ClearCount = 0,
                    BestTicks = elapsedTicks,
                    HighestNgPlusCleared = -1
                };
                bossKills[regionId] = record;
            }

            record.ClearCount++;
            if (elapsedTicks > 0 && (record.BestTicks <= 0 || elapsedTicks < record.BestTicks))
                record.BestTicks = elapsedTicks;
            if (NgPlusTier > record.HighestNgPlusCleared)
                record.HighestNgPlusCleared = NgPlusTier;

            float charmSealMultiplier = Stats.GetValue(AdventureStatKey.SealGainMultiplier, 1f);
            int sealsAwarded = RainPassAdventureRules.CalculateClearSeals(
                regionId, isFirstClear, NgPlusTier, activeAffixes, charmSealMultiplier);
            Seals += sealsAwarded;
            TotalSealsEarned += sealsAwarded;

            string unlockedShortcut = null;
            if (!unlockedShortcuts.Contains(regionId))
            {
                unlockedShortcuts.Add(regionId);
                unlockedShortcut = region.ShortcutName;
            }

            AdventureRegionId? unlockedNext = null;
            if (RainPassAdventureRules.TryGetNextRegion(regionId, out AdventureRegionId nextRegion) &&
                (int)nextRegion > (int)HighestUnlockedRegion)
            {
                HighestUnlockedRegion = nextRegion;
                unlockedNext = nextRegion;
            }

            string unlockedCharm = null;
            if (!string.IsNullOrEmpty(region.UnlockRewardCharmId) && !unlockedCharms.Contains(region.UnlockRewardCharmId))
            {
                unlockedCharms.Add(region.UnlockRewardCharmId);
                unlockedCharm = region.UnlockRewardCharmId;
            }

            string unlockedTech = null;
            if (!string.IsNullOrEmpty(region.UnlockTechniqueId) && !unlockedTechniques.Contains(region.UnlockTechniqueId))
            {
                unlockedTechniques.Add(region.UnlockTechniqueId);
                unlockedTech = region.UnlockTechniqueId;
            }

            Notifications.Enqueue(new NotificationMessage(
                $"{region.Name} Cleared!",
                $"+{sealsAwarded} Seals earned. Shortcut '{region.ShortcutName}' opened.",
                NotificationSeverity.Success,
                3.4,
                $"clear:{regionId}:{record.ClearCount}"));

            if (unlockedCharm != null)
            {
                CharmSpec charm = RainPassAdventureRules.FindCharm(unlockedCharm);
                if (charm != null)
                {
                    Notifications.Enqueue(new NotificationMessage(
                        "Relic Claimed",
                        $"{charm.Name} added to your Campfire satchel.",
                        NotificationSeverity.Success,
                        3.0,
                        "reward-charm:" + charm.Id));
                }
            }

            if (unlockedTech != null)
            {
                WeaponTechniqueSpec tech = RainPassAdventureRules.FindTechnique(unlockedTech);
                if (tech != null)
                {
                    Notifications.Enqueue(new NotificationMessage(
                        "Technique Mastered",
                        $"{tech.Name} ({tech.WeaponKind}) unlocked.",
                        NotificationSeverity.Success,
                        3.0,
                        "reward-tech:" + tech.Id));
                }
            }

            return new AdventureClearSummary(
                regionId,
                isFirstClear,
                sealsAwarded,
                unlockedNext,
                unlockedCharm,
                unlockedTech,
                unlockedShortcut,
                CanAscendNgPlus);
        }

        public AdventureCombatBalance ComputeCombatBalance()
        {
            AdventureRegionSpec region = RainPassAdventureRules.GetRegion(CurrentRegion);
            AdventureEncounterScaling scaling = RainPassAdventureRules.EvaluateScaling(CurrentRegion, NgPlusTier, activeAffixes);

            int maxHealth = Math.Max(40, (int)Math.Round(Stats.GetValue(AdventureStatKey.MaxHealth, 100f)));
            int maxPosture = Math.Max(50, (int)Math.Round(Stats.GetValue(AdventureStatKey.MaxPosture, 100f)));
            int swordDamage = Math.Max(5, (int)Math.Round(Stats.GetValue(AdventureStatKey.SwordDamage, 14f)));
            int bowDamage = Math.Max(5, (int)Math.Round(Stats.GetValue(AdventureStatKey.BowDamage, BowRules.Shot.Damage)));
            int quiver = Math.Max(3, (int)Math.Round(Stats.GetValue(AdventureStatKey.QuiverCapacity, BowRules.QuiverCapacity)));
            int deflectBonus = (int)Math.Round(Stats.GetValue(AdventureStatKey.DeflectWindowBonus, 0f));
            int deflectTicks = ClampInt(CombatRules.DeflectTicks + deflectBonus, 4, 14);
            float recoveryMultiplier = Stats.GetValue(AdventureStatKey.PostureRecovery, 1f);
            int recoveryBonus = ClampInt((int)Math.Round((recoveryMultiplier - 1f) * 6f), 0, 10);
            int dodgeStamina = Math.Max(40, (int)Math.Round(Stats.GetValue(AdventureStatKey.DodgeStamina, 100f)));
            int posturePressure = Math.Max(5, (int)Math.Round(Stats.GetValue(AdventureStatKey.PosturePressure, 15f)));
            float sealMult = scaling.SealRewardMultiplier * Stats.GetValue(AdventureStatKey.SealGainMultiplier, 1f);

            return new AdventureCombatBalance(
                playerMaxHealth: maxHealth,
                playerMaxPosture: maxPosture,
                playerSwordDamage: swordDamage,
                playerBowDamage: bowDamage,
                playerQuiverCapacity: quiver,
                playerDeflectTicks: deflectTicks,
                playerPostureRecoveryBonus: recoveryBonus,
                playerDodgeStamina: dodgeStamina,
                playerPosturePressure: posturePressure,
                enemyHealthMultiplier: scaling.EnemyHealthMultiplier,
                enemyPostureMultiplier: scaling.EnemyPostureMultiplier,
                enemyDamageMultiplier: scaling.EnemyDamageMultiplier,
                sealRewardMultiplier: sealMult,
                targetMapId: MapBiomeToCombatMapId(region.Biome));
        }

        public void ApplyToCombatRun(CombatRun run)
        {
            if (run == null) throw new ArgumentNullException(nameof(run));
            run.ConfigureAdventure(CurrentRegion, ComputeCombatBalance());
        }

        private void InitializeDefaultState()
        {
            CurrentRegion = AdventureRegionId.CedarOutskirts;
            HighestUnlockedRegion = AdventureRegionId.CedarOutskirts;
            DefensePracticeComplete = false;
            CampfireRank = 0;
            Seals = 0;
            TotalSealsEarned = 0;
            NgPlusTier = 0;
            TotalPlaySeconds = 0;
            CurrentBossPhase = BossPhase.Phase1Opening;

            unlockedCharms.Clear();
            equippedCharms.Clear();
            unlockedTechniques.Clear();
            activeAffixes.Clear();
            unlockedShortcuts.Clear();
            bossKills.Clear();

            for (int i = 0; i < RainPassAdventureRules.Charms.Count; i++)
            {
                CharmSpec charm = RainPassAdventureRules.Charms[i];
                if (charm.IsStarter) unlockedCharms.Add(charm.Id);
            }

            for (int i = 0; i < RainPassAdventureRules.Techniques.Count; i++)
            {
                WeaponTechniqueSpec tech = RainPassAdventureRules.Techniques[i];
                if (tech.IsStarter) unlockedTechniques.Add(tech.Id);
            }

            EquippedSwordTechnique = RainPassAdventureRules.DefaultSwordTechniqueId;
            EquippedBowTechnique = RainPassAdventureRules.DefaultBowTechniqueId;
            HealingCharges = MaxHealingCharges;
        }

        private void ApplySaveData(RainPassAdventureSaveData data)
        {
            InitializeDefaultState();

            CampfireRank = ClampInt(data.CampfireRank, 0, RainPassAdventureRules.MaxCampfireRank);
            Seals = Math.Max(0, data.Seals);
            TotalSealsEarned = Math.Max(Seals, data.TotalSealsEarned);
            NgPlusTier = Math.Max(0, data.NgPlusTier);
            TotalPlaySeconds = double.IsNaN(data.TotalPlaySeconds) || data.TotalPlaySeconds < 0 ? 0 : data.TotalPlaySeconds;

            int maxRegionIndex = RainPassAdventureRules.Regions.Count - 1;
            HighestUnlockedRegion = (AdventureRegionId)ClampInt(data.HighestUnlockedRegion, 0, maxRegionIndex);
            CurrentRegion = (AdventureRegionId)ClampInt(data.CurrentRegion, 0, (int)HighestUnlockedRegion);
            DefensePracticeComplete = data.DefensePracticeComplete;

            if (data.UnlockedCharms != null)
            {
                for (int i = 0; i < data.UnlockedCharms.Count; i++)
                {
                    string id = data.UnlockedCharms[i];
                    if (RainPassAdventureRules.FindCharm(id) != null && !unlockedCharms.Contains(id))
                        unlockedCharms.Add(id);
                }
            }

            if (data.EquippedCharms != null)
            {
                var candidate = new List<string>();
                for (int i = 0; i < data.EquippedCharms.Count; i++)
                {
                    string id = data.EquippedCharms[i];
                    if (!unlockedCharms.Contains(id) || candidate.Contains(id)) continue;
                    candidate.Add(id);
                    if (RainPassAdventureRules.ValidateCharmLoadout(candidate, CampfireRank, out _, out _))
                        equippedCharms.Add(id);
                    else
                        candidate.RemoveAt(candidate.Count - 1);
                }
            }

            if (data.UnlockedTechniques != null)
            {
                for (int i = 0; i < data.UnlockedTechniques.Count; i++)
                {
                    string id = data.UnlockedTechniques[i];
                    if (RainPassAdventureRules.FindTechnique(id) != null && !unlockedTechniques.Contains(id))
                        unlockedTechniques.Add(id);
                }
            }

            WeaponTechniqueSpec savedSword = RainPassAdventureRules.FindTechnique(data.EquippedSwordTechnique);
            if (savedSword != null && savedSword.WeaponKind == WeaponStanceKind.Sword && unlockedTechniques.Contains(savedSword.Id))
                EquippedSwordTechnique = savedSword.Id;

            WeaponTechniqueSpec savedBow = RainPassAdventureRules.FindTechnique(data.EquippedBowTechnique);
            if (savedBow != null && savedBow.WeaponKind == WeaponStanceKind.Bow && unlockedTechniques.Contains(savedBow.Id))
                EquippedBowTechnique = savedBow.Id;

            if (data.ActiveAffixes != null)
            {
                for (int i = 0; i < data.ActiveAffixes.Count; i++)
                {
                    var affix = (ChallengeAffixId)data.ActiveAffixes[i];
                    if (Enum.IsDefined(typeof(ChallengeAffixId), affix) && !activeAffixes.Contains(affix))
                        activeAffixes.Add(affix);
                }
            }

            if (data.UnlockedShortcuts != null)
            {
                for (int i = 0; i < data.UnlockedShortcuts.Count; i++)
                {
                    var shortcut = (AdventureRegionId)data.UnlockedShortcuts[i];
                    if (Enum.IsDefined(typeof(AdventureRegionId), shortcut) && !unlockedShortcuts.Contains(shortcut))
                        unlockedShortcuts.Add(shortcut);
                }
            }

            if (data.BossKills != null)
            {
                foreach (var pair in data.BossKills)
                {
                    var regionId = (AdventureRegionId)pair.Key;
                    if (!Enum.IsDefined(typeof(AdventureRegionId), regionId) || pair.Value == null) continue;
                    bossKills[regionId] = new AdventureBossKillRecord
                    {
                        RegionId = (int)regionId,
                        ClearCount = Math.Max(0, pair.Value.ClearCount),
                        BestTicks = Math.Max(0, pair.Value.BestTicks),
                        HighestNgPlusCleared = pair.Value.HighestNgPlusCleared
                    };
                }
            }
        }

        private RainPassAdventureSaveData CaptureSaveData()
        {
            var data = new RainPassAdventureSaveData
            {
                CurrentRegion = (int)CurrentRegion,
                DefensePracticeComplete = DefensePracticeComplete,
                HighestUnlockedRegion = (int)HighestUnlockedRegion,
                CampfireRank = CampfireRank,
                Seals = Seals,
                TotalSealsEarned = TotalSealsEarned,
                NgPlusTier = NgPlusTier,
                UnlockedCharms = new List<string>(unlockedCharms),
                EquippedCharms = new List<string>(equippedCharms),
                UnlockedTechniques = new List<string>(unlockedTechniques),
                EquippedSwordTechnique = EquippedSwordTechnique,
                EquippedBowTechnique = EquippedBowTechnique,
                TotalPlaySeconds = TotalPlaySeconds
            };

            for (int i = 0; i < activeAffixes.Count; i++)
                data.ActiveAffixes.Add((int)activeAffixes[i]);

            for (int i = 0; i < unlockedShortcuts.Count; i++)
                data.UnlockedShortcuts.Add((int)unlockedShortcuts[i]);

            foreach (var pair in bossKills)
            {
                data.BossKills[(int)pair.Key] = new AdventureBossKillRecord
                {
                    RegionId = (int)pair.Key,
                    ClearCount = pair.Value.ClearCount,
                    BestTicks = pair.Value.BestTicks,
                    HighestNgPlusCleared = pair.Value.HighestNgPlusCleared
                };
            }

            return data;
        }

        private void RebuildStats()
        {
            Stats.SetBase(AdventureStatKey.MaxHealth, 100f, minValue: 40f, maxValue: 400f);
            Stats.SetBase(AdventureStatKey.MaxPosture, 100f, minValue: 50f, maxValue: 300f);
            Stats.SetBase(AdventureStatKey.SwordDamage, 14f, minValue: 5f, maxValue: 150f);
            Stats.SetBase(AdventureStatKey.BowDamage, BowRules.Shot.Damage, minValue: 5f, maxValue: 150f);
            Stats.SetBase(AdventureStatKey.DeflectWindowBonus, 0f, minValue: -4f, maxValue: 6f);
            Stats.SetBase(AdventureStatKey.QuiverCapacity, BowRules.QuiverCapacity, minValue: 3f, maxValue: 24f);
            Stats.SetBase(AdventureStatKey.DodgeStamina, 100f, minValue: 40f, maxValue: 260f);
            Stats.SetBase(AdventureStatKey.PosturePressure, 15f, minValue: 5f, maxValue: 120f);
            Stats.SetBase(AdventureStatKey.PostureRecovery, 1f, minValue: 0.4f, maxValue: 3.0f);
            Stats.SetBase(AdventureStatKey.SealGainMultiplier, 1f, minValue: 0.5f, maxValue: 5.0f);

            Stats.RemoveModifiersBySource(CampfireModifierSource);
            for (int i = 0; i < RainPassAdventureRules.Charms.Count; i++)
                Stats.RemoveModifiersBySource(CharmModifierSourcePrefix + RainPassAdventureRules.Charms[i].Id);
            for (int i = 0; i < RainPassAdventureRules.Affixes.Count; i++)
                Stats.RemoveModifiersBySource(AffixModifierSourcePrefix + RainPassAdventureRules.Affixes[i].Id);

            IReadOnlyList<AdventureStatBonus> campfireBonuses = RainPassAdventureRules.GetCampfireRankBonuses(CampfireRank);
            for (int i = 0; i < campfireBonuses.Count; i++)
            {
                AdventureStatBonus bonus = campfireBonuses[i];
                Stats.AddOrReplaceModifier(new StatModifier(
                    "campfire:" + bonus.StatKey,
                    bonus.StatKey,
                    ConvertMode(bonus.Mode),
                    bonus.Value,
                    CampfireModifierSource));
            }

            for (int i = 0; i < equippedCharms.Count; i++)
            {
                CharmSpec charm = RainPassAdventureRules.FindCharm(equippedCharms[i]);
                if (charm == null) continue;
                string source = CharmModifierSourcePrefix + charm.Id;
                for (int b = 0; b < charm.StatBonuses.Count; b++)
                {
                    AdventureStatBonus bonus = charm.StatBonuses[b];
                    Stats.AddOrReplaceModifier(new StatModifier(
                        source + ":" + b,
                        bonus.StatKey,
                        ConvertMode(bonus.Mode),
                        bonus.Value,
                        source));
                }
            }

            for (int i = 0; i < activeAffixes.Count; i++)
            {
                ChallengeAffixSpec affix = RainPassAdventureRules.GetAffix(activeAffixes[i]);
                string source = AffixModifierSourcePrefix + affix.Id;
                if (!affix.PlayerHealthMultiplier.Equals(1f))
                {
                    Stats.AddOrReplaceModifier(new StatModifier(
                        source + ":hp",
                        AdventureStatKey.MaxHealth,
                        StatModifierMode.PercentMultiply,
                        affix.PlayerHealthMultiplier - 1f,
                        source));
                }
                if (affix.DeflectWindowDelta != 0)
                {
                    Stats.AddOrReplaceModifier(new StatModifier(
                        source + ":deflect",
                        AdventureStatKey.DeflectWindowBonus,
                        StatModifierMode.Flat,
                        affix.DeflectWindowDelta,
                        source));
                }
            }
        }

        private void ApplyStatusById(string statusId, string sourceId)
        {
            StatusEffectSpec spec = GetStatusSpec(statusId);
            if (spec != null) StatusEffects.Apply(spec, stacks: 1, sourceId: sourceId);
        }

        private void TriggerEquippedCharmStatus(string statusId, string sourceId)
        {
            for (int i = 0; i < equippedCharms.Count; i++)
            {
                CharmSpec charm = RainPassAdventureRules.FindCharm(equippedCharms[i]);
                if (charm != null && string.Equals(charm.TriggerStatusId, statusId, StringComparison.Ordinal))
                {
                    ApplyStatusById(statusId, sourceId + ":" + charm.Id);
                    return;
                }
            }
        }

        private int ComputeUsedCharmSlots()
        {
            int used = 0;
            for (int i = 0; i < equippedCharms.Count; i++)
            {
                CharmSpec spec = RainPassAdventureRules.FindCharm(equippedCharms[i]);
                if (spec != null) used += spec.SlotCost;
            }
            return used;
        }

        private static StatModifierMode ConvertMode(AdventureModifierMode mode)
        {
            switch (mode)
            {
                case AdventureModifierMode.PercentAdd:
                    return StatModifierMode.PercentAdd;
                case AdventureModifierMode.PercentMultiply:
                    return StatModifierMode.PercentMultiply;
                default:
                    return StatModifierMode.Flat;
            }
        }

        private static int ClampInt(int value, int min, int max) => value < min ? min : value > max ? max : value;

        private static Dictionary<string, StatusEffectSpec> BuildStatusCatalog()
        {
            var map = new Dictionary<string, StatusEffectSpec>(StringComparer.Ordinal);
            void Register(StatusEffectSpec spec) => map[spec.Id] = spec;

            Register(new StatusEffectSpec(
                AdventureStatusId.ParryFury,
                durationSeconds: 6.0,
                maxStacks: 3,
                stackPolicy: StatusStackPolicy.AddStackAndRefresh,
                tags: new[] { "buff", "offense" },
                modifiersPerStack: new[]
                {
                    new StatModifier("sword_dmg", AdventureStatKey.SwordDamage, StatModifierMode.PercentAdd, 0.12f),
                    new StatModifier("posture_press", AdventureStatKey.PosturePressure, StatModifierMode.PercentAdd, 0.10f)
                }));

            Register(new StatusEffectSpec(
                AdventureStatusId.BleedEdge,
                durationSeconds: 5.0,
                maxStacks: 3,
                stackPolicy: StatusStackPolicy.AddStackAndRefresh,
                tags: new[] { "buff", "offense" },
                modifiersPerStack: new[]
                {
                    new StatModifier("sword_dmg", AdventureStatKey.SwordDamage, StatModifierMode.PercentAdd, 0.08f),
                    new StatModifier("posture_press", AdventureStatKey.PosturePressure, StatModifierMode.PercentAdd, 0.08f)
                }));

            Register(new StatusEffectSpec(
                AdventureStatusId.FocusSurge,
                durationSeconds: 6.0,
                maxStacks: 2,
                stackPolicy: StatusStackPolicy.AddStackAndRefresh,
                tags: new[] { "buff", "ranged" },
                modifiersPerStack: new[]
                {
                    new StatModifier("bow_dmg", AdventureStatKey.BowDamage, StatModifierMode.PercentAdd, 0.15f),
                    new StatModifier("deflect", AdventureStatKey.DeflectWindowBonus, StatModifierMode.Flat, 1f)
                }));

            Register(new StatusEffectSpec(
                AdventureStatusId.GuardBreak,
                durationSeconds: 4.0,
                maxStacks: 1,
                stackPolicy: StatusStackPolicy.RefreshDuration,
                tags: new[] { "debuff", "posture" },
                modifiersPerStack: new[]
                {
                    new StatModifier("posture_rec", AdventureStatKey.PostureRecovery, StatModifierMode.PercentAdd, -0.35f)
                }));

            Register(new StatusEffectSpec(
                AdventureStatusId.IronResolve,
                durationSeconds: 10.0,
                maxStacks: 1,
                stackPolicy: StatusStackPolicy.RefreshDuration,
                tags: new[] { "buff", "defense" },
                modifiersPerStack: new[]
                {
                    new StatModifier("posture", AdventureStatKey.MaxPosture, StatModifierMode.Flat, 25f),
                    new StatModifier("deflect", AdventureStatKey.DeflectWindowBonus, StatModifierMode.Flat, 1f),
                    new StatModifier("posture_rec", AdventureStatKey.PostureRecovery, StatModifierMode.PercentAdd, 0.20f)
                }));

            Register(new StatusEffectSpec(
                AdventureStatusId.GaleMomentum,
                durationSeconds: 5.0,
                maxStacks: 2,
                stackPolicy: StatusStackPolicy.AddStackAndRefresh,
                tags: new[] { "buff", "mobility" },
                modifiersPerStack: new[]
                {
                    new StatModifier("stamina", AdventureStatKey.DodgeStamina, StatModifierMode.Flat, 15f),
                    new StatModifier("sword_dmg", AdventureStatKey.SwordDamage, StatModifierMode.PercentAdd, 0.10f)
                }));

            return map;
        }
    }
}
