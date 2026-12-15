using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Foundation.DataPersistence;

namespace AwithGameFrame.Data.Configuration
{
    /// <summary>Thrown when a configuration table fails deserialization, schema, uniqueness, or reference validation.</summary>
    public sealed class ConfigurationValidationException : IOException
    {
        /// <summary>Creates a configuration validation exception with the specified error message.</summary>
        public ConfigurationValidationException(string message) : base(message) { }
        /// <summary>Creates a configuration validation exception with the specified error message and inner exception.</summary>
        public ConfigurationValidationException(string message, Exception innerException) : base(message, innerException) { }
    }

    /// <summary>Serialized configuration document: { "schemaHash": "sha256hex", "rows": [...] }.</summary>
    public sealed class ConfigTableDocument<T>
    {
        /// <summary>Gets or sets the SHA-256 schema hash declared by the serialized document.</summary>
        public string SchemaHash { get; set; }
        /// <summary>Gets or sets the deserialized row list from the configuration document.</summary>
        public List<T> Rows { get; set; }
    }

    /// <summary>Validated typed table. Treat row DTOs as immutable after publication.</summary>
    public sealed class ConfigTable<T>
    {
        private readonly Dictionary<int, T> byId;
        private readonly Func<T, int> getId;
        /// <summary>Gets the validated SHA-256 schema hash of this configuration table.</summary>
        public string SchemaHash { get; }
        /// <summary>Gets the lowercase SHA-256 hash of the raw serialized table payload.</summary>
        public string ContentHash { get; }
        /// <summary>Gets all validated rows in their loaded order.</summary>
        public IReadOnlyList<T> Rows { get; }
        /// <summary>Gets the number of rows in the table.</summary>
        public int Count => Rows.Count;
        /// <summary>Gets the row associated with the specified configuration ID.</summary>
        public T this[int id] => byId[id];

        private ConfigTable(string schemaHash, string contentHash, List<T> rows, Func<T, int> getId)
        {
            SchemaHash = schemaHash;
            ContentHash = contentHash;
            this.getId = getId;
            byId = new Dictionary<int, T>();
            var snapshot = new List<T>(rows);
            for (int index = 0; index < snapshot.Count; index++)
            {
                var row = snapshot[index];
                if (ReferenceEquals(row, null)) throw new ConfigurationValidationException($"Configuration row {index} is null.");
                int id = getId(row);
                if (byId.ContainsKey(id)) throw new ConfigurationValidationException($"Duplicate configuration ID {id}.");
                byId.Add(id, row);
            }
            Rows = new ReadOnlyCollection<T>(snapshot);
        }

        /// <summary>Deserializes, verifies the expected SHA-256 schema hash, and indexes a configuration table.</summary>
        public static async Task<ConfigTable<T>> LoadAsync(byte[] data, ISerializer serializer, string expectedSchemaHash,
            Func<T, int> getId, CancellationToken cancellationToken = default)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (serializer == null) throw new ArgumentNullException(nameof(serializer));
            if (getId == null) throw new ArgumentNullException(nameof(getId));
            if (!IsSha256(expectedSchemaHash)) throw new ArgumentException("An expected SHA-256 schema hash is required.", nameof(expectedSchemaHash));
            cancellationToken.ThrowIfCancellationRequested();
            ConfigTableDocument<T> document;
            try { document = await serializer.DeserializeAsync<ConfigTableDocument<T>>(data).ConfigureAwait(false); }
            catch (OperationCanceledException) { throw; }
            catch (Exception error) { throw new ConfigurationValidationException("The configuration document cannot be deserialized.", error); }
            cancellationToken.ThrowIfCancellationRequested();
            if (document == null || document.Rows == null) throw new ConfigurationValidationException("A configuration document must contain rows.");
            if (!string.Equals(document.SchemaHash, expectedSchemaHash, StringComparison.OrdinalIgnoreCase))
                throw new ConfigurationValidationException($"Configuration schema mismatch: expected {expectedSchemaHash}, got {document.SchemaHash ?? "<missing>"}.");
            using var hash = SHA256.Create();
            var contentHash = BitConverter.ToString(hash.ComputeHash(data)).Replace("-", string.Empty).ToLowerInvariant();
            return new ConfigTable<T>(document.SchemaHash, contentHash, document.Rows, getId);
        }

        /// <summary>Returns whether a row with the specified ID exists in the table.</summary>
        public bool ContainsId(int id) => byId.ContainsKey(id);
        /// <summary>Attempts to retrieve the row with the specified ID.</summary>
        public bool TryGet(int id, out T row) => byId.TryGetValue(id, out row);

        /// <summary>Verifies that every row's foreign-key reference exists in the target configuration table.</summary>
        public void ValidateReferences<TTarget>(ConfigTable<TTarget> target, Func<T, int> getReferenceId,
            string referenceName, bool allowZero = false)
        {
            if (target == null) throw new ArgumentNullException(nameof(target));
            if (getReferenceId == null) throw new ArgumentNullException(nameof(getReferenceId));
            if (string.IsNullOrWhiteSpace(referenceName)) throw new ArgumentException("A reference name is required.", nameof(referenceName));
            foreach (var row in Rows)
            {
                int targetId = getReferenceId(row);
                if (allowZero && targetId == 0) continue;
                if (!target.ContainsId(targetId))
                    throw new ConfigurationValidationException($"Configuration row {getId(row)} reference '{referenceName}' points to missing ID {targetId}.");
            }
        }

        private static bool IsSha256(string hash)
        {
            if (hash == null || hash.Length != 64) return false;
            foreach (char value in hash)
                if (!((value >= '0' && value <= '9') || (value >= 'a' && value <= 'f') || (value >= 'A' && value <= 'F'))) return false;
            return true;
        }
    }
}
