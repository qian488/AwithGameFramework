using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AwithGameFrame.Cli
{
    public sealed class UpmPackageDescriptor
    {
        public UpmPackageDescriptor(string alias, string packageId, string relativeRepoPath)
        {
            Alias = alias;
            PackageId = packageId;
            RelativeRepoPath = relativeRepoPath;
        }

        public string Alias { get; }
        public string PackageId { get; }
        public string RelativeRepoPath { get; }
    }

    public sealed class UpmLinkReport
    {
        public string ManifestPath { get; set; }
        public bool DryRun { get; set; }
        public Dictionary<string, string> AppliedDependencies { get; } = new Dictionary<string, string>(StringComparer.Ordinal);
    }

    public static class UpmManifestLinker
    {
        public const string DefaultRepositoryUrl = "https://github.com/qian488/AwithGameFramework.git";
        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);
        private static readonly JsonSerializerOptions IndentedJson = new JsonSerializerOptions { WriteIndented = true };

        private static readonly UpmPackageDescriptor[] Catalog =
        {
            new UpmPackageDescriptor("core", "com.awithgameframe.core", "src/AwithGameFrame.Core"),
            new UpmPackageDescriptor("data", "com.awithgameframe.data", "src/AwithGameFrame.Data"),
            new UpmPackageDescriptor("gameplay", "com.awithgameframe.gameplay", "src/AwithGameFrame.Gameplay"),
            new UpmPackageDescriptor("networking", "com.awithgameframe.networking", "src/AwithGameFrame.Networking"),
            new UpmPackageDescriptor("unity", "com.awithgameframe.unity", "adapters/unity"),
            new UpmPackageDescriptor("unity-verification", "com.awithgameframe.unity.verification", "adapters/unity-verification"),
            new UpmPackageDescriptor("unity-addressables", "com.awithgameframe.unity.addressables", "adapters/unity-addressables"),
            new UpmPackageDescriptor("unity-hybridclr", "com.awithgameframe.unity.hybridclr", "adapters/unity-hybridclr"),
            new UpmPackageDescriptor("unity-sqlite", "com.awithgameframe.unity.sqlite", "adapters/unity-sqlite"),
            new UpmPackageDescriptor("simulation", "com.awithgameframe.simulation", "suites/AwithGameFrame.Simulation")
        };

        private static readonly string[] DefaultAliases = { "core", "data", "gameplay", "unity", "unity-verification" };

        public static IReadOnlyList<UpmPackageDescriptor> GetCatalog() => Catalog;

        public static UpmLinkReport Link(
            string manifestPath,
            string mode,
            string frameworkRoot,
            string repositoryUrl,
            string gitRef,
            IReadOnlyList<string> packageSelectors,
            bool dryRun)
        {
            if (string.IsNullOrWhiteSpace(manifestPath))
                throw new ArgumentException("Unity Packages/manifest.json path is required.", nameof(manifestPath));

            string fullManifestPath = Path.GetFullPath(manifestPath);
            if (!File.Exists(fullManifestPath))
                throw new ArgumentException("Unity manifest.json not found: " + fullManifestPath);

            string normalizedMode = string.IsNullOrWhiteSpace(mode) ? "file" : mode.Trim().ToLowerInvariant();
            if (normalizedMode != "file" && normalizedMode != "git")
                throw new ArgumentException($"Unsupported mode '{mode}'. Expected 'file' or 'git'.");

            List<UpmPackageDescriptor> selected = ResolvePackages(packageSelectors);
            string manifestDir = Path.GetDirectoryName(fullManifestPath) ?? Directory.GetCurrentDirectory();

            string fullFrameworkRoot = null;
            if (normalizedMode == "file")
            {
                if (string.IsNullOrWhiteSpace(frameworkRoot))
                    throw new ArgumentException("--framework <AwithGameFrameworkRoot> is required when --mode is 'file'.");
                fullFrameworkRoot = Path.GetFullPath(frameworkRoot);
                if (!Directory.Exists(fullFrameworkRoot))
                    throw new ArgumentException("Framework directory does not exist: " + fullFrameworkRoot);
            }
            else
            {
                if (string.IsNullOrWhiteSpace(gitRef))
                    throw new ArgumentException("--ref <gitTagOrCommit> is required when --mode is 'git'.");
            }

            string effectiveRepo = ResolveRepositoryUrl(repositoryUrl);
            string rawJson = File.ReadAllText(fullManifestPath);
            JsonNode rootNode = JsonNode.Parse(rawJson);
            if (!(rootNode is JsonObject rootObj))
                throw new ArgumentException("Unity manifest.json root must be a JSON object.");

            JsonObject dependencies = rootObj["dependencies"] as JsonObject;
            if (dependencies == null)
            {
                dependencies = new JsonObject();
                rootObj["dependencies"] = dependencies;
            }

            var report = new UpmLinkReport
            {
                ManifestPath = fullManifestPath,
                DryRun = dryRun
            };

            foreach (UpmPackageDescriptor descriptor in selected)
            {
                string value;
                if (normalizedMode == "file")
                {
                    string packageDir = Path.Combine(fullFrameworkRoot, descriptor.RelativeRepoPath.Replace('/', Path.DirectorySeparatorChar));
                    string packageJson = Path.Combine(packageDir, "package.json");
                    if (!File.Exists(packageJson))
                        throw new ArgumentException($"Framework package '{descriptor.PackageId}' was not found at '{packageDir}'.");

                    string relativePath = Path.GetRelativePath(manifestDir, packageDir).Replace('\\', '/');
                    value = "file:" + relativePath;
                }
                else
                {
                    value = $"{effectiveRepo}?path=/{descriptor.RelativeRepoPath}#{gitRef.Trim()}";
                }

                dependencies[descriptor.PackageId] = value;
                report.AppliedDependencies[descriptor.PackageId] = value;
            }

            if (!dryRun)
            {
                string updatedJson = rootObj.ToJsonString(IndentedJson).Replace("\r\n", "\n") + "\n";
                File.WriteAllText(fullManifestPath, updatedJson, Utf8NoBom);
            }

            return report;
        }

        internal static void VerifyGitTag(string repositoryUrl, string gitRef)
        {
            if (string.IsNullOrWhiteSpace(gitRef))
                throw new ArgumentException("--ref <tag> is required when using --verify-tag.");

            string tag = gitRef.Trim();
            string tagRef = "refs/tags/" + tag;
            var start = new ProcessStartInfo("git")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Utf8NoBom
            };
            string[] arguments = { "ls-remote", "--exit-code", "--refs", "--tags", "--", ResolveRepositoryUrl(repositoryUrl), tagRef };
            foreach (string argument in arguments)
                start.ArgumentList.Add(argument);

            start.Environment["GIT_TERMINAL_PROMPT"] = "0";
            start.Environment["GCM_INTERACTIVE"] = "never";
            using var process = new Process { StartInfo = start };
            try
            {
                process.Start();
            }
            catch (Win32Exception ex)
            {
                throw new IOException("Git must be installed and available on PATH to use --verify-tag.", ex);
            }

            var references = process.StandardOutput.ReadToEndAsync();
            process.BeginErrorReadLine();
            if (!process.WaitForExit(15_000))
            {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
                throw new IOException("Git tag verification timed out. Check connectivity and repository access.");
            }

            if (process.ExitCode != 0 && process.ExitCode != 2)
                throw new IOException($"Git could not query the repository (exit {process.ExitCode}). Check connectivity and repository access.");

            string output = references.GetAwaiter().GetResult();
            bool exactMatch = output.Split('\n').Any(line => line.TrimEnd('\r').EndsWith("\t" + tagRef, StringComparison.Ordinal));
            if (!exactMatch)
                throw new ArgumentException($"Git tag '{tag}' was not found in the selected repository. Use a published tag or link the local source with --framework.");
        }

        private static string ResolveRepositoryUrl(string repositoryUrl) =>
            string.IsNullOrWhiteSpace(repositoryUrl) ? DefaultRepositoryUrl : repositoryUrl.Trim();

        private static List<UpmPackageDescriptor> ResolvePackages(IReadOnlyList<string> selectors)
        {
            IEnumerable<string> raw = (selectors == null || selectors.Count == 0) ? DefaultAliases : selectors;
            var result = new List<UpmPackageDescriptor>();
            var seen = new HashSet<string>(StringComparer.Ordinal);

            foreach (string token in raw)
            {
                string trimmed = token.Trim();
                if (string.IsNullOrEmpty(trimmed)) continue;

                UpmPackageDescriptor match = Catalog.FirstOrDefault(p =>
                    string.Equals(p.Alias, trimmed, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(p.PackageId, trimmed, StringComparison.OrdinalIgnoreCase));

                if (match == null)
                {
                    string known = string.Join(", ", Catalog.Select(p => p.Alias));
                    throw new ArgumentException($"Unknown UPM package '{trimmed}'. Available: {known}");
                }

                if (seen.Add(match.PackageId))
                    result.Add(match);
            }

            if (result.Count == 0)
                throw new ArgumentException("At least one UPM package must be selected.");

            return result;
        }
    }
}
