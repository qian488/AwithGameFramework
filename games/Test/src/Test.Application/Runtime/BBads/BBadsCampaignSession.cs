using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Extensions.GameSave;
using AwithGameFrame.Extensions.Presentation;
using AwithGameFrame.Gameplay.Effects;
using AwithGameFrame.Gameplay.Stats;
using Test.Domain.BBads;
using JsonSerializer = AwithGameFrame.Foundation.DataPersistence.JsonSerializer;

namespace Test.Application.BBads
{
    public static class BBadsStatKeys
    {
        public const string AttackPower = "bbads.attack_power";
        public const string MaxHealth = "bbads.max_health";
        public const string ChargeRate = "bbads.charge_rate";
        public const string Armor = "bbads.armor";
        public const string GoldGain = "bbads.gold_gain";
        public const string BaseHullMax = "bbads.base_hull_max";
    }

    public sealed class BBadsCombatStatsSnapshot
    {
        public BBadsCombatStatsSnapshot(
            float attackPower,
            float maxHealth,
            float chargeRate,
            float armor,
            float goldGainMultiplier,
            float baseHullMax,
            int activeSynergyCount,
            int activeEffectCount)
        {
            AttackPower = attackPower;
            MaxHealth = maxHealth;
            ChargeRate = chargeRate;
            Armor = armor;
            GoldGainMultiplier = goldGainMultiplier;
            BaseHullMax = baseHullMax;
            ActiveSynergyCount = activeSynergyCount;
            ActiveEffectCount = activeEffectCount;
        }

        public float AttackPower { get; }
        public float MaxHealth { get; }
        public float ChargeRate { get; }
        public float Armor { get; }
        public float GoldGainMultiplier { get; }
        public float BaseHullMax { get; }
        public int ActiveSynergyCount { get; }
        public int ActiveEffectCount { get; }
    }

    public sealed class BBadsUnitCombatModifiers
    {
        public BBadsUnitCombatModifiers(
            float attackMultiplier,
            float healthMultiplier,
            float armor,
            float chargeRate)
        {
            AttackMultiplier = attackMultiplier;
            HealthMultiplier = healthMultiplier;
            Armor = armor;
            ChargeRate = chargeRate;
        }

        public float AttackMultiplier { get; }
        public float HealthMultiplier { get; }
        public float Armor { get; }
        public float ChargeRate { get; }
    }

    public sealed class BBadsOwnedItemData
    {
        public int InstanceId { get; set; }
        public string ItemId { get; set; }
        public int EvolutionTier { get; set; }
        public bool InReserve { get; set; }
    }

    public sealed class BBadsShopOfferData
    {
        public int SlotIndex { get; set; }
        public string ItemId { get; set; }
        public int Cost { get; set; }
        public bool IsLocked { get; set; }
        public bool IsPurchased { get; set; }
    }

    public sealed class BBadsRunCheckpointData
    {
        public uint Seed { get; set; }
        public int CurrentStage { get; set; }
        public int Gold { get; set; }
        public float HullCurrent { get; set; }
        public int BagExpansionCount { get; set; }
        public int NextInstanceId { get; set; }
        public int RollCounter { get; set; }
        public int RefreshCountThisIntermission { get; set; }
        public bool InIntermission { get; set; }
        public bool HasClaimedWelcomeCrate { get; set; }
        public List<BBadsOwnedItemData> Inventory { get; set; } = new List<BBadsOwnedItemData>();
        public List<BBadsShopOfferData> ShopOffers { get; set; } = new List<BBadsShopOfferData>();
    }

    public sealed class BBadsCampaignSaveData
    {
        public int SchemaVersion { get; set; } = BBadsCampaignSession.SaveSchemaVersion;
        public int HighestUnlockedStage { get; set; } = 1;
        public Dictionary<int, int> StageStars { get; set; } = new Dictionary<int, int>();
        public int EndlessEmblems { get; set; }
        public int SpentStars { get; set; }
        public Dictionary<string, int> TalentRanks { get; set; } = new Dictionary<string, int>(StringComparer.Ordinal);
        public int BestEndlessWave { get; set; }
        public int TotalRunsCompleted { get; set; }
        public BBadsRunCheckpointData ActiveCheckpoint { get; set; }
    }

    public sealed class BBadsCampaignSession
    {
        public const int SaveSchemaVersion = 1;
        public const double StageHazardDurationSeconds = 45.0;
        public const int EndlessMilestoneBaseGold = 8;
        public const int EndlessMilestoneGoldPerTier = 2;
        private const int DefaultSaveSlot = 0;

        private const string TalentModifierSource = "talent";
        private const string InventoryModifierSource = "inventory";
        private const string SynergyModifierSource = "synergy";
        private const string SynergyEffectTag = "synergy";
        private const string HazardEffectTag = "hazard";
        private const string FrostMistEffectId = "hazard_frost_mist";
        private const string IronFortificationEffectId = "hazard_iron_fortification";
        private const string FrenzySwarmEffectId = "hazard_frenzy_swarm";
        private const string VenomSporeEffectId = "hazard_venom_spore";
        private const string ThunderStormEffectId = "hazard_thunder_storm";
        private const string WelcomeCrateItemId = "fish_tide";
        public const float BaselineUnitAttackPower = 20f;
        public const float BaselineUnitMaxHealth = 100f;

        private readonly VersionedSaveService<BBadsCampaignSaveData> saveService;
        private readonly Dictionary<int, int> stageStars = new Dictionary<int, int>();
        private readonly Dictionary<BBadsTalentKind, int> talentRanks = new Dictionary<BBadsTalentKind, int>();
        private readonly List<BBadsOwnedItem> inventory = new List<BBadsOwnedItem>();
        private readonly IReadOnlyList<BBadsOwnedItem> readOnlyInventory;
        private readonly List<BBadsOwnedItem> reserveItems = new List<BBadsOwnedItem>();
        private readonly IReadOnlyList<BBadsOwnedItem> readOnlyReserveItems;
        private readonly Dictionary<BBadsSynergyTag, int> lastSynergyTiers = new Dictionary<BBadsSynergyTag, int>();

        private IReadOnlyList<BBadsSynergyBonus> activeSynergies = Array.Empty<BBadsSynergyBonus>();
        private BBadsShopState shop;
        private BBadsStageDefinition cachedCurrentStage;
        private int cachedCurrentStageNumber = -1;
        private BBadsHazardKind activeHazardKind = BBadsHazardKind.None;
        private double activeHazardRemainingSeconds;
        private int nextInstanceId = 1;
        private int nonRareShopRollStreak;

        private BBadsCampaignSession(VersionedSaveService<BBadsCampaignSaveData> saveService, BBadsCampaignSaveData data)
        {
            this.saveService = saveService;
            readOnlyInventory = inventory.AsReadOnly();
            readOnlyReserveItems = reserveItems.AsReadOnly();
            Stats = new StatCollection();
            StatusEffects = new StatusEffectContainer(Stats);
            StatusEffects.Applied += OnStatusEffectApplied;
            StatusEffects.Removed += OnStatusEffectCleared;
            StatusEffects.Expired += OnStatusEffectCleared;
            Notifications = new NotificationQueue(24);

            InitializeBaseStats();
            ApplyLoadedData(data ?? new BBadsCampaignSaveData());
            RecalculateStats(announceSynergyChanges: false);
        }

        public StatCollection Stats { get; }
        public StatusEffectContainer StatusEffects { get; }
        public NotificationQueue Notifications { get; }

        public bool CanPersist => saveService != null;
        public int HighestUnlockedStage { get; private set; } = 1;
        public bool IsEndlessUnlocked => HighestUnlockedStage >= BBadsCampaignRules.EndlessStartStage;
        public int EndlessEmblems { get; private set; }
        public int SpentStars { get; private set; }
        public int BestEndlessWave { get; private set; }
        public int TotalRunsCompleted { get; private set; }

        public bool HasActiveRun { get; private set; }
        public bool InIntermission { get; private set; }
        public bool HasClaimedWelcomeCrate { get; private set; }
        public uint RunSeed { get; private set; } = 1001u;
        public int CurrentStageNumber { get; private set; } = 1;
        public BBadsStageDefinition CurrentStage
        {
            get
            {
                if (cachedCurrentStage == null || cachedCurrentStageNumber != CurrentStageNumber)
                {
                    cachedCurrentStageNumber = CurrentStageNumber;
                    cachedCurrentStage = BBadsCampaignRules.GetStage(CurrentStageNumber);
                }

                return cachedCurrentStage;
            }
        }
        public int Gold { get; private set; }
        public float HullCurrent { get; private set; }
        public float HullMax => Stats.GetValue(BBadsStatKeys.BaseHullMax, BBadsCampaignRules.BaseHullPoints);
        public float ChargeRate => Stats.GetValue(BBadsStatKeys.ChargeRate, 1f);
        public int BagExpansionCount { get; private set; }
        public int BagCapacity => BBadsCampaignRules.ComputeEffectiveBagCapacity(BagExpansionCount, GetTalentRank(BBadsTalentKind.BagCapacity));
        public int UsedBagSlots => BBadsCampaignRules.ComputeUsedBagSlots(inventory);
        public int UsedReserveSlots => BBadsCampaignRules.ComputeUsedReserveSlots(inventory);
        public BBadsShopState Shop => shop;
        public int NonRareShopRollStreak => nonRareShopRollStreak;
        public IReadOnlyList<BBadsOwnedItem> Inventory => readOnlyInventory;
        public IReadOnlyList<BBadsOwnedItem> ReserveItems => readOnlyReserveItems;
        public IReadOnlyList<BBadsSynergyBonus> ActiveSynergies => activeSynergies;
        public int LastEndlessMilestoneStage { get; private set; }
        public int LastEndlessMilestoneTier { get; private set; }
        public int LastEndlessMilestoneGold { get; private set; }
        public string LastEndlessMilestoneSummary { get; private set; } = string.Empty;

        public int TotalEarnedStars
        {
            get
            {
                int sum = EndlessEmblems;
                foreach (KeyValuePair<int, int> pair in stageStars)
                {
                    sum += pair.Value;
                }
                return sum;
            }
        }

        public int AvailableStars => Math.Max(0, TotalEarnedStars - SpentStars);

        public static BBadsCampaignSession CreateInMemory()
        {
            return new BBadsCampaignSession(null, new BBadsCampaignSaveData());
        }

        public static async Task<BBadsCampaignSession> LoadAsync(string saveDirectory, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(saveDirectory))
            {
                throw new ArgumentException("A save directory is required.", nameof(saveDirectory));
            }

            var service = new VersionedSaveService<BBadsCampaignSaveData>(
                saveDirectory,
                new JsonSerializer(),
                SaveSchemaVersion,
                maxSlots: 4);

            SaveLoadResult<BBadsCampaignSaveData> loaded = await service.LoadAsync(DefaultSaveSlot, cancellationToken).ConfigureAwait(false);
            BBadsCampaignSaveData data = loaded.Status == SaveLoadStatus.NotFound ? new BBadsCampaignSaveData() : loaded.Data;
            var session = new BBadsCampaignSession(service, data);

            if (loaded.Status == SaveLoadStatus.RecoveredFromBackup)
            {
                session.Notifications.Enqueue(new NotificationMessage(
                    "Save Recovered",
                    "Campaign progress was restored from the backup checkpoint.",
                    NotificationSeverity.Warning,
                    3.0,
                    "save_recovered"));
            }

            return session;
        }

        public Task<SaveMetadata> SaveAsync(string description = "", CancellationToken cancellationToken = default)
            => SaveAfterAsync(Task.CompletedTask, description, cancellationToken);

        public Task<SaveMetadata> SaveAfterAsync(Task previous, string description = "",
            CancellationToken cancellationToken = default)
        {
            if (saveService == null)
            {
                throw new InvalidOperationException("Cannot persist an in-memory BBadsCampaignSession without a save directory.");
            }

            BBadsCampaignSaveData snapshot = CaptureSaveData();
            string label = string.IsNullOrWhiteSpace(description)
                ? string.Format(CultureInfo.InvariantCulture, "Stage {0} | Stars {1} | Best Endless {2}", CurrentStageNumber, TotalEarnedStars, BestEndlessWave)
                : description;
            return SaveCapturedAsync(previous, snapshot, label, cancellationToken);
        }

        private async Task<SaveMetadata> SaveCapturedAsync(Task previous, BBadsCampaignSaveData snapshot, string label,
            CancellationToken cancellationToken)
        {
            await previous.ConfigureAwait(false);
            return await saveService.SaveAsync(DefaultSaveSlot, snapshot, label, cancellationToken).ConfigureAwait(false);
        }

        public int GetStageStars(int stageNumber)
        {
            return stageStars.TryGetValue(stageNumber, out int stars) ? stars : 0;
        }

        public int GetTalentRank(BBadsTalentKind kind)
        {
            return talentRanks.TryGetValue(kind, out int rank) ? rank : 0;
        }

        public int GetCurrentRefreshCost()
        {
            int refreshes = shop != null ? shop.RefreshCountThisIntermission : 0;
            return BBadsCampaignRules.GetRefreshCost(refreshes, GetTalentRank(BBadsTalentKind.RerollDiscount));
        }

        public int GetCurrentExpandBagCost()
        {
            return BBadsCampaignRules.GetExpandBagCost(BagCapacity);
        }

        public void StartRun(int startStage = 1, uint seed = 1001u)
        {
            if (!TryStartRun(startStage, seed, out string reason))
            {
                throw new InvalidOperationException(reason);
            }
        }

        public bool TryStartRun(int startStage, uint seed, out string reason)
        {
            if (startStage < 1)
            {
                reason = "Stage number must be at least 1.";
                return false;
            }

            if (startStage > HighestUnlockedStage)
            {
                reason = string.Format(CultureInfo.InvariantCulture, "Stage {0} is locked. Highest unlocked stage is {1}.", startStage, HighestUnlockedStage);
                Notifications.Enqueue(new NotificationMessage("Stage Locked", reason, NotificationSeverity.Warning, 2.5, "stage_locked"));
                return false;
            }

            HasActiveRun = true;
            InIntermission = true;
            HasClaimedWelcomeCrate = false;
            ClearLastEndlessMilestone();
            RunSeed = seed;
            CurrentStageNumber = startStage;
            BagExpansionCount = 0;
            nextInstanceId = 1;
            nonRareShopRollStreak = 0;
            inventory.Clear();
            lastSynergyTiers.Clear();
            StatusEffects.Clear();

            Gold = BBadsCampaignRules.ComputeStartingGold(GetTalentRank(BBadsTalentKind.StartingGold));
            RecalculateStats(announceSynergyChanges: false);
            HullCurrent = HullMax;

            shop = BBadsCampaignRules.RollShop(RunSeed, CurrentStageNumber, rollCounter: 1, refreshCountThisIntermission: 0, existingOffers: null);

            BBadsStageDefinition stage = CurrentStage;
            Notifications.Enqueue(new NotificationMessage(
                stage.IsEndless ? "Endless Expedition Started" : "Campaign Run Started",
                string.Format(CultureInfo.InvariantCulture, "{0} ({1}) - {2}g ready.", stage.StageTitle, stage.ChapterName, Gold),
                NotificationSeverity.Info,
                2.8,
                "run_start_" + startStage));

            reason = string.Empty;
            return true;
        }

        public bool TrySelectStage(int stageNumber, out string reason)
        {
            if (!HasActiveRun)
            {
                return TryStartRun(stageNumber, RunSeed, out reason);
            }

            if (!InIntermission)
            {
                reason = "Cannot switch stages while combat is active.";
                return false;
            }

            if (stageNumber < 1 || stageNumber > HighestUnlockedStage)
            {
                reason = string.Format(CultureInfo.InvariantCulture, "Stage {0} is not unlocked.", stageNumber);
                Notifications.Enqueue(new NotificationMessage("Stage Locked", reason, NotificationSeverity.Warning, 2.2, "stage_select_locked"));
                return false;
            }

            CurrentStageNumber = stageNumber;
            int nextRoll = shop != null ? shop.RollCounter + 1 : 1;
            shop = BBadsCampaignRules.RollShop(RunSeed, CurrentStageNumber, nextRoll, 0, shop != null ? shop.Offers : null);
            reason = string.Empty;
            return true;
        }

        public bool TryBuyOffer(int slotIndex, bool toReserve, out BBadsOwnedItem purchasedItem, out string reason)
        {
            purchasedItem = null;
            if (!HasActiveRun || !InIntermission || shop == null)
            {
                reason = "Shop is only available during an active run intermission.";
                return false;
            }

            if (slotIndex < 0 || slotIndex >= shop.Offers.Count)
            {
                reason = "Invalid shop slot index.";
                return false;
            }

            BBadsShopOffer offer = shop.Offers[slotIndex];
            if (offer.IsPurchased)
            {
                reason = "That shop offer has already been purchased.";
                return false;
            }

            if (Gold < offer.Cost)
            {
                reason = string.Format(CultureInfo.InvariantCulture, "Need {0}g (have {1}g).", offer.Cost, Gold);
                Notifications.Enqueue(new NotificationMessage("Not Enough Gold", reason, NotificationSeverity.Warning, 2.0, "gold_shortage"));
                return false;
            }

            BBadsShopItemDefinition definition = BBadsCampaignRules.GetShopItem(offer.ItemId);
            if (toReserve)
            {
                if (UsedReserveSlots >= BBadsCampaignRules.ReserveCapacity)
                {
                    reason = "Reserve bench is full.";
                    Notifications.Enqueue(new NotificationMessage("Reserve Full", reason, NotificationSeverity.Warning, 2.0, "reserve_full"));
                    return false;
                }
            }
            else if (UsedBagSlots + definition.SlotSize > BagCapacity)
            {
                reason = string.Format(CultureInfo.InvariantCulture, "Need {0} free bag slots ({1}/{2} used).", definition.SlotSize, UsedBagSlots, BagCapacity);
                Notifications.Enqueue(new NotificationMessage("Backpack Full", reason, NotificationSeverity.Warning, 2.0, "bag_full"));
                return false;
            }

            Gold -= offer.Cost;
            var updatedOffers = new List<BBadsShopOffer>(shop.Offers);
            updatedOffers[slotIndex] = offer.WithPurchased(true);
            shop = new BBadsShopState(shop.ShopLevel, shop.RollCounter, shop.RefreshCountThisIntermission, updatedOffers);

            purchasedItem = new BBadsOwnedItem(nextInstanceId++, offer.ItemId, 1, toReserve);
            inventory.Add(purchasedItem);
            RecalculateStats(announceSynergyChanges: true);

            reason = string.Empty;
            return true;
        }

        public bool TryGrantBonusItem(string itemId, bool toReserve, out BBadsOwnedItem grantedItem, out string reason)
        {
            grantedItem = null;
            if (!HasActiveRun)
            {
                reason = "An active run is required to receive bonus items.";
                return false;
            }

            if (!BBadsCampaignRules.TryGetShopItem(itemId, out BBadsShopItemDefinition definition))
            {
                reason = "Unknown item ID.";
                return false;
            }

            if (toReserve)
            {
                if (UsedReserveSlots >= BBadsCampaignRules.ReserveCapacity)
                {
                    reason = "Reserve bench is full.";
                    return false;
                }
            }
            else if (UsedBagSlots + definition.SlotSize > BagCapacity)
            {
                reason = "Not enough free backpack slots.";
                return false;
            }

            grantedItem = new BBadsOwnedItem(nextInstanceId++, definition.Id, 1, toReserve);
            inventory.Add(grantedItem);
            RecalculateStats(announceSynergyChanges: true);
            reason = string.Empty;
            return true;
        }

        public bool TryClaimWelcomeCrate(out BBadsOwnedItem grantedItem, out string message)
        {
            grantedItem = null;
            if (!HasActiveRun || !InIntermission)
            {
                message = "Starter crate is only available during an active run intermission.";
                return false;
            }

            if (HasClaimedWelcomeCrate)
            {
                message = "Starter crate has already been claimed this run.";
                return false;
            }

            BBadsShopItemDefinition definition = BBadsCampaignRules.GetShopItem(WelcomeCrateItemId);
            bool fitsInBag = UsedBagSlots + definition.SlotSize <= BagCapacity;
            bool toReserve = !fitsInBag;
            if (toReserve && UsedReserveSlots >= BBadsCampaignRules.ReserveCapacity)
            {
                message = "No free backpack or reserve slots for Starter Crate.";
                Notifications.Enqueue(new NotificationMessage(
                    "Backpack Full",
                    message,
                    NotificationSeverity.Warning,
                    2.0,
                    "welcome_crate_full"));
                return false;
            }

            if (!TryGrantBonusItem(WelcomeCrateItemId, toReserve, out grantedItem, out string grantReason))
            {
                message = grantReason;
                return false;
            }

            HasClaimedWelcomeCrate = true;
            message = "Starter Crate Claimed: Tide Fish!";
            Notifications.Enqueue(new NotificationMessage(
                message,
                toReserve
                    ? "Free Tier 1 Tide Sardine placed in reserve."
                    : "Free Tier 1 Tide Sardine added to your backpack.",
                NotificationSeverity.Success,
                2.6,
                "welcome_crate_claimed"));
            return true;
        }

        public bool TrySellItem(int instanceId, out int goldRefunded, out string reason)
        {
            goldRefunded = 0;
            if (!HasActiveRun || !InIntermission)
            {
                reason = "Items can only be sold during intermission.";
                return false;
            }

            int index = FindInventoryIndex(instanceId);
            if (index < 0)
            {
                reason = "Item instance not found.";
                return false;
            }

            BBadsOwnedItem removed = inventory[index];
            goldRefunded = BBadsCampaignRules.GetSellRefund(removed.ItemId, removed.EvolutionTier);
            inventory.RemoveAt(index);
            Gold += goldRefunded;
            RecalculateStats(announceSynergyChanges: false);

            reason = string.Empty;
            return true;
        }

        public int ComputeReserveSellValue()
        {
            if (reserveItems.Count == 0)
            {
                return 0;
            }

            int total = 0;
            for (int i = 0; i < reserveItems.Count; i++)
            {
                BBadsOwnedItem item = reserveItems[i];
                total += BBadsCampaignRules.GetSellRefund(item.ItemId, item.EvolutionTier);
            }

            return total;
        }

        public bool TrySellAllReserve(out int itemsSold, out int goldEarned)
        {
            itemsSold = 0;
            goldEarned = 0;
            if (!HasActiveRun || !InIntermission)
            {
                return false;
            }

            int refundTotal = 0;
            int soldCount = 0;
            for (int i = inventory.Count - 1; i >= 0; i--)
            {
                BBadsOwnedItem item = inventory[i];
                if (!item.InReserve)
                {
                    continue;
                }

                refundTotal += BBadsCampaignRules.GetSellRefund(item.ItemId, item.EvolutionTier);
                inventory.RemoveAt(i);
                soldCount++;
            }

            if (soldCount <= 0)
            {
                return false;
            }

            Gold += refundTotal;
            itemsSold = soldCount;
            goldEarned = refundTotal;
            RecalculateStats(announceSynergyChanges: false);

            Notifications.Enqueue(new NotificationMessage(
                "Reserve Liquidated",
                string.Format(CultureInfo.InvariantCulture, "Sold {0} reserve item(s) for +{1}g.", soldCount, refundTotal),
                NotificationSeverity.Success,
                2.4,
                "reserve_sell_all_" + soldCount + "_" + refundTotal));

            return true;
        }

        public bool TryMoveItemBetweenBagAndReserve(int instanceId, bool toReserve, out string reason)
        {
            if (!HasActiveRun || !InIntermission)
            {
                reason = "Backpack layout can only be edited during intermission.";
                return false;
            }

            int index = FindInventoryIndex(instanceId);
            if (index < 0)
            {
                reason = "Item instance not found.";
                return false;
            }

            BBadsOwnedItem current = inventory[index];
            if (current.InReserve == toReserve)
            {
                reason = string.Empty;
                return true;
            }

            if (toReserve)
            {
                if (UsedReserveSlots >= BBadsCampaignRules.ReserveCapacity)
                {
                    reason = "Reserve bench is full.";
                    return false;
                }
            }
            else
            {
                BBadsShopItemDefinition def = BBadsCampaignRules.GetShopItem(current.ItemId);
                if (UsedBagSlots + def.SlotSize > BagCapacity)
                {
                    reason = "Not enough free backpack slots.";
                    return false;
                }
            }

            inventory[index] = current.WithReserve(toReserve);
            RecalculateStats(announceSynergyChanges: true);
            reason = string.Empty;
            return true;
        }

        public int AutoPlaceReserveToBag()
        {
            if (!HasActiveRun || !InIntermission)
            {
                return 0;
            }

            var reserveIndices = new List<int>(reserveItems.Count);
            for (int i = 0; i < inventory.Count; i++)
            {
                if (inventory[i].InReserve)
                {
                    reserveIndices.Add(i);
                }
            }

            if (reserveIndices.Count == 0)
            {
                return 0;
            }

            reserveIndices.Sort((leftIdx, rightIdx) =>
            {
                BBadsOwnedItem left = inventory[leftIdx];
                BBadsOwnedItem right = inventory[rightIdx];
                int leftSize = BBadsCampaignRules.TryGetShopItem(left.ItemId, out BBadsShopItemDefinition leftDef) ? leftDef.SlotSize : 1;
                int rightSize = BBadsCampaignRules.TryGetShopItem(right.ItemId, out BBadsShopItemDefinition rightDef) ? rightDef.SlotSize : 1;
                int sizeCmp = leftSize.CompareTo(rightSize);
                if (sizeCmp != 0)
                {
                    return sizeCmp;
                }

                int tierCmp = right.EvolutionTier.CompareTo(left.EvolutionTier);
                if (tierCmp != 0)
                {
                    return tierCmp;
                }

                return left.InstanceId.CompareTo(right.InstanceId);
            });

            int usedBagSlots = UsedBagSlots;
            int bagCapacity = BagCapacity;
            int placedCount = 0;

            for (int i = 0; i < reserveIndices.Count; i++)
            {
                int idx = reserveIndices[i];
                BBadsOwnedItem item = inventory[idx];
                int slotSize = BBadsCampaignRules.TryGetShopItem(item.ItemId, out BBadsShopItemDefinition def) ? def.SlotSize : 1;
                if (usedBagSlots + slotSize > bagCapacity)
                {
                    continue;
                }

                inventory[idx] = item.WithReserve(false);
                usedBagSlots += slotSize;
                placedCount++;
            }

            if (placedCount > 0)
            {
                RecalculateStats(announceSynergyChanges: true);
                Notifications.Enqueue(new NotificationMessage(
                    "Reserve Auto-Placed",
                    string.Format(CultureInfo.InvariantCulture, "Moved {0} reserve item(s) into active backpack.", placedCount),
                    NotificationSeverity.Success,
                    2.4,
                    "reserve_auto_place_" + placedCount));
            }
            else
            {
                Notifications.Enqueue(new NotificationMessage(
                    "Backpack Full",
                    "No free backpack slots for reserve items. Expand bag or merge.",
                    NotificationSeverity.Warning,
                    2.0,
                    "reserve_auto_place_full"));
            }

            return placedCount;
        }

        public bool TryToggleShopLock(int slotIndex)
        {
            if (!HasActiveRun || !InIntermission || shop == null)
            {
                return false;
            }
            if (slotIndex < 0 || slotIndex >= shop.Offers.Count || shop.Offers[slotIndex].IsPurchased)
            {
                return false;
            }

            shop = BBadsCampaignRules.ToggleOfferLock(shop, slotIndex);
            return true;
        }

        public bool TryRefreshShop(out string reason)
        {
            if (!HasActiveRun || !InIntermission || shop == null)
            {
                reason = "Shop refresh is only available during intermission.";
                return false;
            }

            int cost = GetCurrentRefreshCost();
            if (Gold < cost)
            {
                reason = string.Format(CultureInfo.InvariantCulture, "Need {0}g to refresh shop.", cost);
                Notifications.Enqueue(new NotificationMessage("Cannot Refresh", reason, NotificationSeverity.Warning, 2.0, "refresh_shortage"));
                return false;
            }

            Gold -= cost;
            shop = BBadsCampaignRules.RollShopSmoothed(
                RunSeed,
                CurrentStageNumber,
                shop.RollCounter + 1,
                shop.RefreshCountThisIntermission + 1,
                shop.Offers,
                GetPreferredActiveSynergies(),
                nonRareShopRollStreak);
            UpdateNonRareRollStreak(shop);

            reason = string.Empty;
            return true;
        }

        private IReadOnlyList<BBadsSynergyTag> GetPreferredActiveSynergies()
        {
            if (activeSynergies == null || activeSynergies.Count == 0)
                return Array.Empty<BBadsSynergyTag>();

            var sorted = new List<BBadsSynergyBonus>(activeSynergies.Count);
            for (int i = 0; i < activeSynergies.Count; i++)
            {
                if (activeSynergies[i].ActiveCount > 0)
                    sorted.Add(activeSynergies[i]);
            }
            if (sorted.Count == 0)
                return Array.Empty<BBadsSynergyTag>();

            sorted.Sort((a, b) =>
            {
                int cmp = b.ActiveCount.CompareTo(a.ActiveCount);
                return cmp != 0 ? cmp : ((int)a.Synergy).CompareTo((int)b.Synergy);
            });

            var tags = new List<BBadsSynergyTag>(sorted.Count);
            for (int i = 0; i < sorted.Count; i++)
                tags.Add(sorted[i].Synergy);
            return tags;
        }

        private void UpdateNonRareRollStreak(BBadsShopState rolled)
        {
            if (rolled == null) return;
            for (int i = 0; i < rolled.Offers.Count; i++)
            {
                if (BBadsCampaignRules.TryGetShopItem(rolled.Offers[i].ItemId, out BBadsShopItemDefinition def) && def.Rarity >= 2)
                {
                    nonRareShopRollStreak = 0;
                    return;
                }
            }
            nonRareShopRollStreak++;
        }

        public bool TryExpandBag(out string reason)
        {
            if (!HasActiveRun || !InIntermission)
            {
                reason = "Bag expansion is only available during intermission.";
                return false;
            }

            if (!BBadsCampaignRules.CanExpandBag(BagCapacity))
            {
                reason = "Backpack is already at maximum capacity.";
                Notifications.Enqueue(new NotificationMessage("Max Capacity", reason, NotificationSeverity.Info, 2.0, "bag_max"));
                return false;
            }

            int cost = GetCurrentExpandBagCost();
            if (Gold < cost)
            {
                reason = string.Format(CultureInfo.InvariantCulture, "Need {0}g to expand backpack.", cost);
                Notifications.Enqueue(new NotificationMessage("Not Enough Gold", reason, NotificationSeverity.Warning, 2.0, "expand_shortage"));
                return false;
            }

            Gold -= cost;
            BagExpansionCount++;
            Notifications.Enqueue(new NotificationMessage(
                "Backpack Expanded",
                string.Format(CultureInfo.InvariantCulture, "Capacity increased to {0}/{1} slots.", BagCapacity, BBadsCampaignRules.MaxBagCapacity),
                NotificationSeverity.Success,
                2.4,
                "bag_expand_" + BagCapacity));

            reason = string.Empty;
            return true;
        }

        public bool TryMergeItems(int sourceInstanceId, int targetInstanceId, out BBadsOwnedItem evolvedItem, out string reason)
        {
            evolvedItem = null;
            if (!HasActiveRun || !InIntermission)
            {
                reason = "Item evolution is only available during intermission.";
                return false;
            }

            if (!BBadsCampaignRules.TryMergeEvolution(inventory, sourceInstanceId, targetInstanceId, out List<BBadsOwnedItem> updated, out evolvedItem))
            {
                reason = "Items must match type and tier (< Tier 3) to evolve.";
                return false;
            }

            inventory.Clear();
            inventory.AddRange(updated);
            RecalculateStats(announceSynergyChanges: true);

            BBadsShopItemDefinition def = BBadsCampaignRules.GetShopItem(evolvedItem.ItemId);
            Notifications.Enqueue(new NotificationMessage(
                "Item Evolved!",
                string.Format(CultureInfo.InvariantCulture, "{0} upgraded to Tier {1}.", def.DisplayName, evolvedItem.EvolutionTier),
                NotificationSeverity.Success,
                2.6,
                "evolve_" + evolvedItem.ItemId + "_" + evolvedItem.EvolutionTier));

            reason = string.Empty;
            return true;
        }

        public int AutoMergeAll()
        {
            if (!HasActiveRun || !InIntermission)
            {
                return 0;
            }

            int merges = BBadsCampaignRules.TryAutoMergeAll(inventory, out List<BBadsOwnedItem> updated, out List<BBadsOwnedItem> evolved);
            if (merges <= 0)
            {
                return 0;
            }

            inventory.Clear();
            inventory.AddRange(updated);
            RecalculateStats(announceSynergyChanges: true);

            BBadsOwnedItem latest = evolved[evolved.Count - 1];
            BBadsShopItemDefinition def = BBadsCampaignRules.GetShopItem(latest.ItemId);
            Notifications.Enqueue(new NotificationMessage(
                "Evolution Complete!",
                string.Format(CultureInfo.InvariantCulture, "Merged {0} pair(s) — latest: {1} Tier {2}.", merges, def.DisplayName, latest.EvolutionTier),
                NotificationSeverity.Success,
                2.6,
                "automerge_" + latest.ItemId + "_" + latest.EvolutionTier));

            return merges;
        }

        public bool BeginStageCombat()
        {
            if (!HasActiveRun || !InIntermission)
            {
                return false;
            }

            InIntermission = false;
            StatusEffects.DispelByTag(HazardEffectTag);
            ApplyStageHazardEffect(CurrentStage);

            if (CurrentStage.IsBossStage)
            {
                Notifications.Enqueue(new NotificationMessage(
                    "Boss Encounter!",
                    string.Format(CultureInfo.InvariantCulture, "{0} — Boss {1} approaches!", CurrentStage.StageTitle, CurrentStage.BossUnitId),
                    NotificationSeverity.Warning,
                    3.0,
                    "boss_" + CurrentStageNumber));
            }

            return true;
        }

        public int CompleteStageVictory(float remainingHullRatio)
        {
            if (!HasActiveRun)
            {
                throw new InvalidOperationException("No active campaign run is in progress.");
            }

            float clampedRatio = float.IsFinite(remainingHullRatio) ? Math.Clamp(remainingHullRatio, 0.01f, 1f) : 1f;
            BBadsStageDefinition clearedStage = CurrentStage;
            int starsEarned = BBadsCampaignRules.ComputeClearStars(clearedStage.StageNumber, clampedRatio);

            if (clearedStage.IsEndless)
            {
                int endlessWave = clearedStage.StageNumber - BBadsCampaignRules.CampaignStageCount;
                EndlessEmblems += starsEarned;
                if (endlessWave > BestEndlessWave)
                {
                    BestEndlessWave = endlessWave;
                    Notifications.Enqueue(new NotificationMessage(
                        "New Endless Record!",
                        string.Format(CultureInfo.InvariantCulture, "Reached Endless Wave {0}!", BestEndlessWave),
                        NotificationSeverity.Success,
                        3.2,
                        "endless_record_" + BestEndlessWave));
                }
            }
            else
            {
                int previousBest = GetStageStars(clearedStage.StageNumber);
                if (starsEarned > previousBest)
                {
                    stageStars[clearedStage.StageNumber] = starsEarned;
                }
            }

            bool justUnlockedEndless = false;
            if (clearedStage.StageNumber >= HighestUnlockedStage)
            {
                int previousHighest = HighestUnlockedStage;
                HighestUnlockedStage = clearedStage.StageNumber + 1;
                if (previousHighest <= BBadsCampaignRules.CampaignStageCount && HighestUnlockedStage >= BBadsCampaignRules.EndlessStartStage)
                {
                    justUnlockedEndless = true;
                }
            }

            float goldMultiplier = Stats.GetValue(BBadsStatKeys.GoldGain, 1f);
            int goldReward = BBadsCampaignRules.ComputeStageGoldReward(
                clearedStage,
                starsEarned,
                GetTalentRank(BBadsTalentKind.SynergyMastery),
                goldMultiplier);
            int milestoneTier = GetEndlessMilestoneTier(clearedStage.StageNumber);
            int milestoneBonusGold = ComputeEndlessMilestoneBonusGold(clearedStage.StageNumber);
            if (milestoneBonusGold > 0)
            {
                goldReward += milestoneBonusGold;
                LastEndlessMilestoneStage = clearedStage.StageNumber;
                LastEndlessMilestoneTier = milestoneTier;
                LastEndlessMilestoneGold = milestoneBonusGold;
                LastEndlessMilestoneSummary = clearedStage.IsEndless
                    ? string.Format(
                        CultureInfo.InvariantCulture,
                        "Endless Milestone T{0} (Stage {1}): +{2}g Boon!",
                        milestoneTier,
                        clearedStage.StageNumber,
                        milestoneBonusGold)
                    : string.Format(
                        CultureInfo.InvariantCulture,
                        "Endless Gateway Milestone T{0} (Stage {1}): +{2}g Boon!",
                        milestoneTier,
                        clearedStage.StageNumber,
                        milestoneBonusGold);
            }
            else
            {
                ClearLastEndlessMilestone();
            }

            Gold += goldReward;
            HullCurrent = Math.Min(HullMax, Math.Max(1f, HullMax * clampedRatio));

            StatusEffects.DispelByTag(HazardEffectTag);
            if (clearedStage.IsBossStage)
            {
                TotalRunsCompleted++;
                StatusEffects.Apply(
                    new StatusEffectSpec(
                        "boss_momentum",
                        durationSeconds: 30.0,
                        maxStacks: 3,
                        stackPolicy: StatusStackPolicy.AddStackAndRefresh,
                        tags: new[] { "buff", "momentum" },
                        modifiersPerStack: new[]
                        {
                            new StatModifier("atk_pct", BBadsStatKeys.AttackPower, StatModifierMode.PercentAdd, 0.10f)
                        }),
                    stacks: 1,
                    sourceId: "stage_" + clearedStage.StageNumber);
            }

            Notifications.Enqueue(new NotificationMessage(
                "Stage Cleared!",
                string.Format(CultureInfo.InvariantCulture, "{0} cleared ({1}★) +{2}g.", clearedStage.StageTitle, starsEarned, goldReward),
                NotificationSeverity.Success,
                2.8,
                "stage_clear_" + clearedStage.StageNumber));

            if (milestoneBonusGold > 0)
            {
                Notifications.Enqueue(new NotificationMessage(
                    "Endless Milestone Boon!",
                    LastEndlessMilestoneSummary,
                    NotificationSeverity.Success,
                    3.2,
                    "endless_milestone_" + clearedStage.StageNumber));
            }

            if (justUnlockedEndless)
            {
                Notifications.Enqueue(new NotificationMessage(
                    "Endless Mode Unlocked!",
                    "All 15 campaign stages conquered! Endless Abyss (Wave 16+) is now open.",
                    NotificationSeverity.Success,
                    3.6,
                    "endless_unlocked"));
            }

            CurrentStageNumber = clearedStage.StageNumber + 1;
            InIntermission = true;
            int nextRoll = shop != null ? shop.RollCounter + 1 : 1;
            shop = BBadsCampaignRules.RollShop(RunSeed, CurrentStageNumber, nextRoll, 0, shop != null ? shop.Offers : null);
            RecalculateStats(announceSynergyChanges: false);

            return goldReward;
        }

        public void CompleteStageDefeat()
        {
            if (!HasActiveRun)
            {
                return;
            }

            BBadsStageDefinition failedStage = CurrentStage;
            StatusEffects.DispelByTag(HazardEffectTag);
            HullCurrent = 0f;
            HasActiveRun = false;
            InIntermission = false;
            HasClaimedWelcomeCrate = false;
            ClearLastEndlessMilestone();
            reserveItems.Clear();
            shop = null;

            Notifications.Enqueue(new NotificationMessage(
                "Run Ended",
                string.Format(CultureInfo.InvariantCulture, "Base fell on {0}. Spend your {1} stars on talents and retry!", failedStage.StageTitle, AvailableStars),
                NotificationSeverity.Error,
                3.2,
                "run_defeat_" + failedStage.StageNumber));
        }

        public bool TryUpgradeTalent(BBadsTalentKind kind, out string reason)
        {
            int currentRank = GetTalentRank(kind);
            if (!BBadsCampaignRules.CanUpgradeTalent(kind, currentRank, AvailableStars))
            {
                int nextCost = BBadsCampaignRules.GetNextTalentCost(kind, currentRank);
                reason = nextCost < 0
                    ? "Talent is already at maximum rank."
                    : string.Format(CultureInfo.InvariantCulture, "Need {0} stars (available: {1}).", nextCost, AvailableStars);
                Notifications.Enqueue(new NotificationMessage("Upgrade Unavailable", reason, NotificationSeverity.Warning, 2.2, "talent_blocked_" + kind));
                return false;
            }

            int cost = BBadsCampaignRules.GetNextTalentCost(kind, currentRank);
            SpentStars += cost;
            int newRank = currentRank + 1;
            talentRanks[kind] = newRank;

            float previousHullMax = HullMax;
            RecalculateStats(announceSynergyChanges: true);
            if (HasActiveRun && HullMax > previousHullMax)
            {
                HullCurrent += HullMax - previousHullMax;
            }

            BBadsTalentDefinition def = BBadsCampaignRules.GetTalentDefinition(kind);
            Notifications.Enqueue(new NotificationMessage(
                "Talent Upgraded!",
                string.Format(CultureInfo.InvariantCulture, "{0} Rank {1}/{2}.", def.DisplayName, newRank, def.MaxRank),
                NotificationSeverity.Success,
                2.6,
                "talent_up_" + kind + "_" + newRank));

            reason = string.Empty;
            return true;
        }

        public void ApplyTemporaryBuff(StatusEffectSpec spec, int stacks = 1, string sourceId = null)
        {
            if (spec == null)
            {
                throw new ArgumentNullException(nameof(spec));
            }

            StatusEffects.Apply(spec, stacks, sourceId);
        }

        public void Tick(double deltaSeconds) => Tick(deltaSeconds, deltaSeconds);

        public void Tick(double effectSeconds, double notificationSeconds)
        {
            if (effectSeconds > 0.0)
            {
                StatusEffects.Tick(effectSeconds);
                if (activeHazardKind != BBadsHazardKind.None)
                {
                    activeHazardRemainingSeconds = Math.Max(0.0, activeHazardRemainingSeconds - effectSeconds);
                }
            }
            if (notificationSeconds > 0.0)
                Notifications.Tick(notificationSeconds);
        }

        public static int GetEndlessMilestoneTier(int stageNumber)
        {
            if (stageNumber < BBadsCampaignRules.CampaignStageCount ||
                stageNumber % BBadsCampaignRules.StagesPerChapter != 0)
            {
                return 0;
            }

            return ((stageNumber - BBadsCampaignRules.CampaignStageCount) / BBadsCampaignRules.StagesPerChapter) + 1;
        }

        public static int ComputeEndlessMilestoneBonusGold(int stageNumber)
        {
            int tier = GetEndlessMilestoneTier(stageNumber);
            return tier <= 0 ? 0 : EndlessMilestoneBaseGold + ((tier - 1) * EndlessMilestoneGoldPerTier);
        }

        public static float GetChargeRateHazardAdjustment(BBadsStageDefinition stage)
        {
            if (stage == null || stage.HazardIntensity <= 0f)
                return 0f;

            return stage.Hazard switch
            {
                BBadsHazardKind.FrostMist => -0.25f * stage.HazardIntensity,
                BBadsHazardKind.ThunderStorm => 0.15f * stage.HazardIntensity,
                _ => 0f
            };
        }

        public bool IsChargeHazardActive(BBadsHazardKind hazard) => hazard switch
        {
            BBadsHazardKind.FrostMist => StatusEffects.Has(FrostMistEffectId),
            BBadsHazardKind.ThunderStorm => StatusEffects.Has(ThunderStormEffectId),
            _ => false
        };

        public bool TryGetActiveStageHazard(out BBadsHazardKind hazard, out double remainingSeconds)
        {
            if (activeHazardKind != BBadsHazardKind.None)
            {
                hazard = activeHazardKind;
                remainingSeconds = Math.Max(0.0, activeHazardRemainingSeconds);
                return true;
            }

            hazard = BBadsHazardKind.None;
            remainingSeconds = 0.0;
            return false;
        }

        public bool HasRecommendedShopAction()
        {
            if (!HasActiveRun || !InIntermission)
            {
                return false;
            }

            if (HasMergeableOwnedPair())
            {
                return true;
            }

            if (shop == null || shop.Offers == null || shop.Offers.Count == 0)
            {
                return false;
            }

            int usedBagSlots = UsedBagSlots;
            int bagCapacity = BagCapacity;
            for (int i = 0; i < shop.Offers.Count; i++)
            {
                BBadsShopOffer offer = shop.Offers[i];
                if (offer == null || offer.IsPurchased || Gold < offer.Cost)
                {
                    continue;
                }

                if (BBadsCampaignRules.TryGetShopItem(offer.ItemId, out BBadsShopItemDefinition def) &&
                    usedBagSlots + def.SlotSize <= bagCapacity)
                {
                    return true;
                }
            }

            return false;
        }

        public string FormatCampaignToggleLabel(bool isOverlayOpen)
        {
            if (isOverlayOpen)
            {
                return "Close Shop";
            }

            if (!HasActiveRun)
            {
                return "Shop";
            }

            if (InIntermission && !HasClaimedWelcomeCrate)
            {
                return string.Format(CultureInfo.InvariantCulture, "Shop · {0}g · [FREE]", Gold);
            }

            if (InIntermission && HasRecommendedShopAction())
            {
                return string.Format(CultureInfo.InvariantCulture, "Shop · {0}g · [REC]", Gold);
            }

            return string.Format(CultureInfo.InvariantCulture, "Shop · {0}g", Gold);
        }

        public BBadsUnitCombatModifiers GetPlayerUnitCombatModifiers()
        {
            BBadsCombatStatsSnapshot snapshot = GetEffectiveCombatSnapshot();
            float attackMultiplier = Math.Clamp(snapshot.AttackPower / BaselineUnitAttackPower, 0.35f, 4.0f);
            float healthMultiplier = Math.Clamp(snapshot.MaxHealth / BaselineUnitMaxHealth, 0.40f, 4.0f);
            float armor = Math.Max(0f, snapshot.Armor);
            float chargeRate = Math.Clamp(snapshot.ChargeRate, 0.25f, 4.0f);
            return new BBadsUnitCombatModifiers(attackMultiplier, healthMultiplier, armor, chargeRate);
        }

        public (float AttackMultiplier, float HealthMultiplier, float Armor)? PreviewVenomSporePurchase(int slotIndex)
        {
            if (!HasActiveRun || !InIntermission || CurrentStage.Hazard != BBadsHazardKind.VenomSpore ||
                shop == null || slotIndex < 0 || slotIndex >= shop.Offers.Count)
                return null;

            BBadsShopOffer offer = shop.Offers[slotIndex];
            if (offer.IsPurchased || Gold < offer.Cost ||
                !BBadsCampaignRules.TryGetShopItem(offer.ItemId, out BBadsShopItemDefinition item) ||
                UsedBagSlots + item.SlotSize > BagCapacity ||
                (!HasSynergy(item, BBadsSynergyTag.IronBastion) && !HasSynergy(item, BBadsSynergyTag.AlchemistVenom)))
                return null;

            var (inventoryAttack, inventoryHealth, _, inventoryArmor) = GetInventoryStatBonuses();
            var projected = new StatCollection();
            projected.SetBase(BBadsStatKeys.AttackPower,
                Stats.GetBase(BBadsStatKeys.AttackPower) + inventoryAttack + item.BaseAttackBonus, minValue: 1f);
            projected.SetBase(BBadsStatKeys.MaxHealth,
                Stats.GetBase(BBadsStatKeys.MaxHealth) + inventoryHealth + item.BaseHealthBonus, minValue: 10f);
            projected.SetBase(BBadsStatKeys.Armor,
                Stats.GetBase(BBadsStatKeys.Armor) + inventoryArmor + item.BaseArmorBonus, minValue: 0f);

            var (attackPercent, healthPercent) = GetVenomSporeAdjustments(CurrentStage);
            float synergyArmor = 0f;
            int mastery = GetTalentRank(BBadsTalentKind.SynergyMastery);
            for (int i = 0; i < activeSynergies.Count; i++)
            {
                BBadsSynergyBonus current = activeSynergies[i];
                BBadsSynergyBonus next = HasSynergy(item, current.Synergy)
                    ? BBadsCampaignRules.EvaluateSynergyBonus(current.Synergy, current.ActiveCount + 1, mastery)
                    : current;
                attackPercent += next.AttackPercentBonus;
                healthPercent += next.HealthPercentBonus;
                synergyArmor += next.ArmorFlatBonus;
            }
            projected.AddOrReplaceModifier(new StatModifier("preview_atk", BBadsStatKeys.AttackPower,
                StatModifierMode.PercentAdd, attackPercent));
            projected.AddOrReplaceModifier(new StatModifier("preview_hp", BBadsStatKeys.MaxHealth,
                StatModifierMode.PercentAdd, healthPercent));
            projected.AddOrReplaceModifier(new StatModifier("preview_armor", BBadsStatKeys.Armor,
                StatModifierMode.Flat, synergyArmor));

            var effects = new StatusEffectContainer(projected);
            foreach (ActiveStatusEffect active in StatusEffects.GetAll())
                effects.Apply(active.Spec, active.Stacks, active.SourceId);

            return (
                Math.Clamp(projected.GetValue(BBadsStatKeys.AttackPower) / BaselineUnitAttackPower, 0.35f, 4f),
                Math.Clamp(projected.GetValue(BBadsStatKeys.MaxHealth) / BaselineUnitMaxHealth, 0.40f, 4f),
                projected.GetValue(BBadsStatKeys.Armor));
        }

        private static bool HasSynergy(BBadsShopItemDefinition item, BBadsSynergyTag tag) =>
            item.PrimarySynergy == tag || item.SecondarySynergy == tag;

        public static (float Attack, float Health) GetVenomSporeAdjustments(BBadsStageDefinition stage) =>
            stage != null && stage.Hazard == BBadsHazardKind.VenomSpore
                ? (-0.18f * stage.HazardIntensity, -0.12f * stage.HazardIntensity)
                : (0f, 0f);

        public string EvaluateShopRecommendation(out int recommendedOfferSlot)
        {
            recommendedOfferSlot = -1;
            if (!HasActiveRun || !InIntermission)
            {
                return "Ready to Deploy!";
            }

            // Priority 1: Mergeable duplicates already owned.
            if (HasMergeableOwnedPair())
            {
                return "Merge Ready! Click Auto-Merge";
            }

            if (shop == null || shop.Offers == null || shop.Offers.Count == 0)
            {
                return "Ready to Deploy!";
            }

            int usedBagSlots = UsedBagSlots;
            int bagCapacity = BagCapacity;

            // Priority 2: Shop offer that completes a 2 / 4 / 6 synergy breakpoint.
            int bestSynergySlot = -1;
            int bestSynergyTier = 0;
            BBadsSynergyTag bestSynergyTag = default;
            BBadsShopItemDefinition bestSynergyDef = null;

            for (int i = 0; i < shop.Offers.Count; i++)
            {
                BBadsShopOffer offer = shop.Offers[i];
                if (offer == null || offer.IsPurchased || Gold < offer.Cost)
                {
                    continue;
                }

                if (!BBadsCampaignRules.TryGetShopItem(offer.ItemId, out BBadsShopItemDefinition def))
                {
                    continue;
                }

                if (usedBagSlots + def.SlotSize > bagCapacity)
                {
                    continue;
                }

                ConsiderSynergyBreakpoint(offer.SlotIndex, def, def.PrimarySynergy,
                    ref bestSynergySlot, ref bestSynergyTier, ref bestSynergyTag, ref bestSynergyDef);
                if (def.SecondarySynergy.HasValue && def.SecondarySynergy.Value != def.PrimarySynergy)
                {
                    ConsiderSynergyBreakpoint(offer.SlotIndex, def, def.SecondarySynergy.Value,
                        ref bestSynergySlot, ref bestSynergyTier, ref bestSynergyTag, ref bestSynergyDef);
                }
            }

            if (bestSynergySlot >= 0 && bestSynergyDef != null)
            {
                recommendedOfferSlot = bestSynergySlot;
                return string.Format(
                    CultureInfo.InvariantCulture,
                    "Buy {0} to unlock {1} {2}pc!",
                    bestSynergyDef.DisplayName,
                    BBadsCampaignRules.GetSynergyDisplayName(bestSynergyTag),
                    bestSynergyTier);
            }

            // Priority 3: Shop offer matching an owned Tier 1 item for a Tier 2 merge.
            for (int i = 0; i < shop.Offers.Count; i++)
            {
                BBadsShopOffer offer = shop.Offers[i];
                if (offer == null || offer.IsPurchased || Gold < offer.Cost)
                {
                    continue;
                }

                if (!BBadsCampaignRules.TryGetShopItem(offer.ItemId, out BBadsShopItemDefinition def))
                {
                    continue;
                }

                if (usedBagSlots + def.SlotSize > bagCapacity)
                {
                    continue;
                }

                if (HasOwnedTierOneCopy(def.Id))
                {
                    recommendedOfferSlot = offer.SlotIndex;
                    return string.Format(
                        CultureInfo.InvariantCulture,
                        "Buy {0} for a Tier 2 merge!",
                        def.DisplayName);
                }
            }

            // Priority 4: Expand bag or pick best affordable offer, otherwise ready to deploy.
            int bestBuySlot = -1;
            int bestBuyRarity = -1;
            BBadsShopItemDefinition bestBuyDef = null;

            for (int i = 0; i < shop.Offers.Count; i++)
            {
                BBadsShopOffer offer = shop.Offers[i];
                if (offer == null || offer.IsPurchased || Gold < offer.Cost)
                {
                    continue;
                }

                if (!BBadsCampaignRules.TryGetShopItem(offer.ItemId, out BBadsShopItemDefinition def))
                {
                    continue;
                }

                if (usedBagSlots + def.SlotSize > bagCapacity)
                {
                    continue;
                }

                if (def.Rarity > bestBuyRarity)
                {
                    bestBuyRarity = def.Rarity;
                    bestBuySlot = offer.SlotIndex;
                    bestBuyDef = def;
                }
            }

            int expandCost = GetCurrentExpandBagCost();
            bool canExpand = expandCost >= 0 && Gold >= expandCost;

            if (canExpand && bestBuyDef != null)
            {
                recommendedOfferSlot = bestBuySlot;
                return string.Format(CultureInfo.InvariantCulture, "Expand Bag (+2) or buy {0}", bestBuyDef.DisplayName);
            }

            if (bestBuyDef != null)
            {
                recommendedOfferSlot = bestBuySlot;
                return string.Format(CultureInfo.InvariantCulture, "Buy {0} or Ready to Deploy!", bestBuyDef.DisplayName);
            }

            if (canExpand)
            {
                return "Expand Bag (+2) or Ready to Deploy!";
            }

            return "Ready to Deploy!";
        }

        public string FormatNextSynergyGoal()
        {
            if (!HasActiveRun || activeSynergies == null || activeSynergies.Count == 0)
            {
                return string.Empty;
            }

            BBadsSynergyBonus bestBonus = null;
            int bestNextBreakpoint = 0;
            int bestRemaining = int.MaxValue;

            for (int i = 0; i < activeSynergies.Count; i++)
            {
                BBadsSynergyBonus bonus = activeSynergies[i];
                if (bonus == null || bonus.ActiveCount <= 0 || bonus.ActiveCount >= 6)
                {
                    continue;
                }

                int nextBreakpoint = bonus.ActiveCount < 2 ? 2 : (bonus.ActiveCount < 4 ? 4 : 6);
                int remaining = nextBreakpoint - bonus.ActiveCount;

                if (remaining < bestRemaining ||
                    (remaining == bestRemaining && nextBreakpoint > bestNextBreakpoint))
                {
                    bestRemaining = remaining;
                    bestNextBreakpoint = nextBreakpoint;
                    bestBonus = bonus;
                }
            }

            if (bestBonus == null)
            {
                return string.Empty;
            }

            float masteryScale = 1f + BBadsCampaignRules.ComputeTalentBonus(
                BBadsTalentKind.SynergyMastery,
                GetTalentRank(BBadsTalentKind.SynergyMastery));
            BBadsSynergyBonus preview = BuildSynergyPreviewBonus(bestBonus.Synergy, bestNextBreakpoint, masteryScale);
            string statSummary = BBadsCampaignRules.FormatSynergyBonusSummary(preview)
                .Replace("/", " / ", StringComparison.Ordinal);

            return string.Format(
                CultureInfo.InvariantCulture,
                "Next Synergy: {0} {1}/{2} ({3})",
                BBadsCampaignRules.GetSynergyDisplayName(bestBonus.Synergy),
                bestBonus.ActiveCount,
                bestNextBreakpoint,
                statSummary);
        }

        public bool OfferAdvancesSynergyBreakpoint(int offerIndex)
        {
            if (!HasActiveRun || !InIntermission || shop == null || shop.Offers == null)
            {
                return false;
            }

            if (offerIndex < 0 || offerIndex >= shop.Offers.Count)
            {
                return false;
            }

            BBadsShopOffer offer = shop.Offers[offerIndex];
            if (offer == null || offer.IsPurchased)
            {
                return false;
            }

            if (!BBadsCampaignRules.TryGetShopItem(offer.ItemId, out BBadsShopItemDefinition def))
            {
                return false;
            }

            if (IsSynergyOneAwayFromBreakpoint(def.PrimarySynergy))
            {
                return true;
            }

            return def.SecondarySynergy.HasValue &&
                def.SecondarySynergy.Value != def.PrimarySynergy &&
                IsSynergyOneAwayFromBreakpoint(def.SecondarySynergy.Value);
        }

        private bool IsSynergyOneAwayFromBreakpoint(BBadsSynergyTag tag)
        {
            int nextCount = GetActiveSynergyCount(tag) + 1;
            return nextCount == 2 || nextCount == 4 || nextCount == 6;
        }

        private static BBadsSynergyBonus BuildSynergyPreviewBonus(BBadsSynergyTag tag, int targetTier, float masteryScale)
        {
            float tierScale = targetTier == 2 ? 1.0f : (targetTier == 4 ? 2.1f : 3.5f);
            float scale = tierScale * masteryScale;

            switch (tag)
            {
                case BBadsSynergyTag.TideCharge:
                    return new BBadsSynergyBonus(tag, targetTier, targetTier, 0f, 0.04f * scale, 0.14f * scale, 0f, 0f, "synergy_tide_surge");
                case BBadsSynergyTag.FelineSwarm:
                    return new BBadsSynergyBonus(tag, targetTier, targetTier, 0.10f * scale, 0f, 0.08f * scale, 0f, 0f, "synergy_feline_frenzy");
                case BBadsSynergyTag.IronBastion:
                    return new BBadsSynergyBonus(tag, targetTier, targetTier, 0f, 0.14f * scale, 0f, 5f * scale, 0f, "synergy_iron_bulwark");
                case BBadsSynergyTag.StormVolley:
                    return new BBadsSynergyBonus(tag, targetTier, targetTier, 0.16f * scale, 0f, 0f, 0f, 0f, "synergy_storm_overcharge");
                case BBadsSynergyTag.AlchemistVenom:
                    return new BBadsSynergyBonus(tag, targetTier, targetTier, 0.08f * scale, 0f, 0f, 0f, 0.10f * scale, "synergy_venom_toxin");
                default:
                    return new BBadsSynergyBonus(tag, targetTier, targetTier, 0f, 0f, 0f, 0f, 0f, string.Empty);
            }
        }

        private void ConsiderSynergyBreakpoint(
            int slotIndex,
            BBadsShopItemDefinition def,
            BBadsSynergyTag tag,
            ref int bestSlot,
            ref int bestTier,
            ref BBadsSynergyTag bestTag,
            ref BBadsShopItemDefinition bestDef)
        {
            int currentCount = GetActiveSynergyCount(tag);
            int nextCount = currentCount + 1;
            if (nextCount != 2 && nextCount != 4 && nextCount != 6)
            {
                return;
            }

            if (nextCount > bestTier)
            {
                bestTier = nextCount;
                bestSlot = slotIndex;
                bestTag = tag;
                bestDef = def;
            }
        }

        private int GetActiveSynergyCount(BBadsSynergyTag tag)
        {
            for (int i = 0; i < activeSynergies.Count; i++)
            {
                if (activeSynergies[i].Synergy == tag)
                {
                    return activeSynergies[i].ActiveCount;
                }
            }

            return 0;
        }

        private bool HasMergeableOwnedPair()
        {
            for (int i = 0; i < inventory.Count; i++)
            {
                BBadsOwnedItem first = inventory[i];
                if (first.EvolutionTier >= BBadsCampaignRules.MaxEvolutionTier)
                {
                    continue;
                }

                for (int j = i + 1; j < inventory.Count; j++)
                {
                    if (BBadsCampaignRules.CanMergeEvolution(first, inventory[j]))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private bool HasOwnedTierOneCopy(string itemId)
        {
            for (int i = 0; i < inventory.Count; i++)
            {
                BBadsOwnedItem owned = inventory[i];
                if (owned.EvolutionTier == 1 && string.Equals(owned.ItemId, itemId, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static BBadsHazardKind ResolveHazardKind(string effectId) => effectId switch
        {
            FrostMistEffectId => BBadsHazardKind.FrostMist,
            IronFortificationEffectId => BBadsHazardKind.IronFortification,
            FrenzySwarmEffectId => BBadsHazardKind.FrenzySwarm,
            VenomSporeEffectId => BBadsHazardKind.VenomSpore,
            ThunderStormEffectId => BBadsHazardKind.ThunderStorm,
            _ => BBadsHazardKind.None
        };

        public BBadsCombatStatsSnapshot GetEffectiveCombatSnapshot()
        {
            int activeSynergyCount = 0;
            for (int i = 0; i < activeSynergies.Count; i++)
            {
                if (activeSynergies[i].IsActive)
                {
                    activeSynergyCount++;
                }
            }

            return new BBadsCombatStatsSnapshot(
                Stats.GetValue(BBadsStatKeys.AttackPower, 20f),
                Stats.GetValue(BBadsStatKeys.MaxHealth, 100f),
                ChargeRate,
                Stats.GetValue(BBadsStatKeys.Armor, 0f),
                Stats.GetValue(BBadsStatKeys.GoldGain, 1f),
                Stats.GetValue(BBadsStatKeys.BaseHullMax, BBadsCampaignRules.BaseHullPoints),
                activeSynergyCount,
                StatusEffects.Count);
        }

        private void InitializeBaseStats()
        {
            Stats.SetBase(BBadsStatKeys.AttackPower, 20f, minValue: 1f);
            Stats.SetBase(BBadsStatKeys.MaxHealth, 100f, minValue: 10f);
            Stats.SetBase(BBadsStatKeys.ChargeRate, 1.0f, minValue: 0.25f);
            Stats.SetBase(BBadsStatKeys.Armor, 0f, minValue: 0f);
            Stats.SetBase(BBadsStatKeys.GoldGain, 1.0f, minValue: 0.25f);
            Stats.SetBase(BBadsStatKeys.BaseHullMax, BBadsCampaignRules.BaseHullPoints, minValue: 20f);
        }

        private void ApplyLoadedData(BBadsCampaignSaveData data)
        {
            ClearLastEndlessMilestone();
            HighestUnlockedStage = Math.Max(1, data.HighestUnlockedStage);
            EndlessEmblems = Math.Max(0, data.EndlessEmblems);
            SpentStars = Math.Max(0, data.SpentStars);
            BestEndlessWave = Math.Max(0, data.BestEndlessWave);
            TotalRunsCompleted = Math.Max(0, data.TotalRunsCompleted);

            stageStars.Clear();
            if (data.StageStars != null)
            {
                foreach (KeyValuePair<int, int> pair in data.StageStars)
                {
                    if (pair.Key >= 1 && pair.Value > 0)
                    {
                        stageStars[pair.Key] = Math.Min(3, pair.Value);
                    }
                }
            }

            talentRanks.Clear();
            if (data.TalentRanks != null)
            {
                foreach (KeyValuePair<string, int> pair in data.TalentRanks)
                {
                    if (Enum.TryParse(pair.Key, ignoreCase: true, out BBadsTalentKind kind) && pair.Value > 0)
                    {
                        BBadsTalentDefinition def = BBadsCampaignRules.GetTalentDefinition(kind);
                        talentRanks[kind] = Math.Min(def.MaxRank, pair.Value);
                    }
                }
            }

            inventory.Clear();
            if (data.ActiveCheckpoint != null)
            {
                BBadsRunCheckpointData cp = data.ActiveCheckpoint;
                HasActiveRun = true;
                // A checkpoint stores the loadout and economy, while the scene owns the live battle.
                InIntermission = true;
                HasClaimedWelcomeCrate = cp.HasClaimedWelcomeCrate;
                RunSeed = cp.Seed == 0 ? 1001u : cp.Seed;
                CurrentStageNumber = Math.Clamp(cp.CurrentStage, 1, Math.Max(1, HighestUnlockedStage));
                Gold = Math.Max(0, cp.Gold);
                BagExpansionCount = Math.Max(0, cp.BagExpansionCount);
                nextInstanceId = Math.Max(1, cp.NextInstanceId);

                if (cp.Inventory != null)
                {
                    for (int i = 0; i < cp.Inventory.Count; i++)
                    {
                        BBadsOwnedItemData itemData = cp.Inventory[i];
                        if (itemData != null && itemData.InstanceId > 0 && BBadsCampaignRules.TryGetShopItem(itemData.ItemId, out _))
                        {
                            int tier = Math.Clamp(itemData.EvolutionTier, 1, BBadsCampaignRules.MaxEvolutionTier);
                            inventory.Add(new BBadsOwnedItem(itemData.InstanceId, itemData.ItemId, tier, itemData.InReserve));
                            if (itemData.InstanceId >= nextInstanceId)
                            {
                                nextInstanceId = itemData.InstanceId + 1;
                            }
                        }
                    }
                }

                if (cp.ShopOffers != null && cp.ShopOffers.Count == BBadsCampaignRules.ShopSlotCount)
                {
                    var offers = new List<BBadsShopOffer>(cp.ShopOffers.Count);
                    for (int i = 0; i < cp.ShopOffers.Count; i++)
                    {
                        BBadsShopOfferData offerData = cp.ShopOffers[i];
                        offers.Add(new BBadsShopOffer(i, offerData.ItemId, offerData.Cost, offerData.IsLocked, offerData.IsPurchased));
                    }
                    shop = new BBadsShopState(
                        BBadsCampaignRules.GetShopLevelForStage(CurrentStageNumber),
                        Math.Max(1, cp.RollCounter),
                        Math.Max(0, cp.RefreshCountThisIntermission),
                        offers);
                }
                else
                {
                    shop = BBadsCampaignRules.RollShop(RunSeed, CurrentStageNumber, Math.Max(1, cp.RollCounter), Math.Max(0, cp.RefreshCountThisIntermission), null);
                }

                RecalculateStats(announceSynergyChanges: false);
                HullCurrent = cp.HullCurrent > 0f ? Math.Min(HullMax, cp.HullCurrent) : HullMax;
            }
            else
            {
                HasActiveRun = false;
                InIntermission = false;
                HasClaimedWelcomeCrate = false;
                CurrentStageNumber = Math.Min(HighestUnlockedStage, BBadsCampaignRules.CampaignStageCount);
                HullCurrent = HullMax;
                shop = null;
            }
        }

        private BBadsCampaignSaveData CaptureSaveData()
        {
            var data = new BBadsCampaignSaveData
            {
                SchemaVersion = SaveSchemaVersion,
                HighestUnlockedStage = HighestUnlockedStage,
                EndlessEmblems = EndlessEmblems,
                SpentStars = SpentStars,
                BestEndlessWave = BestEndlessWave,
                TotalRunsCompleted = TotalRunsCompleted
            };

            foreach (KeyValuePair<int, int> pair in stageStars)
            {
                data.StageStars[pair.Key] = pair.Value;
            }

            foreach (KeyValuePair<BBadsTalentKind, int> pair in talentRanks)
            {
                data.TalentRanks[pair.Key.ToString()] = pair.Value;
            }

            if (HasActiveRun)
            {
                var cp = new BBadsRunCheckpointData
                {
                    Seed = RunSeed,
                    CurrentStage = CurrentStageNumber,
                    Gold = Gold,
                    HullCurrent = InIntermission ? HullCurrent : HullMax,
                    BagExpansionCount = BagExpansionCount,
                    NextInstanceId = nextInstanceId,
                    RollCounter = shop != null ? shop.RollCounter : 1,
                    RefreshCountThisIntermission = shop != null ? shop.RefreshCountThisIntermission : 0,
                    InIntermission = true,
                    HasClaimedWelcomeCrate = HasClaimedWelcomeCrate
                };

                for (int i = 0; i < inventory.Count; i++)
                {
                    BBadsOwnedItem item = inventory[i];
                    cp.Inventory.Add(new BBadsOwnedItemData
                    {
                        InstanceId = item.InstanceId,
                        ItemId = item.ItemId,
                        EvolutionTier = item.EvolutionTier,
                        InReserve = item.InReserve
                    });
                }

                if (shop != null)
                {
                    for (int i = 0; i < shop.Offers.Count; i++)
                    {
                        BBadsShopOffer offer = shop.Offers[i];
                        cp.ShopOffers.Add(new BBadsShopOfferData
                        {
                            SlotIndex = offer.SlotIndex,
                            ItemId = offer.ItemId,
                            Cost = offer.Cost,
                            IsLocked = offer.IsLocked,
                            IsPurchased = offer.IsPurchased
                        });
                    }
                }

                data.ActiveCheckpoint = cp;
            }

            return data;
        }

        private (float Attack, float Health, float Charge, float Armor) GetInventoryStatBonuses()
        {
            float totalAtk = 0f;
            float totalHp = 0f;
            float totalCharge = 0f;
            float totalArmor = 0f;

            for (int i = 0; i < inventory.Count; i++)
            {
                BBadsOwnedItem item = inventory[i];
                if (item.InReserve || !BBadsCampaignRules.TryGetShopItem(item.ItemId, out BBadsShopItemDefinition def))
                {
                    continue;
                }

                float tierMult = BBadsCampaignRules.GetEvolutionStatMultiplier(item.EvolutionTier);
                totalAtk += def.BaseAttackBonus * tierMult;
                totalHp += def.BaseHealthBonus * tierMult;
                totalCharge += def.BaseChargeBonus * tierMult;
                totalArmor += def.BaseArmorBonus * tierMult;
            }
            return (totalAtk, totalHp, totalCharge, totalArmor);
        }

        private void RecalculateStats(bool announceSynergyChanges)
        {
            SyncReserveCache();
            Stats.RemoveModifiersBySource(TalentModifierSource);
            Stats.RemoveModifiersBySource(InventoryModifierSource);
            Stats.RemoveModifiersBySource(SynergyModifierSource);

            float hullBonus = BBadsCampaignRules.ComputeTalentBonus(BBadsTalentKind.BaseHull, GetTalentRank(BBadsTalentKind.BaseHull));
            if (hullBonus > 0f)
            {
                Stats.AddOrReplaceModifier(new StatModifier("talent_base_hull", BBadsStatKeys.BaseHullMax, StatModifierMode.Flat, hullBonus, TalentModifierSource));
            }

            float chargeBonus = BBadsCampaignRules.ComputeTalentBonus(BBadsTalentKind.ChargeRate, GetTalentRank(BBadsTalentKind.ChargeRate));
            if (chargeBonus > 0f)
            {
                Stats.AddOrReplaceModifier(new StatModifier("talent_charge_rate", BBadsStatKeys.ChargeRate, StatModifierMode.PercentAdd, chargeBonus, TalentModifierSource));
            }

            var (totalAtk, totalHp, totalCharge, totalArmor) = GetInventoryStatBonuses();
            if (totalAtk > 0f)
            {
                Stats.AddOrReplaceModifier(new StatModifier("inv_atk", BBadsStatKeys.AttackPower, StatModifierMode.Flat, totalAtk, InventoryModifierSource));
            }
            if (totalHp > 0f)
            {
                Stats.AddOrReplaceModifier(new StatModifier("inv_hp", BBadsStatKeys.MaxHealth, StatModifierMode.Flat, totalHp, InventoryModifierSource));
            }
            if (totalCharge > 0f)
            {
                Stats.AddOrReplaceModifier(new StatModifier("inv_charge", BBadsStatKeys.ChargeRate, StatModifierMode.PercentAdd, totalCharge, InventoryModifierSource));
            }
            if (totalArmor > 0f)
            {
                Stats.AddOrReplaceModifier(new StatModifier("inv_armor", BBadsStatKeys.Armor, StatModifierMode.Flat, totalArmor, InventoryModifierSource));
            }

            // 3. Synergies (2/4/6-piece bonuses + permanent synergy status auras)
            activeSynergies = BBadsCampaignRules.EvaluateSynergies(inventory, GetTalentRank(BBadsTalentKind.SynergyMastery));
            StatusEffects.DispelByTag(SynergyEffectTag);

            for (int i = 0; i < activeSynergies.Count; i++)
            {
                BBadsSynergyBonus bonus = activeSynergies[i];
                int previousTier = lastSynergyTiers.TryGetValue(bonus.Synergy, out int prev) ? prev : 0;
                lastSynergyTiers[bonus.Synergy] = bonus.ActiveTier;

                if (!bonus.IsActive)
                {
                    continue;
                }

                string prefix = "syn_" + bonus.Synergy;
                if (bonus.AttackPercentBonus > 0f)
                {
                    Stats.AddOrReplaceModifier(new StatModifier(prefix + "_atk", BBadsStatKeys.AttackPower, StatModifierMode.PercentAdd, bonus.AttackPercentBonus, SynergyModifierSource));
                }
                if (bonus.HealthPercentBonus > 0f)
                {
                    Stats.AddOrReplaceModifier(new StatModifier(prefix + "_hp", BBadsStatKeys.MaxHealth, StatModifierMode.PercentAdd, bonus.HealthPercentBonus, SynergyModifierSource));
                }
                if (bonus.ChargeRatePercentBonus > 0f)
                {
                    Stats.AddOrReplaceModifier(new StatModifier(prefix + "_chg", BBadsStatKeys.ChargeRate, StatModifierMode.PercentAdd, bonus.ChargeRatePercentBonus, SynergyModifierSource));
                }
                if (bonus.ArmorFlatBonus > 0f)
                {
                    Stats.AddOrReplaceModifier(new StatModifier(prefix + "_arm", BBadsStatKeys.Armor, StatModifierMode.Flat, bonus.ArmorFlatBonus, SynergyModifierSource));
                }
                if (bonus.GoldBonusPercent > 0f)
                {
                    Stats.AddOrReplaceModifier(new StatModifier(prefix + "_gold", BBadsStatKeys.GoldGain, StatModifierMode.PercentAdd, bonus.GoldBonusPercent, SynergyModifierSource));
                }

                if (!string.IsNullOrEmpty(bonus.StatusEffectId))
                {
                    int tierStacks = bonus.ActiveTier / 2;
                    StatusEffects.Apply(
                        new StatusEffectSpec(
                            bonus.StatusEffectId,
                            durationSeconds: 0.0,
                            maxStacks: 3,
                            stackPolicy: StatusStackPolicy.RefreshDuration,
                            tags: new[] { SynergyEffectTag, "buff" }),
                        stacks: tierStacks,
                        sourceId: prefix);
                }

                if (announceSynergyChanges && bonus.ActiveTier > previousTier)
                {
                    Notifications.Enqueue(new NotificationMessage(
                        "Synergy Activated!",
                        string.Format(CultureInfo.InvariantCulture, "{0} ({1}-Piece) online.", BBadsCampaignRules.GetSynergyDisplayName(bonus.Synergy), bonus.ActiveTier),
                        NotificationSeverity.Success,
                        2.5,
                        "synergy_" + bonus.Synergy + "_" + bonus.ActiveTier));
                }
            }
        }

        private void ApplyStageHazardEffect(BBadsStageDefinition stage)
        {
            if (stage == null || stage.Hazard == BBadsHazardKind.None || stage.HazardIntensity <= 0f)
            {
                return;
            }

            float intensity = stage.HazardIntensity;
            StatusEffectSpec spec;
            switch (stage.Hazard)
            {
                case BBadsHazardKind.FrostMist:
                    spec = new StatusEffectSpec(
                        FrostMistEffectId,
                        durationSeconds: StageHazardDurationSeconds,
                        maxStacks: 1,
                        stackPolicy: StatusStackPolicy.RefreshDuration,
                        tags: new[] { HazardEffectTag, "debuff", "frost" },
                        modifiersPerStack: new[]
                        {
                            new StatModifier("charge_chill", BBadsStatKeys.ChargeRate, StatModifierMode.PercentAdd, GetChargeRateHazardAdjustment(stage))
                        });
                    break;
                case BBadsHazardKind.IronFortification:
                    spec = new StatusEffectSpec(
                        IronFortificationEffectId,
                        durationSeconds: StageHazardDurationSeconds,
                        maxStacks: 1,
                        stackPolicy: StatusStackPolicy.RefreshDuration,
                        tags: new[] { HazardEffectTag, "debuff", "fortified" },
                        modifiersPerStack: new[]
                        {
                            new StatModifier("atk_dampen", BBadsStatKeys.AttackPower, StatModifierMode.PercentAdd, -0.15f * intensity)
                        });
                    break;
                case BBadsHazardKind.FrenzySwarm:
                    spec = new StatusEffectSpec(
                        FrenzySwarmEffectId,
                        durationSeconds: StageHazardDurationSeconds,
                        maxStacks: 1,
                        stackPolicy: StatusStackPolicy.RefreshDuration,
                        tags: new[] { HazardEffectTag, "debuff", "swarm" },
                        modifiersPerStack: new[]
                        {
                            new StatModifier("armor_shred", BBadsStatKeys.Armor, StatModifierMode.Flat, -4f * intensity)
                        });
                    break;
                case BBadsHazardKind.VenomSpore:
                    var (attack, health) = GetVenomSporeAdjustments(stage);
                    spec = new StatusEffectSpec(
                        VenomSporeEffectId,
                        durationSeconds: StageHazardDurationSeconds,
                        maxStacks: 1,
                        stackPolicy: StatusStackPolicy.RefreshDuration,
                        tags: new[] { HazardEffectTag, "debuff", "venom" },
                        modifiersPerStack: new[]
                        {
                            new StatModifier("atk_sap", BBadsStatKeys.AttackPower, StatModifierMode.PercentAdd, attack),
                            new StatModifier("hp_sap", BBadsStatKeys.MaxHealth, StatModifierMode.PercentAdd, health)
                        });
                    break;
                case BBadsHazardKind.ThunderStorm:
                    spec = new StatusEffectSpec(
                        ThunderStormEffectId,
                        durationSeconds: StageHazardDurationSeconds,
                        maxStacks: 1,
                        stackPolicy: StatusStackPolicy.RefreshDuration,
                        tags: new[] { HazardEffectTag, "debuff", "storm" },
                        modifiersPerStack: new[]
                        {
                            new StatModifier("charge_surge", BBadsStatKeys.ChargeRate, StatModifierMode.PercentAdd, GetChargeRateHazardAdjustment(stage)),
                            new StatModifier("hp_shock", BBadsStatKeys.MaxHealth, StatModifierMode.PercentAdd, -0.16f * intensity)
                        });
                    break;
                default:
                    return;
            }

            StatusEffects.Apply(spec, stacks: 1, sourceId: "stage_" + stage.StageNumber);
        }

        private void SyncReserveCache()
        {
            reserveItems.Clear();
            for (int i = 0; i < inventory.Count; i++)
            {
                if (inventory[i].InReserve)
                {
                    reserveItems.Add(inventory[i]);
                }
            }
        }

        private void ClearLastEndlessMilestone()
        {
            LastEndlessMilestoneStage = 0;
            LastEndlessMilestoneTier = 0;
            LastEndlessMilestoneGold = 0;
            LastEndlessMilestoneSummary = string.Empty;
        }

        private void OnStatusEffectApplied(ActiveStatusEffect effect)
        {
            if (effect == null || effect.Spec == null)
            {
                return;
            }

            BBadsHazardKind matched = ResolveHazardKind(effect.Spec.Id);
            if (matched != BBadsHazardKind.None)
            {
                activeHazardKind = matched;
                activeHazardRemainingSeconds = Math.Max(0.0, effect.RemainingSeconds);
            }
        }

        private void OnStatusEffectCleared(ActiveStatusEffect effect)
        {
            if (effect == null || effect.Spec == null)
            {
                return;
            }

            BBadsHazardKind matched = ResolveHazardKind(effect.Spec.Id);
            if (matched != BBadsHazardKind.None && matched == activeHazardKind)
            {
                activeHazardKind = BBadsHazardKind.None;
                activeHazardRemainingSeconds = 0.0;
            }
        }

        private int FindInventoryIndex(int instanceId)
        {
            for (int i = 0; i < inventory.Count; i++)
            {
                if (inventory[i].InstanceId == instanceId)
                {
                    return i;
                }
            }
            return -1;
        }
    }
}
