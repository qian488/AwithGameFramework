using System;
using System.Collections.Generic;
using System.IO;

namespace AwithGameFrame.Simulation
{
    /// <summary>Ordered execution phases within a single deterministic simulation step.</summary>
    public enum SimulationPhase
    {
        /// <summary>Applies buffered player/AI inputs to entities.</summary>
        Input = 0,

        /// <summary>Executes core gameplay rules, cooldowns, buffs, and combat resolution.</summary>
        Logic = 1,

        /// <summary>Integrates movement, collision, and spatial separation.</summary>
        Physics = 2,

        /// <summary>Performs end-of-tick deaths, spawns, and transient state cleanup.</summary>
        Cleanup = 3
    }

    /// <summary>Deterministic simulation system executed once per fixed step by <see cref="SimulationWorld"/>.</summary>
    public interface ISimulationSystem
    {
        /// <summary>Stable diagnostic name of this system.</summary>
        string Name { get; }

        /// <summary>Execution phase in which this system runs.</summary>
        SimulationPhase Phase { get; }

        /// <summary>Ascending order within <see cref="Phase"/>; ties preserve registration order.</summary>
        int Order { get; }

        /// <summary>Executes one fixed-step update over <paramref name="world"/>.</summary>
        void Step(SimulationWorld world, SimulationCommandBuffer commands);
    }

    /// <summary>
    /// Deterministic binary serializer for a component type used by state hashing and snapshot/restore.
    /// </summary>
    /// <typeparam name="T">Component value type.</typeparam>
    public interface ISimulationComponentCodec<T> where T : struct
    {
        /// <summary>Stable canonical key identifying this component type across builds and platforms.</summary>
        string TypeKey { get; }

        /// <summary>Writes <paramref name="component"/> in canonical byte order.</summary>
        void Write(BinaryWriter writer, in T component);

        /// <summary>Reads a component value previously written by <see cref="Write"/>.</summary>
        T Read(BinaryReader reader);
    }

    /// <summary>
    /// FIFO structural command buffer used by systems to defer entity/component mutations
    /// until the end of the active <see cref="SimulationPhase"/>.
    /// </summary>
    public sealed class SimulationCommandBuffer
    {
        private readonly List<Action<SimulationWorld>> pending = new List<Action<SimulationWorld>>();

        /// <summary>Gets the number of queued structural commands awaiting flush.</summary>
        public int PendingCount => pending.Count;

        /// <summary>Enqueues destruction of <paramref name="entity"/> at the next phase boundary.</summary>
        public void DestroyEntity(EntityId entity)
        {
            pending.Add(world => world.DestroyEntity(entity));
        }

        /// <summary>Enqueues setting component <typeparamref name="T"/> on <paramref name="entity"/> if still alive.</summary>
        public void SetComponent<T>(EntityId entity, in T value) where T : struct
        {
            T captured = value;
            pending.Add(world =>
            {
                if (world.IsAlive(entity))
                {
                    world.Set(entity, in captured);
                }
            });
        }

        /// <summary>Enqueues removing component <typeparamref name="T"/> from <paramref name="entity"/>.</summary>
        public void RemoveComponent<T>(EntityId entity) where T : struct
        {
            pending.Add(world =>
            {
                if (world.IsAlive(entity))
                {
                    world.Remove<T>(entity);
                }
            });
        }

        /// <summary>Enqueues a custom deterministic world mutation callback.</summary>
        public void Enqueue(Action<SimulationWorld> action)
        {
            if (action == null)
            {
                throw new ArgumentNullException(nameof(action));
            }

            pending.Add(action);
        }

        /// <summary>Applies all queued commands in exact FIFO order and clears the buffer.</summary>
        public void Flush(SimulationWorld world)
        {
            if (world == null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            for (int i = 0; i < pending.Count; i++)
            {
                pending[i](world);
            }

            pending.Clear();
        }

        /// <summary>Discards all queued commands without executing them.</summary>
        public void Clear()
        {
            pending.Clear();
        }
    }

    /// <summary>Immutable deterministic snapshot captured from a <see cref="SimulationWorld"/>.</summary>
    public sealed class SimulationWorldSnapshot
    {
        private readonly byte[] payload;

        internal SimulationWorldSnapshot(long tick, ulong rngState, string stateHash, byte[] payload)
        {
            Tick = tick;
            RngState = rngState;
            StateHash = stateHash;
            this.payload = payload;
        }

        /// <summary>Gets the simulation tick at which this snapshot was captured.</summary>
        public long Tick { get; }

        /// <summary>Gets the deterministic RNG state captured with this snapshot.</summary>
        public ulong RngState { get; }

        /// <summary>Gets the canonical SHA-256 state hash of the world at capture time.</summary>
        public string StateHash { get; }

        /// <summary>Returns a defensive copy of the binary snapshot payload.</summary>
        public byte[] GetPayloadBytes()
        {
            var copy = new byte[payload.Length];
            Buffer.BlockCopy(payload, 0, copy, 0, payload.Length);
            return copy;
        }

        internal byte[] RawPayload => payload;
    }
}
