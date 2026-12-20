using System;
using System.Collections.Generic;
using System.Linq;
using Test.Domain.BBads;

namespace Test.Application.BBads.Session
{
    public static class BBadsCampaignWaves
    {
        public const float WaveSeconds = 16f;
        public const float BossOvertimeSeconds = 20f;

        private const float FirstFormationTime = 12f;
        private const float ReinforcementDelay = 2f;
        private const int BudgetPerEnemy = 12;

        public static IReadOnlyList<EnemySpawn> Build(BBadsStageDefinition stage, IEnumerable<EnemySpawn> authoredSpawns)
        {
            if (stage == null)
                throw new ArgumentNullException(nameof(stage));
            if (authoredSpawns == null)
                throw new ArgumentNullException(nameof(authoredSpawns));
            if (stage.WaveCount <= 0)
                throw new ArgumentOutOfRangeException(nameof(stage));

            EnemySpawn[][] formations = authoredSpawns
                .Where(spawn => spawn != null && IsRegularEnemy(stage, spawn.UnitId))
                .OrderBy(spawn => spawn.Time)
                .GroupBy(spawn => spawn.Time)
                .Select(group => group.OrderBy(spawn => Math.Abs(spawn.Position.Y)).ToArray())
                .ToArray();
            if (formations.Length == 0)
                return Array.Empty<EnemySpawn>();

            EnemySpawn[][] volleys = formations.Where(formation => formation.Length > 1).ToArray();
            if (volleys.Length == 0)
                volleys = formations;

            int formationIndex = Math.Clamp((stage.StageNumber - 1) / 2, 0, volleys.Length - 1);
            EnemySpawn[] selected = volleys[formationIndex];
            int budgeted = (int)Math.Ceiling((double)stage.EnemyWaveBudget / BudgetPerEnemy);
            int enemyCount = Math.Clamp(budgeted, stage.WaveCount, stage.WaveCount * selected.Length);
            int regularCount = enemyCount / stage.WaveCount;
            int extraWaves = enemyCount % stage.WaveCount;
            var result = new List<EnemySpawn>(enemyCount);
            for (int wave = 0; wave < stage.WaveCount; wave++)
            {
                int waveSize = regularCount + (wave >= stage.WaveCount - extraWaves ? 1 : 0);
                float time = wave == 0 ? FirstFormationTime : wave * WaveSeconds + ReinforcementDelay;
                for (int index = 0; index < waveSize; index++)
                {
                    EnemySpawn authored = selected[index];
                    bool bossSpawn = stage.IsBossStage && wave == stage.WaveCount - 1 && index == 0;
                    result.Add(new EnemySpawn(time, bossSpawn ? stage.BossUnitId : authored.UnitId, authored.Position));
                }
            }
            return result;
        }

        private static bool IsRegularEnemy(BBadsStageDefinition stage, string unitId)
        {
            return !string.IsNullOrWhiteSpace(unitId) &&
                   !unitId.EndsWith("Boss", StringComparison.OrdinalIgnoreCase) &&
                   (!stage.IsBossStage || !string.Equals(unitId, stage.BossUnitId, StringComparison.OrdinalIgnoreCase));
        }
    }
}
