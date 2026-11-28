using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using Test.Application.BBads.Configuration;
using Test.Application.BBads.Session;
using Test.Application.Protocol;
using Test.Domain.BBads;
using Test.Domain.Combat;
using Test.Domain.Combat.Pvp;
using PvpInputFrame = Test.Domain.Combat.Pvp.PvpInputFrame;

namespace Test.Application.Combat.Pvp
{
    public enum BBadsPvpPhase { Preparing, Countdown, Fighting, Finished }
    public enum BBadsPvpItem { Cat, Fish, ReserveFish }

    public sealed class BBadsPvpPlacement
    {
        internal BBadsPvpPlacement(BBadsPvpItem item, GridCell cell)
        {
            Item = item;
            X = cell.X;
            Z = cell.Y;
        }

        public BBadsPvpItem Item { get; }
        public int X { get; }
        public int Z { get; }
    }

    public sealed class BBadsPvpBackpackSnapshot
    {
        internal BBadsPvpBackpackSnapshot(int columns, int rows, bool ready, BBadsPvpItem selectedItem,
            IReadOnlyList<BBadsPvpPlacement> placements)
        {
            Columns = columns;
            Rows = rows;
            Ready = ready;
            SelectedItem = selectedItem;
            Placements = placements;
        }

        public int Columns { get; }
        public int Rows { get; }
        public bool Ready { get; }
        public BBadsPvpItem SelectedItem { get; }
        public IReadOnlyList<BBadsPvpPlacement> Placements { get; }
    }

    public sealed class BBadsPvpNetworkMatch : IPvpNetworkMatch
    {
        public const int CountdownTicks = 3 * CombatRun.StepsPerSecond;
        public const int BoardColumns = 4;
        public const int BoardRows = 2;
        private static readonly BackpackItemDefinition Cat = new BackpackItemDefinition("CatGangster1",
            new[] { new GridCell(0, 0), new GridCell(1, 0), new GridCell(1, 1) });
        private static readonly BackpackItemDefinition Fish = new BackpackItemDefinition("Fish1",
            new[] { new GridCell(0, 0), new GridCell(0, 1) });
        private static readonly Lazy<BBadsConfiguration> Content = new Lazy<BBadsConfiguration>(() => BBadsConfiguration.Load(table =>
        {
            using var stream = typeof(BBadsPvpNetworkMatch).Assembly.GetManifestResourceStream($"Test.BBads.{table}.csv")
                ?? throw new InvalidDataException($"Missing embedded BBads table '{table}'.");
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }));

        private readonly Fighter[] fighters = { new Fighter(), new Fighter() };
        private readonly BBadsBattleLane lane;
        private readonly int fishInterval;
        private readonly float fishAmount, catCost;
        private int tick;
        private int countdown;
        private int nextCharge;
        private int cueSequence;
        private BBadsPvpPhase phase;
        private PvpNetworkMatchResult result;

        public BBadsPvpNetworkMatch()
        {
            var catItem = Content.Value.Items.Single(item => item.Id == Cat.Id);
            var fishItem = Content.Value.Items.Single(item => item.Id == Fish.Id);
            var unit = Content.Value.Units.Single(item => item.Id == catItem.SummonUnitId);
            var attack = Content.Value.AttackProfiles.Single(item => item.Id == unit.AttackProfileId);
            lane = new BBadsBattleLane(unit.Attack, unit.MoveSpeed / CombatRun.StepsPerSecond, unit.AttackRange, unit.MaxHealth,
                attack.ProjectileSpeed / CombatRun.StepsPerSecond, Ticks(unit.AttackInterval), Ticks(attack.HitDelay));
            fishInterval = Ticks(fishItem.Cooldown);
            fishAmount = fishItem.ActivationAmount;
            catCost = catItem.FishCost;
            Snapshot = Capture();
        }

        private static int Ticks(float seconds) => Math.Max(1, (int)Math.Ceiling(seconds * CombatRun.StepsPerSecond));

        public PvpNetworkSnapshot Snapshot { get; private set; }

        public PvpNetworkStepResult Advance(PvpInputFrame playerOne, PvpInputFrame playerTwo)
        {
            if (result != null) return new PvpNetworkStepResult(Snapshot, Array.Empty<PvpNetworkCue>());
            if (playerOne.Tick != tick + 1 || playerTwo.Tick != tick + 1 ||
                playerOne.PlayerId != 0 || playerTwo.PlayerId != 1)
                throw new ArgumentException("BBads PvP input frames must contain both players for the next tick.");

            tick++;
            IReadOnlyList<PvpNetworkCue> cues = Array.Empty<PvpNetworkCue>();
            switch (phase)
            {
                case BBadsPvpPhase.Preparing:
                    Prepare(fighters[0], playerOne);
                    Prepare(fighters[1], playerTwo);
                    if (fighters[0].Ready && fighters[1].Ready)
                    {
                        phase = BBadsPvpPhase.Countdown;
                        countdown = CountdownTicks;
                    }
                    break;
                case BBadsPvpPhase.Countdown:
                    if (--countdown == 0)
                    {
                        phase = BBadsPvpPhase.Fighting;
                        nextCharge = tick + fishInterval;
                        foreach (var fighter in fighters)
                        {
                            var cat = fighter.Items[(int)BBadsPvpItem.Cat];
                            fighter.AdjacentFish = cat == null ? 0 : fighter.Grid.GetAdjacentItems(cat).Count;
                        }
                    }
                    break;
                case BBadsPvpPhase.Fighting:
                    if (tick >= nextCharge)
                    {
                        for (int side = 0; side < fighters.Length; side++)
                        {
                            var fighter = fighters[side];
                            var charge = BBadsSummonCharge.Apply(fighter.Charge, fighter.AdjacentFish * fishAmount, catCost);
                            fighter.Charge = charge.Remaining;
                            for (int summon = 0; summon < charge.Summons; summon++) lane.Summon(side);
                        }
                        nextCharge += fishInterval;
                    }
                    cues = AdvanceLane();
                    break;
            }

            Snapshot = Capture();
            return new PvpNetworkStepResult(Snapshot, cues);
        }

        private static void Prepare(Fighter fighter, PvpInputFrame input)
        {
            if (fighter.Ready) return;
            if ((input.Buttons & PvpButtons.EquipSword) != 0) fighter.Selected = BBadsPvpItem.Cat;
            else if ((input.Buttons & PvpButtons.EquipBow) != 0) fighter.Selected = BBadsPvpItem.Fish;
            else if ((input.Buttons & PvpButtons.EquipReserveFish) != 0) fighter.Selected = BBadsPvpItem.ReserveFish;

            if ((input.Buttons & PvpButtons.AttackPressed) != 0)
                Place(fighter, input.Move);
            var cat = fighter.Items[(int)BBadsPvpItem.Cat];
            fighter.Ready = (input.Buttons & PvpButtons.Finish) != 0 && cat != null &&
                fighter.Grid.GetAdjacentItems(cat).Count > 0;
        }

        private static void Place(Fighter fighter, Vector3 move)
        {
            // Wire moveX/moveY are thousandths of a grid cell on the X/Z plane.
            if (!IsGridCoordinate(move.X, fighter.Grid.Columns) || !IsGridCoordinate(move.Z, fighter.Grid.Rows))
                return;

            var cell = new GridCell((int)move.X, (int)move.Z);
            int index = (int)fighter.Selected;
            var placement = fighter.Items[index];
            if (placement != null)
                fighter.Grid.TryMove(placement.InstanceId, cell);
            else if (fighter.Grid.TryPlaceNew(fighter.Selected == BBadsPvpItem.Cat ? Cat : Fish, cell, out placement))
                fighter.Items[index] = placement;
        }

        private static bool IsGridCoordinate(float value, int size) =>
            value >= 0 && value < size && value == MathF.Truncate(value);

        private IReadOnlyList<PvpNetworkCue> AdvanceLane()
        {
            var hits = lane.Advance(tick);
            bool firstLost = lane.Health(0) <= 0, secondLost = lane.Health(1) <= 0;
            if (firstLost || secondLost)
            {
                int winner = firstLost == secondLost ? -1 : firstLost ? 1 : 0;
                result = new PvpNetworkMatchResult(tick, winner, winner < 0 ? -1 : 1 - winner);
                phase = BBadsPvpPhase.Finished;
                lane.ClearShots();
            }
            if (!hits.FirstHit && !hits.SecondHit) return Array.Empty<PvpNetworkCue>();
            var cues = new List<PvpNetworkCue>(2);
            if (hits.FirstHit) cues.Add(new PvpNetworkCue(++cueSequence, tick, 1, 0, firstLost ? ContactResult.Finish : ContactResult.Hit));
            if (hits.SecondHit) cues.Add(new PvpNetworkCue(++cueSequence, tick, 0, 1, secondLost ? ContactResult.Finish : ContactResult.Hit));
            return cues.AsReadOnly();
        }

        private PvpNetworkSnapshot Capture()
        {
            var first = CapturePlayer(0);
            var second = CapturePlayer(1);
            var battle = new BBadsLaneState
            {
                Units = lane.Units.Select(unit => new BBadsLaneUnit
                {
                    Id = unit.Id, Side = unit.Side, Position = unit.Position, Health = unit.Health, MaxHealth = lane.UnitHealth,
                    Attacking = unit.NextShot > 0 && unit.NextShot - tick > Math.Max(1, CombatRun.StepsPerSecond / 2)
                }).ToArray(),
                Projectiles = lane.Shots.Where(shot => shot.LaunchTick <= tick).Select(shot => new BBadsLaneProjectile
                {
                    Id = shot.Id, Side = shot.Side, Position = shot.Position
                }).ToArray(),
                Spawned = lane.Spawned, Removed = lane.Removed, Launched = lane.ProjectilesLaunched, BaseHits = lane.BaseHits
            };
            return new PvpNetworkSnapshot(tick, HashState(first, second), first, second, result, phase, countdown)
                { BBadsLane = battle };
        }

        private PvpNetworkPlayerState CapturePlayer(int slot)
        {
            var fighter = fighters[slot];
            var placements = new List<BBadsPvpPlacement>(fighter.Items.Length);
            for (int index = 0; index < fighter.Items.Length; index++)
            {
                var item = fighter.Items[index];
                if (item != null) placements.Add(new BBadsPvpPlacement((BBadsPvpItem)index, item.Anchor));
            }
            var backpack = new BBadsPvpBackpackSnapshot(fighter.Grid.Columns, fighter.Grid.Rows,
                fighter.Ready, fighter.Selected, placements.AsReadOnly());
            float health = lane.Health(slot);
            return new PvpNetworkPlayerState(slot, health, 0, 0, 0,
                new Vector3(BBadsBattleLane.PositionOfBase(slot), 0, 0), health > 0, backpack);
        }

        private string HashState(PvpNetworkPlayerState first, PvpNetworkPlayerState second)
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream, Encoding.UTF8, true);
            writer.Write(tick);
            writer.Write((int)phase);
            writer.Write(countdown);
            writer.Write(nextCharge);
            writer.Write(cueSequence);
            WritePlayer(writer, first, fighters[0].Charge);
            WritePlayer(writer, second, fighters[1].Charge);
            writer.Write(lane.Spawned);
            writer.Write(lane.Removed);
            writer.Write(lane.ProjectilesLaunched);
            writer.Write(lane.BaseHits);
            writer.Write(lane.Units.Count);
            foreach (var unit in lane.Units)
            {
                writer.Write(unit.Id);
                writer.Write(unit.Side);
                writer.Write(unit.Position);
                writer.Write(unit.Health);
                writer.Write(unit.NextShot);
            }
            writer.Write(lane.Shots.Count);
            foreach (var shot in lane.Shots)
            {
                writer.Write(shot.Id);
                writer.Write(shot.Side);
                writer.Write(shot.Position);
                writer.Write(shot.TargetId);
                writer.Write(shot.LaunchTick);
            }
            writer.Write(result?.Winner ?? -1);
            writer.Flush();
            stream.Position = 0;
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", string.Empty).ToLowerInvariant();
        }

        private static void WritePlayer(BinaryWriter writer, PvpNetworkPlayerState player, float charge)
        {
            var backpack = player.Backpack;
            writer.Write(player.Health);
            writer.Write(charge);
            writer.Write(backpack.Columns);
            writer.Write(backpack.Rows);
            writer.Write(backpack.Ready);
            writer.Write((int)backpack.SelectedItem);
            writer.Write(backpack.Placements.Count);
            foreach (var placement in backpack.Placements)
            {
                writer.Write((int)placement.Item);
                writer.Write(placement.X);
                writer.Write(placement.Z);
            }
        }

        private sealed class Fighter
        {
            public readonly BackpackGrid Grid = new BackpackGrid(BoardColumns, BoardRows);
            public readonly BackpackPlacement[] Items = new BackpackPlacement[3];
            public float Charge;
            public int AdjacentFish;
            public bool Ready;
            public BBadsPvpItem Selected;
        }
    }
}
