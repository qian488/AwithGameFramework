using System;
using System.IO;

namespace AwithGameFrame.Foundation.DataPersistence
{
    /// <summary>
    /// Classifies persisted data by access frequency and payload size so small frequent writes
    /// stay physically isolated from large snapshots, replay archives, and regenerable caches.
    /// </summary>
    public enum StorageChannel
    {
        /// <summary>High-frequency, small payloads such as preferences, push cursors, and flags.</summary>
        HotState,
        /// <summary>Large versioned save slots and full player profile snapshots.</summary>
        ColdSnapshot,
        /// <summary>Large deterministic replay logs and diagnostic captures.</summary>
        ReplayArchive,
        /// <summary>Regenerable offline caches such as leaderboards or remote catalog mirrors.</summary>
        Cache
    }

    /// <summary>
    /// Resolves physically isolated directories and <see cref="DataPersistenceConfig"/> instances per <see cref="StorageChannel"/>.
    /// </summary>
    public sealed class StorageChannelLayout
    {
        /// <summary>Gets the canonical root directory owning all channel subdirectories.</summary>
        public string RootDirectory { get; }

        /// <summary>Initializes a new <see cref="StorageChannelLayout"/> rooted at <paramref name="rootDirectory"/>.</summary>
        public StorageChannelLayout(string rootDirectory)
        {
            if (string.IsNullOrWhiteSpace(rootDirectory))
            {
                throw new ArgumentException("A non-empty root directory is required.", nameof(rootDirectory));
            }

            RootDirectory = Path.GetFullPath(rootDirectory);
        }

        /// <summary>
        /// Returns the isolated directory path for <paramref name="channel"/> and optional single-segment <paramref name="scope"/>.
        /// </summary>
        public string GetChannelDirectory(StorageChannel channel, string scope = null)
        {
            string segment = GetChannelFolderName(channel);
            if (string.IsNullOrEmpty(scope))
            {
                return Path.Combine(RootDirectory, segment);
            }

            ValidateScopeSegment(scope);
            return Path.Combine(RootDirectory, segment, scope);
        }

        /// <summary>
        /// Builds an isolated <see cref="DataPersistenceConfig"/> pointing both JSON and binary roots inside the specified channel.
        /// </summary>
        public DataPersistenceConfig CreateConfig(StorageChannel channel, string scope = null, DataPersistenceConfig template = null)
        {
            string channelRoot = GetChannelDirectory(channel, scope);
            DataPersistenceConfig config = template != null ? template.CreateSnapshot() : new DataPersistenceConfig();
            config.DataRootPath = channelRoot;
            config.BinaryDataRootPath = Path.Combine(channelRoot, "BinaryData");
            return config;
        }

        private static string GetChannelFolderName(StorageChannel channel)
        {
            switch (channel)
            {
                case StorageChannel.HotState:
                    return "hot-state";
                case StorageChannel.ColdSnapshot:
                    return "snapshots";
                case StorageChannel.ReplayArchive:
                    return "replays";
                case StorageChannel.Cache:
                    return "cache";
                default:
                    throw new ArgumentOutOfRangeException(nameof(channel), channel, "Unsupported storage channel.");
            }
        }

        private static void ValidateScopeSegment(string scope)
        {
            if (string.IsNullOrWhiteSpace(scope) ||
                scope != scope.Trim() ||
                scope == "." ||
                scope == ".." ||
                scope.Contains('/') ||
                scope.Contains('\\') ||
                scope.Contains(':'))
            {
                throw new ArgumentException("Scope must be a single safe path segment without directory separators.", nameof(scope));
            }

            char[] invalidChars = Path.GetInvalidFileNameChars();
            if (scope.IndexOfAny(invalidChars) >= 0)
            {
                throw new ArgumentException("Scope contains characters that are invalid in a path segment.", nameof(scope));
            }
        }
    }
}
