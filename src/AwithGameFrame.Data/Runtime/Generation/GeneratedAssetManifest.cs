using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace AwithGameFrame.Data.Generation
{
    /// <summary>One generated output tracked by a deterministic asset generator.</summary>
    public sealed class GeneratedAssetOutput
    {
        /// <summary>Creates a validated output entry with its portable relative path, byte size, and SHA-256 hash.</summary>
        public GeneratedAssetOutput(string path, long size, string sha256)
        {
            ValidatePath(path);
            if (size < 0) throw new ArgumentOutOfRangeException(nameof(size));
            if (!IsSha256(sha256)) throw new ArgumentException("Expected a SHA-256 output hash.", nameof(sha256));
            Path = path;
            Size = size;
            Sha256 = sha256.ToLowerInvariant();
        }

        /// <summary>Gets the portable relative path of the generated output.</summary>
        public string Path { get; }
        /// <summary>Gets the size of the generated output in bytes.</summary>
        public long Size { get; }
        /// <summary>Gets the lowercase SHA-256 hash of the generated output content.</summary>
        public string Sha256 { get; }

        internal static void ValidatePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || path.IndexOfAny(new[] { '\\', ':', '*', '?', '"', '<', '>', '|', '\0' }) >= 0 ||
                path.Split('/').Any(part => part.Length == 0 || part == "." || part == ".." || part.EndsWith(' ') || part.EndsWith('.')))
                throw new ArgumentException("Expected a portable relative output path.", nameof(path));
        }

        internal static bool IsSha256(string value) => value != null && value.Length == 64 && value.All(IsHex);

        private static bool IsHex(char value) => value >= '0' && value <= '9' || value >= 'a' && value <= 'f' || value >= 'A' && value <= 'F';
    }

    /// <summary>Provenance and output identity for runtime-generated or editor-baked assets.</summary>
    public sealed class GeneratedAssetManifest
    {
        /// <summary>Creates a validated manifest from generator provenance and generated outputs, computing its canonical fingerprint.</summary>
        public GeneratedAssetManifest(string generatorId, string generatorVersion, string inputHash, int? seed,
            IEnumerable<GeneratedAssetOutput> outputs)
        {
            ValidateText(generatorId, nameof(generatorId));
            ValidateText(generatorVersion, nameof(generatorVersion));
            if (!GeneratedAssetOutput.IsSha256(inputHash)) throw new ArgumentException("Expected a SHA-256 input hash.", nameof(inputHash));
            if (outputs == null) throw new ArgumentNullException(nameof(outputs));
            var ordered = outputs.OrderBy(output => output?.Path, StringComparer.Ordinal).ToArray();
            if (ordered.Length == 0 || ordered.Any(output => output == null)) throw new ArgumentException("At least one generated output is required.", nameof(outputs));
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var output in ordered)
                if (!paths.Add(output.Path)) throw new ArgumentException("Generated output paths must be unique.", nameof(outputs));

            GeneratorId = generatorId;
            GeneratorVersion = generatorVersion;
            InputHash = inputHash.ToLowerInvariant();
            Seed = seed;
            Outputs = new ReadOnlyCollection<GeneratedAssetOutput>(ordered);
            Fingerprint = ComputeFingerprint();
        }

        /// <summary>Gets the identifier of the generator that produced the outputs.</summary>
        public string GeneratorId { get; }
        /// <summary>Gets the version string of the generator.</summary>
        public string GeneratorVersion { get; }
        /// <summary>Gets the lowercase SHA-256 hash of the generator inputs.</summary>
        public string InputHash { get; }
        /// <summary>Gets the optional deterministic seed used for generation.</summary>
        public int? Seed { get; }
        /// <summary>Gets the generated outputs ordered by path.</summary>
        public IReadOnlyList<GeneratedAssetOutput> Outputs { get; }
        /// <summary>Gets the lowercase SHA-256 fingerprint covering generator identity, inputs, seed, and outputs.</summary>
        public string Fingerprint { get; }

        /// <summary>Returns whether the supplied provenance and outputs produce the same canonical fingerprint.</summary>
        public bool Matches(string generatorId, string generatorVersion, string inputHash, int? seed,
            IEnumerable<GeneratedAssetOutput> outputs)
        {
            try
            {
                var candidate = new GeneratedAssetManifest(generatorId, generatorVersion, inputHash, seed, outputs);
                return string.Equals(Fingerprint, candidate.Fingerprint, StringComparison.OrdinalIgnoreCase);
            }
            catch (ArgumentException) { return false; }
        }

        private string ComputeFingerprint()
        {
            var canonical = new StringBuilder()
                .Append(GeneratorId).Append('\n')
                .Append(GeneratorVersion).Append('\n')
                .Append(InputHash).Append('\n')
                .Append(Seed?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "<none").Append('\n');
            foreach (var output in Outputs)
                canonical.Append(output.Path).Append('\0').Append(output.Size.ToString(System.Globalization.CultureInfo.InvariantCulture))
                    .Append('\0').Append(output.Sha256).Append('\n');
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(canonical.ToString()))).Replace("-", string.Empty).ToLowerInvariant();
        }

        private static void ValidateText(string value, string name)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Any(char.IsControl)) throw new ArgumentException("Non-empty text without control characters is required.", name);
        }
    }
}
