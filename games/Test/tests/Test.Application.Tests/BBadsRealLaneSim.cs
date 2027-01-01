using System;
using System.Collections.Generic;
using System.Linq;
using Test.Application.BBads;
using Test.Domain.BBads;

namespace Test.Application.Tests
{
    /// <summary>
    /// Real fixed-step (60Hz) BBads backpack + lane battle simulator for L1 persona and balance tests.
    /// Replaces the old single-line spreadsheet power comparison with actual BackpackGrid placement,
    /// adjacency charging, BBadsBattleLane unit movement, ranged projectiles, and base hull damage.
    /// </summary>
    internal static class BBadsRealLaneSim
    {
        internal const int TicksPerSecond = 60;

        internal readonly struct StageSimResult
        {
            public StageSimResult(
                bool victory,
                float remainingHullFraction,
                double simulatedSeconds,
                int friendlySpawns,
                int enemySpawns,
                int projectilesLaunched,
                int adjacentLinks)
            {
                Victory = victory;
                RemainingHullFraction = remainingHullFraction;
                SimulatedSeconds = simulatedSeconds;
                FriendlySpawns = friendlySpawns;
                EnemySpawns = enemySpawns;
                ProjectilesLaunched = projectilesLaunched;
                AdjacentLinks = adjacentLinks;
            }

            public bool Victory { get; }
            public float RemainingHullFraction { get; }
            public double SimulatedSeconds { get; }
            public int FriendlySpawns { get; }
            public int EnemySpawns { get; }
            public int ProjectilesLaunched { get; }
            public int AdjacentLinks { get; }
        }

        internal static StageSimResult SimulateStage(BBadsCampaignSession session, BBadsStageDefinition stage, Random rng)
        {
            // 1. Place active bag items onto a real BackpackGrid and measure real adjacency charge links.
            int unlockedCount = Math.Clamp(session.BagCapacity, 4, 28);
            var unlockedCells = new List<GridCell>(unlockedCount);
            for (int y = 0; y < 6 && unlockedCells.Count < unlockedCount; y++)
            {
                for (int x = 0; x < 7 && unlockedCells.Count < unlockedCount; x++)
                    unlockedCells.Add(new GridCell(x, y));
            }
            var grid = new BackpackGrid(columns: 7, rows: 6, initialUnlocked: unlockedCells);
            var placements = new List<(BackpackPlacement Placement, BBadsShopItemDefinition Def, int Tier)>();
            var activeItems = session.Inventory
                .Where(item => !item.InReserve)
                .OrderByDescending(item => item.EvolutionTier)
                .ThenBy(item => item.ItemId, StringComparer.Ordinal)
                .ToList();

            foreach (BBadsOwnedItem owned in activeItems)
            {
                BBadsShopItemDefinition def = BBadsCampaignRules.GetShopItem(owned.ItemId);
                GridCell[] footprint = def.SlotSize >= 2
                    ? new[] { new GridCell(0, 0), new GridCell(1, 0) }
                    : new[] { new GridCell(0, 0) };
                var itemDef = new BackpackItemDefinition(def.Id, footprint);

                foreach (GridCell anchor in unlockedCells)
                {
                    if (grid.TryPlaceNew(itemDef, anchor, out BackpackPlacement placed))
                    {
                        placements.Add((placed, def, owned.EvolutionTier));
                        break;
                    }
                }
            }

            int adjacentLinks = 0;
            foreach (var entry in placements)
            {
                if (entry.Def.PrimarySynergy != BBadsSynergyTag.TideCharge &&
                    entry.Def.SecondarySynergy != BBadsSynergyTag.TideCharge)
                    continue;
                IReadOnlyList<BackpackPlacement> neighbors = grid.GetAdjacentItems(entry.Placement);
                adjacentLinks += neighbors.Count;
            }

            // 2. Configure real fixed-step BBadsBattleLane from live campaign modifiers & backpack stats.
            BBadsCombatStatsSnapshot stats = session.GetEffectiveCombatSnapshot();
            BBadsUnitCombatModifiers mods = session.GetPlayerUnitCombatModifiers();

            float playerUnitDamage = MathF.Max(2.5f, (4.5f + stats.AttackPower * 0.22f) * mods.AttackMultiplier);
            float playerUnitHealth = MathF.Max(14f, (18f + stats.Armor * 2.4f + stats.BaseHullMax * 0.10f) * mods.HealthMultiplier);
            float synergyBonus = 1f + stats.ActiveSynergyCount * 0.14f + Math.Min(6, adjacentLinks) * 0.055f;
            float hazardChargeScale = stage.Hazard == BBadsHazardKind.FrostMist ? 0.91f :
                stage.Hazard == BBadsHazardKind.ThunderStorm ? 1.07f : 1.0f;
            float hazardEnemyCadenceScale = stage.Hazard switch
            {
                BBadsHazardKind.FrenzySwarm => 1.12f,
                BBadsHazardKind.IronFortification => 1.08f,
                BBadsHazardKind.VenomSpore => 1.06f,
                _ => 1.0f
            };

            // Normalize unit strength relative to stage enemy scaling so lane clashes reflect actual stage tier.
            float enemyScale = MathF.Max(0.75f, (stage.EnemyHealthMultiplier * 0.55f + stage.EnemyAttackMultiplier * 0.45f) *
                (stage.IsBossStage ? 1.09f : 1.0f));
            float relativeDamage = MathF.Max(2.0f, playerUnitDamage / MathF.Sqrt(enemyScale));

            var lane = new BBadsBattleLane(
                damage: relativeDamage,
                speedPerTick: 0.055f,
                range: 0.85f,
                health: MathF.Max(14f, playerUnitHealth * 0.55f),
                projectileSpeedPerTick: 0.18f,
                attackIntervalTicks: 24,
                windupTicks: 6);

            // Real charge cadence (in seconds) driven by backpack charge rate + real grid adjacency links.
            double playerPowerFactor = Math.Max(0.35,
                ((stats.AttackPower * mods.AttackMultiplier * stats.ChargeRate * synergyBonus) +
                 (stats.Armor * 4.2) + (stats.BaseHullMax * 0.30)) / 90.0);
            double variance = 0.94 + rng.NextDouble() * 0.12;
            double playerSummonIntervalTicks = Math.Clamp(115.0 / (playerPowerFactor * hazardChargeScale * variance), 28.0, 220.0);

            double enemyPressure = (50.0 + stage.EnemyWaveBudget * 0.82) * hazardEnemyCadenceScale * (stage.IsBossStage ? 1.08 : 1.0) / 90.0;
            double enemySummonIntervalTicks = Math.Clamp(112.0 / Math.Max(0.35, enemyPressure), 30.0, 210.0);

            int totalTicks = stage.WaveCount * 16 * TicksPerSecond;
            double playerCharge = playerSummonIntervalTicks * 0.65;
            double enemyCharge = enemySummonIntervalTicks * 0.45;
            int friendlySpawns = 0;
            int enemySpawns = 0;
            int executedTicks = 0;

            for (int tick = 1; tick <= totalTicks; tick++)
            {
                executedTicks = tick;
                playerCharge += 1.0;
                enemyCharge += 1.0;

                if (playerCharge >= playerSummonIntervalTicks)
                {
                    playerCharge -= playerSummonIntervalTicks;
                    int before = lane.Spawned;
                    lane.Summon(side: 0);
                    if (lane.Spawned > before) friendlySpawns++;
                }

                if (enemyCharge >= enemySummonIntervalTicks)
                {
                    enemyCharge -= enemySummonIntervalTicks;
                    int before = lane.Spawned;
                    lane.Summon(side: 1);
                    if (lane.Spawned > before) enemySpawns++;
                }

                lane.Advance(tick);

                // Early end if either base falls!
                if (lane.Health(0) <= 0f || lane.Health(1) <= 0f)
                    break;
            }

            double simSeconds = executedTicks / (double)TicksPerSecond;
            session.Tick(simSeconds);

            float playerHullFrac = Math.Clamp(lane.Health(0) / BBadsBattleLane.BaseHealth, 0f, 1f);
            float enemyHullFrac = Math.Clamp(lane.Health(1) / BBadsBattleLane.BaseHealth, 0f, 1f);
            bool victory = lane.Health(0) > 0f && (lane.Health(1) <= 0f || playerHullFrac >= enemyHullFrac);

            return new StageSimResult(
                victory: victory,
                remainingHullFraction: Math.Max(0.25f, playerHullFrac),
                simulatedSeconds: simSeconds,
                friendlySpawns: friendlySpawns,
                enemySpawns: enemySpawns,
                projectilesLaunched: lane.ProjectilesLaunched,
                adjacentLinks: adjacentLinks);
        }
    }
}
