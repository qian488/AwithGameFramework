using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using AwithGameFrame.Core.Replay;

namespace AwithGameFrame.Simulation
{
    /// <summary>
    /// Engine-independent deterministic ECS world supporting generational entities, sparse-set value components,
    /// phased system execution, deferred structural command flushing, canonical SHA-256 hashing, and snapshot/restore.
    /// </summary>
    public sealed class SimulationWorld
    {
        private const uint SnapshotMagic = 0x4157534DU; // "AWSM"
        private const int SnapshotFormatVersion = 1;

        private interface ICodecBinding
        {
            string TypeKey { get; }
            Type ComponentType { get; }
            void WriteCanonical(SimulationWorld world, BinaryWriter writer, IReadOnlyList<EntityId> orderedAlive);
            void WriteSnapshot(SimulationWorld world, BinaryWriter writer);
            void ReadSnapshot(SimulationWorld world, BinaryReader reader);
        }

        private sealed class CodecBinding<T> : ICodecBinding where T : struct
        {
            private readonly ISimulationComponentCodec<T> codec;

            public CodecBinding(ISimulationComponentCodec<T> codec)
            {
                this.codec = codec;
            }

            public string TypeKey => codec.TypeKey;
            public Type ComponentType => typeof(T);

            public void WriteCanonical(SimulationWorld world, BinaryWriter writer, IReadOnlyList<EntityId> orderedAlive)
            {
                SparseSet<T> pool = world.Pool<T>();
                var present = new List<EntityId>(pool.Count);
                for (int i = 0; i < orderedAlive.Count; i++)
                {
                    EntityId entity = orderedAlive[i];
                    if (pool.Has(entity))
                    {
                        present.Add(entity);
                    }
                }

                writer.Write(present.Count);
                for (int i = 0; i < present.Count; i++)
                {
                    EntityId entity = present[i];
                    writer.Write(entity.Index);
                    writer.Write(entity.Version);
                    ref T component = ref pool.GetRef(entity);
                    codec.Write(writer, in component);
                }
            }

            public void WriteSnapshot(SimulationWorld world, BinaryWriter writer)
            {
                SparseSet<T> pool = world.Pool<T>();
                writer.Write(pool.Count);
                for (int i = 0; i < pool.Count; i++)
                {
                    EntityId entity = pool.GetEntityAt(i);
                    writer.Write(entity.Index);
                    writer.Write(entity.Version);
                    ref T component = ref pool.GetValueRefAt(i);
                    codec.Write(writer, in component);
                }
            }

            public void ReadSnapshot(SimulationWorld world, BinaryReader reader)
            {
                SparseSet<T> pool = world.Pool<T>();
                pool.Clear();
                int entryCount = reader.ReadInt32();
                if (entryCount < 0)
                {
                    throw new InvalidDataException($"Negative component entry count for '{TypeKey}'.");
                }

                for (int i = 0; i < entryCount; i++)
                {
                    int index = reader.ReadInt32();
                    int version = reader.ReadInt32();
                    T value = codec.Read(reader);
                    var entity = new EntityId(index, version);
                    if (!world.IsAlive(entity))
                    {
                        throw new InvalidDataException($"Snapshot references non-live entity {entity} in component '{TypeKey}'.");
                    }

                    pool.Set(entity, in value);
                }
            }
        }

        private sealed class SystemEntry
        {
            public SystemEntry(ISimulationSystem system, int registrationOrder)
            {
                System = system;
                RegistrationOrder = registrationOrder;
            }

            public ISimulationSystem System { get; }
            public int RegistrationOrder { get; }
        }

        private readonly Dictionary<Type, IComponentPool> pools = new Dictionary<Type, IComponentPool>();
        private readonly List<IComponentPool> poolList = new List<IComponentPool>();
        private readonly Dictionary<string, ICodecBinding> codecsByKey = new Dictionary<string, ICodecBinding>(StringComparer.Ordinal);
        private readonly List<ICodecBinding> orderedCodecs = new List<ICodecBinding>();
        private readonly List<SystemEntry> systems = new List<SystemEntry>();
        private readonly SimulationCommandBuffer commandBuffer = new SimulationCommandBuffer();
        private readonly List<int> freeIndices = new List<int>();

        private int[] versions;
        private bool[] aliveFlags;
        private int allocatedSlots;
        private int liveEntityCount;
        private bool systemsDirty;

        /// <summary>Initializes a new deterministic simulation world with a fixed step duration and explicit RNG seed.</summary>
        public SimulationWorld(int stepMilliseconds, ulong seed, int initialEntityCapacity = 128)
        {
            if (stepMilliseconds < 1 || stepMilliseconds > 1000)
            {
                throw new ArgumentOutOfRangeException(nameof(stepMilliseconds), "Step duration must be within 1..1000 ms.");
            }

            if (initialEntityCapacity < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(initialEntityCapacity), "Initial entity capacity must be positive.");
            }

            StepMilliseconds = stepMilliseconds;
            StepSeconds = stepMilliseconds / 1000.0;
            Rng = new DeterministicRng(seed);
            versions = new int[initialEntityCapacity];
            aliveFlags = new bool[initialEntityCapacity];
        }

        /// <summary>Gets the number of completed fixed simulation steps.</summary>
        public long Tick { get; private set; }

        /// <summary>Gets the fixed simulation step duration in milliseconds.</summary>
        public int StepMilliseconds { get; }

        /// <summary>Gets the fixed simulation step duration in seconds.</summary>
        public double StepSeconds { get; }

        /// <summary>Gets the number of currently alive entities.</summary>
        public int LiveEntityCount => liveEntityCount;

        /// <summary>Gets the deterministic RNG owned by this world.</summary>
        public DeterministicRng Rng { get; }

        /// <summary>Allocates a new live entity, recycling the lowest freed slot if available.</summary>
        public EntityId CreateEntity()
        {
            int index;
            if (freeIndices.Count > 0)
            {
                int last = freeIndices.Count - 1;
                index = freeIndices[last];
                freeIndices.RemoveAt(last);
            }
            else
            {
                index = allocatedSlots++;
                EnsureEntityCapacity(allocatedSlots);
                if (versions[index] == 0)
                {
                    versions[index] = 1;
                }
            }

            aliveFlags[index] = true;
            liveEntityCount++;
            return new EntityId(index, versions[index]);
        }

        /// <summary>Returns whether <paramref name="entity"/> is currently alive and matches its slot generation.</summary>
        public bool IsAlive(EntityId entity)
        {
            return entity.IsValid &&
                entity.Index < allocatedSlots &&
                aliveFlags[entity.Index] &&
                versions[entity.Index] == entity.Version;
        }

        /// <summary>Destroys <paramref name="entity"/>, removes all attached components, and bumps its slot generation.</summary>
        public bool DestroyEntity(EntityId entity)
        {
            if (!IsAlive(entity))
            {
                return false;
            }

            for (int i = 0; i < poolList.Count; i++)
            {
                poolList[i].Remove(entity);
            }

            aliveFlags[entity.Index] = false;
            int nextVersion = versions[entity.Index] == int.MaxValue ? 1 : versions[entity.Index] + 1;
            versions[entity.Index] = nextVersion;
            freeIndices.Add(entity.Index);
            liveEntityCount--;
            return true;
        }

        /// <summary>Populates <paramref name="destination"/> with all live entities ordered ascending by slot index.</summary>
        public void GetAliveEntities(List<EntityId> destination)
        {
            if (destination == null)
            {
                throw new ArgumentNullException(nameof(destination));
            }

            destination.Clear();
            for (int i = 0; i < allocatedSlots; i++)
            {
                if (aliveFlags[i])
                {
                    destination.Add(new EntityId(i, versions[i]));
                }
            }
        }

        /// <summary>Gets or creates the typed <see cref="SparseSet{T}"/> component pool.</summary>
        public SparseSet<T> Pool<T>() where T : struct
        {
            Type type = typeof(T);
            if (!pools.TryGetValue(type, out IComponentPool existing))
            {
                var created = new SparseSet<T>();
                pools.Add(type, created);
                poolList.Add(created);
                return created;
            }

            return (SparseSet<T>)existing;
        }

        /// <summary>Attaches or replaces component <typeparamref name="T"/> on a live entity.</summary>
        public void Set<T>(EntityId entity, in T value) where T : struct
        {
            EnsureAlive(entity);
            Pool<T>().Set(entity, in value);
        }

        /// <summary>Returns whether a live entity owns component <typeparamref name="T"/>.</summary>
        public bool Has<T>(EntityId entity) where T : struct
        {
            return IsAlive(entity) && pools.TryGetValue(typeof(T), out IComponentPool pool) && pool.Has(entity);
        }

        /// <summary>Attempts to read component <typeparamref name="T"/> from <paramref name="entity"/>.</summary>
        public bool TryGet<T>(EntityId entity, out T value) where T : struct
        {
            if (IsAlive(entity) && pools.TryGetValue(typeof(T), out IComponentPool pool))
            {
                return ((SparseSet<T>)pool).TryGet(entity, out value);
            }

            value = default;
            return false;
        }

        /// <summary>Gets a mutable reference to component <typeparamref name="T"/> on <paramref name="entity"/>.</summary>
        public ref T GetRef<T>(EntityId entity) where T : struct
        {
            EnsureAlive(entity);
            return ref Pool<T>().GetRef(entity);
        }

        /// <summary>Removes component <typeparamref name="T"/> from <paramref name="entity"/> if present.</summary>
        public bool Remove<T>(EntityId entity) where T : struct
        {
            if (!IsAlive(entity) || !pools.TryGetValue(typeof(T), out IComponentPool pool))
            {
                return false;
            }

            return pool.Remove(entity);
        }

        /// <summary>Registers a deterministic codec for component <typeparamref name="T"/> used by hashing and snapshots.</summary>
        public void RegisterComponentCodec<T>(ISimulationComponentCodec<T> codec) where T : struct
        {
            if (codec == null)
            {
                throw new ArgumentNullException(nameof(codec));
            }

            if (string.IsNullOrWhiteSpace(codec.TypeKey))
            {
                throw new ArgumentException("Component codec TypeKey is required.", nameof(codec));
            }

            if (codecsByKey.ContainsKey(codec.TypeKey))
            {
                throw new InvalidOperationException($"Duplicate component codec key '{codec.TypeKey}'.");
            }

            var binding = new CodecBinding<T>(codec);
            codecsByKey.Add(codec.TypeKey, binding);
            orderedCodecs.Add(binding);
            orderedCodecs.Sort((a, b) => string.CompareOrdinal(a.TypeKey, b.TypeKey));
            _ = Pool<T>();
        }

        /// <summary>Registers a simulation system to run in its declared phase and order.</summary>
        public void AddSystem(ISimulationSystem system)
        {
            if (system == null)
            {
                throw new ArgumentNullException(nameof(system));
            }

            systems.Add(new SystemEntry(system, systems.Count));
            systemsDirty = true;
        }

        /// <summary>Advances the world by exactly one fixed simulation step across all phases.</summary>
        public void Step()
        {
            if (systemsDirty)
            {
                systems.Sort(CompareSystems);
                systemsDirty = false;
            }

            Tick++;
            int index = 0;
            for (int phaseValue = (int)SimulationPhase.Input; phaseValue <= (int)SimulationPhase.Cleanup; phaseValue++)
            {
                var phase = (SimulationPhase)phaseValue;
                while (index < systems.Count && systems[index].System.Phase == phase)
                {
                    systems[index].System.Step(this, commandBuffer);
                    index++;
                }

                if (commandBuffer.PendingCount > 0)
                {
                    commandBuffer.Flush(this);
                }
            }
        }

        /// <summary>Computes a canonical lowercase hexadecimal SHA-256 digest of the world's tick, RNG, entities, and registered components.</summary>
        public string ComputeStateHash()
        {
            var alive = new List<EntityId>(liveEntityCount);
            GetAliveEntities(alive);

            using var stream = new MemoryStream();
            using (var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
            {
                writer.Write(Tick);
                writer.Write(Rng.State);
                writer.Write(alive.Count);
                for (int i = 0; i < alive.Count; i++)
                {
                    writer.Write(alive[i].Index);
                    writer.Write(alive[i].Version);
                }

                writer.Write(orderedCodecs.Count);
                for (int i = 0; i < orderedCodecs.Count; i++)
                {
                    writer.Write(orderedCodecs[i].TypeKey);
                    orderedCodecs[i].WriteSnapshot(this, writer);
                }
            }

            return DeterministicDigest.Sha256Hex(stream.ToArray());
        }

        /// <summary>Captures an immutable binary snapshot of the world state, including entity slot versions and free-list order.</summary>
        public SimulationWorldSnapshot CaptureSnapshot()
        {
            var alive = new List<EntityId>(liveEntityCount);
            GetAliveEntities(alive);
            string stateHash = ComputeStateHash();

            using var stream = new MemoryStream();
            using (var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
            {
                writer.Write(SnapshotMagic);
                writer.Write(SnapshotFormatVersion);
                writer.Write(StepMilliseconds);
                writer.Write(Tick);
                writer.Write(Rng.State);
                writer.Write(allocatedSlots);
                for (int i = 0; i < allocatedSlots; i++)
                {
                    writer.Write(versions[i]);
                    writer.Write(aliveFlags[i]);
                }

                writer.Write(freeIndices.Count);
                for (int i = 0; i < freeIndices.Count; i++)
                {
                    writer.Write(freeIndices[i]);
                }

                writer.Write(orderedCodecs.Count);
                for (int i = 0; i < orderedCodecs.Count; i++)
                {
                    writer.Write(orderedCodecs[i].TypeKey);
                    orderedCodecs[i].WriteSnapshot(this, writer);
                }
            }

            return new SimulationWorldSnapshot(Tick, Rng.State, stateHash, stream.ToArray());
        }

        /// <summary>Restores the world to the exact state captured in <paramref name="snapshot"/>.</summary>
        public void RestoreSnapshot(SimulationWorldSnapshot snapshot)
        {
            if (snapshot == null)
            {
                throw new ArgumentNullException(nameof(snapshot));
            }

            using var stream = new MemoryStream(snapshot.RawPayload, writable: false);
            using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: false);

            uint magic = reader.ReadUInt32();
            if (magic != SnapshotMagic)
            {
                throw new InvalidDataException("Invalid simulation snapshot magic header.");
            }

            int formatVersion = reader.ReadInt32();
            if (formatVersion != SnapshotFormatVersion)
            {
                throw new InvalidDataException($"Unsupported simulation snapshot version {formatVersion}.");
            }

            int snapshotStepMs = reader.ReadInt32();
            if (snapshotStepMs != StepMilliseconds)
            {
                throw new InvalidOperationException($"Snapshot step duration ({snapshotStepMs} ms) does not match world step duration ({StepMilliseconds} ms).");
            }

            long savedTick = reader.ReadInt64();
            ulong savedRngState = reader.ReadUInt64();
            int savedAllocatedSlots = reader.ReadInt32();
            if (savedAllocatedSlots < 0)
            {
                throw new InvalidDataException("Snapshot contains a negative entity slot count.");
            }

            EnsureEntityCapacity(savedAllocatedSlots);
            Array.Clear(versions, 0, versions.Length);
            Array.Clear(aliveFlags, 0, aliveFlags.Length);

            int restoredLiveCount = 0;
            for (int i = 0; i < savedAllocatedSlots; i++)
            {
                versions[i] = reader.ReadInt32();
                bool isAlive = reader.ReadBoolean();
                aliveFlags[i] = isAlive;
                if (isAlive)
                {
                    restoredLiveCount++;
                }
            }

            int freeCount = reader.ReadInt32();
            if (freeCount < 0)
            {
                throw new InvalidDataException("Snapshot contains a negative free-list count.");
            }

            freeIndices.Clear();
            for (int i = 0; i < freeCount; i++)
            {
                freeIndices.Add(reader.ReadInt32());
            }

            for (int i = 0; i < poolList.Count; i++)
            {
                poolList[i].Clear();
            }

            allocatedSlots = savedAllocatedSlots;
            liveEntityCount = restoredLiveCount;
            Tick = savedTick;
            Rng.RestoreState(savedRngState);
            commandBuffer.Clear();

            int codecCount = reader.ReadInt32();
            if (codecCount < 0)
            {
                throw new InvalidDataException("Snapshot contains a negative codec count.");
            }

            for (int i = 0; i < codecCount; i++)
            {
                string typeKey = reader.ReadString();
                if (!codecsByKey.TryGetValue(typeKey, out ICodecBinding binding))
                {
                    throw new InvalidOperationException($"Component codec '{typeKey}' is not registered on this world.");
                }

                binding.ReadSnapshot(this, reader);
            }
        }

        /// <summary>
        /// Verifies the current world tick and canonical state hash against an expected tick and digest,
        /// returning <c>null</c> on match or a <see cref="ReplayDivergence"/> diagnostic on mismatch.
        /// </summary>
        public static ReplayDivergence VerifyDigest(int expectedTick, string expectedHash, SimulationWorld actualWorld)
        {
            if (actualWorld == null)
            {
                throw new ArgumentNullException(nameof(actualWorld));
            }

            int simulatedTick = checked((int)actualWorld.Tick);
            string actualHash = actualWorld.ComputeStateHash();
            if (simulatedTick != expectedTick)
            {
                return new ReplayDivergence(
                    "TickMismatch",
                    expectedTick,
                    expectedTick,
                    simulatedTick,
                    expectedHash,
                    actualHash,
                    "SimulationWorld tick does not match expected tick.");
            }

            if (!string.Equals(expectedHash, actualHash, StringComparison.OrdinalIgnoreCase))
            {
                return new ReplayDivergence(
                    "StateMismatch",
                    expectedTick,
                    expectedTick,
                    simulatedTick,
                    expectedHash,
                    actualHash,
                    "SimulationWorld canonical state hash diverged.");
            }

            return null;
        }

        private void EnsureAlive(EntityId entity)
        {
            if (!IsAlive(entity))
            {
                throw new InvalidOperationException($"Entity {entity} is not alive.");
            }
        }

        private void EnsureEntityCapacity(int required)
        {
            if (required <= versions.Length)
            {
                return;
            }

            int nextSize = versions.Length;
            while (nextSize < required)
            {
                nextSize *= 2;
            }

            Array.Resize(ref versions, nextSize);
            Array.Resize(ref aliveFlags, nextSize);
        }

        private static int CompareSystems(SystemEntry left, SystemEntry right)
        {
            int phaseCompare = ((int)left.System.Phase).CompareTo((int)right.System.Phase);
            if (phaseCompare != 0)
            {
                return phaseCompare;
            }

            int orderCompare = left.System.Order.CompareTo(right.System.Order);
            if (orderCompare != 0)
            {
                return orderCompare;
            }

            return left.RegistrationOrder.CompareTo(right.RegistrationOrder);
        }
    }
}
