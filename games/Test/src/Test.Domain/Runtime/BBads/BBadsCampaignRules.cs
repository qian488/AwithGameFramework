using System;
using System.Collections.Generic;
using System.Globalization;

namespace Test.Domain.BBads
{
    public enum BBadsHazardKind
    {
        None = 0,
        FrostMist = 1,
        IronFortification = 2,
        FrenzySwarm = 3,
        VenomSpore = 4,
        ThunderStorm = 5
    }

    public enum BBadsSynergyTag
    {
        TideCharge = 0,
        FelineSwarm = 1,
        IronBastion = 2,
        StormVolley = 3,
        AlchemistVenom = 4
    }

    public enum BBadsTalentKind
    {
        StartingGold = 0,
        BagCapacity = 1,
        RerollDiscount = 2,
        BaseHull = 3,
        ChargeRate = 4,
        SynergyMastery = 5
    }

    public readonly struct BBadsRarityOdds : IEquatable<BBadsRarityOdds>
    {
        public BBadsRarityOdds(float common, float rare, float epic, float legendary)
        {
            Common = common;
            Rare = rare;
            Epic = epic;
            Legendary = legendary;
        }

        public float Common { get; }
        public float Rare { get; }
        public float Epic { get; }
        public float Legendary { get; }

        public bool Equals(BBadsRarityOdds other)
        {
            return Common.Equals(other.Common)
                && Rare.Equals(other.Rare)
                && Epic.Equals(other.Epic)
                && Legendary.Equals(other.Legendary);
        }

        public override bool Equals(object obj)
        {
            return obj is BBadsRarityOdds other && Equals(other);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(Common, Rare, Epic, Legendary);
        }

        public static bool operator ==(BBadsRarityOdds left, BBadsRarityOdds right)
        {
            return left.Equals(right);
        }

        public static bool operator !=(BBadsRarityOdds left, BBadsRarityOdds right)
        {
            return !left.Equals(right);
        }
    }

    public sealed class BBadsStageDefinition
    {
        public BBadsStageDefinition(
            int stageNumber,
            int chapter,
            string chapterName,
            string stageTitle,
            int enemyWaveBudget,
            int waveCount,
            float enemyHealthMultiplier,
            float enemyAttackMultiplier,
            BBadsHazardKind hazard,
            float hazardIntensity,
            int goldReward,
            int bossBonusGold,
            bool isBossStage,
            string bossUnitId)
        {
            StageNumber = stageNumber;
            Chapter = chapter;
            ChapterName = chapterName ?? string.Empty;
            StageTitle = stageTitle ?? string.Empty;
            EnemyWaveBudget = enemyWaveBudget;
            WaveCount = waveCount;
            EnemyHealthMultiplier = enemyHealthMultiplier;
            EnemyAttackMultiplier = enemyAttackMultiplier;
            Hazard = hazard;
            HazardIntensity = hazardIntensity;
            GoldReward = goldReward;
            BossBonusGold = bossBonusGold;
            IsBossStage = isBossStage;
            BossUnitId = bossUnitId ?? string.Empty;
        }

        public int StageNumber { get; }
        public int Chapter { get; }
        public string ChapterName { get; }
        public string StageTitle { get; }
        public int EnemyWaveBudget { get; }
        public int WaveCount { get; }
        public float EnemyHealthMultiplier { get; }
        public float EnemyAttackMultiplier { get; }
        public BBadsHazardKind Hazard { get; }
        public float HazardIntensity { get; }
        public int GoldReward { get; }
        public int BossBonusGold { get; }
        public bool IsBossStage { get; }
        public string BossUnitId { get; }
        public bool IsEndless => StageNumber > BBadsCampaignRules.CampaignStageCount;
        public int MaxStars => IsEndless ? 1 : 3;
    }

    public sealed class BBadsShopItemDefinition
    {
        public BBadsShopItemDefinition(
            string id,
            string displayName,
            BBadsSynergyTag primarySynergy,
            BBadsSynergyTag? secondarySynergy,
            int rarity,
            int baseCost,
            int slotSize,
            float baseAttackBonus,
            float baseHealthBonus,
            float baseChargeBonus,
            float baseArmorBonus)
        {
            Id = id;
            DisplayName = displayName;
            PrimarySynergy = primarySynergy;
            SecondarySynergy = secondarySynergy;
            Rarity = rarity;
            BaseCost = baseCost;
            SlotSize = slotSize;
            BaseAttackBonus = baseAttackBonus;
            BaseHealthBonus = baseHealthBonus;
            BaseChargeBonus = baseChargeBonus;
            BaseArmorBonus = baseArmorBonus;
        }

        public string Id { get; }
        public string DisplayName { get; }
        public BBadsSynergyTag PrimarySynergy { get; }
        public BBadsSynergyTag? SecondarySynergy { get; }
        public int Rarity { get; }
        public int BaseCost { get; }
        public int SlotSize { get; }
        public float BaseAttackBonus { get; }
        public float BaseHealthBonus { get; }
        public float BaseChargeBonus { get; }
        public float BaseArmorBonus { get; }
    }

    public sealed class BBadsOwnedItem
    {
        public BBadsOwnedItem(int instanceId, string itemId, int evolutionTier, bool inReserve)
        {
            if (instanceId <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(instanceId));
            }
            if (string.IsNullOrWhiteSpace(itemId))
            {
                throw new ArgumentException("Item ID cannot be empty.", nameof(itemId));
            }
            if (evolutionTier < 1 || evolutionTier > BBadsCampaignRules.MaxEvolutionTier)
            {
                throw new ArgumentOutOfRangeException(nameof(evolutionTier));
            }

            InstanceId = instanceId;
            ItemId = itemId;
            EvolutionTier = evolutionTier;
            InReserve = inReserve;
        }

        public int InstanceId { get; }
        public string ItemId { get; }
        public int EvolutionTier { get; }
        public bool InReserve { get; }

        public BBadsOwnedItem WithReserve(bool inReserve)
        {
            return new BBadsOwnedItem(InstanceId, ItemId, EvolutionTier, inReserve);
        }

        public BBadsOwnedItem WithEvolutionTier(int nextTier)
        {
            return new BBadsOwnedItem(InstanceId, ItemId, nextTier, InReserve);
        }
    }

    public sealed class BBadsShopOffer
    {
        public BBadsShopOffer(int slotIndex, string itemId, int cost, bool isLocked, bool isPurchased)
        {
            SlotIndex = slotIndex;
            ItemId = itemId ?? string.Empty;
            Cost = cost;
            IsLocked = isLocked;
            IsPurchased = isPurchased;
        }

        public int SlotIndex { get; }
        public string ItemId { get; }
        public int Cost { get; }
        public bool IsLocked { get; }
        public bool IsPurchased { get; }

        public BBadsShopOffer WithLocked(bool locked)
        {
            return new BBadsShopOffer(SlotIndex, ItemId, Cost, locked, IsPurchased);
        }

        public BBadsShopOffer WithPurchased(bool purchased)
        {
            return new BBadsShopOffer(SlotIndex, ItemId, Cost, false, purchased);
        }
    }

    public sealed class BBadsShopState
    {
        public BBadsShopState(int shopLevel, int rollCounter, int refreshCountThisIntermission, IReadOnlyList<BBadsShopOffer> offers)
        {
            if (offers == null)
            {
                throw new ArgumentNullException(nameof(offers));
            }

            ShopLevel = shopLevel;
            RollCounter = rollCounter;
            RefreshCountThisIntermission = refreshCountThisIntermission;
            Offers = new List<BBadsShopOffer>(offers).AsReadOnly();
        }

        public int ShopLevel { get; }
        public int RollCounter { get; }
        public int RefreshCountThisIntermission { get; }
        public IReadOnlyList<BBadsShopOffer> Offers { get; }
    }

    public sealed class BBadsSynergyBonus
    {
        public BBadsSynergyBonus(
            BBadsSynergyTag synergy,
            int activeCount,
            int activeTier,
            float attackPercentBonus,
            float healthPercentBonus,
            float chargeRatePercentBonus,
            float armorFlatBonus,
            float goldBonusPercent,
            string statusEffectId)
        {
            Synergy = synergy;
            ActiveCount = activeCount;
            ActiveTier = activeTier;
            AttackPercentBonus = attackPercentBonus;
            HealthPercentBonus = healthPercentBonus;
            ChargeRatePercentBonus = chargeRatePercentBonus;
            ArmorFlatBonus = armorFlatBonus;
            GoldBonusPercent = goldBonusPercent;
            StatusEffectId = statusEffectId ?? string.Empty;
        }

        public BBadsSynergyTag Synergy { get; }
        public int ActiveCount { get; }
        public int ActiveTier { get; }
        public float AttackPercentBonus { get; }
        public float HealthPercentBonus { get; }
        public float ChargeRatePercentBonus { get; }
        public float ArmorFlatBonus { get; }
        public float GoldBonusPercent { get; }
        public string StatusEffectId { get; }
        public bool IsActive => ActiveTier >= 2;
    }

    public sealed class BBadsTalentDefinition
    {
        public BBadsTalentDefinition(
            BBadsTalentKind kind,
            string displayName,
            string description,
            int maxRank,
            int baseStarCost,
            int costPerRank,
            float effectPerRank)
        {
            Kind = kind;
            DisplayName = displayName;
            Description = description;
            MaxRank = maxRank;
            BaseStarCost = baseStarCost;
            CostPerRank = costPerRank;
            EffectPerRank = effectPerRank;
        }

        public BBadsTalentKind Kind { get; }
        public string DisplayName { get; }
        public string Description { get; }
        public int MaxRank { get; }
        public int BaseStarCost { get; }
        public int CostPerRank { get; }
        public float EffectPerRank { get; }
    }

    public static class BBadsCampaignRules
    {
        public const int CampaignChapterCount = 3;
        public const int StagesPerChapter = 5;
        public const int CampaignStageCount = CampaignChapterCount * StagesPerChapter;
        public const int EndlessStartStage = CampaignStageCount + 1;

        public const int ShopSlotCount = 4;
        public const int BaseBagCapacity = 6;
        public const int MaxBagCapacity = 16;
        public const int ReserveCapacity = 6;
        public const int BaseStartingGold = 12;
        public const float BaseHullPoints = 100f;

        public const int BaseRefreshCost = 2;
        public const int BaseExpandBagCost = 6;
        public const int ExpandBagCostStep = 3;
        public const int ExpandBagSlotGain = 2;
        public const int MaxEvolutionTier = 3;
        public const int CopiesRequiredForEvolution = 2;

        private static readonly IReadOnlyList<BBadsStageDefinition> CampaignStages = BuildCampaignStages();
        private static readonly IReadOnlyList<BBadsShopItemDefinition> ItemCatalog = BuildItemCatalog();
        private static readonly Dictionary<string, BBadsShopItemDefinition> ItemLookup = BuildItemLookup(ItemCatalog);
        private static readonly IReadOnlyList<BBadsTalentDefinition> TalentCatalog = BuildTalentCatalog();
        private static readonly Dictionary<BBadsTalentKind, BBadsTalentDefinition> TalentLookup = BuildTalentLookup(TalentCatalog);

        public static IReadOnlyList<BBadsStageDefinition> GetAllCampaignStages()
        {
            return CampaignStages;
        }

        public static BBadsStageDefinition GetStage(int stageNumber)
        {
            if (stageNumber < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(stageNumber), "Stage number must be at least 1.");
            }

            if (stageNumber <= CampaignStageCount)
            {
                return CampaignStages[stageNumber - 1];
            }

            int endlessDepth = stageNumber - CampaignStageCount;
            int chapter = CampaignChapterCount + 1 + ((endlessDepth - 1) / StagesPerChapter);
            bool isBoss = stageNumber % StagesPerChapter == 0;
            int waveBudget = 320 + (endlessDepth * 55) + (endlessDepth * endlessDepth * 4) + (isBoss ? 90 : 0);
            int waveCount = Math.Min(10, 6 + (endlessDepth / 4));
            float hpMult = 2.60f + (endlessDepth * 0.22f) + (isBoss ? 0.25f : 0f);
            float atkMult = 2.15f + (endlessDepth * 0.16f) + (isBoss ? 0.18f : 0f);
            BBadsHazardKind hazard = (BBadsHazardKind)(((endlessDepth - 1) % 5) + 1);
            float hazardIntensity = Math.Min(1.5f, 0.40f + (endlessDepth * 0.05f));
            int goldReward = 18 + Math.Min(24, endlessDepth * 2);
            int bossBonusGold = isBoss ? 14 + Math.Min(16, endlessDepth) : 0;
            string bossId = isBoss ? SelectEndlessBossId(endlessDepth) : string.Empty;

            return new BBadsStageDefinition(
                stageNumber,
                chapter,
                "Endless Abyss",
                string.Format(CultureInfo.InvariantCulture, "Endless Wave {0}", endlessDepth),
                waveBudget,
                waveCount,
                hpMult,
                atkMult,
                hazard,
                hazardIntensity,
                goldReward,
                bossBonusGold,
                isBoss,
                bossId);
        }

        public static int ComputeClearStars(int stageNumber, float remainingHullRatio)
        {
            if (stageNumber < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(stageNumber));
            }

            if (!float.IsFinite(remainingHullRatio) || remainingHullRatio <= 0f)
            {
                return 0;
            }

            if (stageNumber > CampaignStageCount)
            {
                return 1;
            }

            if (remainingHullRatio >= 0.85f)
            {
                return 3;
            }

            if (remainingHullRatio >= 0.50f)
            {
                return 2;
            }

            return 1;
        }

        public static int ComputeStageGoldReward(BBadsStageDefinition stage, int starsEarned, int synergyMasteryRank, float goldMultiplier = 1f)
        {
            if (stage == null)
            {
                throw new ArgumentNullException(nameof(stage));
            }

            int clampedStars = Math.Max(0, starsEarned);
            int clampedMastery = Math.Max(0, synergyMasteryRank);
            float safeMultiplier = float.IsFinite(goldMultiplier) && goldMultiplier > 0f ? goldMultiplier : 1f;
            int rawGold = stage.GoldReward + (stage.IsBossStage ? stage.BossBonusGold : 0) + (clampedStars * 2) + clampedMastery;
            return Math.Max(1, (int)Math.Round(rawGold * safeMultiplier, MidpointRounding.AwayFromZero));
        }

        public static IReadOnlyList<BBadsShopItemDefinition> GetAllShopItems()
        {
            return ItemCatalog;
        }

        public static bool TryGetShopItem(string itemId, out BBadsShopItemDefinition definition)
        {
            if (string.IsNullOrWhiteSpace(itemId))
            {
                definition = null;
                return false;
            }

            return ItemLookup.TryGetValue(itemId, out definition);
        }

        public static BBadsShopItemDefinition GetShopItem(string itemId)
        {
            if (!TryGetShopItem(itemId, out BBadsShopItemDefinition definition))
            {
                throw new KeyNotFoundException("Unknown BBads shop item '" + (itemId ?? string.Empty) + "'.");
            }

            return definition;
        }

        public static int GetShopLevelForStage(int stageNumber)
        {
            if (stageNumber <= 2)
            {
                return 1;
            }
            if (stageNumber <= 5)
            {
                return 2;
            }
            if (stageNumber <= 9)
            {
                return 3;
            }
            if (stageNumber <= 13)
            {
                return 4;
            }
            return 5;
        }

        public static BBadsRarityOdds GetRarityOdds(int shopLevel)
        {
            int level = Math.Clamp(shopLevel, 1, 5);
            switch (level)
            {
                case 1:
                    return new BBadsRarityOdds(0.75f, 0.25f, 0.00f, 0.00f);
                case 2:
                    return new BBadsRarityOdds(0.55f, 0.35f, 0.10f, 0.00f);
                case 3:
                    return new BBadsRarityOdds(0.35f, 0.40f, 0.20f, 0.05f);
                case 4:
                    return new BBadsRarityOdds(0.20f, 0.35f, 0.30f, 0.15f);
                default:
                    return new BBadsRarityOdds(0.10f, 0.25f, 0.38f, 0.27f);
            }
        }

        public static BBadsShopState RollShop(
            uint seed,
            int stageNumber,
            int rollCounter,
            int refreshCountThisIntermission = 0,
            IReadOnlyList<BBadsShopOffer> existingOffers = null)
        {
            return RollShopInternal(seed, stageNumber, rollCounter, refreshCountThisIntermission, existingOffers,
                preferredSynergies: null, nonRareStreak: 0, enableSmoothing: false);
        }

        /// <summary>
        /// Industry-standard roguelike shop roll with within-shop anti-duplication, rare+ pity after dry streaks
        /// (Slay the Spire style), and synergy offering smoothing on repeated refreshes (Backpack Battles style).
        /// </summary>
        public static BBadsShopState RollShopSmoothed(
            uint seed,
            int stageNumber,
            int rollCounter,
            int refreshCountThisIntermission,
            IReadOnlyList<BBadsShopOffer> existingOffers,
            IReadOnlyList<BBadsSynergyTag> preferredSynergies,
            int nonRareStreak = 0)
        {
            return RollShopInternal(seed, stageNumber, rollCounter, refreshCountThisIntermission, existingOffers,
                preferredSynergies, Math.Max(0, nonRareStreak), enableSmoothing: true);
        }

        private static BBadsShopState RollShopInternal(
            uint seed,
            int stageNumber,
            int rollCounter,
            int refreshCountThisIntermission,
            IReadOnlyList<BBadsShopOffer> existingOffers,
            IReadOnlyList<BBadsSynergyTag> preferredSynergies,
            int nonRareStreak,
            bool enableSmoothing)
        {
            int clampedStage = Math.Max(1, stageNumber);
            int clampedRoll = Math.Max(0, rollCounter);
            int clampedRefresh = Math.Max(0, refreshCountThisIntermission);
            int shopLevel = GetShopLevelForStage(clampedStage);
            BBadsRarityOdds odds = GetRarityOdds(shopLevel);
            var offers = new List<BBadsShopOffer>(ShopSlotCount);
            var usedItemIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var unlockedSlots = new List<int>(ShopSlotCount);

            for (int slot = 0; slot < ShopSlotCount; slot++)
            {
                if (existingOffers != null && slot < existingOffers.Count)
                {
                    BBadsShopOffer current = existingOffers[slot];
                    if (current != null && current.IsLocked && !current.IsPurchased && TryGetShopItem(current.ItemId, out _))
                    {
                        offers.Add(new BBadsShopOffer(slot, current.ItemId, current.Cost, true, false));
                        usedItemIds.Add(current.ItemId);
                        continue;
                    }
                }

                uint slotHash = MixHash(seed, (uint)clampedStage, (uint)clampedRoll, (uint)slot);
                int rarity = PickRarity(slotHash, odds);
                BBadsShopItemDefinition picked = enableSmoothing
                    ? PickItemForRarityAvoiding(rarity, MixHash(slotHash, 0x9E3779B9u, (uint)slot, 1u), usedItemIds)
                    : PickItemForRarity(rarity, MixHash(slotHash, 0x9E3779B9u, (uint)slot, 1u));
                offers.Add(new BBadsShopOffer(slot, picked.Id, picked.BaseCost, false, false));
                usedItemIds.Add(picked.Id);
                unlockedSlots.Add(slot);
            }

            if (enableSmoothing && unlockedSlots.Count > 0)
            {
                // 1. Rare+ pity (Slay the Spire style): after >= 4 consecutive dry rolls at shop level >= 2, guarantee a Rare+.
                if (shopLevel >= 2 && nonRareStreak >= 4 && !HasRareOrHigher(offers))
                {
                    int pitySlot = unlockedSlots[unlockedSlots.Count - 1];
                    uint pityHash = MixHash(seed, (uint)clampedStage, (uint)clampedRoll, 0x517CC1B7u);
                    BBadsShopItemDefinition rarePick = PickItemForRarityAvoiding(2, pityHash, usedItemIds);
                    offers[pitySlot] = new BBadsShopOffer(pitySlot, rarePick.Id, rarePick.BaseCost, false, false);
                    usedItemIds.Add(rarePick.Id);
                }

                // 2. Synergy offering smoothing (Backpack Battles style): on 2nd+ refresh in an intermission,
                // guarantee at least one slot supports the player's top active synergy if none rolled naturally.
                if (clampedRefresh >= 2 && preferredSynergies != null && preferredSynergies.Count > 0)
                {
                    BBadsSynergyTag topSynergy = preferredSynergies[0];
                    if (!HasSynergyOffer(offers, topSynergy))
                    {
                        int targetSlot = unlockedSlots[0];
                        int maxRarity = Math.Min(4, shopLevel);
                        uint synHash = MixHash(seed, (uint)clampedStage, (uint)clampedRoll, 0x27D4EB2Fu);
                        BBadsShopItemDefinition synPick = PickItemForSynergy(topSynergy, maxRarity, synHash, usedItemIds);
                        if (synPick != null)
                        {
                            offers[targetSlot] = new BBadsShopOffer(targetSlot, synPick.Id, synPick.BaseCost, false, false);
                        }
                    }
                }
            }

            return new BBadsShopState(shopLevel, clampedRoll, clampedRefresh, offers);
        }

        public static BBadsShopState ToggleOfferLock(BBadsShopState shop, int slotIndex)
        {
            if (shop == null)
            {
                throw new ArgumentNullException(nameof(shop));
            }
            if (slotIndex < 0 || slotIndex >= shop.Offers.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(slotIndex));
            }

            var updated = new List<BBadsShopOffer>(shop.Offers.Count);
            for (int i = 0; i < shop.Offers.Count; i++)
            {
                BBadsShopOffer offer = shop.Offers[i];
                if (i == slotIndex && !offer.IsPurchased)
                {
                    updated.Add(offer.WithLocked(!offer.IsLocked));
                }
                else
                {
                    updated.Add(offer);
                }
            }

            return new BBadsShopState(shop.ShopLevel, shop.RollCounter, shop.RefreshCountThisIntermission, updated);
        }

        public static int GetRefreshCost(int refreshCountThisIntermission, int rerollDiscountRank)
        {
            int count = Math.Max(0, refreshCountThisIntermission);
            int discount = Math.Max(0, rerollDiscountRank);
            int cost = BaseRefreshCost + count - discount;
            return Math.Max(0, cost);
        }

        public static bool CanExpandBag(int currentBagCapacity)
        {
            return currentBagCapacity < MaxBagCapacity;
        }

        public static int GetExpandBagCost(int currentBagCapacity)
        {
            if (currentBagCapacity >= MaxBagCapacity)
            {
                return -1;
            }

            int expansionsSoFar = Math.Max(0, (currentBagCapacity - BaseBagCapacity) / ExpandBagSlotGain);
            return BaseExpandBagCost + (expansionsSoFar * ExpandBagCostStep);
        }

        public static int ComputeEffectiveBagCapacity(int bagExpansionCount, int bagCapacityTalentRank)
        {
            int expansions = Math.Max(0, bagExpansionCount) * ExpandBagSlotGain;
            int talentSlots = Math.Max(0, bagCapacityTalentRank);
            return Math.Clamp(BaseBagCapacity + expansions + talentSlots, BaseBagCapacity, MaxBagCapacity);
        }

        public static int ComputeStartingGold(int startingGoldTalentRank)
        {
            int rank = Math.Max(0, startingGoldTalentRank);
            return BaseStartingGold + (rank * 4);
        }

        public static float ComputeBaseHullMax(int baseHullTalentRank)
        {
            int rank = Math.Max(0, baseHullTalentRank);
            return BaseHullPoints + (rank * 20f);
        }

        public static int GetSellRefund(string itemId, int evolutionTier)
        {
            BBadsShopItemDefinition def = GetShopItem(itemId);
            int tier = Math.Clamp(evolutionTier, 1, MaxEvolutionTier);
            int investedCopies = tier == 1 ? 1 : (tier == 2 ? 2 : 4);
            int totalValue = def.BaseCost * investedCopies;
            return Math.Max(1, (totalValue * 60) / 100);
        }

        public static float GetEvolutionStatMultiplier(int evolutionTier)
        {
            int tier = Math.Clamp(evolutionTier, 1, MaxEvolutionTier);
            switch (tier)
            {
                case 1:
                    return 1.00f;
                case 2:
                    return 1.85f;
                default:
                    return 3.25f;
            }
        }

        public static bool CanMergeEvolution(BBadsOwnedItem source, BBadsOwnedItem target)
        {
            if (source == null || target == null)
            {
                return false;
            }
            if (source.InstanceId == target.InstanceId)
            {
                return false;
            }
            if (source.EvolutionTier != target.EvolutionTier || target.EvolutionTier >= MaxEvolutionTier)
            {
                return false;
            }

            return string.Equals(source.ItemId, target.ItemId, StringComparison.OrdinalIgnoreCase);
        }

        public static bool TryMergeEvolution(
            IReadOnlyList<BBadsOwnedItem> inventory,
            int sourceInstanceId,
            int targetInstanceId,
            out List<BBadsOwnedItem> updatedInventory,
            out BBadsOwnedItem evolvedItem)
        {
            updatedInventory = null;
            evolvedItem = null;
            if (inventory == null || sourceInstanceId == targetInstanceId)
            {
                return false;
            }

            BBadsOwnedItem source = null;
            BBadsOwnedItem target = null;
            for (int i = 0; i < inventory.Count; i++)
            {
                BBadsOwnedItem candidate = inventory[i];
                if (candidate.InstanceId == sourceInstanceId)
                {
                    source = candidate;
                }
                else if (candidate.InstanceId == targetInstanceId)
                {
                    target = candidate;
                }
            }

            if (!CanMergeEvolution(source, target))
            {
                return false;
            }

            evolvedItem = target.WithEvolutionTier(target.EvolutionTier + 1);
            updatedInventory = new List<BBadsOwnedItem>(inventory.Count - 1);
            for (int i = 0; i < inventory.Count; i++)
            {
                BBadsOwnedItem item = inventory[i];
                if (item.InstanceId == sourceInstanceId)
                {
                    continue;
                }

                updatedInventory.Add(item.InstanceId == targetInstanceId ? evolvedItem : item);
            }

            return true;
        }

        public static int TryAutoMergeAll(
            IReadOnlyList<BBadsOwnedItem> inventory,
            out List<BBadsOwnedItem> updatedInventory,
            out List<BBadsOwnedItem> evolvedItems)
        {
            evolvedItems = new List<BBadsOwnedItem>();
            if (inventory == null || inventory.Count < 2)
            {
                updatedInventory = inventory == null ? new List<BBadsOwnedItem>() : new List<BBadsOwnedItem>(inventory);
                return 0;
            }

            var working = new List<BBadsOwnedItem>(inventory);
            int merges = 0;
            bool mergedInPass = true;

            while (mergedInPass)
            {
                mergedInPass = false;
                for (int i = 0; i < working.Count && !mergedInPass; i++)
                {
                    BBadsOwnedItem first = working[i];
                    if (first.EvolutionTier >= MaxEvolutionTier)
                    {
                        continue;
                    }

                    for (int j = i + 1; j < working.Count; j++)
                    {
                        BBadsOwnedItem second = working[j];
                        if (!CanMergeEvolution(first, second))
                        {
                            continue;
                        }

                        // Keep the active bag item as target if one is active and the other is in reserve.
                        BBadsOwnedItem target = (!first.InReserve || second.InReserve) ? first : second;
                        BBadsOwnedItem source = ReferenceEquals(target, first) ? second : first;
                        if (TryMergeEvolution(working, source.InstanceId, target.InstanceId, out List<BBadsOwnedItem> next, out BBadsOwnedItem evolved))
                        {
                            working = next;
                            evolvedItems.Add(evolved);
                            merges++;
                            mergedInPass = true;
                            break;
                        }
                    }
                }
            }

            updatedInventory = working;
            return merges;
        }

        public static int ComputeUsedBagSlots(IReadOnlyList<BBadsOwnedItem> inventory)
        {
            if (inventory == null)
            {
                return 0;
            }

            int used = 0;
            for (int i = 0; i < inventory.Count; i++)
            {
                BBadsOwnedItem item = inventory[i];
                if (item.InReserve)
                {
                    continue;
                }

                if (TryGetShopItem(item.ItemId, out BBadsShopItemDefinition def))
                {
                    used += def.SlotSize;
                }
                else
                {
                    used += 1;
                }
            }

            return used;
        }

        public static int ComputeUsedReserveSlots(IReadOnlyList<BBadsOwnedItem> inventory)
        {
            if (inventory == null)
            {
                return 0;
            }

            int used = 0;
            for (int i = 0; i < inventory.Count; i++)
            {
                if (inventory[i].InReserve)
                {
                    used++;
                }
            }

            return used;
        }

        public static IReadOnlyList<BBadsSynergyBonus> EvaluateSynergies(
            IReadOnlyList<BBadsOwnedItem> inventory,
            int synergyMasteryRank = 0)
        {
            var counts = new int[5];
            if (inventory != null)
            {
                for (int i = 0; i < inventory.Count; i++)
                {
                    BBadsOwnedItem owned = inventory[i];
                    if (owned.InReserve)
                    {
                        continue;
                    }

                    if (!TryGetShopItem(owned.ItemId, out BBadsShopItemDefinition def))
                    {
                        continue;
                    }

                    counts[(int)def.PrimarySynergy]++;
                    if (def.SecondarySynergy.HasValue && def.SecondarySynergy.Value != def.PrimarySynergy)
                    {
                        counts[(int)def.SecondarySynergy.Value]++;
                    }
                }
            }

            var results = new List<BBadsSynergyBonus>(5);
            for (int i = 0; i < 5; i++)
            {
                results.Add(EvaluateSynergyBonus((BBadsSynergyTag)i, counts[i], synergyMasteryRank));
            }

            return results.AsReadOnly();
        }

        public static BBadsSynergyBonus EvaluateSynergyBonus(BBadsSynergyTag tag, int activeCount, int masteryRank = 0)
        {
            int tier = activeCount >= 6 ? 6 : activeCount >= 4 ? 4 : activeCount >= 2 ? 2 : 0;
            float masteryScale = 1f + ComputeTalentBonus(BBadsTalentKind.SynergyMastery, masteryRank);
            return BuildSynergyBonus(tag, activeCount, tier, masteryScale);
        }

        public static IReadOnlyList<BBadsTalentDefinition> GetAllTalents()
        {
            return TalentCatalog;
        }

        public static BBadsTalentDefinition GetTalentDefinition(BBadsTalentKind kind)
        {
            if (!TalentLookup.TryGetValue(kind, out BBadsTalentDefinition definition))
            {
                throw new ArgumentOutOfRangeException(nameof(kind));
            }

            return definition;
        }

        public static int GetNextTalentCost(BBadsTalentKind kind, int currentRank)
        {
            BBadsTalentDefinition def = GetTalentDefinition(kind);
            if (currentRank < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(currentRank));
            }
            if (currentRank >= def.MaxRank)
            {
                return -1;
            }

            return def.BaseStarCost + (currentRank * def.CostPerRank);
        }

        public static bool CanUpgradeTalent(BBadsTalentKind kind, int currentRank, int availableStars)
        {
            if (currentRank < 0 || availableStars < 0)
            {
                return false;
            }

            int cost = GetNextTalentCost(kind, currentRank);
            return cost > 0 && availableStars >= cost;
        }

        public static float ComputeTalentBonus(BBadsTalentKind kind, int rank)
        {
            BBadsTalentDefinition def = GetTalentDefinition(kind);
            int clampedRank = Math.Clamp(rank, 0, def.MaxRank);
            return def.EffectPerRank * clampedRank;
        }

        public static string GetSynergyDisplayName(BBadsSynergyTag tag)
        {
            switch (tag)
            {
                case BBadsSynergyTag.TideCharge:
                    return "Tide Charge";
                case BBadsSynergyTag.FelineSwarm:
                    return "Feline Swarm";
                case BBadsSynergyTag.IronBastion:
                    return "Iron Bastion";
                case BBadsSynergyTag.StormVolley:
                    return "Storm Volley";
                case BBadsSynergyTag.AlchemistVenom:
                    return "Alchemist Venom";
                default:
                    return tag.ToString();
            }
        }

        public static string FormatSynergyBonusSummary(BBadsSynergyBonus bonus)
        {
            if (bonus == null)
            {
                return string.Empty;
            }

            if (bonus.IsActive)
            {
                return FormatSynergyStatParts(bonus);
            }

            BBadsSynergyBonus preview = BuildSynergyBonus(bonus.Synergy, 2, 2, 1f);
            string previewStats = FormatSynergyStatParts(preview);
            return string.IsNullOrEmpty(previewStats) ? string.Empty : "2pc: " + previewStats;
        }

        private static string FormatSynergyStatParts(BBadsSynergyBonus bonus)
        {
            var parts = new List<string>(5);
            if (bonus.AttackPercentBonus > 0f)
            {
                int pct = (int)Math.Round(bonus.AttackPercentBonus * 100f, MidpointRounding.AwayFromZero);
                parts.Add(string.Format(CultureInfo.InvariantCulture, "+{0}% ATK", pct));
            }

            if (bonus.HealthPercentBonus > 0f)
            {
                int pct = (int)Math.Round(bonus.HealthPercentBonus * 100f, MidpointRounding.AwayFromZero);
                parts.Add(string.Format(CultureInfo.InvariantCulture, "+{0}% HP", pct));
            }

            if (bonus.ChargeRatePercentBonus > 0f)
            {
                int pct = (int)Math.Round(bonus.ChargeRatePercentBonus * 100f, MidpointRounding.AwayFromZero);
                parts.Add(string.Format(CultureInfo.InvariantCulture, "+{0}% Chg", pct));
            }

            if (bonus.ArmorFlatBonus > 0f)
            {
                int armor = (int)Math.Round(bonus.ArmorFlatBonus, MidpointRounding.AwayFromZero);
                parts.Add(string.Format(CultureInfo.InvariantCulture, "+{0} ARM", armor));
            }

            if (bonus.GoldBonusPercent > 0f)
            {
                int pct = (int)Math.Round(bonus.GoldBonusPercent * 100f, MidpointRounding.AwayFromZero);
                parts.Add(string.Format(CultureInfo.InvariantCulture, "+{0}% Gold", pct));
            }

            return string.Join("/", parts);
        }

        public static string GetHazardDisplayName(BBadsHazardKind hazard)
        {
            switch (hazard)
            {
                case BBadsHazardKind.None:
                    return "Clear Skies";
                case BBadsHazardKind.FrostMist:
                    return "Frost Mist";
                case BBadsHazardKind.IronFortification:
                    return "Iron Fortification";
                case BBadsHazardKind.FrenzySwarm:
                    return "Frenzy Swarm";
                case BBadsHazardKind.VenomSpore:
                    return "Venom Spore";
                case BBadsHazardKind.ThunderStorm:
                    return "Thunder Storm";
                default:
                    return hazard.ToString();
            }
        }

        public static string GetStageCounterHint(BBadsStageDefinition stage)
        {
            if (stage == null)
            {
                return string.Empty;
            }

            string hazardHint;
            switch (stage.Hazard)
            {
                case BBadsHazardKind.None:
                    hazardHint = "Clear Skies: No hazard — invest in economy, merges, or a 2pc synergy.";
                    break;
                case BBadsHazardKind.FrostMist:
                    hazardHint = "Frost Mist slows Fish charge — build Tide Charge or pair extra Fish.";
                    break;
                case BBadsHazardKind.IronFortification:
                    hazardHint = "Iron Fortification dampens ATK — stack Storm Volley or Tier 2 merges.";
                    break;
                case BBadsHazardKind.FrenzySwarm:
                    hazardHint = "Frenzy Swarm shreds Armor — reinforce with Iron Bastion & AoE cats.";
                    break;
                case BBadsHazardKind.VenomSpore:
                    hazardHint = "Iron Bastion keeps cats alive. Alchemist Venom helps cats hit harder.";
                    break;
                case BBadsHazardKind.ThunderStorm:
                    hazardHint = "Thunder Storm surges Charge, cuts HP — add Iron Bastion & rush cats.";
                    break;
                default:
                    hazardHint = "Prepare your strongest synergies and merges before deploying.";
                    break;
            }

            return stage.IsBossStage
                ? hazardHint + " Boss wave: defeat the boss to advance. Focus cats already in range."
                : hazardHint;
        }

        private static BBadsSynergyBonus BuildSynergyBonus(BBadsSynergyTag tag, int count, int tier, float masteryScale)
        {
            if (tier == 0)
            {
                return new BBadsSynergyBonus(tag, count, 0, 0f, 0f, 0f, 0f, 0f, string.Empty);
            }

            float tierScale = tier == 2 ? 1.0f : (tier == 4 ? 2.1f : 3.5f);
            float scale = tierScale * masteryScale;

            switch (tag)
            {
                case BBadsSynergyTag.TideCharge:
                    return new BBadsSynergyBonus(tag, count, tier, 0f, 0.04f * scale, 0.14f * scale, 0f, 0f, "synergy_tide_surge");
                case BBadsSynergyTag.FelineSwarm:
                    return new BBadsSynergyBonus(tag, count, tier, 0.10f * scale, 0f, 0.08f * scale, 0f, 0f, "synergy_feline_frenzy");
                case BBadsSynergyTag.IronBastion:
                    return new BBadsSynergyBonus(tag, count, tier, 0f, 0.14f * scale, 0f, 5f * scale, 0f, "synergy_iron_bulwark");
                case BBadsSynergyTag.StormVolley:
                    return new BBadsSynergyBonus(tag, count, tier, 0.16f * scale, 0f, 0f, 0f, 0f, "synergy_storm_overcharge");
                case BBadsSynergyTag.AlchemistVenom:
                    return new BBadsSynergyBonus(tag, count, tier, 0.08f * scale, 0f, 0f, 0f, 0.10f * scale, "synergy_venom_toxin");
                default:
                    return new BBadsSynergyBonus(tag, count, tier, 0f, 0f, 0f, 0f, 0f, string.Empty);
            }
        }

        private static int PickRarity(uint hash, BBadsRarityOdds odds)
        {
            float roll = (hash & 0x00FFFFFFu) / 16777216f;
            if (roll < odds.Common)
            {
                return 1;
            }
            roll -= odds.Common;
            if (roll < odds.Rare)
            {
                return 2;
            }
            roll -= odds.Rare;
            if (roll < odds.Epic)
            {
                return 3;
            }
            return 4;
        }

        private static BBadsShopItemDefinition PickItemForRarity(int rarity, uint hash)
        {
            var candidates = new List<BBadsShopItemDefinition>();
            for (int i = 0; i < ItemCatalog.Count; i++)
            {
                if (ItemCatalog[i].Rarity == rarity)
                {
                    candidates.Add(ItemCatalog[i]);
                }
            }

            if (candidates.Count == 0)
            {
                return ItemCatalog[(int)(hash % (uint)ItemCatalog.Count)];
            }

            return candidates[(int)(hash % (uint)candidates.Count)];
        }

        private static BBadsShopItemDefinition PickItemForRarityAvoiding(int rarity, uint hash, HashSet<string> usedItemIds)
        {
            var fresh = new List<BBadsShopItemDefinition>();
            var fallback = new List<BBadsShopItemDefinition>();
            for (int i = 0; i < ItemCatalog.Count; i++)
            {
                BBadsShopItemDefinition item = ItemCatalog[i];
                if (item.Rarity != rarity) continue;
                fallback.Add(item);
                if (!usedItemIds.Contains(item.Id))
                    fresh.Add(item);
            }

            if (fresh.Count > 0)
                return fresh[(int)(hash % (uint)fresh.Count)];
            if (fallback.Count > 0)
                return fallback[(int)(hash % (uint)fallback.Count)];
            return ItemCatalog[(int)(hash % (uint)ItemCatalog.Count)];
        }

        private static BBadsShopItemDefinition PickItemForSynergy(BBadsSynergyTag tag, int maxRarity, uint hash, HashSet<string> usedItemIds)
        {
            var fresh = new List<BBadsShopItemDefinition>();
            var fallback = new List<BBadsShopItemDefinition>();
            for (int i = 0; i < ItemCatalog.Count; i++)
            {
                BBadsShopItemDefinition item = ItemCatalog[i];
                if (item.Rarity > maxRarity) continue;
                if (item.PrimarySynergy != tag && item.SecondarySynergy != tag) continue;
                fallback.Add(item);
                if (!usedItemIds.Contains(item.Id))
                    fresh.Add(item);
            }

            if (fresh.Count > 0)
                return fresh[(int)(hash % (uint)fresh.Count)];
            return fallback.Count > 0 ? fallback[(int)(hash % (uint)fallback.Count)] : null;
        }

        private static bool HasRareOrHigher(IReadOnlyList<BBadsShopOffer> offers)
        {
            for (int i = 0; i < offers.Count; i++)
            {
                if (TryGetShopItem(offers[i].ItemId, out BBadsShopItemDefinition def) && def.Rarity >= 2)
                    return true;
            }
            return false;
        }

        private static bool HasSynergyOffer(IReadOnlyList<BBadsShopOffer> offers, BBadsSynergyTag tag)
        {
            for (int i = 0; i < offers.Count; i++)
            {
                if (TryGetShopItem(offers[i].ItemId, out BBadsShopItemDefinition def) &&
                    (def.PrimarySynergy == tag || def.SecondarySynergy == tag))
                    return true;
            }
            return false;
        }

        private static uint MixHash(uint a, uint b, uint c, uint d)
        {
            uint h = 2166136261u;
            h = (h ^ a) * 16777619u;
            h = (h ^ b) * 16777619u;
            h = (h ^ c) * 16777619u;
            h = (h ^ d) * 16777619u;
            h ^= h >> 16;
            h *= 0x85EBCA6Bu;
            h ^= h >> 13;
            h *= 0xC2B2AE35u;
            h ^= h >> 16;
            return h;
        }

        private static string SelectEndlessBossId(int endlessDepth)
        {
            int index = ((endlessDepth / StagesPerChapter) - 1) % 3;
            switch (index)
            {
                case 0:
                    return "EnemyGiantZombieBoss";
                case 1:
                    return "EnemyFrostBear";
                default:
                    return "EnemySkeletonMage";
            }
        }

        private static IReadOnlyList<BBadsStageDefinition> BuildCampaignStages()
        {
            return new List<BBadsStageDefinition>
            {
                // Chapter 1: Alleyway Docks (Stages 1-5)
                new BBadsStageDefinition(1, 1, "Alleyway Docks", "1-1 Dockside Skirmish", 45, 3, 1.00f, 1.00f, BBadsHazardKind.None, 0.00f, 8, 0, false, string.Empty),
                new BBadsStageDefinition(2, 1, "Alleyway Docks", "1-2 Pier Ambush", 60, 3, 1.08f, 1.05f, BBadsHazardKind.None, 0.00f, 9, 0, false, string.Empty),
                new BBadsStageDefinition(3, 1, "Alleyway Docks", "1-3 Fishmarket Rush", 78, 4, 1.16f, 1.10f, BBadsHazardKind.FrenzySwarm, 0.15f, 10, 0, false, string.Empty),
                new BBadsStageDefinition(4, 1, "Alleyway Docks", "1-4 Cargo Yard Siege", 98, 4, 1.25f, 1.16f, BBadsHazardKind.IronFortification, 0.20f, 11, 0, false, string.Empty),
                new BBadsStageDefinition(5, 1, "Alleyway Docks", "1-5 Wharf Overlord", 125, 5, 1.38f, 1.24f, BBadsHazardKind.FrenzySwarm, 0.25f, 13, 8, true, "EnemyGiantZombie"),

                // Chapter 2: Frostbound Harbor (Stages 6-10)
                new BBadsStageDefinition(6, 2, "Frostbound Harbor", "2-1 Frozen Breakwater", 145, 4, 1.48f, 1.30f, BBadsHazardKind.FrostMist, 0.25f, 13, 0, false, string.Empty),
                new BBadsStageDefinition(7, 2, "Frostbound Harbor", "2-2 Glacial Pack", 168, 4, 1.58f, 1.38f, BBadsHazardKind.FrostMist, 0.30f, 14, 0, false, string.Empty),
                new BBadsStageDefinition(8, 2, "Frostbound Harbor", "2-3 Blighted Drydock", 192, 5, 1.70f, 1.46f, BBadsHazardKind.VenomSpore, 0.30f, 15, 0, false, string.Empty),
                new BBadsStageDefinition(9, 2, "Frostbound Harbor", "2-4 Icebreaker Bastion", 218, 5, 1.82f, 1.54f, BBadsHazardKind.IronFortification, 0.35f, 16, 0, false, string.Empty),
                new BBadsStageDefinition(10, 2, "Frostbound Harbor", "2-5 Frost Bear Matriarch", 250, 5, 1.96f, 1.64f, BBadsHazardKind.FrostMist, 0.40f, 18, 11, true, "EnemyFrostBear"),

                // Chapter 3: Iron Citadel (Stages 11-15)
                new BBadsStageDefinition(11, 3, "Iron Citadel", "3-1 Outer Ramparts", 268, 5, 2.08f, 1.72f, BBadsHazardKind.ThunderStorm, 0.35f, 18, 0, false, string.Empty),
                new BBadsStageDefinition(12, 3, "Iron Citadel", "3-2 Alchemical Foundry", 286, 5, 2.20f, 1.80f, BBadsHazardKind.VenomSpore, 0.40f, 19, 0, false, string.Empty),
                new BBadsStageDefinition(13, 3, "Iron Citadel", "3-3 Voltaic Spire", 304, 6, 2.32f, 1.90f, BBadsHazardKind.ThunderStorm, 0.45f, 20, 0, false, string.Empty),
                new BBadsStageDefinition(14, 3, "Iron Citadel", "3-4 Dread Guard", 322, 6, 2.45f, 2.00f, BBadsHazardKind.IronFortification, 0.50f, 21, 0, false, string.Empty),
                new BBadsStageDefinition(15, 3, "Iron Citadel", "3-5 Citadel Dreadnought", 360, 6, 2.65f, 2.15f, BBadsHazardKind.ThunderStorm, 0.55f, 24, 16, true, "EnemyGiantZombieBoss")
            }.AsReadOnly();
        }

        private static IReadOnlyList<BBadsShopItemDefinition> BuildItemCatalog()
        {
            return new List<BBadsShopItemDefinition>
            {
                // Rarity 1 (Common) - 5 items covering all 5 synergies
                new BBadsShopItemDefinition("fish_tide", "Tide Sardine", BBadsSynergyTag.TideCharge, null, 1, 3, 1, 1f, 6f, 0.12f, 0f),
                new BBadsShopItemDefinition("cat_stray", "Stray Cat", BBadsSynergyTag.FelineSwarm, null, 1, 3, 1, 5f, 10f, 0.04f, 0f),
                new BBadsShopItemDefinition("iron_crate", "Iron Crate", BBadsSynergyTag.IronBastion, null, 1, 3, 1, 2f, 18f, 0f, 3f),
                new BBadsShopItemDefinition("cat_gangster", "Gangster Cat", BBadsSynergyTag.StormVolley, BBadsSynergyTag.FelineSwarm, 1, 4, 1, 7f, 8f, 0.02f, 0f),
                new BBadsShopItemDefinition("venom_flask", "Alchemist Flask", BBadsSynergyTag.AlchemistVenom, null, 1, 3, 1, 4f, 8f, 0.05f, 1f),

                // Rarity 2 (Rare) - 5 dual/stronger items
                new BBadsShopItemDefinition("fish_koi", "Golden Koi", BBadsSynergyTag.TideCharge, BBadsSynergyTag.AlchemistVenom, 2, 5, 1, 3f, 12f, 0.20f, 1f),
                new BBadsShopItemDefinition("cat_baseball", "Baseball Cat", BBadsSynergyTag.FelineSwarm, BBadsSynergyTag.IronBastion, 2, 5, 1, 9f, 20f, 0.05f, 2f),
                new BBadsShopItemDefinition("aegis_bell", "Bastion Bell", BBadsSynergyTag.IronBastion, BBadsSynergyTag.TideCharge, 2, 5, 1, 4f, 28f, 0.08f, 5f),
                new BBadsShopItemDefinition("cat_grenade", "Grenade Cat", BBadsSynergyTag.StormVolley, BBadsSynergyTag.AlchemistVenom, 2, 6, 1, 12f, 12f, 0.04f, 0f),
                new BBadsShopItemDefinition("plague_vial", "Plague Censer", BBadsSynergyTag.AlchemistVenom, BBadsSynergyTag.TideCharge, 2, 5, 1, 8f, 14f, 0.10f, 1f),

                // Rarity 3 (Epic) - 3 high-impact items
                new BBadsShopItemDefinition("cat_rocket", "Rocket Cat", BBadsSynergyTag.StormVolley, BBadsSynergyTag.FelineSwarm, 3, 8, 2, 20f, 20f, 0.08f, 1f),
                new BBadsShopItemDefinition("citadel_bulkhead", "Citadel Bulkhead", BBadsSynergyTag.IronBastion, BBadsSynergyTag.StormVolley, 3, 8, 2, 10f, 45f, 0.05f, 9f),
                new BBadsShopItemDefinition("abyss_leviathan", "Abyssal Lanternfish", BBadsSynergyTag.TideCharge, BBadsSynergyTag.AlchemistVenom, 3, 8, 1, 11f, 24f, 0.32f, 2f),

                // Rarity 4 (Legendary) - 2 capstone items
                new BBadsShopItemDefinition("tempest_admiral", "Tempest Admiral Cat", BBadsSynergyTag.StormVolley, BBadsSynergyTag.TideCharge, 4, 11, 2, 30f, 34f, 0.26f, 4f),
                new BBadsShopItemDefinition("alchemist_sovereign", "Venom Sovereign", BBadsSynergyTag.AlchemistVenom, BBadsSynergyTag.IronBastion, 4, 11, 2, 24f, 44f, 0.18f, 7f)
            }.AsReadOnly();
        }

        private static Dictionary<string, BBadsShopItemDefinition> BuildItemLookup(IReadOnlyList<BBadsShopItemDefinition> items)
        {
            var lookup = new Dictionary<string, BBadsShopItemDefinition>(items.Count, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < items.Count; i++)
            {
                lookup.Add(items[i].Id, items[i]);
            }
            return lookup;
        }

        private static IReadOnlyList<BBadsTalentDefinition> BuildTalentCatalog()
        {
            return new List<BBadsTalentDefinition>
            {
                new BBadsTalentDefinition(BBadsTalentKind.StartingGold, "Starting Gold", "+4 starting gold per rank at the start of every run.", 5, 2, 2, 4f),
                new BBadsTalentDefinition(BBadsTalentKind.BagCapacity, "Bag Capacity", "+1 starting backpack slot capacity per rank.", 4, 3, 2, 1f),
                new BBadsTalentDefinition(BBadsTalentKind.RerollDiscount, "Reroll Discount", "-1 gold shop refresh cost per rank.", 3, 2, 2, 1f),
                new BBadsTalentDefinition(BBadsTalentKind.BaseHull, "Base Hull", "+20 max hull durability per rank.", 5, 2, 2, 20f),
                new BBadsTalentDefinition(BBadsTalentKind.ChargeRate, "Charge Rate", "+8% fish & summon charge rate per rank.", 5, 2, 2, 0.08f),
                new BBadsTalentDefinition(BBadsTalentKind.SynergyMastery, "Synergy Mastery", "+12% effectiveness for all active synergy bonuses per rank.", 5, 3, 3, 0.12f)
            }.AsReadOnly();
        }

        private static Dictionary<BBadsTalentKind, BBadsTalentDefinition> BuildTalentLookup(IReadOnlyList<BBadsTalentDefinition> talents)
        {
            var lookup = new Dictionary<BBadsTalentKind, BBadsTalentDefinition>(talents.Count);
            for (int i = 0; i < talents.Count; i++)
            {
                lookup.Add(talents[i].Kind, talents[i]);
            }
            return lookup;
        }
    }
}
