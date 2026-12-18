using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace AwithGameFrame.Cli
{
    public sealed class DomainPurityReport
    {
        public int ProjectCount { get; set; }
        public int SourceFileCount { get; set; }
        public List<string> Failures { get; } = new List<string>();
    }

    public static class DomainPurityChecker
    {
        private static readonly Regex NonCodeRegex = new Regex(
            @"(?s)/\*.*?\*/|//[^\r\n]*|@""(?:""""|[^""])*""|""(?:\\.|[^""\\])*""|'(?:\\.|[^'\\])*'",
            RegexOptions.Compiled);

        private static readonly Regex ForbiddenCodeRegex = new Regex(
            @"\b(UnityEngine|UnityEditor|UniTask|Cysharp\.Threading\.Tasks|Godot|System\.Net|System\.IO|Microsoft\.AspNetCore)\b",
            RegexOptions.Compiled);

        private static readonly Regex ForbiddenRefRegex = new Regex(
            @"AwithGameFrame\.|Unity|Godot|UniTask|Cysharp|Microsoft\.AspNetCore",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static DomainPurityReport Check(string rootPath)
        {
            if (string.IsNullOrWhiteSpace(rootPath) || !Directory.Exists(rootPath))
                throw new DirectoryNotFoundException("Directory not found: " + rootPath);

            var report = new DomainPurityReport();
            foreach (string projectFile in Directory.EnumerateFiles(rootPath, "*.Domain.csproj", SearchOption.AllDirectories))
            {
                if (IsBuildArtifact(projectFile)) continue;
                report.ProjectCount++;

                XDocument doc = XDocument.Load(projectFile);
                foreach (XElement reference in doc.Descendants())
                {
                    string localName = reference.Name.LocalName;
                    if (localName != "ProjectReference" && localName != "Reference" && localName != "PackageReference")
                        continue;

                    string include = (string)reference.Attribute("Include") ?? string.Empty;
                    if (localName == "PackageReference" && IsAllowedAnalyzerPackage(reference, include))
                        continue;
                    if (localName == "ProjectReference" && IsAllowedAnalyzerProject(reference, include))
                        continue;

                    if (ForbiddenRefRegex.IsMatch(include))
                    {
                        report.Failures.Add($"Domain project must depend on BCL only: {projectFile} -> {include}");
                    }
                }

                string projectDir = Path.GetDirectoryName(projectFile) ?? rootPath;
                string scanDir = Directory.Exists(Path.Combine(projectDir, "Runtime"))
                    ? Path.Combine(projectDir, "Runtime")
                    : projectDir;

                foreach (string sourceFile in Directory.EnumerateFiles(scanDir, "*.cs", SearchOption.AllDirectories))
                {
                    if (IsBuildArtifact(sourceFile)) continue;
                    report.SourceFileCount++;
                    string stripped = NonCodeRegex.Replace(File.ReadAllText(sourceFile), " ");
                    Match match = ForbiddenCodeRegex.Match(stripped);
                    if (match.Success)
                    {
                        report.Failures.Add($"Forbidden host or engine dependency '{match.Value}' in Domain source: {sourceFile}");
                    }
                }
            }

            return report;
        }

        private static bool IsAllowedAnalyzerPackage(XElement packageReference, string include)
        {
            if (!include.Equals("AwithGameFrame.Analyzers", StringComparison.OrdinalIgnoreCase))
                return false;

            string privateAssets = (string)packageReference.Attribute("PrivateAssets");
            if (string.IsNullOrWhiteSpace(privateAssets))
            {
                foreach (XElement child in packageReference.Elements())
                {
                    if (child.Name.LocalName.Equals("PrivateAssets", StringComparison.OrdinalIgnoreCase))
                    {
                        privateAssets = child.Value;
                        break;
                    }
                }
            }

            return !string.IsNullOrWhiteSpace(privateAssets) &&
                   privateAssets.Trim().Equals("all", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsAllowedAnalyzerProject(XElement projectReference, string include)
        {
            string normalized = include.Replace('\\', '/');
            if (!normalized.EndsWith("AwithGameFrame.Analyzers.csproj", StringComparison.OrdinalIgnoreCase))
                return false;

            string outputItemType = GetMetadata(projectReference, "OutputItemType");
            string refOutput = GetMetadata(projectReference, "ReferenceOutputAssembly");
            return string.Equals(outputItemType, "Analyzer", StringComparison.OrdinalIgnoreCase) &&
                   string.Equals(refOutput, "false", StringComparison.OrdinalIgnoreCase);
        }

        private static string GetMetadata(XElement element, string name)
        {
            string attr = (string)element.Attribute(name);
            if (!string.IsNullOrWhiteSpace(attr)) return attr.Trim();
            foreach (XElement child in element.Elements())
            {
                if (child.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase))
                    return child.Value?.Trim();
            }
            return null;
        }

        private static bool IsBuildArtifact(string path)
        {
            string normalized = path.Replace('\\', '/');
            return normalized.Contains("/bin/", StringComparison.OrdinalIgnoreCase) ||
                   normalized.Contains("/obj/", StringComparison.OrdinalIgnoreCase) ||
                   normalized.Contains("/artifacts/", StringComparison.OrdinalIgnoreCase);
        }
    }
}
