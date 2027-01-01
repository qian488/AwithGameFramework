using System.Collections.Generic;
using System.Numerics;
using NUnit.Framework;
using Test.Application.Combat;
using Test.Domain.Combat;

namespace Test.Application.Tests
{
    [TestFixture]
    public sealed class CombatRunIndustryFeelTests
    {
        private sealed class FixedArenaSpace : ICombatSpace
        {
            private readonly Vector3[] positions = new Vector3[4];

            public void Reset(Encounter encounter, int actorCount)
            {
                positions[0] = Vector3.Zero;
                for (int i = 1; i < actorCount; i++)
                    positions[i] = new Vector3(0f, 0f, 1.8f);
            }

            public Vector3 Position(int actor) => positions[actor];
            public void Move(int actor, Vector3 displacement) => positions[actor] += displacement;

            public void Sweep(int actor, Vector3 facing, Strike strike, List<int> contacts)
            {
                for (int i = 0; i < 2; i++)
                {
                    if (i == actor) continue;
                    if (Vector3.Distance(positions[actor], positions[i]) <= strike.Reach)
                        contacts.Add(i);
                }
            }

            public bool TraceArrow(Vector3 from, Vector3 to, out int target)
            {
                target = 0;
                return false;
            }
        }

        [Test]
        public void GuardPressedDuringDodgeIsBufferedAndExecutesOnFirstActionableTick()
        {
            var space = new FixedArenaSpace();
            var run = new CombatRun(space);

            // Start a dodge (lasts CombatRules.DodgeTicks = 14 ticks).
            run.Queue(CombatButtons.Dodge);
            run.Step(Vector3.Zero, Vector3.UnitZ, guard: false);
            Assert.That(run.View(0).Dodging, Is.True);

            // Advance until 3 ticks remain in Dodge, then press Guard (inside GuardBufferTicks = 6).
            for (int i = 0; i < CombatRules.DodgeTicks - 4; i++)
                run.Step(Vector3.Zero, Vector3.UnitZ, guard: false);

            run.Queue(CombatButtons.Guard);
            run.Step(Vector3.Zero, Vector3.UnitZ, guard: true);
            Assert.That(run.View(0).Dodging, Is.True, "Still dodging when guard was buffered.");

            // Finish remaining dodge ticks; on the first post-dodge tick, buffered guard must activate automatically.
            bool guardActivated = false;
            for (int i = 0; i < 6; i++)
            {
                run.Step(Vector3.Zero, Vector3.UnitZ, guard: true);
                if (!run.View(0).Dodging && run.View(0).Guarding && run.DeflectRemaining > 0)
                {
                    guardActivated = true;
                    break;
                }
            }

            Assert.That(guardActivated, Is.True, "Buffered guard should stamp GuardPressed immediately once dodge finishes.");
            Assert.That(run.RunBufferedActionCount, Is.GreaterThanOrEqualTo(1));
        }

        [Test]
        public void LateRecoveryGuardCancelCutsFinalSwordRecoveryIntoActiveGuard()
        {
            var space = new FixedArenaSpace();
            var run = new CombatRun(space);

            // Start a player sword swing (Windup 11 + Active 5 + Recovery 18 = 34 ticks).
            run.Queue(CombatButtons.Attack);
            run.Step(Vector3.Zero, Vector3.UnitZ, guard: false);
            Assert.That(run.View(0).Phase, Is.EqualTo(AttackPhase.Windup));

            // Advance into late Recovery (29 ticks elapsed -> 5 ticks remaining <= RecoveryGuardCancelTicks = 6).
            for (int i = 0; i < 29; i++)
                run.Step(Vector3.Zero, Vector3.UnitZ, guard: false);
            Assert.That(run.View(0).Phase, Is.EqualTo(AttackPhase.Recovery));

            // Queue Guard during late recovery -> must cancel Recovery immediately into Guard with fresh deflect window.
            run.Queue(CombatButtons.Guard);
            run.Step(Vector3.Zero, Vector3.UnitZ, guard: true);

            FighterView player = run.View(0);
            Assert.That(player.Phase, Is.EqualTo(AttackPhase.Ready));
            Assert.That(player.Guarding, Is.True);
            Assert.That(run.DeflectRemaining, Is.EqualTo(CombatRules.DeflectTicks));
            Assert.That(run.RunRecoveryCancelGuardCount, Is.EqualTo(1));
        }

        [Test]
        public void ActionCombatTelemetryDistinguishesEarlyGuardLateParryAndStrikeKindHits()
        {
            var space = new FixedArenaSpace();
            var run = new CombatRun(space);
            // Use a TrialOpponent with a Heavy strike so we deterministically verify Heavy hit + late guard telemetry.
            var heavyTrial = new TrialOpponent(99, "Heavy Sentinel", "Heavy strike telemetry trial.", health: 120, posture: 120,
                attackIntervalTicks: 18, strike: new Strike(20, 4, 20, 12, 14, 3.0f, 120f, StrikeKind.Heavy));
            run.StartTrial(heavyTrial);

            // 1. Hold guard early (outside 8-tick deflect window) to record an Early Guard block.
            bool sawEarlyGuard = false;
            run.Queue(CombatButtons.Guard);
            for (int t = 0; t < 120 && !sawEarlyGuard; t++)
            {
                run.Step(Vector3.Zero, Vector3.UnitZ, guard: true);
                if (run.RunEarlyGuardCount > 0)
                    sawEarlyGuard = true;
            }
            Assert.That(sawEarlyGuard, Is.True, "Holding guard early before impact should increment RunEarlyGuardCount.");

            // 2. Drop guard to eat a clean Heavy hit, then press Guard 2 ticks late to record RunLateGuardHitCount.
            int hitsBefore = run.RunHitsTakenHeavy;
            bool ateHeavyHit = false;
            for (int t = 0; t < 140 && !ateHeavyHit; t++)
            {
                run.Step(Vector3.Zero, Vector3.UnitZ, guard: false);
                if (run.RunHitsTakenHeavy > hitsBefore)
                    ateHeavyHit = true;
            }
            Assert.That(ateHeavyHit, Is.True, "Eating an unguarded Heavy trial strike should increment RunHitsTakenHeavy.");

            // Press Guard 2 ticks after getting hit -> classic Sekiro 'late parry' diagnostic.
            run.Step(Vector3.Zero, Vector3.UnitZ, guard: false);
            run.Queue(CombatButtons.Guard);
            run.Step(Vector3.Zero, Vector3.UnitZ, guard: true);
            Assert.That(run.RunLateGuardHitCount, Is.GreaterThanOrEqualTo(1));
        }
    }
}
