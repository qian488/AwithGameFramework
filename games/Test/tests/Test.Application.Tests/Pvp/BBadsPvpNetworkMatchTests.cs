using System;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using Test.Application.Combat.Pvp;
using Test.Domain.Combat.Pvp;

namespace Test.Application.Tests.Pvp
{
    public sealed class BBadsPvpNetworkMatchTests
    {
        [TestCase(0)]
        [TestCase(1)]
        public void BothSidesSummonAndTheStrongerBackpackWinsByDestroyingABase(int stronger)
        {
            var first = new BBadsPvpNetworkMatch();
            var second = new BBadsPvpNetworkMatch();
            Prepare(first, stronger);
            Prepare(second, stronger);
            Assert.That(first.Snapshot.CountdownTicksRemaining, Is.EqualTo(BBadsPvpNetworkMatch.CountdownTicks));
            bool bothAlive = false, projectilesObserved = false, moving = false;
            for (int tick = 5; tick <= 3600 && first.Snapshot.Result == null; tick++)
            {
                var old = first.Snapshot.BBadsLane;
                var snapshot = first.Advance(Frame(tick, 0), Frame(tick, 1)).Snapshot;
                var expected = second.Advance(Frame(tick, 0), Frame(tick, 1)).Snapshot;
                Assert.That(snapshot.StateHash, Is.EqualTo(expected.StateHash));
                var lane = snapshot.BBadsLane;
                bothAlive |= lane.Units.Any(unit => unit.Side == 0) && lane.Units.Any(unit => unit.Side == 1);
                projectilesObserved |= lane.Projectiles.Length > 0;
                if (!moving) moving = old.Units.Any(source => lane.Units.Any(unit => unit.Id == source.Id && unit.Position != source.Position));
            }
            var result = first.Snapshot;
            Assert.That(result.Phase, Is.EqualTo(BBadsPvpPhase.Finished));
            Assert.That(result.Result.Winner, Is.EqualTo(stronger));
            Assert.That(stronger == 0 ? result.PlayerTwo.Health : result.PlayerOne.Health, Is.Zero);
            Assert.That(bothAlive && projectilesObserved && moving, Is.True);
            Assert.That(result.BBadsLane.Removed, Is.GreaterThan(0));
            Assert.That(result.BBadsLane.BaseHits, Is.GreaterThan(0));
            Assert.That(result.BBadsLane.Projectiles, Is.Empty);
            Assert.That(first.Advance(Frame(result.Tick, 0), Frame(result.Tick, 1)).Snapshot, Is.SameAs(result));
        }

        [Test]
        public void BackpackUsesRealFootprintsAndReadyRequiresAdjacentCharge()
        {
            var match = new BBadsPvpNetworkMatch();
            match.Advance(Frame(1, 0, PvpButtons.AttackPressed, 3), Frame(1, 1));
            match.Advance(Frame(2, 0, PvpButtons.AttackPressed | PvpButtons.Finish, 0), Frame(2, 1));
            match.Advance(Frame(3, 0, PvpButtons.EquipBow | PvpButtons.AttackPressed | PvpButtons.Finish, 1), Frame(3, 1));
            match.Advance(Frame(4, 0, PvpButtons.AttackPressed | PvpButtons.Finish, 3), Frame(4, 1));
            Assert.That(match.Snapshot.PlayerOne.Backpack.Ready, Is.False);
            Assert.That(match.Snapshot.PlayerOne.Backpack.Placements.Select(item => item.Item),
                Is.EqualTo(new[] { BBadsPvpItem.Cat, BBadsPvpItem.Fish }));
            match.Advance(Frame(5, 0, PvpButtons.AttackPressed | PvpButtons.Finish, 2), Frame(5, 1));
            var locked = match.Snapshot;
            Assert.That(locked.PlayerOne.Backpack.Ready, Is.True);
            Assert.That(locked.PlayerTwo.Backpack.Ready, Is.False);
            match.Advance(Frame(6, 0, PvpButtons.EquipSword | PvpButtons.AttackPressed, 1), Frame(6, 1));
            Assert.That(match.Snapshot.PlayerOne.Backpack.Placements.Single(item => item.Item == BBadsPvpItem.Cat).X, Is.Zero);
        }

        [Test]
        public void FramesRequireBothSlotsAndRainPassKeepsItsSnapshotContract()
        {
            IPvpNetworkMatch match = new BBadsPvpNetworkMatch();
            Assert.Throws<ArgumentException>(() => match.Advance(Frame(1, 1), Frame(1, 0)));
            Assert.Throws<ArgumentException>(() => match.Advance(Frame(1, 0), Frame(2, 1)));
            Assert.That(match.Snapshot.Tick, Is.Zero);
            IPvpNetworkMatch rainPass = new RainPassPvpNetworkMatch();
            var snapshot = rainPass.Advance(Frame(1, 0), Frame(1, 1)).Snapshot;
            Assert.That(snapshot.StateHash, Has.Length.EqualTo(64));
            Assert.That(snapshot.BBadsLane, Is.Null);
            Assert.That(snapshot.PlayerOne.Backpack, Is.Null);
        }

        private static void Prepare(BBadsPvpNetworkMatch match, int stronger)
        {
            var place = PvpButtons.AttackPressed;
            match.Advance(Frame(1, 0, place, 1), Frame(1, 1, place, 1));
            match.Advance(Frame(2, 0, PvpButtons.EquipBow | place), Frame(2, 1, PvpButtons.EquipBow | place));
            var reserve = PvpButtons.EquipReserveFish | place;
            match.Advance(Frame(3, 0, stronger == 0 ? reserve : PvpButtons.None, 3),
                Frame(3, 1, stronger == 1 ? reserve : PvpButtons.None, 3));
            match.Advance(Frame(4, 0, PvpButtons.Finish), Frame(4, 1, PvpButtons.Finish));
        }

        private static PvpInputFrame Frame(int tick, int side, PvpButtons buttons = PvpButtons.None, float x = 0) =>
            new PvpInputFrame(tick, side, buttons, new Vector3(x, 0, 0), Vector3.Zero);
    }
}
