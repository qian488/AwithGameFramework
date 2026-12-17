using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace AwithGameFrame.Cli
{
    public sealed class UnityMetaReport
    {
        public int MetaCount { get; set; }
        public int UniqueGuidCount { get; set; }
        public List<string> Failures { get; } = new List<string>();
    }

    public static class UnityMetaChecker
    {
        private static readonly Regex GuidRegex = new Regex(@"(?m)^guid:[ \t]*([a-fA-F0-9]{32})[ \t]*\r?$", RegexOptions.Compiled);
        private static readonly Regex IgnoredExtensionRegex = new Regex(@"^\.(csproj|sln|slnx|suo|user|userprefs|tmp)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly string ZeroGuid = new string('0', 32);

        public static UnityMetaReport Check(string assetsPath)
        {
            if (string.IsNullOrWhiteSpace(assetsPath) || !Directory.Exists(assetsPath))
                throw new DirectoryNotFoundException("Unity assets directory not found: " + assetsPath);

            string root = Path.GetFullPath(assetsPath);
            var report = new UnityMetaReport();
            var guids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var stack = new Stack<string>();
            stack.Push(root);

            while (stack.Count > 0)
            {
                string current = stack.Pop();
                foreach (string entryPath in Directory.EnumerateFileSystemEntries(current))
                {
                    string name = Path.GetFileName(entryPath);
                    if (name.StartsWith('.') || name.EndsWith('~'))
                        continue;

                    FileAttributes attributes = File.GetAttributes(entryPath);
                    if ((attributes & FileAttributes.ReparsePoint) != 0)
                    {
                        report.Failures.Add("Linked Unity asset is not supported: " + entryPath);
                        continue;
                    }

                    bool isDirectory = (attributes & FileAttributes.Directory) != 0;
                    if (isDirectory)
                    {
                        stack.Push(entryPath);
                    }
                    else
                    {
                        string ext = Path.GetExtension(entryPath);
                        if (string.Equals(ext, ".meta", StringComparison.OrdinalIgnoreCase))
                        {
                            report.MetaCount++;
                            string content = File.ReadAllText(entryPath);
                            MatchCollection matches = GuidRegex.Matches(content);
                            if (matches.Count != 1 || string.Equals(matches[0].Groups[1].Value, ZeroGuid, StringComparison.Ordinal))
                            {
                                report.Failures.Add("Missing or invalid Unity GUID: " + entryPath);
                                continue;
                            }

                            string guid = matches[0].Groups[1].Value;
                            if (guids.TryGetValue(guid, out string existing))
                            {
                                report.Failures.Add($"Duplicate Unity GUID {guid}: {existing} and {entryPath}");
                            }
                            else
                            {
                                guids.Add(guid, entryPath);
                            }
                            continue;
                        }

                        if (IgnoredExtensionRegex.IsMatch(ext))
                            continue;
                    }

                    if (!File.Exists(entryPath + ".meta"))
                    {
                        report.Failures.Add("Unity import asset is missing its .meta file: " + entryPath);
                    }
                }
            }

            report.UniqueGuidCount = guids.Count;
            return report;
        }
    }
}
