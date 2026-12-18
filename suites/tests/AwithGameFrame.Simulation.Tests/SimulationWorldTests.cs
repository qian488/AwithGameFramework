using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using AwithGameFrame.Core.Hosting;
using AwithGameFrame.Core.Replay;
using NUnit.Framework;

namespace AwithGameFrame.Simulation.Tests
{
    [TestFixture]
    public sealed class SimulationWorldTests
    {
        private struct Position
        {
            public int X;
            public int Y;
        }

        private struct Velocity
        {
            public int Dx;
            public int Dy;
        }

        private struct Health
        {
            public int Current;
            public int CooldownTicks;
        }

        private sealed class PositionCodec : ISimulationComponentCodec<Position>
        {
            public string TypeKey => "pos";

            public void Write(BinaryWriter writer, in Position component)
            {
                writer.Write(component.X);
                writer.Write(component.Y);
            }

            public Position Read(BinaryReader reader)
            {
                return new Position
                {
                    X = reader.ReadInt32(),
                    Y = reader.ReadInt32()
                };
            }
        }

        private sealed class VelocityCodec : ISimulationComponentCodec<Velocity>
        {
            public string TypeKey => "vel";

            public void Write(BinaryWriter writer, in Velocity component)
            {
                writer.Write(component.Dx);
                writer.Write(component.Dy);
            }

            public Velocity Read(BinaryReader reader)
            {
                return new Velocity
                {
                    Dx = reader.ReadInt32(),
                    Dy = reader.ReadInt32()
                };
            }
        }

        private sealed class HealthCodec : ISimulationComponentCodec<Health>
        {
            public string TypeKey => "hp";

            public void Write(BinaryWriter writer, in Health component)
            {
                writer.Write(component.Current);
                writer.Write(component.CooldownTicks);
            }

            public Health Read(BinaryReader reader)
            {
                return new Health
                {
                    Current = reader.ReadInt32(),
                    CooldownTicks = reader.ReadInt32()
                };
            }
        }

        private sealed class TraceSystem : ISimulationSystem
        {
            private readonly List<string> trace;
            private readonly Action<SimulationWorld, SimulationCommandBuffer> action;

            public TraceSystem(
                string name,
                SimulationPhase phase,
                int order,
                List<string> trace,
                Action<SimulationWorld, SimulationCommandBuffer> action = null)
            {
                Name = name;
                Phase = phase;
                Order = order;
                this.trace = trace;
                this.action = action;
            }

            public string Name { get; }
            public SimulationPhase Phase { get; }
            public int Order { get; }

            public void Step(SimulationWorld world, SimulationCommandBuffer commands)
            {
                trace.Add(Name);
                action?.Invoke(world, commands);
            }
        }

        private sealed class CombatAndMovementSystem : ISimulationSystem
        {
            public string Name => "CombatAndMovement";
            public SimulationPhase Phase => SimulationPhase.Logic;
            public int Order => 0;

            public void Step(SimulationWorld world, SimulationCommandBuffer commands)
            {
                SparseSet<Position> positions = world.Pool<Position>();
                SparseSet<Velocity> velocities = world.Pool<Velocity>();
                SparseSet<Health> healths = world.Pool<Health>();

                for (int i = 0; i < positions.Count; i++)
                {
                    EntityId entity = positions.GetEntityAt(i);
                    ref Position pos = ref positions.GetValueRefAt(i);
                    if (velocities.TryGet(entity, out Velocity vel))
                    {
                        pos.X += vel.Dx;
                        pos.Y += vel.Dy;
                    }

                    if (healths.Has(entity))
                    {
                        ref Health hp = ref healths.GetRef(entity);
                        if (hp.CooldownTicks > 0)
                        {
                            hp.CooldownTicks--;
                        }
                        else if (world.Rng.NextPermille() < 120)
                        {
                            hp.Current -= world.Rng.NextInt(5, 25);
                            hp.CooldownTicks = 3;
                            if (hp.Current <= 0)
                            {
                                commands.DestroyEntity(entity);
                            }
                        }
                    }
                }
            }
        }

        [Test]
        public void EntityId_Lifecycle_RecyclesSlotWithIncrementedVersionAndInvalidatesStaleHandles()
        {
            var world = new SimulationWorld(stepMilliseconds: 33, seed: 42UL);
            EntityId first = world.CreateEntity();
            world.Set(first, new Position { X = 10, Y = 20 });

            Assert.That(first.IsValid, Is.True);
            Assert.That(world.IsAlive(first), Is.True);
            Assert.That(world.LiveEntityCount, Is.EqualTo(1));

            Assert.That(world.DestroyEntity(first), Is.True);
            Assert.That(world.DestroyEntity(first), Is.False);
            Assert.That(world.IsAlive(first), Is.False);
            Assert.That(world.Has<Position>(first), Is.False);
            Assert.That(world.LiveEntityCount, Is.EqualTo(0));

            EntityId recycled = world.CreateEntity();
            Assert.That(recycled.Index, Is.EqualTo(first.Index));
            Assert.That(recycled.Version, Is.EqualTo(first.Version + 1));
            Assert.That(world.IsAlive(recycled), Is.True);
            Assert.That(world.IsAlive(first), Is.False);
            Assert.That(world.Has<Position>(recycled), Is.False);
        }

        [Test]
        public void SparseSet_AddUpdateSwapRemove_PreservesDenseIntegrityAndZeroStaleReads()
        {
            var pool = new SparseSet<Position>(initialCapacity: 2);
            var e0 = new EntityId(0, 1);
            var e1 = new EntityId(1, 1);
            var e2 = new EntityId(2, 1);

            pool.Set(e0, new Position { X = 1, Y = 10 });
            pool.Set(e1, new Position { X = 2, Y = 20 });
            pool.Set(e2, new Position { X = 3, Y = 30 });

            Assert.That(pool.Count, Is.EqualTo(3));
            Assert.That(pool.Remove(e1), Is.True);
            Assert.That(pool.Count, Is.EqualTo(2));
            Assert.That(pool.Has(e1), Is.False);
            Assert.That(pool.TryGet(e2, out Position p2), Is.True);
            Assert.That(p2.X, Is.EqualTo(3));

            ref Position p0 = ref pool.GetRef(e0);
            p0.X = 99;
            Assert.That(pool.TryGet(e0, out Position updated0), Is.True);
            Assert.That(updated0.X, Is.EqualTo(99));

            // Stale version handle at same index must not read current version's value.
            Assert.That(pool.Has(new EntityId(0, 2)), Is.False);
        }

        [Test]
        public void Systems_ExecuteInPhaseOrderAndFlushCommandBufferAtPhaseBoundaries()
        {
            var world = new SimulationWorld(stepMilliseconds: 50, seed: 7UL);
            EntityId target = world.CreateEntity();
            world.Set(target, new Position { X = 1, Y = 1 });

            var trace = new List<string>();
            bool seenAliveInLogicB = false;
            bool seenAliveInPhysics = true;

            world.AddSystem(new TraceSystem("Cleanup", SimulationPhase.Cleanup, 0, trace));
            world.AddSystem(new TraceSystem("Physics", SimulationPhase.Physics, 0, trace, (w, _) =>
            {
                seenAliveInPhysics = w.IsAlive(target);
            }));
            world.AddSystem(new TraceSystem("LogicB", SimulationPhase.Logic, 10, trace, (w, _) =>
            {
                seenAliveInLogicB = w.IsAlive(target);
            }));
            world.AddSystem(new TraceSystem("LogicA", SimulationPhase.Logic, 0, trace, (_, cmd) =>
            {
                cmd.DestroyEntity(target);
            }));
            world.AddSystem(new TraceSystem("Input", SimulationPhase.Input, 0, trace));

            world.Step();

            Assert.That(trace, Is.EqualTo(new[] { "Input", "LogicA", "LogicB", "Physics", "Cleanup" }));
            Assert.That(seenAliveInLogicB, Is.True, "Command buffer must defer destruction until end of Logic phase.");
            Assert.That(seenAliveInPhysics, Is.False, "Command buffer must flush before Physics phase.");
            Assert.That(world.Tick, Is.EqualTo(1));
        }

        [Test]
        public void DeterministicSimulation_120Entities_150Ticks_ProducesByteIdenticalHashesAcrossIndependentWorlds()
        {
            SimulationWorld worldA = BuildCombatWorld(seed: 123456789UL, entityCount: 120);
            SimulationWorld worldB = BuildCombatWorld(seed: 123456789UL, entityCount: 120);

            Assert.That(worldA.ComputeStateHash(), Is.EqualTo(worldB.ComputeStateHash()));

            for (int tick = 0; tick < 150; tick++)
            {
                worldA.Step();
                worldB.Step();
            }

            string hashA = worldA.ComputeStateHash();
            string hashB = worldB.ComputeStateHash();

            Assert.That(hashA, Is.EqualTo(hashB));
            Assert.That(worldA.LiveEntityCount, Is.EqualTo(worldB.LiveEntityCount));
            Assert.That(worldA.LiveEntityCount, Is.LessThan(120), "Combat system should eliminate some entities over 150 ticks.");
            Assert.That(SimulationWorld.VerifyDigest(150, hashA, worldB), Is.Null);
        }

        [Test]
        public void SnapshotAndRestore_MidMatch_ReproducesIdenticalFutureHashAndDetectsDivergence()
        {
            SimulationWorld authoritative = BuildCombatWorld(seed: 987654321UL, entityCount: 64);
            SimulationWorld restored = BuildCombatWorld(seed: 11111UL, entityCount: 2);

            for (int i = 0; i < 40; i++)
            {
                authoritative.Step();
            }

            SimulationWorldSnapshot snapshot = authoritative.CaptureSnapshot();
            restored.RestoreSnapshot(snapshot);
            Assert.That(restored.Tick, Is.EqualTo(40));
            Assert.That(restored.ComputeStateHash(), Is.EqualTo(snapshot.StateHash));

            for (int i = 0; i < 60; i++)
            {
                authoritative.Step();
                restored.Step();
            }

            Assert.That(restored.ComputeStateHash(), Is.EqualTo(authoritative.ComputeStateHash()));
            Assert.That(SimulationWorld.VerifyDigest(100, authoritative.ComputeStateHash(), restored), Is.Null);

            // Perturb one entity in restored world and verify divergence diagnostics.
            var alive = new List<EntityId>();
            restored.GetAliveEntities(alive);
            Assert.That(alive.Count, Is.GreaterThan(0));
            ref Position perturbed = ref restored.GetRef<Position>(alive[0]);
            perturbed.X += 1;

            ReplayDivergence divergence = SimulationWorld.VerifyDigest(100, authoritative.ComputeStateHash(), restored);
            Assert.That(divergence, Is.Not.Null);
            Assert.That(divergence.Reason, Is.EqualTo("StateMismatch"));
            Assert.That(divergence.SimulatedTick, Is.EqualTo(100));
        }

        [Test]
        public async Task FixedStepSimulationModule_IntegratesWithGameHost_SupportsSubStepClampAndPauseResume()
        {
            var world = new SimulationWorld(stepMilliseconds: 50, seed: 55UL);
            int beforeCount = 0;
            int afterCount = 0;
            var module = new FixedStepSimulationModule(
                world,
                maxSubStepsPerTick: 2,
                beforeStep: _ => beforeCount++,
                afterStep: _ => afterCount++);

            var host = new GameHost();
            host.AddModule(module);
            await host.StartAsync();

            Assert.That(host.Services.Get<SimulationWorld>(), Is.SameAs(world));

            // 0.08s = 1 step (0.05s) + 0.03s remainder
            host.Tick(0.08);
            Assert.That(world.Tick, Is.EqualTo(1));
            Assert.That(beforeCount, Is.EqualTo(1));
            Assert.That(afterCount, Is.EqualTo(1));

            // Large lag spike (0.50s) must clamp to MaxSubStepsPerTick = 2.
            host.Tick(0.50);
            Assert.That(world.Tick, Is.EqualTo(3));

            await host.PauseAsync();
            host.Tick(0.20);
            Assert.That(world.Tick, Is.EqualTo(3), "Paused host must not advance fixed-step simulation.");

            await host.ResumeAsync();
            host.Tick(0.05);
            Assert.That(world.Tick, Is.GreaterThanOrEqualTo(4));

            await host.StopAsync();
        }

        private static SimulationWorld BuildCombatWorld(ulong seed, int entityCount)
        {
            var world = new SimulationWorld(stepMilliseconds: 33, seed: seed);
            world.RegisterComponentCodec(new PositionCodec());
            world.RegisterComponentCodec(new VelocityCodec());
            world.RegisterComponentCodec(new HealthCodec());
            world.AddSystem(new CombatAndMovementSystem());

            for (int i = 0; i < entityCount; i++)
            {
                EntityId entity = world.CreateEntity();
                world.Set(entity, new Position { X = i * 10, Y = (i % 7) * 5 });
                world.Set(entity, new Velocity { Dx = (i % 3) - 1, Dy = ((i + 1) % 3) - 1 });
                world.Set(entity, new Health { Current = 40 + (i % 30), CooldownTicks = i % 4 });
            }

            return world;
        }
    }
}
