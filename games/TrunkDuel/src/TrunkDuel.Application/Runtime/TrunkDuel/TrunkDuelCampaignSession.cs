using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Extensions.GameSave;
using AwithGameFrame.Extensions.Presentation;
using AwithGameFrame.Gameplay.Effects;
using AwithGameFrame.Gameplay.Stats;
using TrunkDuel.Domain.TrunkDuel;
using JsonSerializer = AwithGameFrame.Foundation.DataPersistence.JsonSerializer;

namespace TrunkDuel.Application.TrunkDuel
{
    public sealed class TrunkDuelCampaignSaveData
    {
        public int SchemaVersion { get; set; } = TrunkDuelCampaignSession.CurrentSchemaVersion;
        public int HighestUnlockedStage { get; set; } = 1;
        public int HighestClearedStage { get; set; }
        public int HighestEndlessFloor { get; set; }
        public int Shards { get; set; }
        public int Gold { get; set; }
        public Dictionary<int, int> StageBestStars { get; set; } = new Dictionary<int, int>();
        public List<int> UnlockedHeroIds { get; set; } = new List<int>();
        public Dictionary<int, int> HeroStarLevels { get; set; } = new Dictionary<int, int>();
        public List<int> ActiveDeckHeroIds { get; set; } = new List<int>();
        public List<int> OwnedRelicIds { get; set; } = new List<int>();
        public List<int> EquippedRelicIds { get; set; } = new List<int>();
        public uint DraftSeed { get; set; } = 20261218u;
        public int DraftRound { get; set; }
        public int CurrentWinStreak { get; set; }
        public int BestWinStreak { get; set; }
    }

    public sealed class TrunkDuelEndlessMilestone
    {
        public TrunkDuelEndlessMilestone(
            int targetEndlessFloors,
            int targetStageNumber,
            int currentEndlessFloors,
            string title,
            string summary)
        {
            TargetEndlessFloors = targetEndlessFloors;
            TargetStageNumber = targetStageNumber;
            CurrentEndlessFloors = currentEndlessFloors;
            Title = title ?? string.Empty;
            Summary = summary ?? string.Empty;
        }

        public int TargetEndlessFloors { get; }
        public int TargetStageNumber { get; }
        public int CurrentEndlessFloors { get; }
        public string Title { get; }
        public string Summary { get; }
        public float Progress => TargetEndlessFloors <= 0
            ? 0f
            : Math.Max(0f, Math.Min(1f, (float)CurrentEndlessFloors / TargetEndlessFloors));
        public int RemainingFloors => Math.Max(0, TargetEndlessFloors - CurrentEndlessFloors);
    }

    public sealed class TrunkDuelHeroCombatSnapshot
    {
        public TrunkDuelHeroCombatSnapshot(
            TrunkDuelHeroSpec hero,
            int starLevel,
            StatCollection stats,
            StatusEffectContainer statusEffects)
        {
            Hero = hero ?? throw new ArgumentNullException(nameof(hero));
            StarLevel = starLevel;
            Stats = stats ?? throw new ArgumentNullException(nameof(stats));
            StatusEffects = statusEffects ?? throw new ArgumentNullException(nameof(statusEffects));
            ActiveStatuses = statusEffects.GetAll();
        }

        public TrunkDuelHeroSpec Hero { get; }
        public int StarLevel { get; }
        public StatCollection Stats { get; }
        public StatusEffectContainer StatusEffects { get; }
        public IReadOnlyList<ActiveStatusEffect> ActiveStatuses { get; }

        public float EffectiveHealth => Stats.GetValue(TrunkDuelStatKeys.MaxHealth);
        public float EffectiveDamage => Stats.GetValue(TrunkDuelStatKeys.AttackDamage);
        public float EffectiveAttackSpeed => Stats.GetValue(TrunkDuelStatKeys.AttackSpeed);
        public float EffectiveRange => Stats.GetValue(TrunkDuelStatKeys.AttackRange);
        public float EffectiveArmor => Stats.GetValue(TrunkDuelStatKeys.Armor);
        public float EffectiveSkillPower => Stats.GetValue(TrunkDuelStatKeys.SkillPower);
        public float EffectiveCritChance => Stats.GetValue(TrunkDuelStatKeys.CritChance);

        public int CombatPower
        {
            get
            {
                double dps = EffectiveDamage * EffectiveAttackSpeed * (1.0d + (EffectiveCritChance * 0.55d));
                double skillFactor = (EffectiveSkillPower / 100.0d) * EffectiveDamage * 0.45d;
                double durability = (EffectiveHealth * 0.24d) + (EffectiveArmor * 1.9d);
                return Math.Max(1, (int)Math.Round(durability + (dps * 1.65d) + skillFactor));
            }
        }
    }

    public sealed class TrunkDuelStageClearResult
    {
        public TrunkDuelStageClearResult(
            TrunkDuelStageSpec stage,
            bool victory,
            int starsEarned,
            int bestStars,
            int shardsGranted,
            bool firstClear,
            bool chapterJustCleared,
            bool endlessJustUnlocked,
            int remainingLife,
            int battleDurationSeconds,
            bool isAscensionBoss = false,
            int bonusGoldGranted = 0)
        {
            Stage = stage ?? throw new ArgumentNullException(nameof(stage));
            Victory = victory;
            StarsEarned = starsEarned;
            BestStars = bestStars;
            ShardsGranted = shardsGranted;
            FirstClear = firstClear;
            ChapterJustCleared = chapterJustCleared;
            EndlessJustUnlocked = endlessJustUnlocked;
            RemainingLife = remainingLife;
            BattleDurationSeconds = battleDurationSeconds;
            IsAscensionBoss = isAscensionBoss;
            BonusGoldGranted = bonusGoldGranted;
        }

        public TrunkDuelStageSpec Stage { get; }
        public bool Victory { get; }
        public int StarsEarned { get; }
        public int BestStars { get; }
        public int ShardsGranted { get; }
        public bool FirstClear { get; }
        public bool ChapterJustCleared { get; }
        public bool EndlessJustUnlocked { get; }
        public int RemainingLife { get; }
        public int BattleDurationSeconds { get; }
        public bool IsAscensionBoss { get; }
        public int BonusGoldGranted { get; }
    }

    public sealed class TrunkDuelCampaignSession
    {
        public const int CurrentSchemaVersion = 1;
        public const int MaxHeroStarLevel = 3;
        public const int DefaultSaveSlot = 0;
        public const int AscensionBossFloorInterval = 5;
        public const int AscensionBossBaseBonusGold = 50;
        public const int AscensionBossTierBonusGoldStep = 25;

        private static readonly JsonSerializer Serializer = new JsonSerializer();

        private readonly VersionedSaveService<TrunkDuelCampaignSaveData> saveService;
        private readonly int slotIndex;
        private readonly TrunkDuelCampaignSaveData data;
        private readonly List<TrunkDuelRelicSpec> currentDraftChoices = new List<TrunkDuelRelicSpec>();
        private TrunkDuelSynergyEvaluation cachedSynergies;

        private TrunkDuelCampaignSession(
            VersionedSaveService<TrunkDuelCampaignSaveData> saveService,
            int slotIndex,
            TrunkDuelCampaignSaveData data)
        {
            this.saveService = saveService;
            this.slotIndex = slotIndex;
            this.data = data ?? throw new ArgumentNullException(nameof(data));
            Notifications = new NotificationQueue(maxPending: 24);
            NormalizeState();
            cachedSynergies = TrunkDuelExtendedCatalog.EvaluateSynergies(this.data.ActiveDeckHeroIds);
        }

        public NotificationQueue Notifications { get; }
        public bool HasPersistence => saveService != null;
        public int HighestUnlockedStage => data.HighestUnlockedStage;
        public int HighestClearedStage => data.HighestClearedStage;
        public int HighestEndlessFloor => data.HighestEndlessFloor;
        public int CurrentWinStreak => data.CurrentWinStreak;
        public int BestWinStreak => data.BestWinStreak;
        public bool IsEndlessUnlocked => data.HighestClearedStage >= TrunkDuelExtendedCatalog.CampaignStageCount;
        public int Shards => data.Shards;
        public int Gold => data.Gold;
        public uint DraftSeed => data.DraftSeed;
        public int DraftRound => data.DraftRound;
        public IReadOnlyList<int> UnlockedHeroIds => data.UnlockedHeroIds.AsReadOnly();
        public IReadOnlyList<int> ActiveDeckHeroIds => data.ActiveDeckHeroIds.AsReadOnly();
        public IReadOnlyList<int> OwnedRelicIds => data.OwnedRelicIds.AsReadOnly();
        public IReadOnlyList<int> EquippedRelicIds => data.EquippedRelicIds.AsReadOnly();
        public IReadOnlyList<TrunkDuelRelicSpec> CurrentDraftChoices => currentDraftChoices.AsReadOnly();
        public bool HasPendingRelicDraft => currentDraftChoices.Count > 0;
        public TrunkDuelSynergyEvaluation ActiveSynergies => cachedSynergies;

        public int TotalStars
        {
            get
            {
                int total = 0;
                foreach (KeyValuePair<int, int> pair in data.StageBestStars)
                {
                    if (pair.Key >= 1 && pair.Key <= TrunkDuelExtendedCatalog.CampaignStageCount)
                    {
                        total += pair.Value;
                    }
                }

                return total;
            }
        }

        public static TrunkDuelCampaignSession CreateInMemory(uint initialDraftSeed = 20261218u)
        {
            TrunkDuelCampaignSaveData fresh = CreateFreshSave(initialDraftSeed);
            return new TrunkDuelCampaignSession(null, DefaultSaveSlot, fresh);
        }

        public static async Task<TrunkDuelCampaignSession> LoadOrCreateAsync(
            string saveDirectory,
            int slotIndex = DefaultSaveSlot,
            uint initialDraftSeed = 20261218u,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(saveDirectory))
            {
                throw new ArgumentException("A save directory is required.", nameof(saveDirectory));
            }

            var service = new VersionedSaveService<TrunkDuelCampaignSaveData>(
                saveDirectory,
                Serializer,
                CurrentSchemaVersion,
                migrations: null,
                maxSlots: 4);

            SaveLoadResult<TrunkDuelCampaignSaveData> loaded =
                await service.LoadAsync(slotIndex, cancellationToken).ConfigureAwait(false);

            TrunkDuelCampaignSaveData state = loaded.Status == SaveLoadStatus.NotFound || loaded.Data == null
                ? CreateFreshSave(initialDraftSeed)
                : loaded.Data;

            return new TrunkDuelCampaignSession(service, slotIndex, state);
        }

        public async Task<SaveMetadata> SaveAsync(CancellationToken cancellationToken = default)
        {
            if (saveService == null)
            {
                return null;
            }

            string summary = string.Format(
                CultureInfo.InvariantCulture,
                "Stage {0} | Stars {1} | Endless {2}",
                data.HighestClearedStage,
                TotalStars,
                data.HighestEndlessFloor);

            return await saveService.SaveAsync(slotIndex, data, summary, cancellationToken).ConfigureAwait(false);
        }

        public void TickNotifications(double deltaSeconds)
        {
            Notifications.Tick(deltaSeconds);
        }

        public int GetBestStars(int stageNumber)
        {
            return data.StageBestStars.TryGetValue(stageNumber, out int stars) ? stars : 0;
        }

        public bool IsStageUnlocked(int stageNumber)
        {
            if (stageNumber <= 0)
            {
                return false;
            }

            if (stageNumber <= TrunkDuelExtendedCatalog.CampaignStageCount)
            {
                return stageNumber <= data.HighestUnlockedStage;
            }

            if (!IsEndlessUnlocked)
            {
                return false;
            }

            int nextEndlessFloor = Math.Max(TrunkDuelExtendedCatalog.EndlessStartFloor, data.HighestEndlessFloor + 1);
            return stageNumber <= nextEndlessFloor;
        }

        public bool IsHeroUnlocked(int heroId)
        {
            return data.UnlockedHeroIds.Contains(heroId);
        }

        public int GetHeroStarLevel(int heroId)
        {
            if (data.HeroStarLevels.TryGetValue(heroId, out int stars))
            {
                return Math.Max(1, Math.Min(MaxHeroStarLevel, stars));
            }

            return 1;
        }

        public bool CanUnlockHero(int heroId, out string reason)
        {
            if (!TrunkDuelExtendedCatalog.TryGetHero(heroId, out TrunkDuelHeroSpec hero))
            {
                reason = "Unknown hero.";
                return false;
            }

            if (data.UnlockedHeroIds.Contains(heroId))
            {
                reason = "Hero is already unlocked.";
                return false;
            }

            int requiredClearedStages = Math.Max(0, (hero.UnlockChapterRequirement - 1) * TrunkDuelExtendedCatalog.StagesPerChapter);
            bool chapterReached = data.HighestClearedStage >= requiredClearedStages;
            if (!chapterReached)
            {
                reason = string.Format(
                    CultureInfo.InvariantCulture,
                    "Clear Chapter {0} first (Stage {1}).",
                    hero.UnlockChapterRequirement - 1,
                    requiredClearedStages);
                return false;
            }

            if (TotalStars >= hero.UnlockStarRequirement)
            {
                reason = string.Format(
                    CultureInfo.InvariantCulture,
                    "Milestone ready ({0} stars).",
                    hero.UnlockStarRequirement);
                return true;
            }

            if (data.Shards >= hero.UnlockShardCost)
            {
                reason = string.Format(
                    CultureInfo.InvariantCulture,
                    "Unlock for {0} shards.",
                    hero.UnlockShardCost);
                return true;
            }

            reason = string.Format(
                CultureInfo.InvariantCulture,
                "Need {0} stars or {1} shards.",
                hero.UnlockStarRequirement,
                hero.UnlockShardCost);
            return false;
        }

        public bool TryUnlockHero(int heroId, out string reason)
        {
            if (!CanUnlockHero(heroId, out reason))
            {
                return false;
            }

            TrunkDuelHeroSpec hero = TrunkDuelExtendedCatalog.GetHero(heroId);
            bool freeMilestone = TotalStars >= hero.UnlockStarRequirement;
            if (!freeMilestone)
            {
                data.Shards -= hero.UnlockShardCost;
            }

            data.UnlockedHeroIds.Add(heroId);
            data.UnlockedHeroIds.Sort();
            if (!data.HeroStarLevels.ContainsKey(heroId))
            {
                data.HeroStarLevels[heroId] = 1;
            }

            string unlockMethod = freeMilestone
                ? "Campaign milestone reached"
                : string.Format(CultureInfo.InvariantCulture, "Spent {0} shards", hero.UnlockShardCost);

            Notifications.Enqueue(new NotificationMessage(
                "Hero Unlocked: " + hero.Name,
                string.Format(CultureInfo.InvariantCulture, "{0} {1} · {2}", hero.Faction, hero.HeroClass, unlockMethod),
                NotificationSeverity.Success,
                durationSeconds: 3.0d,
                dedupKey: "unlock_hero_" + heroId.ToString(CultureInfo.InvariantCulture)));

            reason = "Unlocked " + hero.Name + ".";
            return true;
        }

        public bool TryPromoteHeroStar(int heroId, int shardCost = 20)
        {
            if (shardCost < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(shardCost));
            }

            if (!data.UnlockedHeroIds.Contains(heroId))
            {
                return false;
            }

            int current = GetHeroStarLevel(heroId);
            if (current >= MaxHeroStarLevel || data.Shards < shardCost)
            {
                return false;
            }

            data.Shards -= shardCost;
            int nextStar = current + 1;
            data.HeroStarLevels[heroId] = nextStar;
            TrunkDuelHeroSpec hero = TrunkDuelExtendedCatalog.GetHero(heroId);

            Notifications.Enqueue(new NotificationMessage(
                string.Format(CultureInfo.InvariantCulture, "{0} Promoted to {1}-Star", hero.Name, nextStar),
                string.Format(CultureInfo.InvariantCulture, "Combat scaling x{0:0.00}", hero.GetStarMultiplier(nextStar)),
                NotificationSeverity.Success,
                durationSeconds: 2.8d));

            return true;
        }

        public bool TrySetActiveDeck(IReadOnlyList<int> heroIds, out string reason)
        {
            if (heroIds == null || heroIds.Count == 0)
            {
                reason = "Active deck must contain at least 1 hero.";
                return false;
            }

            if (heroIds.Count > TrunkDuelExtendedCatalog.MaxActiveDeckSize)
            {
                reason = string.Format(
                    CultureInfo.InvariantCulture,
                    "Active deck cannot exceed {0} heroes.",
                    TrunkDuelExtendedCatalog.MaxActiveDeckSize);
                return false;
            }

            var seen = new HashSet<int>();
            var nextDeck = new List<int>(heroIds.Count);
            for (int i = 0; i < heroIds.Count; i++)
            {
                int id = heroIds[i];
                if (!seen.Add(id))
                {
                    reason = "Active deck cannot contain duplicate heroes.";
                    return false;
                }

                if (!data.UnlockedHeroIds.Contains(id))
                {
                    reason = "All deck heroes must be unlocked first.";
                    return false;
                }

                nextDeck.Add(id);
            }

            var previousTierKeys = CaptureTriggeredSynergyKeys(cachedSynergies);
            data.ActiveDeckHeroIds.Clear();
            data.ActiveDeckHeroIds.AddRange(nextDeck);
            cachedSynergies = TrunkDuelExtendedCatalog.EvaluateSynergies(data.ActiveDeckHeroIds);
            EmitNewlyActivatedSynergyNotifications(previousTierKeys, cachedSynergies);

            reason = string.Empty;
            return true;
        }

        public bool TryToggleHeroInDeck(int heroId, out string reason)
        {
            if (!data.UnlockedHeroIds.Contains(heroId))
            {
                reason = "Unlock this hero before deploying to the deck.";
                return false;
            }

            var updated = new List<int>(data.ActiveDeckHeroIds);
            int existingIndex = updated.IndexOf(heroId);
            if (existingIndex >= 0)
            {
                if (updated.Count <= 1)
                {
                    reason = "Keep at least 1 hero in your active deck.";
                    return false;
                }

                updated.RemoveAt(existingIndex);
                return TrySetActiveDeck(updated, out reason);
            }

            if (updated.Count >= TrunkDuelExtendedCatalog.MaxActiveDeckSize)
            {
                reason = string.Format(
                    CultureInfo.InvariantCulture,
                    "Deck is full ({0}/{0}). Remove a hero first.",
                    TrunkDuelExtendedCatalog.MaxActiveDeckSize);
                return false;
            }

            updated.Add(heroId);
            return TrySetActiveDeck(updated, out reason);
        }

        public bool TryApplyBestSynergyDeck(TrunkDuelFaction? preferredFaction, out string summary)
        {
            if (preferredFaction.HasValue && !Enum.IsDefined(typeof(TrunkDuelFaction), preferredFaction.Value))
            {
                throw new ArgumentOutOfRangeException(nameof(preferredFaction));
            }

            int unlockedCount = data.UnlockedHeroIds.Count;
            if (unlockedCount == 0)
            {
                summary = "No unlocked heroes available.";
                return false;
            }

            int targetSize = Math.Min(TrunkDuelExtendedCatalog.MaxActiveDeckSize, unlockedCount);
            var candidates = new TrunkDuelHeroSpec[unlockedCount];
            var candidateStars = new int[unlockedCount];
            for (int i = 0; i < unlockedCount; i++)
            {
                int id = data.UnlockedHeroIds[i];
                candidates[i] = TrunkDuelExtendedCatalog.GetHero(id);
                candidateStars[i] = GetHeroStarLevel(id);
            }

            var currentIndices = new int[targetSize];
            var factionCounts = new int[4];
            var classCounts = new int[4];
            int bestScore = int.MinValue;
            int bestStars = int.MinValue;
            var tiedDecks = new List<int[]>();

            SearchBestSynergySubsets(
                candidates,
                candidateStars,
                targetSize,
                preferredFaction,
                startIndex: 0,
                depth: 0,
                currentStars: 0,
                currentIndices,
                factionCounts,
                classCounts,
                ref bestScore,
                ref bestStars,
                tiedDecks);

            if (tiedDecks.Count == 0)
            {
                summary = "Unable to build a valid squad.";
                return false;
            }

            int[] bestDeck = tiedDecks[0];
            if (tiedDecks.Count > 1)
            {
                int bestPower = int.MinValue;
                for (int i = 0; i < tiedDecks.Count; i++)
                {
                    int[] deck = tiedDecks[i];
                    TrunkDuelSynergyEvaluation eval = TrunkDuelExtendedCatalog.EvaluateSynergies(deck);
                    int power = ComputeDeckPowerForSynergies(deck, eval);
                    if (power > bestPower)
                    {
                        bestPower = power;
                        bestDeck = deck;
                    }
                }
            }

            if (!TrySetActiveDeck(bestDeck, out string reason))
            {
                summary = reason;
                return false;
            }

            int activeSynergyCount = cachedSynergies.TriggeredSynergies.Count;
            int finalPower = ComputeActiveDeckPower();
            string synergyWord = activeSynergyCount == 1 ? "synergy" : "synergies";
            summary = string.Format(
                CultureInfo.InvariantCulture,
                "Applied {0}-hero squad ({1} {2} · Power {3})",
                bestDeck.Length,
                activeSynergyCount,
                synergyWord,
                finalPower);

            Notifications.Enqueue(new NotificationMessage(
                "Best Synergy Squad Applied",
                summary,
                NotificationSeverity.Success,
                durationSeconds: 2.6d,
                dedupKey: "auto_build_squad"));

            return true;
        }

        private static void SearchBestSynergySubsets(
            TrunkDuelHeroSpec[] candidates,
            int[] candidateStars,
            int targetSize,
            TrunkDuelFaction? preferredFaction,
            int startIndex,
            int depth,
            int currentStars,
            int[] currentIndices,
            int[] factionCounts,
            int[] classCounts,
            ref int bestScore,
            ref int bestStars,
            List<int[]> tiedDecks)
        {
            if (depth == targetSize)
            {
                int score = ScoreSynergyCounts(factionCounts, classCounts, preferredFaction);
                if (score < bestScore)
                {
                    return;
                }

                if (score > bestScore || currentStars > bestStars)
                {
                    bestScore = score;
                    bestStars = currentStars;
                    tiedDecks.Clear();
                }
                else if (currentStars < bestStars)
                {
                    return;
                }

                var deck = new int[targetSize];
                for (int i = 0; i < targetSize; i++)
                {
                    deck[i] = candidates[currentIndices[i]].Id;
                }

                tiedDecks.Add(deck);
                return;
            }

            int remainingNeeded = targetSize - depth;
            int limit = candidates.Length - remainingNeeded;
            for (int i = startIndex; i <= limit; i++)
            {
                TrunkDuelHeroSpec hero = candidates[i];
                int f = (int)hero.Faction;
                int c = (int)hero.HeroClass;
                currentIndices[depth] = i;
                factionCounts[f]++;
                classCounts[c]++;

                SearchBestSynergySubsets(
                    candidates,
                    candidateStars,
                    targetSize,
                    preferredFaction,
                    i + 1,
                    depth + 1,
                    currentStars + candidateStars[i],
                    currentIndices,
                    factionCounts,
                    classCounts,
                    ref bestScore,
                    ref bestStars,
                    tiedDecks);

                factionCounts[f]--;
                classCounts[c]--;
            }
        }

        private static int ScoreSynergyCounts(int[] factionCounts, int[] classCounts, TrunkDuelFaction? preferredFaction)
        {
            int score = 0;
            for (int i = 0; i < factionCounts.Length; i++)
            {
                int count = factionCounts[i];
                if (count >= 4)
                {
                    score += 130;
                }
                else if (count >= 2)
                {
                    score += 30;
                }
            }

            for (int i = 0; i < classCounts.Length; i++)
            {
                int count = classCounts[i];
                if (count >= 4)
                {
                    score += 130;
                }
                else if (count >= 2)
                {
                    score += 30;
                }
            }

            if (preferredFaction.HasValue)
            {
                int prefCount = factionCounts[(int)preferredFaction.Value];
                if (prefCount >= 4)
                {
                    score += 140;
                }
                else if (prefCount >= 2)
                {
                    score += 60;
                }
                else if (prefCount == 1)
                {
                    score += 20;
                }
            }

            return score;
        }

        public IReadOnlyList<TrunkDuelRelicSpec> RollRelicDraftChoices(int count = 3)
        {
            IReadOnlyList<TrunkDuelRelicSpec> rolled = TrunkDuelExtendedCatalog.DraftRelics(
                data.DraftSeed,
                data.DraftRound,
                data.EquippedRelicIds,
                count);

            currentDraftChoices.Clear();
            for (int i = 0; i < rolled.Count; i++)
            {
                currentDraftChoices.Add(rolled[i]);
            }

            return currentDraftChoices.AsReadOnly();
        }

        public bool TryPickDraftRelic(int relicId, out TrunkDuelRelicSpec picked)
        {
            picked = null;
            for (int i = 0; i < currentDraftChoices.Count; i++)
            {
                if (currentDraftChoices[i].Id == relicId)
                {
                    picked = currentDraftChoices[i];
                    break;
                }
            }

            if (picked == null)
            {
                return false;
            }

            if (!data.OwnedRelicIds.Contains(picked.Id))
            {
                data.OwnedRelicIds.Add(picked.Id);
                data.OwnedRelicIds.Sort();
            }

            if (!data.EquippedRelicIds.Contains(picked.Id))
            {
                data.EquippedRelicIds.Add(picked.Id);
            }

            data.DraftRound += 1;
            currentDraftChoices.Clear();

            Notifications.Enqueue(new NotificationMessage(
                "Relic Drafted: " + picked.Name,
                string.Format(CultureInfo.InvariantCulture, "[{0}] {1}", picked.Rarity, picked.Description),
                picked.Rarity == TrunkDuelRelicRarity.Mythic ? NotificationSeverity.Success : NotificationSeverity.Info,
                durationSeconds: 3.0d,
                dedupKey: "draft_relic_" + picked.Id.ToString(CultureInfo.InvariantCulture)));

            return true;
        }

        public void ClearEquippedRelics()
        {
            data.EquippedRelicIds.Clear();
            currentDraftChoices.Clear();
        }

        public void GrantShards(int amount, string reason = null)
        {
            if (amount <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(amount));
            }

            data.Shards = checked(data.Shards + amount);
            if (!string.IsNullOrWhiteSpace(reason))
            {
                Notifications.Enqueue(new NotificationMessage(
                    string.Format(CultureInfo.InvariantCulture, "+{0} Shards", amount),
                    reason,
                    NotificationSeverity.Info,
                    durationSeconds: 2.2d));
            }
        }

        public TrunkDuelHeroCombatSnapshot ComputeHeroCombatSnapshot(
            int heroId,
            IReadOnlyList<TrunkDuelBattleStatusSpec> extraBattleStatuses = null,
            double simulateElapsedSeconds = 0d)
        {
            return ComputeHeroCombatSnapshotCore(heroId, cachedSynergies, extraBattleStatuses, simulateElapsedSeconds);
        }

        internal TrunkDuelHeroCombatSnapshot ComputeCampaignCombatSnapshot(
            int heroId, TrunkDuelSynergyEvaluation synergies, TrunkDuelRelicSpec draftRelic) =>
            ComputeHeroCombatSnapshotCore(heroId, synergies, null, 0d, draftRelic);

        private TrunkDuelHeroCombatSnapshot ComputeHeroCombatSnapshotCore(
            int heroId,
            TrunkDuelSynergyEvaluation synergies,
            IReadOnlyList<TrunkDuelBattleStatusSpec> extraBattleStatuses,
            double simulateElapsedSeconds,
            TrunkDuelRelicSpec draftRelic = null)
        {
            TrunkDuelHeroSpec hero = TrunkDuelExtendedCatalog.GetHero(heroId);
            int starLevel = GetHeroStarLevel(heroId);

            var stats = new StatCollection();
            stats.SetBase(TrunkDuelStatKeys.MaxHealth, hero.BaseHealth, minValue: 1f);
            stats.SetBase(TrunkDuelStatKeys.AttackDamage, hero.BaseDamage, minValue: 1f);
            stats.SetBase(TrunkDuelStatKeys.AttackSpeed, hero.BaseAttackSpeed, minValue: 0.25f, maxValue: 5.0f);
            stats.SetBase(TrunkDuelStatKeys.AttackRange, hero.BaseRange, minValue: 1f, maxValue: 8f);
            stats.SetBase(TrunkDuelStatKeys.Armor, hero.BaseArmor, minValue: 0f);
            stats.SetBase(TrunkDuelStatKeys.SkillPower, 100f, minValue: 10f);
            stats.SetBase(TrunkDuelStatKeys.CritChance, 0.05f, minValue: 0f, maxValue: 1f);

            float starScaleDelta = hero.GetStarMultiplier(starLevel) - 1f;
            if (starScaleDelta > 0f)
            {
                stats.AddOrReplaceModifier(new StatModifier("star_hp", TrunkDuelStatKeys.MaxHealth, StatModifierMode.PercentMultiply, starScaleDelta, "star_tier"));
                stats.AddOrReplaceModifier(new StatModifier("star_dmg", TrunkDuelStatKeys.AttackDamage, StatModifierMode.PercentMultiply, starScaleDelta, "star_tier"));
                stats.AddOrReplaceModifier(new StatModifier("star_armor", TrunkDuelStatKeys.Armor, StatModifierMode.PercentMultiply, starScaleDelta * 0.5f, "star_tier"));
            }

            for (int i = 0; i < synergies.CombinedStatBonuses.Count; i++)
            {
                stats.AddOrReplaceModifier(ToStatModifier(synergies.CombinedStatBonuses[i]));
            }

            var statuses = new StatusEffectContainer(stats);
            for (int i = 0; i < synergies.BattleStartStatuses.Count; i++)
            {
                statuses.Apply(ToStatusEffectSpec(synergies.BattleStartStatuses[i]), stacks: 1, sourceId: "synergy");
            }

            for (int i = 0; i < data.EquippedRelicIds.Count; i++)
            {
                if (!TrunkDuelExtendedCatalog.TryGetRelic(data.EquippedRelicIds[i], out TrunkDuelRelicSpec relic))
                {
                    continue;
                }

                ApplyRelic(relic);
            }

            if (draftRelic != null && !data.EquippedRelicIds.Contains(draftRelic.Id)) ApplyRelic(draftRelic);

            if (extraBattleStatuses != null)
            {
                for (int i = 0; i < extraBattleStatuses.Count; i++)
                {
                    if (extraBattleStatuses[i] != null)
                    {
                        statuses.Apply(ToStatusEffectSpec(extraBattleStatuses[i]), stacks: 1, sourceId: "battle");
                    }
                }
            }

            if (simulateElapsedSeconds > 0d)
            {
                statuses.Tick(simulateElapsedSeconds);
            }

            return new TrunkDuelHeroCombatSnapshot(hero, starLevel, stats, statuses);

            void ApplyRelic(TrunkDuelRelicSpec relic)
            {
                foreach (TrunkDuelStatBonus bonus in relic.StatBonuses)
                    stats.AddOrReplaceModifier(ToStatModifier(bonus));
                if (relic.BattleStartStatus != null)
                    statuses.Apply(ToStatusEffectSpec(relic.BattleStartStatus), stacks: 1,
                        sourceId: "relic:" + relic.Id.ToString(CultureInfo.InvariantCulture));
            }
        }

        private int ComputeDeckPowerForSynergies(IReadOnlyList<int> heroIds, TrunkDuelSynergyEvaluation synergies)
        {
            int total = 0;
            for (int i = 0; i < heroIds.Count; i++)
            {
                total += ComputeHeroCombatSnapshotCore(heroIds[i], synergies, null, 0d).CombatPower;
            }

            return total;
        }

        public int ComputeActiveDeckPower()
        {
            int total = 0;
            for (int i = 0; i < data.ActiveDeckHeroIds.Count; i++)
            {
                total += ComputeHeroCombatSnapshot(data.ActiveDeckHeroIds[i]).CombatPower;
            }

            return total;
        }

        public int PreviewRelicPowerDelta(int relicId)
        {
            if (!TrunkDuelExtendedCatalog.TryGetRelic(relicId, out TrunkDuelRelicSpec relic))
            {
                return 0;
            }

            if (data.EquippedRelicIds.Contains(relicId))
            {
                return 0;
            }

            int baseline = ComputeActiveDeckPower();
            int projected = 0;
            for (int i = 0; i < data.ActiveDeckHeroIds.Count; i++)
            {
                TrunkDuelHeroCombatSnapshot snap = ComputeHeroCombatSnapshot(data.ActiveDeckHeroIds[i]);
                for (int b = 0; b < relic.StatBonuses.Count; b++)
                {
                    snap.Stats.AddOrReplaceModifier(ToStatModifier(relic.StatBonuses[b]));
                }

                if (relic.BattleStartStatus != null)
                {
                    snap.StatusEffects.Apply(
                        ToStatusEffectSpec(relic.BattleStartStatus),
                        stacks: 1,
                        sourceId: "preview_relic:" + relic.Id.ToString(CultureInfo.InvariantCulture));
                }

                projected += snap.CombatPower;
            }

            return projected - baseline;
        }

        public static string FormatRelicStatPreview(TrunkDuelRelicSpec relic)
        {
            if (relic == null)
            {
                return string.Empty;
            }

            var parts = new List<string>(4);
            for (int i = 0; i < relic.StatBonuses.Count; i++)
            {
                parts.Add(FormatStatBonusToken(relic.StatBonuses[i]));
            }

            if (relic.BattleStartStatus != null)
            {
                string duration = relic.BattleStartStatus.DurationSeconds > 0d
                    ? string.Format(CultureInfo.InvariantCulture, " ({0:0}s)", relic.BattleStartStatus.DurationSeconds)
                    : " (Perm)";
                parts.Add(relic.BattleStartStatus.DisplayName + duration);
            }

            return string.Join(" · ", parts);
        }

        private static string FormatStatBonusToken(TrunkDuelStatBonus bonus)
        {
            string label = bonus.StatKey switch
            {
                TrunkDuelStatKeys.MaxHealth => "HP",
                TrunkDuelStatKeys.AttackDamage => "ATK",
                TrunkDuelStatKeys.AttackSpeed => "ASPD",
                TrunkDuelStatKeys.AttackRange => "RNG",
                TrunkDuelStatKeys.SkillPower => "SKILL",
                TrunkDuelStatKeys.Armor => "ARM",
                TrunkDuelStatKeys.CritChance => "CRIT",
                _ => bonus.StatKey
            };

            if (bonus.StatKey == TrunkDuelStatKeys.CritChance && bonus.Mode == TrunkDuelStatModMode.Flat)
            {
                return string.Format(CultureInfo.InvariantCulture, "+{0:0}% {1}", bonus.Value * 100f, label);
            }

            if (bonus.Mode == TrunkDuelStatModMode.PercentAdd)
            {
                return string.Format(CultureInfo.InvariantCulture, "+{0:0}% {1}", bonus.Value * 100f, label);
            }

            if (bonus.Mode == TrunkDuelStatModMode.PercentMultiply)
            {
                return string.Format(CultureInfo.InvariantCulture, "x{0:0.00} {1}", 1f + bonus.Value, label);
            }

            return string.Format(CultureInfo.InvariantCulture, "+{0:0} {1}", bonus.Value, label);
        }

        public static bool IsEndlessAscensionBossFloor(int stageNumber)
        {
            return stageNumber >= TrunkDuelExtendedCatalog.EndlessStartFloor &&
                   (stageNumber % AscensionBossFloorInterval == 0);
        }

        public static bool IsAscensionBossStage(TrunkDuelStageSpec stage)
        {
            return stage != null && stage.IsEndless && IsEndlessAscensionBossFloor(stage.StageNumber);
        }

        public static bool IsBossEncounter(TrunkDuelStageSpec stage)
        {
            if (stage == null)
            {
                return false;
            }

            return stage.IsEndless
                ? IsEndlessAscensionBossFloor(stage.StageNumber)
                : stage.IsChapterBoss;
        }

        public static int GetAscensionBossBonusGold(int stageNumber)
        {
            if (!IsEndlessAscensionBossFloor(stageNumber))
            {
                return 0;
            }

            int bossTier = Math.Max(1, (stageNumber - TrunkDuelExtendedCatalog.CampaignStageCount + 1) / AscensionBossFloorInterval);
            return AscensionBossBaseBonusGold + ((bossTier - 1) * AscensionBossTierBonusGoldStep);
        }

        public static string FormatNextStageLabel(TrunkDuelStageSpec nextStage)
        {
            if (nextStage == null)
            {
                return string.Empty;
            }

            return nextStage.IsEndless
                ? string.Format(CultureInfo.InvariantCulture, "Next: Endless F{0}", nextStage.StageNumber)
                : string.Format(CultureInfo.InvariantCulture, "Next: Ch.{0}", nextStage.StageCode);
        }

        public bool TryGetNextStage(int currentStageNumber, out TrunkDuelStageSpec nextStage)
        {
            nextStage = null;
            if (currentStageNumber <= 0)
            {
                return false;
            }

            int candidate = currentStageNumber + 1;
            if (!IsStageUnlocked(candidate))
            {
                return false;
            }

            nextStage = TrunkDuelExtendedCatalog.GetStage(candidate);
            return true;
        }

        public TrunkDuelCampaignBattle StartBattle(int stageNumber, DuelRules layout)
        {
            if (layout == null) throw new ArgumentNullException(nameof(layout));
            TrunkDuelStageSpec stage = TrunkDuelExtendedCatalog.GetStage(stageNumber);
            if (!IsStageUnlocked(stageNumber))
            {
                throw new InvalidOperationException("Stage " + stage.StageCode + " is locked.");
            }

            return new TrunkDuelCampaignBattle(this, stage, layout);
        }

        public TrunkDuelEndlessMilestone GetNextEndlessMilestone()
        {
            int clearedEndless = Math.Max(0, data.HighestEndlessFloor - TrunkDuelExtendedCatalog.CampaignStageCount);
            int targetEndless = ((clearedEndless / 5) + 1) * 5;
            int targetStage = TrunkDuelExtendedCatalog.CampaignStageCount + targetEndless;
            string title = targetEndless switch
            {
                5 => "Ascension Vanguard",
                10 => "Spire Conqueror",
                15 => "Eclipse Sovereign",
                20 => "Eternal Grandmaster",
                _ => string.Format(CultureInfo.InvariantCulture, "Mythic Ascendant ({0})", targetEndless)
            };

            string summary = string.Format(
                CultureInfo.InvariantCulture,
                "Next Milestone: {0} ({1}/{2} Endless Floors · E-{3})",
                title,
                clearedEndless,
                targetEndless,
                targetStage);

            return new TrunkDuelEndlessMilestone(
                targetEndless,
                targetStage,
                clearedEndless,
                title,
                summary);
        }

        public string EvaluateSynergyRecommendation(out int recommendedHeroId)
        {
            recommendedHeroId = 0;
            IReadOnlyList<TrunkDuelHeroSpec> allHeroes = TrunkDuelExtendedCatalog.Heroes;
            TrunkDuelSynergyEvaluation baseline = cachedSynergies;
            bool hasOpenSlot = data.ActiveDeckHeroIds.Count < TrunkDuelExtendedCatalog.MaxActiveDeckSize;

            TrunkDuelHeroSpec bestHero = null;
            int bestRemovedHeroId = 0;
            int bestAvailability = -1;
            int bestNetGain = 0;
            int bestNew4pc = 0;
            int bestNew2pc = 0;
            List<string> bestTierTitles = null;

            for (int i = 0; i < allHeroes.Count; i++)
            {
                TrunkDuelHeroSpec candidate = allHeroes[i];
                if (data.ActiveDeckHeroIds.Contains(candidate.Id))
                {
                    continue;
                }

                int availability = data.UnlockedHeroIds.Contains(candidate.Id)
                    ? 2
                    : CanUnlockHero(candidate.Id, out _) ? 1 : 0;

                int localRemovedId = 0;
                int localNetGain = 0;
                int localNew4pc = 0;
                int localNew2pc = 0;
                List<string> localTitles = null;

                if (hasOpenSlot)
                {
                    var trial = new List<int>(data.ActiveDeckHeroIds.Count + 1);
                    trial.AddRange(data.ActiveDeckHeroIds);
                    trial.Add(candidate.Id);
                    TrunkDuelSynergyEvaluation eval = TrunkDuelExtendedCatalog.EvaluateSynergies(trial);
                    CompareSynergyEvaluations(baseline, eval, out localNetGain, out localNew4pc, out localNew2pc, out localTitles);
                }
                else
                {
                    var trial = new List<int>(data.ActiveDeckHeroIds);
                    for (int slot = 0; slot < data.ActiveDeckHeroIds.Count; slot++)
                    {
                        int removedId = data.ActiveDeckHeroIds[slot];
                        trial[slot] = candidate.Id;
                        TrunkDuelSynergyEvaluation eval = TrunkDuelExtendedCatalog.EvaluateSynergies(trial);
                        CompareSynergyEvaluations(baseline, eval, out int gain, out int new4, out int new2, out List<string> titles);
                        trial[slot] = removedId;

                        if (gain <= 0 || titles.Count == 0)
                        {
                            continue;
                        }

                        bool betterSwap = localTitles == null
                            || gain > localNetGain
                            || (gain == localNetGain && new4 > localNew4pc)
                            || (gain == localNetGain && new4 == localNew4pc && new2 > localNew2pc);
                        if (betterSwap)
                        {
                            localRemovedId = removedId;
                            localNetGain = gain;
                            localNew4pc = new4;
                            localNew2pc = new2;
                            localTitles = titles;
                        }
                    }
                }

                if (localNetGain <= 0 || localTitles == null || localTitles.Count == 0)
                {
                    continue;
                }

                if (IsBetterRecommendation(
                    candidate, availability, localNetGain, localNew4pc, localNew2pc,
                    bestHero, bestAvailability, bestNetGain, bestNew4pc, bestNew2pc))
                {
                    bestHero = candidate;
                    bestRemovedHeroId = localRemovedId;
                    bestAvailability = availability;
                    bestNetGain = localNetGain;
                    bestNew4pc = localNew4pc;
                    bestNew2pc = localNew2pc;
                    bestTierTitles = localTitles;
                }
            }

            if (bestHero == null || bestTierTitles == null || bestTierTitles.Count == 0)
            {
                return "Synergies optimized — deck is at peak single-swap breakpoints.";
            }

            recommendedHeroId = bestHero.Id;
            string tiersText = string.Join(" + ", bestTierTitles);
            string removedName = bestRemovedHeroId > 0 && TrunkDuelExtendedCatalog.TryGetHero(bestRemovedHeroId, out TrunkDuelHeroSpec removed)
                ? removed.Name
                : string.Empty;

            if (bestAvailability == 2)
            {
                return string.IsNullOrEmpty(removedName)
                    ? string.Format(CultureInfo.InvariantCulture, "Tip: Deploy {0} for {1}.", bestHero.Name, tiersText)
                    : string.Format(CultureInfo.InvariantCulture, "Tip: Swap {0} -> {1} for {2}.", removedName, bestHero.Name, tiersText);
            }

            if (bestAvailability == 1)
            {
                return string.IsNullOrEmpty(removedName)
                    ? string.Format(CultureInfo.InvariantCulture, "Tip: Unlock & deploy {0} for {1}.", bestHero.Name, tiersText)
                    : string.Format(CultureInfo.InvariantCulture, "Tip: Unlock {0} (swap {1}) for {2}.", bestHero.Name, removedName, tiersText);
            }

            return string.IsNullOrEmpty(removedName)
                ? string.Format(CultureInfo.InvariantCulture, "Goal: Unlock {0} for {1}.", bestHero.Name, tiersText)
                : string.Format(CultureInfo.InvariantCulture, "Goal: Unlock {0} (swap {1}) for {2}.", bestHero.Name, removedName, tiersText);
        }

        private static bool IsBetterRecommendation(
            TrunkDuelHeroSpec candidate,
            int availability,
            int netGain,
            int new4pc,
            int new2pc,
            TrunkDuelHeroSpec currentBest,
            int bestAvailability,
            int bestNetGain,
            int bestNew4pc,
            int bestNew2pc)
        {
            if (currentBest == null)
            {
                return true;
            }

            if (availability != bestAvailability)
            {
                return availability > bestAvailability;
            }

            if (netGain != bestNetGain)
            {
                return netGain > bestNetGain;
            }

            if (new4pc != bestNew4pc)
            {
                return new4pc > bestNew4pc;
            }

            if (new2pc != bestNew2pc)
            {
                return new2pc > bestNew2pc;
            }

            if (candidate.UnlockChapterRequirement != currentBest.UnlockChapterRequirement)
            {
                return candidate.UnlockChapterRequirement < currentBest.UnlockChapterRequirement;
            }

            if (candidate.UnlockStarRequirement != currentBest.UnlockStarRequirement)
            {
                return candidate.UnlockStarRequirement < currentBest.UnlockStarRequirement;
            }

            return candidate.Id < currentBest.Id;
        }

        private static void CompareSynergyEvaluations(
            TrunkDuelSynergyEvaluation baseline,
            TrunkDuelSynergyEvaluation candidate,
            out int netGain,
            out int new4pc,
            out int new2pc,
            out List<string> newlyReachedTitles)
        {
            netGain = 0;
            new4pc = 0;
            new2pc = 0;
            newlyReachedTitles = new List<string>(2);

            IReadOnlyList<TrunkDuelSynergyDefinition> definitions = TrunkDuelExtendedCatalog.Synergies;
            for (int i = 0; i < definitions.Count; i++)
            {
                string id = definitions[i].Id;
                TrunkDuelSynergyTier oldTier = FindTriggeredTier(baseline, id);
                TrunkDuelSynergyTier newTier = FindTriggeredTier(candidate, id);
                int oldReq = oldTier == null ? 0 : oldTier.RequiredCount;
                int newReq = newTier == null ? 0 : newTier.RequiredCount;

                int oldScore = oldReq >= 4 ? 50 : oldReq >= 2 ? 25 : 0;
                int newScore = newReq >= 4 ? 50 : newReq >= 2 ? 25 : 0;
                netGain += newScore - oldScore;

                if (newReq > oldReq && newTier != null)
                {
                    if (newReq >= 4)
                    {
                        new4pc++;
                    }
                    else
                    {
                        new2pc++;
                    }

                    newlyReachedTitles.Add(newTier.Title);
                }
            }
        }

        private static TrunkDuelSynergyTier FindTriggeredTier(TrunkDuelSynergyEvaluation evaluation, string synergyId)
        {
            if (evaluation == null)
            {
                return null;
            }

            for (int i = 0; i < evaluation.TriggeredSynergies.Count; i++)
            {
                TrunkDuelActiveSynergy active = evaluation.TriggeredSynergies[i];
                if (string.Equals(active.Definition.Id, synergyId, StringComparison.Ordinal))
                {
                    return active.ActiveTier;
                }
            }

            return null;
        }

        public TrunkDuelStageClearResult RecordStageOutcome(
            int stageNumber,
            bool victory,
            int remainingLife,
            int battleDurationSeconds)
        {
            TrunkDuelStageSpec stage = TrunkDuelExtendedCatalog.GetStage(stageNumber);
            if (!IsStageUnlocked(stageNumber))
            {
                throw new InvalidOperationException("Stage " + stage.StageCode + " is locked.");
            }

            int starsEarned = TrunkDuelExtendedCatalog.EvaluateStarRating(stage, victory, remainingLife, battleDurationSeconds);
            int previousBest = GetBestStars(stageNumber);
            bool firstClear = victory && previousBest == 0;
            int bestStars = Math.Max(previousBest, starsEarned);
            int shardsGranted = 0;
            bool isAscensionBoss = IsAscensionBossStage(stage);
            int bonusGoldGranted = 0;
            bool chapterJustCleared = false;
            bool endlessJustUnlocked = false;

            if (victory)
            {
                data.StageBestStars[stageNumber] = bestStars;
                shardsGranted = firstClear ? stage.FirstClearShards : stage.RepeatClearShards;
                data.Shards = checked(data.Shards + shardsGranted);
                if (isAscensionBoss)
                {
                    int baseBonusGold = GetAscensionBossBonusGold(stageNumber);
                    bonusGoldGranted = firstClear ? baseBonusGold : Math.Max(15, baseBonusGold / 2);
                    data.Gold = checked(data.Gold + bonusGoldGranted);
                }

                data.CurrentWinStreak += 1;
                if (data.CurrentWinStreak > data.BestWinStreak)
                {
                    data.BestWinStreak = data.CurrentWinStreak;
                }

                if (!stage.IsEndless)
                {
                    bool wasEndlessUnlocked = IsEndlessUnlocked;
                    if (stageNumber > data.HighestClearedStage)
                    {
                        data.HighestClearedStage = stageNumber;
                        if (stage.IsChapterBoss)
                        {
                            chapterJustCleared = true;
                        }
                    }

                    if (stageNumber < TrunkDuelExtendedCatalog.CampaignStageCount &&
                        data.HighestUnlockedStage < stageNumber + 1)
                    {
                        data.HighestUnlockedStage = stageNumber + 1;
                    }

                    if (!wasEndlessUnlocked && IsEndlessUnlocked)
                    {
                        endlessJustUnlocked = true;
                    }
                }
                else
                {
                    if (stageNumber > data.HighestEndlessFloor)
                    {
                        data.HighestEndlessFloor = stageNumber;
                    }
                }

                if (stage.IsChapterBoss || stage.IsEndless)
                {
                    RollRelicDraftChoices(3);
                }

                EmitStageVictoryNotifications(stage, starsEarned, shardsGranted, bonusGoldGranted, isAscensionBoss, chapterJustCleared, endlessJustUnlocked);
            }
            else
            {
                data.CurrentWinStreak = 0;
                Notifications.Enqueue(new NotificationMessage(
                    "Defeat on " + stage.StageCode,
                    "Review the final formation, then reposition allies or change your roster.",
                    NotificationSeverity.Warning,
                    durationSeconds: 3.0d));
            }

            return new TrunkDuelStageClearResult(
                stage,
                victory,
                starsEarned,
                bestStars,
                shardsGranted,
                firstClear,
                chapterJustCleared,
                endlessJustUnlocked,
                remainingLife,
                battleDurationSeconds,
                isAscensionBoss,
                bonusGoldGranted);
        }

        private void EmitStageVictoryNotifications(
            TrunkDuelStageSpec stage,
            int starsEarned,
            int shardsGranted,
            int bonusGoldGranted,
            bool isAscensionBoss,
            bool chapterJustCleared,
            bool endlessJustUnlocked)
        {
            string rewardBody = bonusGoldGranted > 0
                ? string.Format(CultureInfo.InvariantCulture, "{0} · +{1} Shards · +{2} Gold", stage.Name, shardsGranted, bonusGoldGranted)
                : string.Format(CultureInfo.InvariantCulture, "{0} · +{1} Shards", stage.Name, shardsGranted);
            Notifications.Enqueue(new NotificationMessage(
                string.Format(CultureInfo.InvariantCulture, "Cleared {0} ({1}★)", stage.StageCode, starsEarned),
                rewardBody,
                NotificationSeverity.Success,
                durationSeconds: 2.8d));

            if (isAscensionBoss && bonusGoldGranted > 0)
            {
                Notifications.Enqueue(new NotificationMessage(
                    string.Format(CultureInfo.InvariantCulture, "Ascension Boss Defeated · {0}", stage.StageCode),
                    string.Format(CultureInfo.InvariantCulture, "Bonus +{0} Gold earned · Relic Draft ready!", bonusGoldGranted),
                    NotificationSeverity.Success,
                    durationSeconds: 3.4d,
                    dedupKey: "ascension_boss_" + stage.StageNumber.ToString(CultureInfo.InvariantCulture)));
            }

            if (chapterJustCleared)
            {
                Notifications.Enqueue(new NotificationMessage(
                    string.Format(CultureInfo.InvariantCulture, "Chapter {0} Cleared!", stage.ChapterNumber),
                    "New campaign chapter and hero milestones unlocked. Relic Draft ready!",
                    NotificationSeverity.Success,
                    durationSeconds: 3.4d,
                    dedupKey: "chapter_clear_" + stage.ChapterNumber.ToString(CultureInfo.InvariantCulture)));
            }

            if (endlessJustUnlocked)
            {
                Notifications.Enqueue(new NotificationMessage(
                    "Endless Tower Unlocked!",
                    "Floor 17+ Ascension is now open. Push your synergy & relic build to the limit.",
                    NotificationSeverity.Success,
                    durationSeconds: 4.0d,
                    dedupKey: "endless_unlocked"));
            }
        }

        private void EmitNewlyActivatedSynergyNotifications(
            HashSet<string> previousTierKeys,
            TrunkDuelSynergyEvaluation current)
        {
            for (int i = 0; i < current.TriggeredSynergies.Count; i++)
            {
                TrunkDuelActiveSynergy active = current.TriggeredSynergies[i];
                string key = SynergyTierKey(active);
                if (!previousTierKeys.Contains(key))
                {
                    Notifications.Enqueue(new NotificationMessage(
                        "Synergy Active: " + active.ActiveTier.Title,
                        active.ActiveTier.Summary,
                        NotificationSeverity.Info,
                        durationSeconds: 2.6d,
                        dedupKey: "synergy_" + key));
                }
            }
        }

        private static HashSet<string> CaptureTriggeredSynergyKeys(TrunkDuelSynergyEvaluation evaluation)
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            if (evaluation == null)
            {
                return keys;
            }

            for (int i = 0; i < evaluation.TriggeredSynergies.Count; i++)
            {
                keys.Add(SynergyTierKey(evaluation.TriggeredSynergies[i]));
            }

            return keys;
        }

        private static string SynergyTierKey(TrunkDuelActiveSynergy synergy)
        {
            return synergy.Definition.Id + ":" + synergy.ActiveTier.RequiredCount.ToString(CultureInfo.InvariantCulture);
        }

        private static StatModifier ToStatModifier(TrunkDuelStatBonus bonus)
        {
            return new StatModifier(
                bonus.Id,
                bonus.StatKey,
                (StatModifierMode)(int)bonus.Mode,
                bonus.Value,
                bonus.Source);
        }

        private static StatusEffectSpec ToStatusEffectSpec(TrunkDuelBattleStatusSpec spec)
        {
            var modifiers = new List<StatModifier>(spec.ModifiersPerStack.Count);
            for (int i = 0; i < spec.ModifiersPerStack.Count; i++)
            {
                modifiers.Add(ToStatModifier(spec.ModifiersPerStack[i]));
            }

            return new StatusEffectSpec(
                spec.Id,
                spec.DurationSeconds,
                spec.MaxStacks,
                StatusStackPolicy.AddStackAndRefresh,
                spec.Tags,
                modifiers);
        }

        private static TrunkDuelCampaignSaveData CreateFreshSave(uint initialDraftSeed)
        {
            IReadOnlyList<int> starters = TrunkDuelExtendedCatalog.GetStarterHeroIds();
            var unlocked = new List<int>(starters);
            var deck = new List<int>(starters);
            var stars = new Dictionary<int, int>(starters.Count);
            for (int i = 0; i < starters.Count; i++)
            {
                stars[starters[i]] = 1;
            }

            return new TrunkDuelCampaignSaveData
            {
                SchemaVersion = CurrentSchemaVersion,
                HighestUnlockedStage = 1,
                HighestClearedStage = 0,
                HighestEndlessFloor = 0,
                Shards = 0,
                StageBestStars = new Dictionary<int, int>(),
                UnlockedHeroIds = unlocked,
                HeroStarLevels = stars,
                ActiveDeckHeroIds = deck,
                OwnedRelicIds = new List<int>(),
                EquippedRelicIds = new List<int>(),
                DraftSeed = initialDraftSeed == 0u ? 20261218u : initialDraftSeed,
                DraftRound = 0
            };
        }

        private void NormalizeState()
        {
            data.SchemaVersion = CurrentSchemaVersion;
            if (data.HighestUnlockedStage < 1)
            {
                data.HighestUnlockedStage = 1;
            }

            if (data.HighestUnlockedStage > TrunkDuelExtendedCatalog.CampaignStageCount)
            {
                data.HighestUnlockedStage = TrunkDuelExtendedCatalog.CampaignStageCount;
            }

            if (data.HighestClearedStage < 0)
            {
                data.HighestClearedStage = 0;
            }

            if (data.StageBestStars == null)
            {
                data.StageBestStars = new Dictionary<int, int>();
            }

            if (data.UnlockedHeroIds == null)
            {
                data.UnlockedHeroIds = new List<int>();
            }

            if (data.HeroStarLevels == null)
            {
                data.HeroStarLevels = new Dictionary<int, int>();
            }

            if (data.ActiveDeckHeroIds == null)
            {
                data.ActiveDeckHeroIds = new List<int>();
            }

            if (data.OwnedRelicIds == null)
            {
                data.OwnedRelicIds = new List<int>();
            }

            if (data.EquippedRelicIds == null)
            {
                data.EquippedRelicIds = new List<int>();
            }

            IReadOnlyList<int> starters = TrunkDuelExtendedCatalog.GetStarterHeroIds();
            for (int i = 0; i < starters.Count; i++)
            {
                if (!data.UnlockedHeroIds.Contains(starters[i]))
                {
                    data.UnlockedHeroIds.Add(starters[i]);
                }
            }

            data.UnlockedHeroIds.RemoveAll(id => !TrunkDuelExtendedCatalog.TryGetHero(id, out _));
            data.UnlockedHeroIds.Sort();

            for (int i = 0; i < data.UnlockedHeroIds.Count; i++)
            {
                int id = data.UnlockedHeroIds[i];
                if (!data.HeroStarLevels.ContainsKey(id))
                {
                    data.HeroStarLevels[id] = 1;
                }
            }

            data.ActiveDeckHeroIds.RemoveAll(id => !data.UnlockedHeroIds.Contains(id));
            if (data.ActiveDeckHeroIds.Count == 0)
            {
                for (int i = 0; i < starters.Count && data.ActiveDeckHeroIds.Count < TrunkDuelExtendedCatalog.MaxActiveDeckSize; i++)
                {
                    data.ActiveDeckHeroIds.Add(starters[i]);
                }
            }

            data.OwnedRelicIds.RemoveAll(id => !TrunkDuelExtendedCatalog.TryGetRelic(id, out _));
            data.EquippedRelicIds.RemoveAll(id => !TrunkDuelExtendedCatalog.TryGetRelic(id, out _));
            if (data.DraftSeed == 0u)
            {
                data.DraftSeed = 20261218u;
            }

            if (data.CurrentWinStreak < 0)
            {
                data.CurrentWinStreak = 0;
            }

            if (data.BestWinStreak < data.CurrentWinStreak)
            {
                data.BestWinStreak = data.CurrentWinStreak;
            }

            if (data.Gold < 0)
            {
                data.Gold = 0;
            }
        }
    }
}
