using System;
using System.Linq;
using BBads.Combat;
using BBads.Data;
using Test.Application.BBads.Session;
using Test.Domain.BBads;
using UnityEngine;
using Point = System.Numerics.Vector2;

namespace BBads.Timeline
{
    public sealed class ScenarioRunner : MonoBehaviour
    {
        [SerializeField] ScenarioDefinition scenario;
        [SerializeField] bool playOnStart = true;
        [SerializeField] bool useUnscaledTime;

        BBadsSpawnSchedule schedule;
        BBadsBattleClock clock;
        ScenarioDefinition authoredScenario;
        ScenarioDefinition campaignScenario;

        public event Action<EnemySpawnEvent> EnemySpawnRequested;
        public event Action<ItemSpawnEvent> ItemSpawnRequested;
        public event Action Completed;

        public ScenarioDefinition Scenario => scenario;
        public float Elapsed => schedule?.Elapsed ?? 0f;
        public bool IsPlaying => schedule?.IsPlaying ?? false;

        void Start()
        {
            if (playOnStart && scenario != null)
                Play();
        }

        internal void SetClock(BBadsBattleClock value) => clock = value;

        void Update()
        {
            float delta = useUnscaledTime
                ? clock != null ? clock.UnscaledDelta : Time.unscaledDeltaTime
                : clock != null ? clock.Delta : Time.deltaTime;
            if (delta > 0f)
                Tick(delta);
        }

        public void SetScenario(ScenarioDefinition value)
        {
            schedule?.Dispose();
            schedule = null;
            DestroyCampaignScenario();
            scenario = value;
            authoredScenario = value;
        }

        internal bool PrepareCampaignStage(BBadsStageDefinition stage, bool arrangeOpeningPair,
            out ItemSpawnEvent openingFish, out ItemSpawnEvent openingCat)
        {
            openingFish = null;
            openingCat = null;
            ScenarioDefinition source = authoredScenario != null ? authoredScenario : scenario;
            if (source == null)
                return false;

            var enemies = BBadsCampaignWaves.Build(stage, source.EnemySpawns.Where(spawn => spawn != null)
                .Select(spawn => new EnemySpawn(spawn.time, spawn.unitId, new Point(spawn.position.x, spawn.position.y))));
            if (enemies.Count == 0)
                return false;

            var next = ScriptableObject.CreateInstance<ScenarioDefinition>();
            next.LoadCampaignData(source, $"campaign_{stage.StageNumber}", enemies.Select(ToEnemySpawnEvent),
                stage.WaveCount, stage.WaveCount * BBadsCampaignWaves.WaveSeconds,
                stage.EnemyHealthMultiplier, stage.EnemyAttackMultiplier,
                stage.IsBossStage, stage.BossUnitId, stage.IsBossStage ? BBadsCampaignWaves.BossOvertimeSeconds : 0f);
            if (arrangeOpeningPair && !next.TryTakeOpeningPair(out openingFish, out openingCat))
            {
                Destroy(next);
                return false;
            }
            schedule?.Dispose();
            schedule = null;
            authoredScenario = source;
            DestroyCampaignScenario();
            campaignScenario = next;
            scenario = next;
            return true;
        }

        public void Play()
        {
            if (scenario == null)
            {
                Debug.LogError("ScenarioRunner requires a ScenarioDefinition.", this);
                return;
            }

            if (schedule == null)
                CreateSchedule();
            schedule.Play();
        }

        void CreateSchedule()
        {
            schedule = new BBadsSpawnSchedule(scenario.Duration,
                scenario.EnemySpawns.Where(spawn => spawn != null).Select(spawn =>
                    new EnemySpawn(spawn.time, spawn.unitId, new Point(spawn.position.x, spawn.position.y))),
                scenario.ItemSpawns.Where(spawn => spawn != null).Select(spawn =>
                    new ItemSpawn(spawn.appearTime, spawn.itemId, spawn.placeTime, spawn.x, spawn.y)));
            schedule.EnemySpawnRequested += spawn => EnemySpawnRequested?.Invoke(ToEnemySpawnEvent(spawn));
            schedule.ItemSpawnRequested += spawn => ItemSpawnRequested?.Invoke(new ItemSpawnEvent
            {
                appearTime = spawn.AppearTime, itemId = spawn.ItemId, placeTime = spawn.PlaceTime,
                x = spawn.X, y = spawn.Y
            });
            schedule.Completed += () => Completed?.Invoke();
        }

        public void Pause() => schedule?.Pause();
        public void ResetRun() => schedule?.ResetRun();
        public void Tick(float deltaTime) => schedule?.Tick(deltaTime);

        static EnemySpawnEvent ToEnemySpawnEvent(EnemySpawn spawn) => new EnemySpawnEvent
        {
            time = spawn.Time, unitId = spawn.UnitId, position = new Vector2(spawn.Position.X, spawn.Position.Y)
        };

        void DestroyCampaignScenario()
        {
            if (campaignScenario != null)
                Destroy(campaignScenario);
            campaignScenario = null;
        }

        void OnDestroy()
        {
            schedule?.Dispose();
            DestroyCampaignScenario();
        }
    }
}
