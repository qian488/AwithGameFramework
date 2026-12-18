using System;
using System.Globalization;

namespace AwithGameFrame.Simulation
{
    /// <summary>
    /// Generational handle identifying a live entity inside a <see cref="SimulationWorld"/>.
    /// Recycling an index increments its version so stale handles are rejected deterministically.
    /// </summary>
    public readonly struct EntityId : IEquatable<EntityId>
    {
        /// <summary>Gets the sentinel value representing no entity.</summary>
        public static EntityId None => default;

        /// <summary>Initializes an entity identifier with the given slot index and generation version.</summary>
        public EntityId(int index, int version)
        {
            if (index < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(index), "Entity index cannot be negative.");
            }

            if (version < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(version), "Entity version cannot be negative.");
            }

            Index = index;
            Version = version;
        }

        /// <summary>Gets the zero-based entity slot index.</summary>
        public int Index { get; }

        /// <summary>Gets the generation version of the entity slot (0 denotes <see cref="None"/>).</summary>
        public int Version { get; }

        /// <summary>Gets a value indicating whether this handle represents <see cref="None"/>.</summary>
        public bool IsNone => Version == 0;

        /// <summary>Gets a value indicating whether this handle carries a non-zero generation version.</summary>
        public bool IsValid => Version > 0;

        /// <inheritdoc />
        public bool Equals(EntityId other)
        {
            return Index == other.Index && Version == other.Version;
        }

        /// <inheritdoc />
        public override bool Equals(object obj)
        {
            return obj is EntityId other && Equals(other);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            unchecked
            {
                return (Index * 397) ^ Version;
            }
        }

        /// <inheritdoc />
        public override string ToString()
        {
            return IsNone
                ? "Entity(None)"
                : string.Format(CultureInfo.InvariantCulture, "Entity({0}v{1})", Index, Version);
        }

        /// <summary>Compares two entity handles for value equality.</summary>
        public static bool operator ==(EntityId left, EntityId right)
        {
            return left.Equals(right);
        }

        /// <summary>Compares two entity handles for value inequality.</summary>
        public static bool operator !=(EntityId left, EntityId right)
        {
            return !left.Equals(right);
        }
    }
}
