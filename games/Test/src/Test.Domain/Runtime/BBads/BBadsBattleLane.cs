using System;
using System.Collections.Generic;

namespace Test.Domain.BBads
{
    public sealed class BBadsBattleLane
    {
        public const float BasePosition = 3.5f;
        public const int BaseHealth = 40;
        public const int UnitsPerSide = 6;
        public const int ProjectileLimit = 24;

        public sealed class Unit
        {
            internal Unit(int id, int side, float position, float health)
            {
                Id = id;
                Side = side;
                Position = position;
                Health = health;
            }
            public int Id { get; }
            public int Side { get; }
            public float Position { get; internal set; }
            public float Health { get; internal set; }
            public int NextShot { get; internal set; }
        }

        public sealed class Shot
        {
            internal Shot(int id, int side, int targetId, float position, int launchTick)
            {
                Id = id;
                Side = side;
                TargetId = targetId;
                Position = position;
                LaunchTick = launchTick;
            }
            public int Id { get; }
            public int Side { get; }
            public int TargetId { get; }
            public float Position { get; internal set; }
            public int LaunchTick { get; }
        }

        private readonly List<Unit> units = new List<Unit>();
        private readonly List<Shot> shots = new List<Shot>();
        private readonly float[] bases = { BaseHealth, BaseHealth };
        private readonly int[] counts = new int[2];
        private readonly float damage, speed, range, shotSpeed;
        private readonly int interval, windup;
        private int nextId;

        public BBadsBattleLane(float damage, float speedPerTick, float range, float health,
            float projectileSpeedPerTick, int attackIntervalTicks, int windupTicks)
        {
            this.damage = damage;
            speed = speedPerTick;
            this.range = range;
            UnitHealth = health;
            shotSpeed = projectileSpeedPerTick;
            interval = attackIntervalTicks;
            windup = windupTicks;
        }

        public float UnitHealth { get; }
        public IReadOnlyList<Unit> Units => units;
        public IReadOnlyList<Shot> Shots => shots;
        public float Health(int side) => bases[side];
        public int Spawned { get; private set; }
        public int Removed { get; private set; }
        public int ProjectilesLaunched { get; private set; }
        public int BaseHits { get; private set; }

        public void Summon(int side)
        {
            if (counts[side] >= UnitsPerSide) return;
            units.Add(new Unit(++nextId, side, PositionOfBase(side) * .92f, UnitHealth));
            counts[side]++;
            Spawned++;
        }

        public (bool FirstHit, bool SecondHit) Advance(int tick)
        {
            foreach (var unit in units)
            {
                int enemy = 1 - unit.Side;
                var target = FindTarget(unit, enemy);
                float position = target?.Position ?? PositionOfBase(enemy);
                float distance = Math.Abs(position - unit.Position);
                if (distance > range + .0001f)
                {
                    unit.Position = MoveTowards(unit.Position, position, Math.Min(speed, distance - range));
                    continue;
                }
                if (tick < unit.NextShot || shots.Count >= ProjectileLimit) continue;
                shots.Add(new Shot(++nextId, unit.Side, target?.Id ?? 0, unit.Position, tick + windup));
                unit.NextShot = tick + interval;
            }
            float first = bases[0], second = bases[1];
            for (int index = 0; index < shots.Count;)
            {
                var shot = shots[index];
                if (AdvanceShot(shot, tick)) shots.RemoveAt(index);
                else index++;
            }
            for (int index = units.Count - 1; index >= 0; index--)
            {
                if (units[index].Health > 0) continue;
                counts[units[index].Side]--;
                units.RemoveAt(index);
                Removed++;
            }
            return (bases[0] < first, bases[1] < second);
        }

        public void ClearShots() => shots.Clear();

        public static float PositionOfBase(int side) => side == 0 ? -BasePosition : BasePosition;

        private Unit FindTarget(Unit source, int enemy)
        {
            Unit nearest = null;
            float best = Math.Abs(PositionOfBase(enemy) - source.Position);
            foreach (var unit in units)
            {
                if (unit.Side != enemy) continue;
                float distance = Math.Abs(source.Position - unit.Position);
                if (distance >= best) continue;
                best = distance;
                nearest = unit;
            }
            return nearest;
        }

        private bool AdvanceShot(Shot shot, int tick)
        {
            if (tick < shot.LaunchTick) return false;
            if (tick == shot.LaunchTick) ProjectilesLaunched++;
            int enemy = 1 - shot.Side;
            var target = shot.TargetId == 0 ? null : units.Find(unit => unit.Id == shot.TargetId && unit.Health > 0);
            if (shot.TargetId != 0 && target == null) return true;
            float position = target?.Position ?? PositionOfBase(enemy);
            if (Math.Abs(position - shot.Position) > shotSpeed)
            {
                shot.Position = MoveTowards(shot.Position, position, shotSpeed);
                return false;
            }
            if (target != null) target.Health = BBadsCombatRules.ApplyDamage(target.Health, damage).RemainingHealth;
            else if (bases[enemy] > 0)
            {
                bases[enemy] = BBadsCombatRules.ApplyDamage(bases[enemy], damage).RemainingHealth;
                BaseHits++;
            }
            return true;
        }

        private static float MoveTowards(float from, float to, float step) =>
            from + Math.Sign(to - from) * Math.Min(step, Math.Abs(to - from));
    }
}
