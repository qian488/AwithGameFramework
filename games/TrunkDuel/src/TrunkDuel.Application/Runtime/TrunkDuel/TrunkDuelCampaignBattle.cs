using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TrunkDuel.Domain.TrunkDuel;

namespace TrunkDuel.Application.TrunkDuel
{
    public sealed class TrunkDuelUnitCombatReport
    {
        public TrunkDuelUnitCombatReport(
            int fighterId,
            int seat,
            int heroId,
            string name,
            int stars,
            int damageDealt,
            double dps,
            int damageTaken,
            int kills,
            int critCount,
            int skillCasts,
            bool survived,
            int remainingHealth,
            int maxHealth)
        {
            FighterId = fighterId;
            Seat = seat;
            HeroId = heroId;
            Name = name ?? string.Empty;
            Stars = stars;
            DamageDealt = damageDealt;
            Dps = dps;
            DamageTaken = damageTaken;
            Kills = kills;
            CritCount = critCount;
            SkillCasts = skillCasts;
            Survived = survived;
            RemainingHealth = remainingHealth;
            MaxHealth = maxHealth;
        }

        public int FighterId { get; }
        public int Seat { get; }
        public int HeroId { get; }
        public string Name { get; }
        public int Stars { get; }
        public int DamageDealt { get; }
        public double Dps { get; }
        public int DamageTaken { get; }
        public int Kills { get; }
        public int CritCount { get; }
        public int SkillCasts { get; }
        public bool Survived { get; }
        public int RemainingHealth { get; }
        public int MaxHealth { get; }
    }

    public sealed class TrunkDuelBattleReport
    {
        public TrunkDuelBattleReport(
            IReadOnlyList<TrunkDuelUnitCombatReport> allyReports,
            IReadOnlyList<TrunkDuelUnitCombatReport> enemyReports,
            TrunkDuelUnitCombatReport mvp,
            int totalAllyDamage,
            int totalEnemyDamage,
            double durationSeconds,
            string diagnosis)
        {
            AllyReports = allyReports ?? Array.Empty<TrunkDuelUnitCombatReport>();
            EnemyReports = enemyReports ?? Array.Empty<TrunkDuelUnitCombatReport>();
            Mvp = mvp;
            TotalAllyDamage = totalAllyDamage;
            TotalEnemyDamage = totalEnemyDamage;
            DurationSeconds = durationSeconds;
            Diagnosis = diagnosis ?? string.Empty;
        }

        public IReadOnlyList<TrunkDuelUnitCombatReport> AllyReports { get; }
        public IReadOnlyList<TrunkDuelUnitCombatReport> EnemyReports { get; }
        public TrunkDuelUnitCombatReport Mvp { get; }
        public int TotalAllyDamage { get; }
        public int TotalEnemyDamage { get; }
        public double DurationSeconds { get; }
        public string Diagnosis { get; }
    }

    public sealed class TrunkDuelCampaignBattle
    {
        private const int SolarShieldArmor = 65;
        private const int SolarShieldSeconds = 2;
        private const int BossIntervalSeconds = 8;
        private const int HeartwoodHealthPercent = 20;
        private const int RiftSkillDamagePercent = 35;
        private const int RiftCriticalChancePercent = 30;

        private readonly TrunkDuelCampaignSession campaign;
        private readonly Func<int, int, int, DuelFighterStats> statsAtTick;
        private readonly Dictionary<int, Func<int, DuelFighterStats>> enemies;
        private bool relicDraftApplied;

        internal TrunkDuelCampaignBattle(TrunkDuelCampaignSession campaign, TrunkDuelStageSpec stage, DuelRules layout)
            : this(campaign, stage, layout, campaign.ActiveDeckHeroIds)
        {
        }

        private TrunkDuelCampaignBattle(TrunkDuelCampaignSession campaign, TrunkDuelStageSpec stage, DuelRules layout,
            IReadOnlyList<int> deck)
        {
            this.campaign = campaign;
            Stage = stage;
            enemies = new Dictionary<int, Func<int, DuelFighterStats>>();
            var enemyOnlyDefinitions = new List<DuelHero>();
            foreach (int heroId in stage.EnemyHeroIds)
            {
                if (enemies.ContainsKey(heroId)) continue;
                Func<int, DuelFighterStats> profiles = BuildEnemyProfiles(TrunkDuelExtendedCatalog.GetHero(heroId), stage);
                enemies.Add(heroId, profiles);
                if (!deck.Contains(heroId)) enemyOnlyDefinitions.Add(profiles(0).Hero);
            }

            statsAtTick = CreateBattleProfiles(deck, draftRelic: null);
            var roster = new List<DuelHero>();
            foreach (int heroId in deck) roster.Add(statsAtTick(0, heroId, 0).Hero);

            uint seed = (uint)stage.StageNumber;
            var rules = new DuelRules(layout.Columns, layout.Rows, 1, 1, checked(layout.SummonCost * 2),
                layout.SummonCost, layout.PrepareTicks,
                checked((stage.ThreeStarMaxDurationSeconds + 8) * DuelSession.TicksPerSecond),
                roster, additionalHeroes: enemyOnlyDefinitions);
            var player = new DuelBoard(rules, seed);
            var opponent = new DuelBoard(rules, seed);
            PlaceSquad(player, rules, deck, campaign.GetHeroStarLevel);
            PlaceSquad(opponent, rules, stage.EnemyHeroIds, _ => stage.EnemyStarTier);

            Match = new DuelSession(rules, seed, player, opponent, statsAtTick);
        }

        private TrunkDuelCampaignBattle(TrunkDuelCampaignBattle previous, TrunkDuelRelicSpec draftRelic = null)
        {
            campaign = previous.campaign;
            Stage = previous.Stage;
            enemies = previous.enemies;
            statsAtTick = draftRelic == null
                ? previous.statsAtTick
                : CreateBattleProfiles(campaign.ActiveDeckHeroIds, draftRelic);
            IsRetryAfterDefeat = !previous.Result.Victory;
            DuelSession match = previous.Match;
            Match = new DuelSession(match.Rules, (uint)Stage.StageNumber, match.Player.Copy(),
                match.Opponent.Copy(), statsAtTick, grantOpeningFood: false);
        }

        public TrunkDuelStageSpec Stage { get; }
        public DuelSession Match { get; }
        public TrunkDuelStageClearResult Result { get; private set; }
        public bool IsBossBattle => TrunkDuelCampaignSession.IsBossEncounter(Stage);
        public bool IsAscensionBoss => TrunkDuelCampaignSession.IsAscensionBossStage(Stage);
        public bool HasPendingRelicDraft => campaign.HasPendingRelicDraft;
        public int PendingRelicDraftCount => campaign.CurrentDraftChoices.Count;
        public int AlliesDeployed { get; private set; }
        public int AlliesAlive { get; private set; }
        public int EnemiesAlive { get; private set; }
        public int AllyHealthPercent { get; private set; }
        public DuelFighter ToughestSurvivor { get; private set; }
        public TrunkDuelBattleReport Report { get; private set; }
        public bool IsRetryAfterDefeat { get; }
        public bool CanCompareRoster => Result?.Victory == false && !HasPendingRelicDraft &&
            Match.Player.Roster.Select(hero => hero.Id).SequenceEqual(campaign.ActiveDeckHeroIds) &&
            campaign.UnlockedHeroIds.Except(campaign.ActiveDeckHeroIds).Any();

        public bool TryGetNextStage(out TrunkDuelStageSpec nextStage)
        {
            if (Result == null || !Result.Victory)
            {
                nextStage = null;
                return false;
            }

            return campaign.TryGetNextStage(Stage.StageNumber, out nextStage);
        }

        public TrunkDuelSynergyEvaluation EvaluatePlayerBoardSynergies()
        {
            var heroIds = new List<int>(Match.Player.Cells.Count);
            for (int i = 0; i < Match.Player.Cells.Count; i++)
            {
                DuelPiece piece = Match.Player.Cells[i];
                if (piece != null) heroIds.Add(piece.HeroId);
            }

            return TrunkDuelExtendedCatalog.EvaluateSynergies(heroIds);
        }

        public static string DescribeBossMechanic(TrunkDuelStageSpec stage) =>
            stage != null && TrunkDuelCampaignSession.IsBossEncounter(stage) ? GetBossMechanic(stage) switch
        {
            1 => $"Solar Bulwark: vanguards gain {SolarShieldArmor} armor for {SolarShieldSeconds}s every {BossIntervalSeconds}s.",
            2 => $"Heartwood Regeneration: enemies enter battle with {HeartwoodHealthPercent}% more maximum HP.",
            3 => $"Overcharge Surge: enemy attack speed rises at {BossIntervalSeconds}s and {2 * BossIntervalSeconds}s.",
            _ => $"Rift Cataclysm: enemies deal {RiftSkillDamagePercent}% more skill damage with {RiftCriticalChancePercent}% critical chance."
        } : string.Empty;

        public DuelFighterStats GetEnemyOpeningStats(int slot)
        {
            DuelPiece enemy = Match.Opponent.Cells[slot];
            return enemy == null ? null : statsAtTick(1, enemy.HeroId, 0);
        }

        public TrunkDuelCampaignBattle Retry()
        {
            if (Result == null) throw new InvalidOperationException("Finish and record the battle before retrying.");
            return new TrunkDuelCampaignBattle(this);
        }

        public bool TryPreviewDraftRelic(int relicId, out TrunkDuelFormationProjection projection)
        {
            TrunkDuelRelicSpec offered = FindDraftRelicForRetry(relicId);
            projection = offered == null ? default : ProjectFormation(Match.Player, Match.Opponent,
                CreateBattleProfiles(campaign.ActiveDeckHeroIds, offered));
            return offered != null;
        }

        public bool TryDraftRelicAndRetry(int relicId, out TrunkDuelCampaignBattle retry)
        {
            retry = null;
            TrunkDuelRelicSpec offered = FindDraftRelicForRetry(relicId);
            if (offered == null) return false;

            var proposedRetry = new TrunkDuelCampaignBattle(this, offered);
            if (!campaign.TryPickDraftRelic(relicId, out _)) return false;
            relicDraftApplied = true;
            retry = proposedRetry;
            return true;
        }

        private TrunkDuelRelicSpec FindDraftRelicForRetry(int relicId)
        {
            if (Result == null || Result.Victory || relicDraftApplied) return null;
            foreach (TrunkDuelRelicSpec relic in campaign.CurrentDraftChoices)
                if (relic.Id == relicId) return relic;
            return null;
        }

        private Func<int, int, int, DuelFighterStats> CreateBattleProfiles(
            IReadOnlyList<int> heroIds, TrunkDuelRelicSpec draftRelic)
        {
            TrunkDuelSynergyEvaluation synergies = TrunkDuelExtendedCatalog.EvaluateSynergies(heroIds);
            var allies = new Dictionary<int, SortedList<int, DuelFighterStats>>();
            foreach (int heroId in heroIds)
                allies.Add(heroId, BuildAllyProfiles(campaign.ComputeCampaignCombatSnapshot(heroId, synergies, draftRelic)));

            return (seat, heroId, tick) =>
            {
                if (seat == 1) return enemies[heroId](tick);
                SortedList<int, DuelFighterStats> profiles = allies[heroId];
                for (int index = profiles.Count - 1; index > 0; index--)
                    if (tick >= profiles.Keys[index]) return profiles.Values[index];
                return profiles.Values[0];
            };
        }

        public bool TryReposition(int source, int target) =>
            Match.Phase == DuelPhase.Preparing && Match.Player.TryReposition(source, target);

        public IEnumerable<TrunkDuelRosterSwap> EvaluateRosterSwaps()
        {
            if (!CanCompareRoster) yield break;
            int[] startingDeck = campaign.ActiveDeckHeroIds.ToArray();
            int[] bench = campaign.UnlockedHeroIds.Except(startingDeck).ToArray();
            TrunkDuelFormationProjection baseline = ProjectOpeningDeck(startingDeck);
            var candidate = (int[])startingDeck.Clone();
            foreach (int heroId in bench)
            {
                for (int slot = 0; slot < candidate.Length; slot++)
                {
                    int previousHero = candidate[slot];
                    candidate[slot] = heroId;
                    TrunkDuelFormationProjection projection = ProjectOpeningDeck(candidate);
                    candidate[slot] = previousHero;
                    yield return new TrunkDuelRosterSwap(previousHero, heroId, baseline, projection);
                }
            }
        }

        public bool TrySwapRosterAndRetry(TrunkDuelRosterSwap swap, out TrunkDuelCampaignBattle retry)
        {
            retry = null;
            if (swap == null || !CanCompareRoster || !campaign.IsHeroUnlocked(swap.IncomingHeroId)) return false;
            int[] deck = campaign.ActiveDeckHeroIds.ToArray();
            int slot = Array.IndexOf(deck, swap.OutgoingHeroId);
            if (slot < 0 || deck.Contains(swap.IncomingHeroId)) return false;

            deck[slot] = swap.IncomingHeroId;
            var proposedRetry = CreateRosterOpening(deck);
            if (!campaign.TrySetActiveDeck(deck, out _)) return false;
            retry = proposedRetry;
            return true;
        }

        private TrunkDuelFormationProjection ProjectOpeningDeck(IReadOnlyList<int> deck)
        {
            TrunkDuelCampaignBattle opening = CreateRosterOpening(deck);
            return opening.ProjectFormation(opening.Match.Player, opening.Match.Opponent);
        }

        private TrunkDuelCampaignBattle CreateRosterOpening(IReadOnlyList<int> deck)
        {
            var opening = new TrunkDuelCampaignBattle(campaign, Stage, Match.Rules, deck);
            opening.Match.TrySummon();
            opening.Match.TrySummon();
            return opening;
        }

        public IEnumerable<TrunkDuelFormationMove> EvaluateFormationMoves()
        {
            if (Match.Phase != DuelPhase.Preparing || !IsRetryAfterDefeat) yield break;

            DuelBoard player = Match.Player.Copy();
            DuelBoard opponent = Match.Opponent.Copy();
            TrunkDuelFormationProjection baseline = ProjectFormation(player, opponent);
            for (int source = 0; source < player.Cells.Count; source++)
            {
                if (player.Cells[source] == null) continue;
                for (int target = 0; target < player.Cells.Count; target++)
                {
                    if (source == target || (target < source && player.Cells[target] != null) || player.CanMerge(source, target))
                        continue;

                    DuelBoard candidate = player.Copy();
                    candidate.TryReposition(source, target);
                    yield return new TrunkDuelFormationMove(source, target, baseline, ProjectFormation(candidate, opponent));
                }
            }
        }

        private TrunkDuelFormationProjection ProjectFormation(DuelBoard player, DuelBoard opponent,
            Func<int, int, int, DuelFighterStats> battleProfiles = null)
        {
            var fight = new DuelFight(Match.Rules, player, opponent, null, battleProfiles ?? statsAtTick);
            while (!fight.IsFinished) fight.Step();

            long allyHealth = 0;
            long allyMaxHealth = 0;
            long enemyHealth = 0;
            int enemiesAlive = 0;
            foreach (DuelFighter fighter in fight.Fighters)
            {
                if (fighter.Seat == 0)
                {
                    allyHealth += fighter.Health;
                    allyMaxHealth += fighter.MaxHealth;
                }
                else if (fighter.Health > 0)
                {
                    enemyHealth += fighter.Health;
                    enemiesAlive++;
                }
            }

            int allyHealthPercent = allyMaxHealth == 0 ? 0 : (int)(100 * allyHealth / allyMaxHealth);
            return new TrunkDuelFormationProjection(fight.Winner == 0, allyHealthPercent, enemiesAlive, enemyHealth);
        }

        public int AutoArrangeFormation()
        {
            if (Match.Phase != DuelPhase.Preparing)
            {
                return 0;
            }

            int columns = Match.Rules.Columns;
            int rows = Match.Rules.Rows;
            int cellCount = Match.Player.Cells.Count;
            if (columns <= 0 || rows <= 0 || cellCount == 0)
            {
                return 0;
            }

            int[] rowOrder = BuildCenterOutRowOrder(rows);
            var frontSlots = new int[cellCount];
            var rearSlots = new int[cellCount];
            var frontRank = new int[cellCount];
            var rearRank = new int[cellCount];

            int cursor = 0;
            for (int x = columns - 1; x >= 0; x--)
            {
                for (int r = 0; r < rows; r++)
                {
                    int slot = (rowOrder[r] * columns) + x;
                    frontSlots[cursor] = slot;
                    frontRank[slot] = cursor;
                    cursor++;
                }
            }

            cursor = 0;
            for (int x = 0; x < columns; x++)
            {
                for (int r = 0; r < rows; r++)
                {
                    int slot = (rowOrder[r] * columns) + x;
                    rearSlots[cursor] = slot;
                    rearRank[slot] = cursor;
                    cursor++;
                }
            }

            var frontline = new List<ArrangeUnit>();
            var backline = new List<ArrangeUnit>();
            for (int slot = 0; slot < cellCount; slot++)
            {
                DuelPiece piece = Match.Player.Cells[slot];
                if (piece == null)
                {
                    continue;
                }

                bool isVanguard;
                int roleOrder;
                int baseHealth;
                if (TrunkDuelExtendedCatalog.TryGetHero(piece.HeroId, out TrunkDuelHeroSpec spec))
                {
                    isVanguard = spec.HeroClass == TrunkDuelHeroClass.Vanguard;
                    roleOrder = spec.HeroClass switch
                    {
                        TrunkDuelHeroClass.Marksman => 0,
                        TrunkDuelHeroClass.Arcanist => 1,
                        TrunkDuelHeroClass.Support => 2,
                        _ => 0
                    };
                    baseHealth = spec.BaseHealth;
                }
                else
                {
                    DuelHero fallback = null;
                    IReadOnlyList<DuelHero> definitions = Match.Rules.HeroDefinitions;
                    for (int h = 0; h < definitions.Count; h++)
                    {
                        if (definitions[h].Id == piece.HeroId)
                        {
                            fallback = definitions[h];
                            break;
                        }
                    }
                    isVanguard = fallback == null || fallback.Range <= 1;
                    roleOrder = 0;
                    baseHealth = fallback?.Health ?? 0;
                }

                var entry = new ArrangeUnit(
                    slot,
                    piece,
                    roleOrder,
                    baseHealth,
                    isVanguard ? frontRank[slot] : rearRank[slot]);
                if (isVanguard)
                {
                    frontline.Add(entry);
                }
                else
                {
                    backline.Add(entry);
                }
            }

            if (frontline.Count + backline.Count == 0)
            {
                return 0;
            }

            frontline.Sort(CompareFrontlineUnits);
            backline.Sort(CompareBacklineUnits);

            var desired = new DuelPiece[cellCount];
            int movedCount = 0;

            int frontCursor = 0;
            for (int i = 0; i < frontline.Count; i++)
            {
                while (frontCursor < cellCount && desired[frontSlots[frontCursor]] != null)
                {
                    frontCursor++;
                }

                int targetSlot = frontSlots[frontCursor];
                desired[targetSlot] = frontline[i].Piece;
                if (frontline[i].OriginalSlot != targetSlot)
                {
                    movedCount++;
                }
            }

            int rearCursor = 0;
            for (int i = 0; i < backline.Count; i++)
            {
                while (rearCursor < cellCount && desired[rearSlots[rearCursor]] != null)
                {
                    rearCursor++;
                }

                int targetSlot = rearSlots[rearCursor];
                desired[targetSlot] = backline[i].Piece;
                if (backline[i].OriginalSlot != targetSlot)
                {
                    movedCount++;
                }
            }

            if (movedCount == 0)
            {
                return 0;
            }

            for (int target = 0; target < cellCount; target++)
            {
                DuelPiece wanted = desired[target];
                if (wanted == null || ReferenceEquals(Match.Player.Cells[target], wanted))
                {
                    continue;
                }

                int source = -1;
                for (int i = 0; i < cellCount; i++)
                {
                    if (ReferenceEquals(Match.Player.Cells[i], wanted))
                    {
                        source = i;
                        break;
                    }
                }

                if (source >= 0)
                {
                    Match.Player.TryReposition(source, target);
                }
            }

            return movedCount;
        }

        private static int[] BuildCenterOutRowOrder(int rows)
        {
            var order = new int[rows];
            for (int y = 0; y < rows; y++)
            {
                order[y] = y;
            }

            Array.Sort(order, (a, b) =>
            {
                int distA = Math.Abs((a * 2) - (rows - 1));
                int distB = Math.Abs((b * 2) - (rows - 1));
                int cmp = distA.CompareTo(distB);
                return cmp != 0 ? cmp : a.CompareTo(b);
            });
            return order;
        }

        private static int CompareFrontlineUnits(ArrangeUnit a, ArrangeUnit b)
        {
            int cmp = b.Piece.Stars.CompareTo(a.Piece.Stars);
            if (cmp != 0) return cmp;
            cmp = b.Piece.Level.CompareTo(a.Piece.Level);
            if (cmp != 0) return cmp;
            cmp = b.BaseHealth.CompareTo(a.BaseHealth);
            if (cmp != 0) return cmp;
            cmp = a.Piece.HeroId.CompareTo(b.Piece.HeroId);
            return cmp != 0 ? cmp : a.SlotRank.CompareTo(b.SlotRank);
        }

        private static int CompareBacklineUnits(ArrangeUnit a, ArrangeUnit b)
        {
            int cmp = a.RoleOrder.CompareTo(b.RoleOrder);
            if (cmp != 0) return cmp;
            cmp = b.Piece.Stars.CompareTo(a.Piece.Stars);
            if (cmp != 0) return cmp;
            cmp = b.Piece.Level.CompareTo(a.Piece.Level);
            if (cmp != 0) return cmp;
            cmp = a.Piece.HeroId.CompareTo(b.Piece.HeroId);
            return cmp != 0 ? cmp : a.SlotRank.CompareTo(b.SlotRank);
        }

        private readonly struct ArrangeUnit
        {
            public ArrangeUnit(int originalSlot, DuelPiece piece, int roleOrder, int baseHealth, int slotRank)
            {
                OriginalSlot = originalSlot;
                Piece = piece;
                RoleOrder = roleOrder;
                BaseHealth = baseHealth;
                SlotRank = slotRank;
            }

            public int OriginalSlot { get; }
            public DuelPiece Piece { get; }
            public int RoleOrder { get; }
            public int BaseHealth { get; }
            public int SlotRank { get; }
        }

        public TrunkDuelStageClearResult Complete()
        {
            if (Result != null) return Result;
            if (Match.Phase != DuelPhase.Finished)
                throw new InvalidOperationException("Finish the battle before recording its result.");

            long alliedHealth = 0;
            long alliedMaxHealth = 0;
            foreach (DuelFighter fighter in Match.Fight.Fighters)
            {
                if (fighter.Seat == 0)
                {
                    AlliesDeployed++;
                    if (fighter.Health > 0) AlliesAlive++;
                    alliedHealth += fighter.Health;
                    alliedMaxHealth += fighter.MaxHealth;
                }
                else if (fighter.Health > 0)
                {
                    EnemiesAlive++;
                    if (ToughestSurvivor == null || fighter.Health > ToughestSurvivor.Health)
                        ToughestSurvivor = fighter;
                }
            }

            AllyHealthPercent = alliedMaxHealth == 0 ? 0 : (int)(100 * alliedHealth / alliedMaxHealth);
            bool victory = Match.Winner == 0;
            int remainingLife = victory ? AllyHealthPercent >= 60 ? 3 : AllyHealthPercent >= 30 ? 2 : 1 : 0;
            int seconds = (int)Math.Ceiling((double)Match.Fight.Tick / DuelSession.TicksPerSecond);
            Report = BuildBattleReport(victory);
            Result = campaign.RecordStageOutcome(Stage.StageNumber, victory, remainingLife, seconds);
            return Result;
        }

        public string FormatStarChecklist()
        {
            if (Result == null)
            {
                return string.Empty;
            }

            int requiredHealthPercent = Stage.ThreeStarMinRemainingLife >= 3
                ? 60
                : Stage.ThreeStarMinRemainingLife == 2 ? 30 : 1;
            bool victoryOk = Result.Victory;
            bool healthOk = victoryOk && AllyHealthPercent >= requiredHealthPercent;
            bool timeOk = victoryOk && Result.BattleDurationSeconds <= Stage.ThreeStarMaxDurationSeconds;

            return string.Format(
                CultureInfo.InvariantCulture,
                "{0} Victory  |  {1} Squad HP >= {2}%  |  {3} Time <= {4}s",
                victoryOk ? "[OK]" : "[X]",
                healthOk ? "[OK]" : "[X]",
                requiredHealthPercent,
                timeOk ? "[OK]" : "[X]",
                Stage.ThreeStarMaxDurationSeconds);
        }

        private TrunkDuelBattleReport BuildBattleReport(bool victory)
        {
            double durationSeconds = Math.Max(0.1d, (double)Match.Fight.Tick / DuelSession.TicksPerSecond);
            var allies = new List<TrunkDuelUnitCombatReport>();
            var enemies = new List<TrunkDuelUnitCombatReport>();
            int totalAllyDamage = 0;
            int totalEnemyDamage = 0;
            int frontlineTotal = 0;
            int frontlineDead = 0;
            int backlineTotal = 0;

            foreach (DuelFighter fighter in Match.Fight.Fighters)
            {
                string name = TrunkDuelExtendedCatalog.TryGetHero(fighter.HeroId, out TrunkDuelHeroSpec spec)
                    ? spec.Name
                    : "Hero " + fighter.HeroId.ToString(CultureInfo.InvariantCulture);
                double dps = fighter.DamageDealt / durationSeconds;
                var entry = new TrunkDuelUnitCombatReport(
                    fighter.Id,
                    fighter.Seat,
                    fighter.HeroId,
                    name,
                    fighter.Stars,
                    fighter.DamageDealt,
                    dps,
                    fighter.DamageTaken,
                    fighter.Kills,
                    fighter.CritCount,
                    fighter.SkillCasts,
                    fighter.Health > 0,
                    fighter.Health,
                    fighter.MaxHealth);

                if (fighter.Seat == 0)
                {
                    allies.Add(entry);
                    totalAllyDamage += fighter.DamageDealt;
                    if (spec != null)
                    {
                        if (spec.BaseRange <= 1)
                        {
                            frontlineTotal++;
                            if (fighter.Health <= 0) frontlineDead++;
                        }
                        else
                        {
                            backlineTotal++;
                        }
                    }
                }
                else
                {
                    enemies.Add(entry);
                    totalEnemyDamage += fighter.DamageDealt;
                }
            }

            allies.Sort((a, b) =>
            {
                int cmp = b.DamageDealt.CompareTo(a.DamageDealt);
                if (cmp != 0) return cmp;
                cmp = b.Kills.CompareTo(a.Kills);
                return cmp != 0 ? cmp : a.FighterId.CompareTo(b.FighterId);
            });
            enemies.Sort((a, b) =>
            {
                int cmp = b.DamageDealt.CompareTo(a.DamageDealt);
                return cmp != 0 ? cmp : a.FighterId.CompareTo(b.FighterId);
            });

            TrunkDuelUnitCombatReport mvp = allies.Count > 0 ? allies[0] : null;
            string diagnosis = BuildDiagnosis(victory, mvp, totalAllyDamage, frontlineTotal, frontlineDead, backlineTotal);
            return new TrunkDuelBattleReport(
                allies.AsReadOnly(),
                enemies.AsReadOnly(),
                mvp,
                totalAllyDamage,
                totalEnemyDamage,
                durationSeconds,
                diagnosis);
        }

        private string BuildDiagnosis(
            bool victory,
            TrunkDuelUnitCombatReport mvp,
            int totalAllyDamage,
            int frontlineTotal,
            int frontlineDead,
            int backlineTotal)
        {
            if (victory)
            {
                if (AlliesDeployed > 0 && AlliesAlive == AlliesDeployed && AllyHealthPercent >= 80)
                {
                    return "Clean sweep — full squad survived with high health.";
                }

                if (mvp != null && totalAllyDamage > 0 && mvp.DamageDealt * 2 >= totalAllyDamage)
                {
                    return string.Format(
                        CultureInfo.InvariantCulture,
                        "MVP carry — {0} dealt {1} dmg ({2:0.0} DPS, {3} KOs).",
                        mvp.Name,
                        mvp.DamageDealt,
                        mvp.Dps,
                        mvp.Kills);
                }

                if (AlliesDeployed > 2 && AlliesAlive <= 2)
                {
                    return "Close victory — frontline held just long enough to finish the enemy.";
                }

                return "Balanced victory — steady output across frontline and backline.";
            }

            if (AlliesDeployed == 0)
            {
                return "No allies deployed — summon or keep heroes on the board before pressing Ready.";
            }

            if (Match.Fight.Tick >= Match.Rules.BattleTicks)
            {
                return "Timed out — raise DPS with Marksman/Arcanist synergies or offensive relics.";
            }

            if (IsBossBattle && Match.Fight.Tick >= BossIntervalSeconds * 2 * DuelSession.TicksPerSecond)
            {
                string prefix = IsAscensionBoss ? "Ascension Boss surge" : "Boss surge";
                return string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} ({1}) — burst enemies faster or bolster frontline armor/HP.",
                    prefix,
                    Stage.BossMechanicName);
            }

            if (frontlineTotal > 0 && frontlineDead == frontlineTotal && backlineTotal > 0)
            {
                return "Frontline collapsed early — place Vanguards forward near center to shield ranged allies.";
            }

            if (ToughestSurvivor != null)
            {
                string survivorName = TrunkDuelExtendedCatalog.TryGetHero(ToughestSurvivor.HeroId, out TrunkDuelHeroSpec hero)
                    ? hero.Name
                    : "Enemy";
                return string.Format(
                    CultureInfo.InvariantCulture,
                    "Outlasted by {0} ({1}/{2} HP left) — reposition focus fire or upgrade stars.",
                    survivorName,
                    ToughestSurvivor.Health,
                    ToughestSurvivor.MaxHealth);
            }

            return "Defeated — adjust tile positioning, synergies, or hero star tiers.";
        }

        private static SortedList<int, DuelFighterStats> BuildAllyProfiles(TrunkDuelHeroCombatSnapshot snapshot)
        {
            var expirations = new SortedSet<int>();
            foreach (var status in snapshot.ActiveStatuses)
                if (!status.Spec.IsPermanent)
                    expirations.Add((int)Math.Ceiling(status.RemainingSeconds * DuelSession.TicksPerSecond));

            var profiles = new SortedList<int, DuelFighterStats> { [0] = FromAllySnapshot(snapshot) };
            int previousTick = 0;
            foreach (int tick in expirations)
            {
                // Advance just beyond each expiration to handle floating-point rounding at the tick boundary.
                snapshot.StatusEffects.Tick((tick - previousTick) / (double)DuelSession.TicksPerSecond + 1e-8);
                profiles[tick] = FromAllySnapshot(snapshot);
                previousTick = tick;
            }
            return profiles;
        }

        private static DuelFighterStats FromAllySnapshot(TrunkDuelHeroCombatSnapshot snapshot)
        {
            // The board applies the tier shown on the fighting piece. Remove that factor from the roster stats.
            double additionalTiers = snapshot.StarLevel - 1;
            double health = snapshot.EffectiveHealth / (1 + additionalTiers / 3);
            double attack = snapshot.EffectiveDamage / (1 + additionalTiers / 2);
            double skill = snapshot.EffectiveDamage * snapshot.Hero.ActiveSkill.PowerRatio * snapshot.EffectiveSkillPower / 100;
            return ToFighterStats(snapshot.Hero, health, attack, snapshot.EffectiveRange,
                skill, snapshot.EffectiveAttackSpeed, snapshot.EffectiveArmor, snapshot.EffectiveCritChance);
        }

        private static Func<int, DuelFighterStats> BuildEnemyProfiles(TrunkDuelHeroSpec hero, TrunkDuelStageSpec stage)
        {
            double health = hero.BaseHealth * stage.EnemyPowerMultiplier;
            double attack = hero.BaseDamage * stage.EnemyPowerMultiplier;
            double skill = attack * hero.ActiveSkill.PowerRatio;
            bool boss = TrunkDuelCampaignSession.IsBossEncounter(stage);
            int mechanic = GetBossMechanic(stage);
            if (boss && mechanic == 2) health *= 1d + HeartwoodHealthPercent / 100d;
            if (boss && mechanic == 4) skill *= 1d + RiftSkillDamagePercent / 100d;
            float critChance = boss && mechanic == 4 ? RiftCriticalChancePercent / 100f : 0.05f;

            DuelFighterStats Profile(double speed, double armor) =>
                ToFighterStats(hero, health, attack, hero.BaseRange, skill, speed, armor, critChance);

            DuelFighterStats baseline = Profile(hero.BaseAttackSpeed, hero.BaseArmor);
            int interval = BossIntervalSeconds * DuelSession.TicksPerSecond;
            if (boss && mechanic == 1 && hero.HeroClass == TrunkDuelHeroClass.Vanguard)
            {
                DuelFighterStats shielded = Profile(hero.BaseAttackSpeed, hero.BaseArmor + SolarShieldArmor);
                return tick => tick % interval < SolarShieldSeconds * DuelSession.TicksPerSecond ? shielded : baseline;
            }
            if (boss && mechanic == 3)
            {
                DuelFighterStats charged = Profile(hero.BaseAttackSpeed * 1.25, hero.BaseArmor);
                DuelFighterStats overcharged = Profile(hero.BaseAttackSpeed * 1.55, hero.BaseArmor);
                return tick => tick >= 2 * interval ? overcharged : tick >= interval ? charged : baseline;
            }
            return _ => baseline;
        }

        private static int GetBossMechanic(TrunkDuelStageSpec stage) =>
            stage.IsEndless
                ? (stage.StageInChapter - 1) % TrunkDuelExtendedCatalog.CampaignChapterCount + 1
                : stage.ChapterNumber;

        private static DuelFighterStats ToFighterStats(TrunkDuelHeroSpec hero, double health, double damage, double range,
            double skill, double attackSpeed, double armor, double critChance) =>
            new DuelFighterStats(new DuelHero(hero.Id, hero.Name, Quantize(health), Quantize(damage), Quantize(range), Quantize(skill)),
                Quantize(DuelSession.TicksPerSecond / attackSpeed), (int)Math.Round(armor), (int)Math.Round(critChance * 100));

        private static int Quantize(double value) => Math.Max(1, (int)Math.Min(int.MaxValue, Math.Round(value)));

        private static void PlaceSquad(DuelBoard board, DuelRules rules, IReadOnlyList<int> heroIds, Func<int, int> stars)
        {
            foreach (int id in heroIds)
            {
                bool frontline = TrunkDuelExtendedCatalog.GetHero(id).BaseRange == 1;
                int desiredColumn = frontline ? rules.Columns - 1 : Math.Max(0, rules.Columns - 3);
                int bestSlot = -1;
                int bestDistance = int.MaxValue;
                for (int slot = 0; slot < board.Cells.Count; slot++)
                {
                    if (board.Cells[slot] != null) continue;
                    int distance = Math.Abs(slot % rules.Columns - desiredColumn) * rules.Rows +
                        Math.Abs(slot / rules.Columns - rules.Rows / 2);
                    if (distance >= bestDistance) continue;
                    bestSlot = slot;
                    bestDistance = distance;
                }
                if (!board.TryPlaceStartingHero(bestSlot, id, stars(id)))
                    throw new InvalidOperationException("The squad does not fit the campaign board.");
            }
        }
    }
}
