using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Extensions.GameSave;

namespace AwithGameFrame.Gameplay.Settings
{
    /// <summary>Represents a serializable input binding entry stored in user settings.</summary>
    [Serializable]
    public sealed class UserInputBinding
    {
        /// <summary>Gets or sets the target input context identifier.</summary>
        public string ContextId { get; set; }
        /// <summary>Gets or sets the logical action name.</summary>
        public string Action { get; set; }
        /// <summary>Gets or sets the bound control identifier.</summary>
        public string Control { get; set; }
        /// <summary>Gets or sets the axis scale multiplier.</summary>
        public float Scale { get; set; } = 1;
        /// <summary>Gets or sets the control dead-zone threshold.</summary>
        public float DeadZone { get; set; } = 0.1f;
    }

    /// <summary>Serializable desired settings. Service snapshots are independent copies.</summary>
    [Serializable]
    public sealed class UserSettingsData
    {
        /// <summary>Gets or sets the preferred localization culture name.</summary>
        public string Language { get; set; } = "en";
        /// <summary>Gets or sets the master audio volume in the range [0, 1].</summary>
        public float MasterVolume { get; set; } = 1;
        /// <summary>Gets or sets a value indicating whether master audio is muted.</summary>
        public bool MasterMuted { get; set; }
        /// <summary>Gets or sets per-bus audio volumes keyed by bus name.</summary>
        public Dictionary<string, float> BusVolumes { get; set; } = new Dictionary<string, float>(StringComparer.Ordinal);
        /// <summary>Gets or sets per-bus mute states keyed by bus name.</summary>
        public Dictionary<string, bool> BusMuted { get; set; } = new Dictionary<string, bool>(StringComparer.Ordinal);
        /// <summary>Gets or sets the persisted user input binding overrides.</summary>
        public List<UserInputBinding> InputBindings { get; set; } = new List<UserInputBinding>();
    }

    /// <summary>Persists and loads serialized <see cref="UserSettingsData"/> snapshots.</summary>
    public interface IUserSettingsStore
    {
        /// <summary>Null means no saved settings. Corruption and incompatible versions must throw.</summary>
        Task<UserSettingsData> LoadAsync(CancellationToken cancellationToken);
        /// <summary>Persists the specified user settings snapshot.</summary>
        Task SaveAsync(UserSettingsData settings, CancellationToken cancellationToken);
    }

    /// <summary>Atomic local settings, checksums, backup recovery and explicit schema migrations.</summary>
    public sealed class VersionedUserSettingsStore : IUserSettingsStore
    {
        private readonly VersionedSaveService<UserSettingsData> saves;
        private readonly int slot;
        /// <summary>Initializes a settings store backed by a versioned save service and slot.</summary>
        public VersionedUserSettingsStore(VersionedSaveService<UserSettingsData> saves, int slot = 0)
        {
            this.saves = saves ?? throw new ArgumentNullException(nameof(saves));
            saves.GetFilePath(slot);
            this.slot = slot;
        }
        /// <summary>Gets the save load status produced by the most recent load operation.</summary>
        public SaveLoadStatus LastLoadStatus { get; private set; }
        /// <summary>Gets a value indicating whether the most recent load applied a schema migration.</summary>
        public bool WasMigrated { get; private set; }
        /// <inheritdoc />
        public async Task<UserSettingsData> LoadAsync(CancellationToken cancellationToken)
        {
            var loaded = await saves.LoadAsync(slot, cancellationToken).ConfigureAwait(false);
            LastLoadStatus = loaded.Status;
            WasMigrated = loaded.WasMigrated;
            return loaded.Status == SaveLoadStatus.NotFound ? null : loaded.Data;
        }
        /// <inheritdoc />
        public async Task SaveAsync(UserSettingsData settings, CancellationToken cancellationToken)
        { await saves.SaveAsync(slot, settings, "User settings", cancellationToken).ConfigureAwait(false); }
    }

    /// <summary>Event published after user settings are initialized or updated.</summary>
    public sealed class UserSettingsChanged
    {
        /// <summary>Gets the settings service that published this change.</summary>
        public UserSettingsService Service { get; }
        /// <summary>Gets the revision number of the committed settings.</summary>
        public long Revision { get; }
        /// <summary>Gets an independent snapshot of the committed settings.</summary>
        public UserSettingsData Settings { get; }
        internal UserSettingsChanged(UserSettingsService service, long revision, UserSettingsData settings)
        { Service = service; Revision = revision; Settings = settings; }
    }
}
