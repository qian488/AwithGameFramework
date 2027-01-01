using System;
using System.Collections.Generic;
using Test.Domain.Combat;

namespace Test.Application.Combat
{
    public enum CombatMapId { CedarGrove, SaltCauseway, EmberFoundry }
    public enum EnemyWeapon { ShortSword, TwinBlades, Spear, Poleaxe, ShieldMace, Maul }

    public sealed class MapEnemy
    {
        internal MapEnemy(string name, EnemyWeapon weapon, int health, int posture, int cooldown, float speed, float lunge,
            bool guards, Strike[] opening, Strike[] followUp = null, Strike[] desperation = null)
        {
            Name = name;
            Weapon = weapon;
            Health = health;
            Posture = posture;
            Cooldown = cooldown;
            Speed = speed;
            Lunge = lunge;
            Guards = guards;
            Opening = opening;
            FollowUp = followUp;
            Desperation = desperation;
        }

        public string Name { get; }
        public EnemyWeapon Weapon { get; }
        internal int Health { get; }
        internal int Posture { get; }
        internal int Cooldown { get; }
        internal float Speed { get; }
        internal float Lunge { get; }
        internal bool Guards { get; }
        private Strike[] Opening { get; }
        private Strike[] FollowUp { get; }
        private Strike[] Desperation { get; }

        internal Strike[] Moves(int attack, int health, int? maxHealth = null, BossPhase? bossPhase = null)
        {
            if (bossPhase.HasValue)
            {
                if (bossPhase.Value == BossPhase.Phase3Desperation && Desperation != null)
                    return Desperation;
                if (bossPhase.Value == BossPhase.Phase2Enrage && FollowUp != null)
                    return attack % 3 == 2 && Opening != null ? Opening : FollowUp;
                return Opening;
            }
            return Desperation != null && (long)health * 2 <= (maxHealth ?? Health)
                ? Desperation
                : FollowUp != null && attack % 2 != 0 ? FollowUp : Opening;
        }
    }

    public sealed class CombatMap
    {
        private CombatMap(CombatMapId id, string name, string advice, string bossAdvice, float gateDepth, int guards,
            MapEnemy patrol, MapEnemy boss, AdventureRegionId? regionId = null)
        {
            Id = id;
            Name = name;
            Advice = advice;
            BossAdvice = bossAdvice;
            GateDepth = gateDepth;
            Guards = guards;
            Patrol = patrol;
            Boss = boss;
            RegionId = regionId;
        }

        public CombatMapId Id { get; }
        public AdventureRegionId? RegionId { get; }
        public string Name { get; }
        public string Advice { get; }
        public string BossAdvice { get; }
        public float GateDepth { get; }
        public int Guards { get; }
        public MapEnemy Patrol { get; }
        public MapEnemy Boss { get; }

        internal CombatMap WithBoss(MapEnemy boss, string advice, AdventureRegionId? regionId = null) =>
            new CombatMap(Id, Name, Advice, advice, GateDepth, Guards, Patrol, boss, regionId ?? RegionId);

        internal CombatMap WithRegion(AdventureRegionId regionId) =>
            new CombatMap(Id, Name, Advice, BossAdvice, GateDepth, Guards, Patrol, Boss, regionId);

        public static CombatMap ForAdventureRegion(AdventureRegionId region) => region switch
        {
            AdventureRegionId.CedarOutskirts => Routes[0].WithBoss(
                new MapEnemy("Grove Outrider", EnemyWeapon.ShortSword, 88, 89, 59, 3.1f, .48f, false,
                    new[] { new Strike(34, 4, 36, 19, 19, 2.25f, 95, StrikeKind.Normal) },
                    new[]
                    {
                        new Strike(30, 4, 8, 17, 18, 2.30f, 96, StrikeKind.Combo),
                        new Strike(24, 5, 35, 22, 22, 2.44f, 108, StrikeKind.Combo)
                    },
                    new[]
                    {
                        new Strike(26, 4, 6, 17, 19, 2.30f, 98, StrikeKind.Combo),
                        new Strike(18, 4, 10, 19, 21, 2.38f, 104, StrikeKind.Combo),
                        new Strike(46, 5, 40, 27, 26, 2.55f, 118, StrikeKind.Heavy)
                    }),
                "Watch the blade draw back. Deflect the cut, then punish the recovery.",
                AdventureRegionId.CedarOutskirts),
            AdventureRegionId.MistwoodBridge => Routes[0].WithRegion(AdventureRegionId.MistwoodBridge),
            AdventureRegionId.SaltCauseway => Routes[1].WithRegion(AdventureRegionId.SaltCauseway),
            AdventureRegionId.TidalBastion => Routes[1].WithBoss(
                new MapEnemy("Tidebreaker Warden", EnemyWeapon.ShieldMace, 128, 124, 66, 2.3f, .45f, true,
                    new[]
                    {
                        new Strike(41, 4, 15, 20, 20, 2.25f, 80, StrikeKind.Combo),
                        new Strike(31, 5, 43, 24, 28, 2.6f, 112, StrikeKind.Combo)
                    },
                    new[] { new Strike(55, 5, 48, 29, 31, 2.7f, 125, StrikeKind.Heavy) },
                    new[]
                    {
                        new Strike(34, 4, 10, 20, 22, 2.35f, 92, StrikeKind.Combo),
                        new Strike(26, 4, 12, 23, 25, 2.55f, 110, StrikeKind.Combo),
                        new Strike(52, 6, 48, 32, 34, 2.8f, 130, StrikeKind.Heavy)
                    }),
                "Circle the shield or wait out both mace swings before countering.",
                AdventureRegionId.TidalBastion),
            AdventureRegionId.EmberFoundry => Routes[2].WithRegion(AdventureRegionId.EmberFoundry),
            AdventureRegionId.AshSovereignSanctum => Routes[2].WithBoss(
                new MapEnemy("Ash Sovereign", EnemyWeapon.Maul, 147, 135, 65, 2.55f, .65f, false,
                    new[] { new Strike(63, 6, 43, 29, 28, 2.9f, 112, StrikeKind.Heavy) },
                    new[]
                    {
                        new Strike(45, 5, 13, 22, 21, 2.65f, 98, StrikeKind.Combo),
                        new Strike(35, 6, 45, 28, 30, 3.05f, 130, StrikeKind.Heavy)
                    },
                    new[]
                    {
                        new Strike(43, 5, 12, 22, 21, 2.65f, 105, StrikeKind.Combo),
                        new Strike(34, 5, 12, 24, 25, 2.8f, 118, StrikeKind.Combo),
                        new Strike(54, 6, 52, 31, 32, 3.15f, 140, StrikeKind.Heavy)
                    }),
                "When the Sovereign is wounded, wait for the delayed third slam.",
                AdventureRegionId.AshSovereignSanctum),
            _ => throw new ArgumentOutOfRangeException(nameof(region))
        };

        public static IReadOnlyList<CombatMap> Routes { get; } = Array.AsReadOnly(new[]
        {
            new CombatMap(CombatMapId.CedarGrove, "Cedar Grove", "Deflect the quick cuts.", "Watch for a third cut at low health.", 16, 3,
                new MapEnemy("Grove Scout", EnemyWeapon.ShortSword, 42, 49, 44, 3.1f, .48f, false,
                    new[] { new Strike(23, 4, 22, 12, 17, 1.95f, 85, StrikeKind.Normal) }),
                new MapEnemy("Twinblade Keeper", EnemyWeapon.TwinBlades, 116, 110, 55, 3f, .44f, false,
                    new[] { new Strike(42, 4, 34, 25, 25, 2.4f, 108, StrikeKind.Heavy) },
                    new[]
                    {
                        new Strike(26, 4, 5, 15, 17, 2.15f, 95, StrikeKind.Combo),
                        new Strike(13, 4, 27, 17, 20, 2.35f, 104, StrikeKind.Combo)
                    },
                    new[]
                    {
                        new Strike(26, 4, 4, 15, 17, 2.15f, 95, StrikeKind.Combo),
                        new Strike(13, 4, 7, 17, 20, 2.35f, 104, StrikeKind.Combo),
                        new Strike(21, 5, 36, 24, 24, 2.55f, 120, StrikeKind.Heavy)
                    })),
            new CombatMap(CombatMapId.SaltCauseway, "Salt Causeway", "Sidestep the long spear thrust.", "Step off the thrust line. Deflect the wide sweep.", 19, 2,
                new MapEnemy("Salt Lancer", EnemyWeapon.Spear, 50, 56, 53, 2.4f, .72f, false,
                    new[] { new Strike(41, 4, 28, 18, 20, 3.15f, 42, StrikeKind.Heavy) }),
                new MapEnemy("Breakwater Marshal", EnemyWeapon.Poleaxe, 138, 123, 62, 2.6f, .87f, false,
                    new[]
                    {
                        new Strike(49, 5, 15, 26, 26, 3.45f, 48, StrikeKind.Combo),
                        new Strike(28, 5, 34, 25, 26, 2.95f, 130, StrikeKind.Combo)
                    },
                    new[] { new Strike(57, 5, 42, 34, 29, 3.15f, 128, StrikeKind.Heavy) },
                    new[]
                    {
                        new Strike(40, 5, 11, 24, 25, 3.45f, 52, StrikeKind.Combo),
                        new Strike(24, 5, 12, 26, 27, 2.95f, 130, StrikeKind.Combo),
                        new Strike(52, 6, 44, 36, 32, 3.25f, 136, StrikeKind.Heavy)
                    })),
            new CombatMap(CombatMapId.EmberFoundry, "Ember Foundry", "Flank shields or strike after the mace swings.", "Punish the long recovery after a hammer slam.", 21, 2,
                new MapEnemy("Furnace Guard", EnemyWeapon.ShieldMace, 57, 62, 69, 2.1f, .28f, true,
                    new[] { new Strike(38, 5, 32, 21, 21, 2.28f, 106, StrikeKind.Normal) }),
                new MapEnemy("Cinder Smith", EnemyWeapon.Maul, 155, 135, 58, 2.25f, .55f, false,
                    new[] { new Strike(67, 7, 54, 39, 38, 2.85f, 126, StrikeKind.Heavy) },
                    new[]
                    {
                        new Strike(46, 5, 11, 24, 28, 2.55f, 115, StrikeKind.Combo),
                        new Strike(42, 7, 48, 36, 36, 2.9f, 130, StrikeKind.Heavy)
                    },
                    new[]
                    {
                        new Strike(40, 5, 10, 24, 27, 2.55f, 115, StrikeKind.Combo),
                        new Strike(30, 5, 12, 27, 30, 2.75f, 122, StrikeKind.Combo),
                        new Strike(56, 7, 52, 41, 40, 3.05f, 138, StrikeKind.Heavy)
                    }))
        });
    }
}
