using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;

namespace AwithGameFrame.Cli
{
    public sealed class BundledSkill
    {
        public string Name { get; set; }
        public string Description { get; set; }
        public string Content { get; set; }
    }

    public sealed class SkillInstallReport
    {
        public List<string> Created { get; } = new List<string>();
        public List<string> Overwritten { get; } = new List<string>();
        public List<string> Skipped { get; } = new List<string>();
    }

    public static class SkillInstaller
    {
        private const string ResourcePrefix = "AwithGameFrame.Cli.Skills.";
        private const string ResourceSuffix = ".SKILL.md";
        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

        public static IReadOnlyList<BundledSkill> ListBundledSkills()
        {
            Assembly assembly = typeof(SkillInstaller).Assembly;
            string[] names = assembly.GetManifestResourceNames();
            var result = new List<BundledSkill>();

            foreach (string resourceName in names)
            {
                if (!resourceName.StartsWith(ResourcePrefix, StringComparison.Ordinal) ||
                    !resourceName.EndsWith(ResourceSuffix, StringComparison.Ordinal))
                {
                    continue;
                }

                using (Stream stream = assembly.GetManifestResourceStream(resourceName))
                {
                    if (stream == null) continue;
                    using (var reader = new StreamReader(stream, Encoding.UTF8))
                    {
                        string content = NormalizeLineEndings(reader.ReadToEnd());
                        string fallbackName = resourceName.Substring(
                            ResourcePrefix.Length,
                            resourceName.Length - ResourcePrefix.Length - ResourceSuffix.Length);
                        (string parsedName, string description) = ParseFrontmatter(content, fallbackName);
                        result.Add(new BundledSkill
                        {
                            Name = parsedName,
                            Description = description,
                            Content = content
                        });
                    }
                }
            }

            result.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.Ordinal));
            return result;
        }

        public static SkillInstallReport Install(
            string targetRoot,
            IReadOnlyList<string> targets,
            IReadOnlyList<string> skillFilter,
            bool force)
        {
            return Install(targetRoot, targets, skillFilter, force, withNotes: false);
        }

        public static SkillInstallReport Install(
            string targetRoot,
            IReadOnlyList<string> targets,
            IReadOnlyList<string> skillFilter,
            bool force,
            bool withNotes)
        {
            if (string.IsNullOrWhiteSpace(targetRoot))
                throw new ArgumentException("Target root directory is required.", nameof(targetRoot));

            string fullRoot = Path.GetFullPath(targetRoot);
            IReadOnlyList<BundledSkill> bundled = ListBundledSkills();
            if (bundled.Count == 0)
                throw new InvalidOperationException("No bundled skills were found in AwithGameFrame.Cli.");

            List<BundledSkill> selected = SelectSkills(bundled, skillFilter);
            List<string> expandedTargets = ExpandTargets(targets);
            var report = new SkillInstallReport();

            foreach (string target in expandedTargets)
            {
                foreach (BundledSkill skill in selected)
                {
                    (string relativePath, string fileContent) = BuildTargetArtifact(target, skill);
                    WriteArtifact(fullRoot, relativePath, fileContent, force, report);
                }
            }

            if (withNotes)
            {
                WriteArtifact(fullRoot, Path.Combine(".agents", "notes", "README.md"), BuildNotesIndexTemplate(), force, report);
            }

            return report;
        }

        private static void WriteArtifact(
            string fullRoot,
            string relativePath,
            string fileContent,
            bool force,
            SkillInstallReport report)
        {
            string destination = Path.Combine(fullRoot, relativePath);
            string parentDir = Path.GetDirectoryName(destination);
            if (!string.IsNullOrEmpty(parentDir))
                Directory.CreateDirectory(parentDir);

            bool exists = File.Exists(destination);
            if (exists && !force)
            {
                report.Skipped.Add(relativePath.Replace('\\', '/'));
                return;
            }

            File.WriteAllText(destination, fileContent, Utf8NoBom);
            if (exists)
                report.Overwritten.Add(relativePath.Replace('\\', '/'));
            else
                report.Created.Add(relativePath.Replace('\\', '/'));
        }

        private static string BuildNotesIndexTemplate()
        {
            return NormalizeLineEndings(
@"# Project Engineering Notes (Low-Token Pitfall Index)

Store verified, non-obvious engineering lessons, production constraints, and recurring pitfalls here so future human and AI sessions avoid repeating past mistakes.

## Rules

- Keep each note short (<= 30 lines): state **Symptom / Context**, **Invariant / Root Cause**, **Rule to Follow**, and **Verification Entry**.
- Record only facts verified against code or real runs; remove or mark notes superseded when architecture changes.
- Link to module READMEs or tests instead of duplicating full guides.

## Index

| Area | Note File | Summary |
| --- | --- | --- |
| Example | `example-storage-isolation.md` | Keep hot small state separate from large snapshots to prevent I/O contention. |
");
        }

        private static List<BundledSkill> SelectSkills(IReadOnlyList<BundledSkill> bundled, IReadOnlyList<string> filter)
        {
            if (filter == null || filter.Count == 0)
                return new List<BundledSkill>(bundled);

            var byName = bundled.ToDictionary(s => s.Name, StringComparer.OrdinalIgnoreCase);
            var selected = new List<BundledSkill>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string requested in filter)
            {
                if (!byName.TryGetValue(requested, out BundledSkill skill))
                {
                    string available = string.Join(", ", bundled.Select(s => s.Name));
                    throw new ArgumentException($"Unknown skill '{requested}'. Available skills: {available}");
                }

                if (seen.Add(skill.Name))
                    selected.Add(skill);
            }

            return selected;
        }

        private static List<string> ExpandTargets(IReadOnlyList<string> targets)
        {
            var expanded = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            IEnumerable<string> raw = (targets == null || targets.Count == 0) ? new[] { "agents" } : targets;

            foreach (string rawTarget in raw)
            {
                string normalized = rawTarget.Trim().ToLowerInvariant();
                if (normalized == "all")
                {
                    AddTarget(expanded, seen, "agents");
                    AddTarget(expanded, seen, "claude");
                    AddTarget(expanded, seen, "cursor");
                }
                else if (normalized == "agents" || normalized == "claude" || normalized == "codex" || normalized == "cursor")
                {
                    AddTarget(expanded, seen, normalized);
                }
                else
                {
                    throw new ArgumentException($"Unsupported target '{rawTarget}'. Expected: agents, claude, cursor, codex, or all.");
                }
            }

            return expanded;
        }

        private static void AddTarget(List<string> list, HashSet<string> seen, string value)
        {
            if (seen.Add(value))
                list.Add(value);
        }

        private static (string RelativePath, string Content) BuildTargetArtifact(string target, BundledSkill skill)
        {
            switch (target)
            {
                case "agents":
                    return (Path.Combine(".agents", "skills", skill.Name, "SKILL.md"), skill.Content);
                case "claude":
                    return (Path.Combine(".claude", "skills", skill.Name, "SKILL.md"), skill.Content);
                case "codex":
                    return (Path.Combine(".codex", "skills", skill.Name, "SKILL.md"), skill.Content);
                case "cursor":
                    return (Path.Combine(".cursor", "rules", skill.Name + ".mdc"), ConvertToCursorMdc(skill));
                default:
                    throw new ArgumentException("Unsupported target: " + target);
            }
        }

        private static string ConvertToCursorMdc(BundledSkill skill)
        {
            string body = StripFrontmatter(skill.Content).TrimStart('\n');
            var sb = new StringBuilder();
            sb.Append("---\n");
            sb.Append("description: ").Append(skill.Description).Append('\n');
            sb.Append("alwaysApply: false\n");
            sb.Append("---\n\n");
            sb.Append(body);
            if (!body.EndsWith('\n')) sb.Append('\n');
            return sb.ToString();
        }

        private static (string Name, string Description) ParseFrontmatter(string content, string fallbackName)
        {
            string name = fallbackName;
            string description = string.Empty;

            if (!content.StartsWith("---\n", StringComparison.Ordinal))
                return (name, description);

            int endIndex = content.IndexOf("\n---\n", 4, StringComparison.Ordinal);
            if (endIndex < 0)
                return (name, description);

            string header = content.Substring(4, endIndex - 4);
            string[] lines = header.Split('\n');
            foreach (string rawLine in lines)
            {
                string line = rawLine.Trim();
                if (line.StartsWith("name:", StringComparison.OrdinalIgnoreCase))
                {
                    name = line.Substring(5).Trim().Trim('"', '\'');
                }
                else if (line.StartsWith("description:", StringComparison.OrdinalIgnoreCase))
                {
                    description = line.Substring(12).Trim().Trim('"', '\'');
                }
            }

            return (name, description);
        }

        private static string StripFrontmatter(string content)
        {
            if (!content.StartsWith("---\n", StringComparison.Ordinal))
                return content;

            int endIndex = content.IndexOf("\n---\n", 4, StringComparison.Ordinal);
            if (endIndex < 0)
                return content;

            return content.Substring(endIndex + 5);
        }

        private static string NormalizeLineEndings(string text)
        {
            return text.Replace("\r\n", "\n").Replace('\r', '\n');
        }
    }
}
