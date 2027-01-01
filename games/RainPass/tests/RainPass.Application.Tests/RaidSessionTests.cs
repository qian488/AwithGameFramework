using System;
using System.IO;
using System.Numerics;
using System.Threading.Tasks;
using AwithGameFrame.Core.Hosting;
using NUnit.Framework;
using Test.Application.Combat;
using Test.Domain.Combat;

namespace Test.Application.Tests
{
    public sealed class RaidSessionTests
    {
        [Test]
        public async Task SeatsKeepTheirInputAndTimeAcrossPauseAndDeviceReplacement()
        {
            var content = await RaidContent.LoadAsync();
            var root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            using var session = new RaidSession(content.Balance, root, new GameHost().Events);
            Assert.That(session.Claim(1), Is.EqualTo(0));
            Assert.That(session.Claim(1), Is.EqualTo(-1));
            Assert.That(session.Claim(2), Is.EqualTo(1));
            session.ToggleReady(0);
            session.ToggleReady(1);
            Step(session);
            var firstStart = session.State.Sword.Position;
            var secondStart = session.State.Bow.Position;
            var moveFirst = new RaidInput(Vector2.UnitX, guard: true);
            var moveSecond = new RaidInput(-Vector2.UnitX);
            Step(session, moveFirst, moveSecond);
            Assert.That(session.State.Sword.Position.X, Is.GreaterThan(firstStart.X));
            Assert.That(session.State.Bow.Position.X, Is.LessThan(secondStart.X));
            Assert.That(session.State.Sword.Guarding, Is.True);
            Assert.That(session.State.Bow.Guarding, Is.False);

            int stopped = session.State.Tick;
            session.TogglePause();
            Step(session, moveFirst, moveSecond);
            session.LoseDevice(1);
            session.LoseDevice(2);
            Assert.That(session.Claim(3), Is.EqualTo(0));
            Assert.That(session.Claim(4), Is.EqualTo(1));
            Step(session, moveFirst);
            Assert.That(session.Phase, Is.EqualTo(RaidPhase.WaitingForDevices));
            Step(session);
            Assert.That(session.Phase, Is.EqualTo(RaidPhase.Paused));
            session.TogglePause();
            Step(session, moveFirst);
            Assert.That(session.State.Tick, Is.EqualTo(stopped));
            Step(session);
            Step(session, second: new RaidInput(Vector2.Zero, attack: true));
            Assert.That(session.State.Sword.Phase, Is.EqualTo(AttackPhase.Ready));
            Assert.That(session.State.Bow.Phase, Is.EqualTo(AttackPhase.Windup));
        }

        [Test]
        public async Task RescueNeedsContinuousHoldAndCanOnlySucceedOnce()
        {
            var content = await RaidContent.LoadAsync();
            var rules = content.Balance;
            var state = RaidRules.Start(rules);
            Assert.That(RaidRules.ChooseTarget(Vector2.Zero, Vector2.UnitX, true, -Vector2.UnitX, true), Is.EqualTo(0));
            Assert.That(RaidRules.ChooseTarget(Vector2.Zero, Vector2.UnitX, false, -Vector2.UnitX, true), Is.EqualTo(1));
            while (state.Sword.Vitality.Alive && state.Tick < 1800) state = RaidRules.Step(rules, state, default, default);
            Assert.That(state.Sword.Vitality.Alive, Is.False);
            Assert.That(state.Bow.Vitality.Alive, Is.True);
            var hold = new RaidInput(Vector2.Zero, rescue: true, guard: true);
            while (state.RescueProgress < 12 && state.Outcome == RaidOutcome.Fighting)
                state = RaidRules.Step(rules, state, default, TowardAlly(state));
            Assert.That(state.RescueProgress, Is.EqualTo(12), Snapshot(state));
            state = RaidRules.Step(rules, state, default, new RaidInput(Vector2.Zero, guard: true));
            Assert.That(state.RescueProgress, Is.Zero);
            while (!state.RescueUsed && state.Outcome == RaidOutcome.Fighting)
                state = RaidRules.Step(rules, state, default, hold);
            Assert.That(state.RescueUsed, Is.True, Snapshot(state));
            Assert.That(state.Sword.Vitality.Health, Is.GreaterThan(0));
            while (state.Outcome == RaidOutcome.Fighting && state.Tick < 3600)
                state = RaidRules.Step(rules, state, default, default);
            Assert.That(state.Outcome, Is.EqualTo(RaidOutcome.Defeat));
        }

        [Test]
        public void CooperationCanWinAndRetainTheBestTimeAcrossSessions()
        {
            var content = RaidContent.LoadAsync().GetAwaiter().GetResult();
            string root = Path.Combine(Path.GetTempPath(), "RainPassCoop-" + Guid.NewGuid().ToString("N"));
            try
            {
                using var session = new RaidSession(content.Balance, root, new GameHost().Events);
                session.Claim(1);
                session.Claim(2);
                session.ToggleReady(0);
                session.ToggleReady(1);
                Step(session);
                for (int i = 0; i < 1800 && session.Phase == RaidPhase.Fighting; i++)
                {
                    var rules = WinInputs(session.State, i);
                    Step(session, rules.sword, rules.bow);
                }
                Assert.That(session.State.Outcome, Is.EqualTo(RaidOutcome.Victory), Snapshot(session.State));
                session.SaveVictoryAsync().GetAwaiter().GetResult();
                int tick = session.State.Tick;
                Assert.That(session.Retry(), Is.True);
                Assert.That(session.Device(0), Is.EqualTo(1));
                Assert.That(session.State.Tick, Is.Zero);
                Assert.That(session.State.RescueUsed, Is.False);
                Assert.That(session.State.Boss.Vitality.Health, Is.EqualTo(content.Balance.BossHealth));
                using var reopened = new RaidSession(content.Balance, root, new GameHost().Events);
                reopened.OpenAsync().GetAwaiter().GetResult();
                Assert.That(reopened.BestTicks, Is.EqualTo(tick));
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
        }

        private static (RaidInput sword, RaidInput bow) WinInputs(RaidState state, int tick)
        {
            var offset = state.Boss.Position - state.Sword.Position;
            bool aboutToHit = state.Boss.Phase == AttackPhase.Windup && state.Boss.Move.Windup - state.Boss.Elapsed <= 5;
            bool close = offset.LengthSquared() < 1.85f * 1.85f;
            var sword = new RaidInput(close ? Vector2.Zero : Unit(offset), attack: tick % 2 == 0, guard: aboutToHit);
            var bow = new RaidInput(Vector2.Zero, attack: tick % 2 == 0);
            return (sword, bow);
        }

        private static RaidInput TowardAlly(RaidState state)
        {
            var offset = state.Sword.Position - state.Bow.Position;
            return offset.LengthSquared() < 1.62f * 1.62f
                ? new RaidInput(Vector2.Zero, guard: true, rescue: true) : new RaidInput(Unit(offset));
        }

        private static Vector2 Unit(Vector2 value) => value.LengthSquared() > .0001f ? Vector2.Normalize(value) : Vector2.Zero;

        private static void Step(RaidSession session, RaidInput first = default, RaidInput second = default) =>
            session.Advance(1d / RaidRules.StepsPerSecond, first, second,
                first.Move == Vector2.Zero && second.Move == Vector2.Zero && !first.Attack && !second.Attack);

        private static string Snapshot(RaidState state) => $"Tick {state.Tick}, " +
            $"sword {state.Sword.Vitality.Health}@{state.Sword.Position}, bow {state.Bow.Vitality.Health}@{state.Bow.Position}, " +
            $"boss {state.Boss.Vitality.Health}@{state.Boss.Position}, rescue {state.RescueProgress}, {state.Outcome}";
    }
}
