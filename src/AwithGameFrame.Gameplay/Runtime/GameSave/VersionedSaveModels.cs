using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace AwithGameFrame.Extensions.GameSave
{
    /// <summary>Describes the outcome of loading a save slot.</summary>
    public enum SaveLoadStatus
    {
        /// <summary>No primary or backup save file exists for the slot.</summary>
        NotFound,
        /// <summary>The primary save file was loaded successfully.</summary>
        Loaded,
        /// <summary>The primary save file was missing or invalid and data was recovered from its backup.</summary>
        RecoveredFromBackup
    }

    /// <summary>Describes the save envelopes found while inspecting a slot without loading it.</summary>
    public enum SaveSlotStatus
    {
        /// <summary>No primary or backup save file exists.</summary>
        Empty,
        /// <summary>The primary save envelope passed validation.</summary>
        PrimaryValid,
        /// <summary>The primary is missing or invalid and the backup envelope passed validation.</summary>
        BackupValid,
        /// <summary>A save file exists, but neither envelope passed validation.</summary>
        Corrupted
    }

    /// <summary>Read-only status and stored metadata for a save slot.</summary>
    public sealed class SaveSlotInfo
    {
        /// <summary>Gets the zero-based slot index, including for empty or corrupted slots.</summary>
        public int SlotIndex { get; }
        /// <summary>Gets the result of verifying the available save envelopes.</summary>
        public SaveSlotStatus Status { get; }
        /// <summary>Gets metadata from the valid primary or backup envelope, or null if neither is valid.</summary>
        public SaveMetadata Metadata { get; }

        internal SaveSlotInfo(int slotIndex, SaveSlotStatus status, SaveMetadata metadata = null)
        {
            SlotIndex = slotIndex;
            Status = status;
            Metadata = metadata;
        }
    }

    /// <summary>Metadata committed in the same file as the game data.</summary>
    public sealed class SaveMetadata
    {
        /// <summary>Gets the zero-based save slot index.</summary>
        public int SlotIndex { get; }
        /// <summary>Gets the schema version stored in the save envelope.</summary>
        public int SchemaVersion { get; }
        /// <summary>Gets the UTC timestamp when the save was created.</summary>
        public DateTime SavedAtUtc { get; }
        /// <summary>Gets the optional human-readable save description.</summary>
        public string Description { get; }

        internal SaveMetadata(int slotIndex, int schemaVersion, DateTime savedAtUtc, string description)
        {
            SlotIndex = slotIndex;
            SchemaVersion = schemaVersion;
            SavedAtUtc = savedAtUtc;
            Description = description;
        }
    }

    /// <summary>Represents the result of loading a versioned save slot.</summary>
    public sealed class SaveLoadResult<T> where T : class
    {
        /// <summary>Gets the load outcome status.</summary>
        public SaveLoadStatus Status { get; }
        /// <summary>Gets the deserialized save payload, or null when the slot was not found.</summary>
        public T Data { get; }
        /// <summary>Gets the save metadata, or null when the slot was not found.</summary>
        public SaveMetadata Metadata { get; }
        /// <summary>Gets a value indicating whether schema migrations were applied during loading.</summary>
        public bool WasMigrated { get; }

        internal SaveLoadResult(SaveLoadStatus status, T data = null, SaveMetadata metadata = null, bool wasMigrated = false)
        {
            Status = status;
            Data = data;
            Metadata = metadata;
            WasMigrated = wasMigrated;
        }
    }

    /// <summary>A single schema upgrade. Delegates must return serialized data for ToVersion.</summary>
    public sealed class SaveMigration
    {
        /// <summary>Gets the source schema version this migration upgrades from.</summary>
        public int FromVersion { get; }
        /// <summary>Gets the target schema version this migration upgrades to.</summary>
        public int ToVersion { get; }
        private readonly Func<byte[], CancellationToken, Task<byte[]>> migrate;

        /// <summary>Initializes a single-step schema migration.</summary>
        public SaveMigration(int fromVersion, int toVersion, Func<byte[], CancellationToken, Task<byte[]>> migrate)
        {
            if (fromVersion < 1) throw new ArgumentOutOfRangeException(nameof(fromVersion));
            if (toVersion != fromVersion + 1) throw new ArgumentException("A migration must advance exactly one schema version.", nameof(toVersion));
            this.migrate = migrate ?? throw new ArgumentNullException(nameof(migrate));
            FromVersion = fromVersion;
            ToVersion = toVersion;
        }

        internal Task<byte[]> ApplyAsync(byte[] data, CancellationToken cancellationToken) => migrate(data, cancellationToken);
    }

    /// <summary>Thrown when neither the primary save file nor its backup can be read or verified.</summary>
    public sealed class SaveCorruptedException : IOException
    {
        /// <summary>Gets the index of the corrupted save slot.</summary>
        public int SlotIndex { get; }
        /// <summary>Initializes a corruption exception for the specified save slot.</summary>
        public SaveCorruptedException(int slotIndex, Exception innerException)
            : base($"Save slot {slotIndex} has no valid primary file or backup.", innerException)
        {
            SlotIndex = slotIndex;
        }
    }

    /// <summary>Unsupported schema or failed migration. These errors never fall back to an older backup.</summary>
    public sealed class SaveVersionException : InvalidOperationException
    {
        /// <summary>Gets the schema version stored in the save file.</summary>
        public int StoredVersion { get; }
        /// <summary>Gets the current schema version supported by the service.</summary>
        public int CurrentVersion { get; }

        /// <summary>Initializes a save version mismatch or migration failure exception.</summary>
        public SaveVersionException(int storedVersion, int currentVersion, string message, Exception innerException = null)
            : base(message, innerException)
        {
            StoredVersion = storedVersion;
            CurrentVersion = currentVersion;
        }
    }
}
