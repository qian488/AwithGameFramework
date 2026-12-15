using System;

namespace AwithGameFrame.Core.Resources
{
    /// <summary>Limits idle retention only; live leases are never evicted to satisfy a cache budget.</summary>
    public sealed class ResourceCacheOptions
    {
        /// <summary>Creates cache retention limits specifying the maximum retained bytes and entry count.</summary>
        public ResourceCacheOptions(long maxBytes, int maxEntries = 128)
        {
            if (maxBytes < 0) throw new ArgumentOutOfRangeException(nameof(maxBytes));
            if (maxEntries < 0) throw new ArgumentOutOfRangeException(nameof(maxEntries));
            MaxBytes = maxBytes;
            MaxEntries = maxEntries;
        }

        /// <summary>Maximum estimated total bytes retained in the idle cache.</summary>
        public long MaxBytes { get; }
        /// <summary>Maximum number of idle entries retained in the cache.</summary>
        public int MaxEntries { get; }
    }

    /// <summary>Point-in-time summary of entries and estimated bytes currently retained in the idle resource cache.</summary>
    public readonly struct ResourceCacheSnapshot
    {
        internal ResourceCacheSnapshot(int entries, long bytes) { Entries = entries; EstimatedBytes = bytes; }
        /// <summary>Number of idle entries currently cached.</summary>
        public int Entries { get; }
        /// <summary>Estimated total bytes of all idle entries currently cached.</summary>
        public long EstimatedBytes { get; }
    }
}
