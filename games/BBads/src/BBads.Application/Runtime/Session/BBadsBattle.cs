using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using BBads.Application.Configuration;
using BBads.Domain;

namespace BBads.Application.Session
{
    public enum BattleResult { Running, Victory, BaseFallen, BossEscaped }

    public sealed class BattleUnit
    {
        internal BattleUnit(BBadsUnit definition, Vector2 position, float health, float power, float armor, bool boss)
        {
            Definition = definition;
            Position = position;
            Health = MaxHealth = health;
            Power = power;
            Armor = armor;
            IsBoss = boss;
        }

        public BBadsUnit Definition { get; }
        public Vector2 Position { get; internal set; }
        public float Health { get; internal set; }
        public float MaxHealth { get; }
        public bool IsBoss { get; }
        internal float Power { get; }
        internal float Armor { get; }
        internal float ReadyAt { get; set; }
    }

    public sealed class BattleShot
    {
        internal BattleShot(BattleUnit source, BattleUnit target, BBadsAttackProfile profile, float due)
        {
            Source = source;
            Target = target;
            Profile = profile;
            Due = due;
            Start = source.Position;
            Position = Start;
            Aim = target?.Position ?? BBadsBattle.BasePosition;
        }

        public Vector2 Position { get; internal set; }
        public BBadsAttackProfile Profile { get; }
        public bool IsVisible { get; internal set; }
        internal Vector2 Start { get; }
        internal Vector2 Aim { get; }
        internal BattleUnit Source { get; }
        internal BattleUnit Target { get; }
        internal float Due { get; }
    }

    public sealed class BBadsBattle : IDisposable
    {
        public static readonly Vector2 BasePosition = new Vector2(-2.6f, 0.45f);
        private readonly BBadsContent content;
        private BBadsSpawnSchedule schedule;
        private readonly BBadsSummonPositions summons;
        private readonly BBadsCampaignSession campaign;
        private readonly List<BattleUnit> units = new List<BattleUnit>();
        private readonly List<BattleUnit> defenders = new List<BattleUnit>();
        private readonly List<BattleUnit> invaders = new List<BattleUnit>();
        private readonly List<BattleShot> shots = new List<BattleShot>();
        private bool bossDefeated;
        private bool opened;
        private readonly EnemySpawn[] enemies;
        private readonly ItemSpawn[] drops;
        private readonly float duration;
        private readonly List<BattleCard> purchased = new List<BattleCard>();

        public BBadsBattle(BBadsContent content, BBadsCampaignSession campaign = null, bool arrangePair = false)
        {
            this.content = content;
            this.campaign = campaign;
            Stage = campaign?.CurrentStage;
            Hull = MaxHull = campaign?.HullMax ?? BBadsCampaignRules.BaseHullPoints;
            Backpack = new BBadsBattleBackpack(content);
            Units = units.AsReadOnly();
            Shots = shots.AsReadOnly();

            BBadsScenario scenario = content.Scenario;
            enemies = scenario.EnemySpawns.Select(row => new EnemySpawn(row.Time, row.EnemyId, new Vector2(row.X, row.Y))).ToArray();
            var itemSpawns = scenario.ItemSpawns.Select(row => new ItemSpawn(row.AppearTime, row.ItemId, row.PlaceTime, row.X, row.Y));
            if (Stage != null)
            {
                enemies = BBadsCampaignWaves.Build(Stage, enemies).ToArray();
                WaveLimit = Stage.WaveCount * BBadsCampaignWaves.WaveSeconds;
                duration = WaveLimit + (Stage.IsBossStage ? BBadsCampaignWaves.BossOvertimeSeconds : 0f);
                itemSpawns = itemSpawns.Where(row => row.AppearTime <= WaveLimit && (!row.HasScheduledPlacement || row.PlaceTime <= WaveLimit));
                foreach (BBadsOwnedItem item in campaign.Inventory.Where(owned => !owned.InReserve))
                {
                    string id = BBadsContent.ResolveShopItem(item);
                    BattleCard card = Backpack.Add(id);
                    purchased.Add(card);
                    if (!arrangePair) Backpack.AutoPlace(card);
                }

            }
            else
            {
                duration = Math.Max(enemies.Max(row => row.Time), itemSpawns.Max(row => Math.Max(row.AppearTime, row.PlaceTime))) + 2f;
                WaveLimit = duration;
            }

            summons = new BBadsSummonPositions(scenario.SummonPositions.Select(row => new Vector2(row.X, row.Y)));
            drops = itemSpawns.ToArray();
            IsArranging = arrangePair;
            if (arrangePair)
            {
                ItemSpawn fish = drops.First(drop => drop.ItemId == "Fish1");
                ItemSpawn cat = drops.First(drop => drop.ItemId == "CatRocket1");
                Backpack.Add(fish.ItemId);
                Backpack.Add(cat.ItemId);
                ConfigureSchedule(drops.Where(drop => drop != fish && drop != cat));
            }
            else
            {
                ConfigureSchedule(drops);
                Start();
            }
        }

        public BBadsStageDefinition Stage { get; }
        public BBadsBattleBackpack Backpack { get; private set; }
        public IReadOnlyList<BattleUnit> Units { get; }
        public IReadOnlyList<BattleShot> Shots { get; }
        public float Hull { get; private set; }
        public float MaxHull { get; }
        public float Elapsed => schedule.Elapsed;
        public float WaveLimit { get; }
        public float Duration => schedule.Duration;
        public int FriendlySpawns { get; private set; }
        public int EnemySpawns { get; private set; }
        public bool IsArranging { get; private set; }
        public bool FocusBoss { get; set; }
        public BattleResult Result { get; private set; }

        public void Start(bool skipLayout = false)
        {
            if (opened) return;
            if (skipLayout && IsArranging)
            {
                Backpack = new BBadsBattleBackpack(content);
                foreach (BattleCard card in purchased)
                    Backpack.AutoPlace(Backpack.Add(card.Item.Id));
                ConfigureSchedule(drops);
            }
            if (campaign != null && !campaign.BeginStageCombat())
                throw new InvalidOperationException("A campaign battle must start from the intermission.");
            IsArranging = false;
            opened = true;
            schedule.Play();
        }

        private void ConfigureSchedule(IEnumerable<ItemSpawn> items)
        {
            schedule?.Dispose();
            schedule = new BBadsSpawnSchedule(duration, enemies, items);
            schedule.EnemySpawnRequested += row => Spawn(row.UnitId, row.Position);
            schedule.ItemSpawnRequested += row => Backpack.Add(row.ItemId, row.HasScheduledPlacement ? row : null);
        }

        public void Tick(float delta)
        {
            if (!opened || Result != BattleResult.Running || delta <= 0 || !float.IsFinite(delta)) return;
            schedule.Tick(delta);
            campaign?.Tick(delta);
            Backpack.Tick(delta, Elapsed, campaign?.ChargeRate ?? 1f, id =>
            {
                if (summons.TryTakeNext(out Vector2 position)) Spawn(id, position);
            });

            foreach (BattleUnit unit in units)
                if (unit.Health > 0) MoveOrAttack(unit, delta);

            for (int i = shots.Count - 1; i >= 0; i--)
                if (StepShot(shots[i], delta)) shots.RemoveAt(i);

            foreach (BattleUnit unit in units)
                bossDefeated |= unit.IsBoss && unit.Health <= 0;
            units.RemoveAll(unit => unit.Health <= 0);
            defenders.RemoveAll(unit => unit.Health <= 0);
            invaders.RemoveAll(unit => unit.Health <= 0);

            if (Hull <= 0) Finish(BattleResult.BaseFallen);
            else if (Stage?.IsBossStage == true && bossDefeated && Elapsed >= WaveLimit) Finish(BattleResult.Victory);
            else if (schedule.IsCompleted) Finish(Stage?.IsBossStage == true && !bossDefeated ? BattleResult.BossEscaped : BattleResult.Victory);
        }

        private void Spawn(string id, Vector2 position)
        {
            BBadsUnit row = content.Unit(id);
            bool player = row.Camp == BBadsUnitCamp.Player;
            var bonuses = campaign?.GetPlayerUnitCombatModifiers();
            float health = row.MaxHealth * (player ? bonuses?.HealthMultiplier ?? 1f : Stage?.EnemyHealthMultiplier ?? 1f);
            float attack = row.Attack * (player ? bonuses?.AttackMultiplier ?? 1f : Stage?.EnemyAttackMultiplier ?? 1f);
            bool boss = Stage?.IsBossStage == true && string.Equals(Stage.BossUnitId, id, StringComparison.OrdinalIgnoreCase);
            var unit = new BattleUnit(row, position, health, attack, player ? bonuses?.Armor ?? 0f : 0f, boss);
            units.Add(unit);
            (player ? defenders : invaders).Add(unit);
            if (player) FriendlySpawns++;
            else EnemySpawns++;
        }

        private void MoveOrAttack(BattleUnit unit, float delta)
        {
            bool friendly = unit.Definition.Camp == BBadsUnitCamp.Player;
            BattleUnit target = null;
            float distance = unit.Definition.SearchRange;
            foreach (BattleUnit other in friendly ? invaders : defenders)
            {
                if (other.Health <= 0) continue;
                float candidate = Vector2.Distance(other.Position, unit.Position);
                if (friendly && FocusBoss && other.IsBoss && candidate <= unit.Definition.AttackRange + other.Definition.BodyRadius)
                {
                    target = other;
                    break;
                }
                if (candidate >= distance) continue;
                distance = candidate;
                target = other;
            }

            if (friendly && target == null) return;
            Vector2 position = target?.Position ?? BasePosition;
            float range = unit.Definition.AttackRange + (target?.Definition.BodyRadius ?? 0.18f);
            float gap = Vector2.Distance(position, unit.Position);
            if (gap > range)
            {
                unit.Position = MoveTowards(unit.Position, position, Math.Min(gap - range, unit.Definition.MoveSpeed * delta));
                return;
            }
            if (unit.ReadyAt > Elapsed) return;
            BBadsAttackProfile profile = content.Attack(unit.Definition.AttackProfileId);
            shots.Add(new BattleShot(unit, target, profile, Elapsed + profile.HitDelay));
            unit.ReadyAt = Elapsed + unit.Definition.AttackInterval;
        }

        private bool StepShot(BattleShot shot, float delta)
        {
            if (Elapsed < shot.Due) return false;
            Vector2 destination = shot.Profile.ProjectileTrajectory == BBadsProjectileTrajectory.Homing
                ? shot.Target?.Position ?? BasePosition
                : shot.Aim;
            if (!shot.Source.Definition.IsMelee && !string.IsNullOrEmpty(shot.Profile.ProjectileResourcePath))
            {
                shot.IsVisible = true;
                shot.Position = MoveTowards(shot.Position, destination, shot.Profile.ProjectileSpeed * delta);
                if (Vector2.DistanceSquared(shot.Position, destination) > 0.0001f) return false;
            }

            if (shot.Target == null)
            {
                Hull = BBadsCombatRules.ApplyDamage(Hull, shot.Source.Power).RemainingHealth;
                return true;
            }
            if (shot.Source.Definition.AoeRange > 0)
            {
                List<BattleUnit> targets = shot.Source.Definition.Camp == BBadsUnitCamp.Player ? invaders : defenders;
                foreach (BattleUnit unit in targets)
                    if (Vector2.Distance(unit.Position, destination) <= shot.Source.Definition.AoeRange)
                        Damage(unit, shot.Source.Power);
            }
            else if (Vector2.Distance(shot.Target.Position, destination) <= shot.Target.Definition.BodyRadius + shot.Source.Definition.AttackSize)
            {
                Damage(shot.Target, shot.Source.Power);
            }
            return true;
        }

        private static void Damage(BattleUnit target, float damage)
        {
            if (target.Health <= 0) return;
            float effective = target.Armor > 0f ? Math.Max(1f, damage * 100f / (100f + target.Armor * 4f)) : damage;
            target.Health = BBadsCombatRules.ApplyDamage(target.Health, effective).RemainingHealth;
        }

        private static Vector2 MoveTowards(Vector2 from, Vector2 to, float amount)
        {
            Vector2 difference = to - from;
            float length = difference.Length();
            return length <= amount ? to : from + difference * (amount / length);
        }

        private void Finish(BattleResult result)
        {
            schedule.Pause();
            Result = result;
            if (campaign == null) return;
            if (result == BattleResult.Victory) campaign.CompleteStageVictory(Hull / MaxHull);
            else campaign.CompleteStageDefeat();
        }

        public void Dispose() => schedule.Dispose();
    }
}
