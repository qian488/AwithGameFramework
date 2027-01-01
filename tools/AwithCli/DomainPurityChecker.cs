using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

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
        private const string ArchitectureLayerOption = "awith_architecture_layer";

        private static readonly HashSet<string> ExcludedDirectories = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".git", ".godot", ".nuget-packages", ".tools", ".vs", "artifacts", "bin", "Library", "Logs", "node_modules", "obj", "Temp"
        };

        private static readonly EnumerationOptions DiscoveryOptions = new EnumerationOptions
        {
            IgnoreInaccessible = false,
            AttributesToSkip = FileAttributes.ReparsePoint
        };

        private static readonly HashSet<string> ForbiddenNames = new HashSet<string>(StringComparer.Ordinal)
        {
            "UnityEngine", "UnityEditor", "Godot", "UniTask", "Cysharp.Threading.Tasks",
            "System.IO", "System.Net", "System.Environment", "System.Diagnostics.Process", "Microsoft.AspNetCore"
        };

        private static readonly string[] ForbiddenReferences =
        {
            "AwithGameFrame", "Unity", "UnityEngine", "UnityEditor", "Godot", "GodotSharp",
            "UniTask", "Cysharp.Threading.Tasks", "Microsoft.AspNetCore"
        };

        public static DomainPurityReport Check(string rootPath)
        {
            if (string.IsNullOrWhiteSpace(rootPath) || !Directory.Exists(rootPath))
                throw new DirectoryNotFoundException("Directory not found: " + rootPath);

            string root = Path.GetFullPath(rootPath);
            string[] projects = EnumerateFiles(root, "*.csproj").ToArray();
            var report = new DomainPurityReport();
            if (projects.Length == 0) return report;

            var projectDirectories = new HashSet<string>(projects.Select(Path.GetDirectoryName), StringComparer.Ordinal);
            AnalyzerConfigSet configs = ReadEditorConfigs(root, out bool hasLayerOptions);
            foreach (string projectFile in projects)
            {
                string projectName = Path.GetFileNameWithoutExtension(projectFile);
                bool namedDomain = projectName.EndsWith(".Domain", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(projectName, "Domain", StringComparison.OrdinalIgnoreCase);
                if (!namedDomain && !hasLayerOptions) continue;

                string projectDir = Path.GetDirectoryName(projectFile);
                string[] projectSources = EnumerateFiles(projectDir, "*.cs", projectDirectories).ToArray();
                string[] sources = projectSources.Where(source => IsDomainSource(source, namedDomain, configs)).ToArray();
                if (!namedDomain && sources.Length == 0) continue;

                report.ProjectCount++;
                XDocument project = XDocument.Load(projectFile);
                if (namedDomain || sources.Length == projectSources.Length)
                    CheckProjectReferences(projectFile, project, report);

                CheckSources(sources, project, report);
            }

            return report;
        }

        private static void CheckSources(string[] sources, XDocument project, DomainPurityReport report)
        {
            var symbols = project.Descendants()
                .Where(element => element.Name.LocalName == "DefineConstants" &&
                    element.AncestorsAndSelf().All(node => node.Attribute("Condition") == null))
                .SelectMany(element => element.Value.Split(new[] { ';', ',' }, StringSplitOptions.TrimEntries))
                .Where(SyntaxFacts.IsValidIdentifier);
            var options = CSharpParseOptions.Default.WithPreprocessorSymbols(symbols);
            var trees = sources.Select(path => CSharpSyntaxTree.ParseText(File.ReadAllText(path), options, path)).ToArray();
            report.SourceFileCount += trees.Length;

            // Bind only candidate names to distinguish an engine namespace from a game-defined type.
            var compilation = new Lazy<CSharpCompilation>(() => CSharpCompilation.Create("DomainCheck", syntaxTrees: trees));
            foreach (var tree in trees)
            {
                SemanticModel model = null;
                foreach (var identifier in tree.GetRoot().DescendantNodes().OfType<IdentifierNameSyntax>())
                {
                    var (prefix, forbidden) = FindForbiddenPrefix(identifier);
                    if (prefix == null) continue;
                    model ??= compilation.Value.GetSemanticModel(tree);
                    var symbol = model.GetSymbolInfo(prefix).Symbol;
                    if (symbol != null && symbol.Locations.Any(location => location.IsInSource)) continue;
                    report.Failures.Add($"Forbidden host or engine dependency '{forbidden}' in Domain source: {tree.FilePath}");
                    break;
                }
            }
        }

        private static (SyntaxNode Node, string Name) FindForbiddenPrefix(IdentifierNameSyntax identifier)
        {
            string name = identifier.Identifier.ValueText;
            if (name != "System" && name != "Cysharp" && name != "Microsoft" && !ForbiddenNames.Contains(name))
                return default;

            SyntaxNode current = identifier;
            if (identifier.Parent is AliasQualifiedNameSyntax alias && alias.Name == identifier && alias.Alias.Identifier.ValueText == "global")
                current = alias;

            while (true)
            {
                SimpleNameSyntax part;
                if (current.Parent is QualifiedNameSyntax qualified && qualified.Left == current)
                    part = qualified.Right;
                else if (current.Parent is MemberAccessExpressionSyntax access && access.Expression == current)
                    part = access.Name;
                else
                    return current.Parent is UsingDirectiveSyntax && ForbiddenNames.Contains(name) ? (current, name) : default;

                if (ForbiddenNames.Contains(name)) return (current, name);
                name += "." + part.Identifier.ValueText;
                current = current.Parent;
            }
        }

        private static void CheckProjectReferences(string projectFile, XDocument project, DomainPurityReport report)
        {
            foreach (XElement reference in project.Descendants())
            {
                string localName = reference.Name.LocalName;
                if (localName != "ProjectReference" && localName != "Reference" &&
                    localName != "PackageReference" && localName != "FrameworkReference")
                    continue;

                string include = (string)reference.Attribute("Include");
                if (string.IsNullOrWhiteSpace(include)) continue;
                if (localName == "PackageReference" && IsAllowedAnalyzerPackage(reference, include))
                    continue;
                if (localName == "ProjectReference" &&
                    string.Equals(GetMetadata(reference, "ReferenceOutputAssembly"), "false", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (localName == "ProjectReference" || include.Split(';').Any(IsForbiddenReference) ||
                    IsForbiddenReference(GetMetadata(reference, "HintPath")))
                    report.Failures.Add($"Domain project must depend on BCL only: {projectFile} -> {include}");
            }
        }

        private static bool IsForbiddenReference(string include)
        {
            if (string.IsNullOrWhiteSpace(include)) return false;
            string name = Path.GetFileName(include.Split(',')[0].Trim().Replace('\\', '/'));
            if (name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                name = name.Substring(0, name.Length - 4);
            return ForbiddenReferences.Any(prefix => name.Equals(prefix, StringComparison.OrdinalIgnoreCase) ||
                name.StartsWith(prefix + ".", StringComparison.OrdinalIgnoreCase));
        }

        private static AnalyzerConfigSet ReadEditorConfigs(string root, out bool hasLayerOptions)
        {
            var paths = new List<string>(EnumerateFiles(root, ".editorconfig"));
            for (DirectoryInfo parent = Directory.GetParent(root); parent != null; parent = parent.Parent)
            {
                string path = Path.Combine(parent.FullName, ".editorconfig");
                if (File.Exists(path)) paths.Add(path);
            }

            var configs = new List<AnalyzerConfig>(paths.Count);
            hasLayerOptions = false;
            foreach (string path in paths)
            {
                string text = File.ReadAllText(path);
                hasLayerOptions |= text.Contains(ArchitectureLayerOption, StringComparison.OrdinalIgnoreCase);
                configs.Add(AnalyzerConfig.Parse(text, path));
            }

            return AnalyzerConfigSet.Create(configs);
        }

        private static bool IsDomainSource(string source, bool namedDomain, AnalyzerConfigSet configs)
        {
            var options = configs.GetOptionsForSourcePath(source).AnalyzerOptions;
            if (options.TryGetValue(ArchitectureLayerOption, out string configured))
            {
                switch (configured.Trim().ToLowerInvariant())
                {
                    case "domain":
                        return true;
                    case "application":
                    case "portable":
                    case "none":
                    case "host":
                    case "adapter":
                    case "client":
                    case "server":
                        return false;
                }
            }

            return namedDomain;
        }

        private static IEnumerable<string> EnumerateFiles(string directory, string pattern, HashSet<string> projectDirectories = null)
        {
            foreach (string file in Directory.EnumerateFiles(directory, pattern, DiscoveryOptions))
                yield return file;

            foreach (string child in Directory.EnumerateDirectories(directory, "*", DiscoveryOptions))
            {
                if (ExcludedDirectories.Contains(Path.GetFileName(child)) || projectDirectories?.Contains(child) == true)
                    continue;

                foreach (string file in EnumerateFiles(child, pattern, projectDirectories))
                    yield return file;
            }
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
    }
}
