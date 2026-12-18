using System;
using System.Collections.Generic;

namespace AwithGameFrame.Simulation
{
    /// <summary>Non-generic component pool contract managed by <see cref="SimulationWorld"/>.</summary>
    public interface IComponentPool
    {
        /// <summary>Gets the component value type stored by this pool.</summary>
        Type ComponentType { get; }

        /// <summary>Gets the number of active components in this pool.</summary>
        int Count { get; }

        /// <summary>Returns whether <paramref name="entity"/> currently owns a component in this pool.</summary>
        bool Has(EntityId entity);

        /// <summary>Removes the component owned by <paramref name="entity"/> if present.</summary>
        bool Remove(EntityId entity);

        /// <summary>Clears all entries in this pool without reallocating backing buffers.</summary>
        void Clear();
    }

    /// <summary>
    /// Contiguous sparse-set storage for unmanaged/value-type components.
    /// Provides O(1) lookup, O(1) swap-remove, zero boxing, and cache-friendly dense iteration.
    /// </summary>
    /// <typeparam name="T">Component value type.</typeparam>
    public sealed class SparseSet<T> : IComponentPool where T : struct
    {
        private int[] sparse;
        private EntityId[] denseEntities;
        private T[] denseValues;
        private int count;

        /// <summary>Initializes a sparse set with optional initial dense and sparse capacities.</summary>
        public SparseSet(int initialCapacity = 32)
        {
            if (initialCapacity < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(initialCapacity), "Initial capacity must be positive.");
            }

            sparse = new int[initialCapacity];
            denseEntities = new EntityId[initialCapacity];
            denseValues = new T[initialCapacity];
        }

        /// <inheritdoc />
        public Type ComponentType => typeof(T);

        /// <inheritdoc />
        public int Count => count;

        /// <summary>Gets the entity stored at dense slot <paramref name="denseIndex"/>.</summary>
        public EntityId GetEntityAt(int denseIndex)
        {
            if ((uint)denseIndex >= (uint)count)
            {
                throw new ArgumentOutOfRangeException(nameof(denseIndex));
            }

            return denseEntities[denseIndex];
        }

        /// <summary>Gets a mutable reference to the component at dense slot <paramref name="denseIndex"/>.</summary>
        public ref T GetValueRefAt(int denseIndex)
        {
            if ((uint)denseIndex >= (uint)count)
            {
                throw new ArgumentOutOfRangeException(nameof(denseIndex));
            }

            return ref denseValues[denseIndex];
        }

        /// <inheritdoc />
        public bool Has(EntityId entity)
        {
            return TryGetDenseIndex(entity, out _);
        }

        /// <summary>Attempts to read the component attached to <paramref name="entity"/>.</summary>
        public bool TryGet(EntityId entity, out T value)
        {
            if (TryGetDenseIndex(entity, out int denseIndex))
            {
                value = denseValues[denseIndex];
                return true;
            }

            value = default;
            return false;
        }

        /// <summary>Gets a mutable reference to the component attached to <paramref name="entity"/>.</summary>
        public ref T GetRef(EntityId entity)
        {
            if (!TryGetDenseIndex(entity, out int denseIndex))
            {
                throw new KeyNotFoundException($"Entity {entity} does not have component {typeof(T).Name}.");
            }

            return ref denseValues[denseIndex];
        }

        /// <summary>Adds or overwrites the component attached to <paramref name="entity"/>.</summary>
        public void Set(EntityId entity, in T value)
        {
            if (!entity.IsValid)
            {
                throw new ArgumentException("A valid entity handle is required.", nameof(entity));
            }

            EnsureSparseCapacity(entity.Index + 1);
            int slot = sparse[entity.Index];
            if (slot > 0)
            {
                int existingDense = slot - 1;
                if (denseEntities[existingDense] == entity)
                {
                    denseValues[existingDense] = value;
                    return;
                }

                // Overwrite stale version entry at this entity index cleanly.
                denseEntities[existingDense] = entity;
                denseValues[existingDense] = value;
                return;
            }

            EnsureDenseCapacity(count + 1);
            int denseIndex = count++;
            denseEntities[denseIndex] = entity;
            denseValues[denseIndex] = value;
            sparse[entity.Index] = denseIndex + 1;
        }

        /// <inheritdoc />
        public bool Remove(EntityId entity)
        {
            if (!TryGetDenseIndex(entity, out int denseIndex))
            {
                return false;
            }

            int lastIndex = count - 1;
            if (denseIndex != lastIndex)
            {
                EntityId movedEntity = denseEntities[lastIndex];
                denseEntities[denseIndex] = movedEntity;
                denseValues[denseIndex] = denseValues[lastIndex];
                sparse[movedEntity.Index] = denseIndex + 1;
            }

            denseEntities[lastIndex] = default;
            denseValues[lastIndex] = default;
            sparse[entity.Index] = 0;
            count = lastIndex;
            return true;
        }

        /// <inheritdoc />
        public void Clear()
        {
            for (int i = 0; i < count; i++)
            {
                sparse[denseEntities[i].Index] = 0;
                denseEntities[i] = default;
                denseValues[i] = default;
            }

            count = 0;
        }

        private bool TryGetDenseIndex(EntityId entity, out int denseIndex)
        {
            if (entity.IsValid && entity.Index < sparse.Length)
            {
                int slot = sparse[entity.Index];
                if (slot > 0)
                {
                    int candidate = slot - 1;
                    if (candidate < count && denseEntities[candidate] == entity)
                    {
                        denseIndex = candidate;
                        return true;
                    }
                }
            }

            denseIndex = -1;
            return false;
        }

        private void EnsureSparseCapacity(int required)
        {
            if (required <= sparse.Length)
            {
                return;
            }

            int nextSize = sparse.Length;
            while (nextSize < required)
            {
                nextSize *= 2;
            }

            Array.Resize(ref sparse, nextSize);
        }

        private void EnsureDenseCapacity(int required)
        {
            if (required <= denseEntities.Length)
            {
                return;
            }

            int nextSize = denseEntities.Length * 2;
            while (nextSize < required)
            {
                nextSize *= 2;
            }

            Array.Resize(ref denseEntities, nextSize);
            Array.Resize(ref denseValues, nextSize);
        }
    }
}
