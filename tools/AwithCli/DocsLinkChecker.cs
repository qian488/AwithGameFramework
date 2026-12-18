using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace AwithGameFrame.Cli
{
    public sealed class DocsLinkReport
    {
        public int DocumentCount { get; set; }
        public int TargetCount { get; set; }
        public List<string> Failures { get; } = new List<string>();
    }

    public static class DocsLinkChecker
    {
        private static readonly HashSet<string> ExcludedDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".git", ".godot", ".nuget", ".nuget-packages", ".tools", ".dotnet", ".vs", ".idea",
            "artifacts", "Library", "Temp", "Logs", "obj", "bin", "node_modules", "legacy", "Packages"
        };

        private static readonly Regex FenceRegex = new Regex(@"^\s*(`{3,}|~{3,})", RegexOptions.Compiled);
        private static readonly Regex InlineCodeRegex = new Regex(@"`[^`]*`", RegexOptions.Compiled);
        private static readonly Regex InlineLinkRegex = new Regex(@"!?\[[^\]]*\]\((<[^>]+>|[^)\s]+)(?:\s+""[^""]*"")?\)", RegexOptions.Compiled);
        private static readonly Regex RefDefRegex = new Regex(@"^\s*\[[^\]]+\]:\s*(<[^>]+>|\S+)", RegexOptions.Compiled);
        private static readonly Regex SchemeRegex = new Regex(@"^[a-zA-Z][a-zA-Z0-9+.-]*:", RegexOptions.Compiled);

        public static DocsLinkReport Check(string rootPath)
        {
            if (string.IsNullOrWhiteSpace(rootPath) || !Directory.Exists(rootPath))
                throw new DirectoryNotFoundException("Repository root directory not found: " + rootPath);

            string root = Path.GetFullPath(rootPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var report = new DocsLinkReport();
            var documents = new List<string>();
            CollectDocuments(root, documents);

            foreach (string doc in documents)
            {
                report.DocumentCount++;
                string docDir = Path.GetDirectoryName(doc) ?? root;
                string relDoc = GetRelativePath(root, doc);
                string[] lines = File.ReadAllLines(doc);
                string fenceChar = null;
                int fenceLength = 0;

                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i];
                    Match fence = FenceRegex.Match(line);
                    if (fence.Success)
                    {
                        string marker = fence.Groups[1].Value;
                        if (fenceChar == null)
                        {
                            fenceChar = marker[0].ToString();
                            fenceLength = marker.Length;
                        }
                        else if (marker[0].ToString() == fenceChar && marker.Length >= fenceLength)
                        {
                            fenceChar = null;
                            fenceLength = 0;
                        }
                        continue;
                    }
                    if (fenceChar != null) continue;

                    Match refMatch = RefDefRegex.Match(line);
                    if (refMatch.Success)
                    {
                        ValidateTarget(root, docDir, relDoc, i + 1, refMatch.Groups[1].Value, report);
                        continue;
                    }

                    string stripped = InlineCodeRegex.Replace(line, string.Empty);
                    foreach (Match match in InlineLinkRegex.Matches(stripped))
                    {
                        ValidateTarget(root, docDir, relDoc, i + 1, match.Groups[1].Value, report);
                    }
                }
            }

            return report;
        }

        private static void CollectDocuments(string dir, List<string> results)
        {
            foreach (string file in Directory.EnumerateFiles(dir))
            {
                string ext = Path.GetExtension(file);
                if (string.Equals(ext, ".md", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(ext, ".mdc", StringComparison.OrdinalIgnoreCase))
                {
                    results.Add(file);
                }
            }

            foreach (string subDir in Directory.EnumerateDirectories(dir))
            {
                string name = Path.GetFileName(subDir);
                if (ExcludedDirs.Contains(name) || name.EndsWith('~'))
                    continue;
                CollectDocuments(subDir, results);
            }
        }

        private static void ValidateTarget(string root, string docDir, string relDoc, int lineNumber, string rawTarget, DocsLinkReport report)
        {
            string target = rawTarget.Trim();
            if (target.StartsWith('<') && target.EndsWith('>') && target.Length >= 2)
                target = target.Substring(1, target.Length - 2).Trim();

            if (string.IsNullOrEmpty(target) || target.StartsWith('#') || SchemeRegex.IsMatch(target))
                return;

            int hashIndex = target.IndexOf('#');
            if (hashIndex >= 0) target = target.Substring(0, hashIndex);
            int queryIndex = target.IndexOf('?');
            if (queryIndex >= 0) target = target.Substring(0, queryIndex);
            if (string.IsNullOrEmpty(target)) return;

            string decoded = Uri.UnescapeDataString(target);
            string fullTarget = decoded.StartsWith('/')
                ? Path.GetFullPath(Path.Combine(root, decoded.TrimStart('/')))
                : Path.GetFullPath(Path.Combine(docDir, decoded));

            report.TargetCount++;
            if (!IsWithinRoot(fullTarget, root))
            {
                report.Failures.Add($"{relDoc}:{lineNumber}: local link leaves repository: {rawTarget}");
                return;
            }

            if (!File.Exists(fullTarget) && !Directory.Exists(fullTarget))
            {
                report.Failures.Add($"{relDoc}:{lineNumber}: missing local link target: {rawTarget}");
            }
        }

        private static bool IsWithinRoot(string candidate, string root)
        {
            string normalized = Path.GetFullPath(candidate).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return string.Equals(normalized, root, StringComparison.OrdinalIgnoreCase) ||
                   normalized.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }

        private static string GetRelativePath(string root, string path)
        {
            return Path.GetRelativePath(root, path).Replace('\\', '/');
        }
    }
}
