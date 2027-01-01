using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;

namespace AwithGameFrame.Cli
{
    public static class Program
    {
        public static int Main(string[] args)
        {
            return Run(args ?? Array.Empty<string>(), Console.Out, Console.Error);
        }

        public static int Run(string[] args, TextWriter stdout, TextWriter stderr)
        {
            if (args.Length == 0 || IsHelp(args[0]))
            {
                PrintHelp(stdout);
                return 0;
            }

            string command = args[0].ToLowerInvariant();
            if (command == "version" || command == "--version" || command == "-v")
            {
                string version = typeof(Program).Assembly
                    .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                    ?? typeof(Program).Assembly.GetName().Version?.ToString()
                    ?? "0.0.0";
                stdout.WriteLine("awith " + version);
                return 0;
            }

            if (command == "check")
            {
                return RunCheck(args, stdout, stderr);
            }

            if (command == "skills")
            {
                return RunSkills(args, stdout, stderr);
            }

            if (command == "upm")
            {
                return RunUpm(args, stdout, stderr);
            }

            stderr.WriteLine("Unknown command: " + args[0]);
            PrintHelp(stderr);
            return 2;
        }

        private static int RunCheck(string[] args, TextWriter stdout, TextWriter stderr)
        {
            if (args.Length < 2 || IsHelp(args[1]))
            {
                PrintCheckHelp(stdout);
                return args.Length < 2 ? 2 : 0;
            }

            string subcommand = args[1].ToLowerInvariant();
            string[] rest = new string[args.Length - 2];
            Array.Copy(args, 2, rest, 0, rest.Length);

            try
            {
                switch (subcommand)
                {
                    case "unity-meta":
                        return RunUnityMeta(rest, stdout, stderr);
                    case "docs":
                        return RunDocs(rest, stdout, stderr);
                    case "coverage":
                        return RunCoverage(rest, stdout, stderr);
                    case "domain":
                        return RunDomain(rest, stdout, stderr);
                    default:
                        stderr.WriteLine("Unknown check target: " + args[1]);
                        PrintCheckHelp(stderr);
                        return 2;
                }
            }
            catch (Exception ex) when (ex is ArgumentException || ex is IOException || ex is UnauthorizedAccessException || ex is System.Xml.XmlException)
            {
                stderr.WriteLine("Error: " + ex.Message);
                return 1;
            }
        }

        private static int RunUnityMeta(string[] args, TextWriter stdout, TextWriter stderr)
        {
            string assetsPath = ReadOption(args, "--assets") ?? ReadPositional(args);
            if (string.IsNullOrWhiteSpace(assetsPath))
            {
                stderr.WriteLine("Usage: awith check unity-meta --assets <UnityAssetsOrPackageDir>");
                return 2;
            }

            UnityMetaReport report = UnityMetaChecker.Check(assetsPath);
            if (report.Failures.Count > 0)
            {
                stderr.WriteLine("Unity metadata check failed:");
                foreach (string failure in report.Failures) stderr.WriteLine("  " + failure);
                return 1;
            }

            stdout.WriteLine($"Unity metadata passed: {report.MetaCount} .meta files, {report.UniqueGuidCount} unique GUIDs.");
            return 0;
        }

        private static int RunDocs(string[] args, TextWriter stdout, TextWriter stderr)
        {
            string root = ReadOption(args, "--root") ?? ReadPositional(args) ?? Directory.GetCurrentDirectory();
            DocsLinkReport report = DocsLinkChecker.Check(root);
            if (report.Failures.Count > 0)
            {
                stderr.WriteLine("Documentation links failed:");
                foreach (string failure in report.Failures) stderr.WriteLine("  " + failure);
                return 1;
            }

            stdout.WriteLine($"Documentation links passed: {report.DocumentCount} documents, {report.TargetCount} local targets.");
            return 0;
        }

        private static int RunCoverage(string[] args, TextWriter stdout, TextWriter stderr)
        {
            string resultsDir = ReadOption(args, "--results") ?? ReadPositional(args);
            if (string.IsNullOrWhiteSpace(resultsDir))
            {
                stderr.WriteLine("Usage: awith check coverage --results <TestResultsDir> --threshold <Assembly>=<0.80> [...]");
                return 2;
            }

            var thresholds = new Dictionary<string, double>(StringComparer.Ordinal);
            for (int i = 0; i < args.Length; i++)
            {
                if (!string.Equals(args[i], "--threshold", StringComparison.OrdinalIgnoreCase)) continue;
                if (i + 1 >= args.Length) throw new ArgumentException("Missing value for --threshold.");
                string spec = args[++i];
                int eq = spec.IndexOf('=');
                if (eq <= 0 || eq == spec.Length - 1)
                    throw new ArgumentException("Expected --threshold <PackageName>=<0.0..1.0>, got: " + spec);
                string pkg = spec.Substring(0, eq).Trim();
                if (!double.TryParse(spec.Substring(eq + 1).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double min) ||
                    min < 0.0 || min > 1.0)
                {
                    throw new ArgumentException("Invalid threshold value in: " + spec);
                }
                thresholds[pkg] = min;
            }

            if (thresholds.Count == 0)
            {
                stderr.WriteLine("Specify at least one --threshold <PackageName>=<0.80>.");
                return 2;
            }

            CoverageReport report = CoverageChecker.Check(resultsDir, thresholds);
            foreach (string line in report.SummaryLines) stdout.WriteLine(line);
            if (report.Failures.Count > 0)
            {
                foreach (string failure in report.Failures) stderr.WriteLine("  " + failure);
                return 1;
            }
            return 0;
        }

        private static int RunDomain(string[] args, TextWriter stdout, TextWriter stderr)
        {
            if (args.Length > 0 && IsHelp(args[0]))
            {
                stdout.WriteLine("Usage: awith check domain [--path <dir>] [--require-projects]");
                return 0;
            }

            string root = null;
            bool requireProjects = false;
            for (int i = 0; i < args.Length; i++)
            {
                string argument = args[i];
                if (string.Equals(argument, "--require-projects", StringComparison.OrdinalIgnoreCase))
                {
                    requireProjects = true;
                    continue;
                }

                if (string.Equals(argument, "--path", StringComparison.OrdinalIgnoreCase))
                    argument = ReadRequiredOptionValue(args, ref i);
                else if (argument.StartsWith('-'))
                    throw new ArgumentException($"Unknown check domain option '{argument}'.");

                if (root != null) throw new ArgumentException("Specify only one path for check domain.");
                root = argument;
            }

            DomainPurityReport report = DomainPurityChecker.Check(root ?? Directory.GetCurrentDirectory());
            if (report.Failures.Count > 0)
            {
                stderr.WriteLine("Domain purity check failed:");
                foreach (string failure in report.Failures) stderr.WriteLine("  " + failure);
                return 1;
            }

            if (report.ProjectCount == 0)
            {
                const string noMatches = "No Domain projects matched. Use a .Domain project or mark source files with awith_architecture_layer = domain in .editorconfig.";
                if (requireProjects)
                {
                    stderr.WriteLine(noMatches);
                    return 1;
                }

                stdout.WriteLine("Domain purity check skipped. " + noMatches);
                return 0;
            }

            stdout.WriteLine($"Domain purity passed: {report.ProjectCount} Domain project(s), {report.SourceFileCount} source files.");
            return 0;
        }

        private static int RunSkills(string[] args, TextWriter stdout, TextWriter stderr)
        {
            if (args.Length < 2 || IsHelp(args[1]))
            {
                PrintSkillsHelp(stdout);
                return args.Length < 2 ? 2 : 0;
            }

            string subcommand = args[1].ToLowerInvariant();
            string[] rest = new string[args.Length - 2];
            Array.Copy(args, 2, rest, 0, rest.Length);

            try
            {
                switch (subcommand)
                {
                    case "list":
                        IReadOnlyList<BundledSkill> skills = SkillInstaller.ListBundledSkills();
                        foreach (BundledSkill skill in skills)
                            stdout.WriteLine($"{skill.Name} - {skill.Description}");
                        return 0;
                    case "init":
                        return RunSkillsInit(rest, stdout, stderr);
                    default:
                        stderr.WriteLine("Unknown skills command: " + args[1]);
                        PrintSkillsHelp(stderr);
                        return 2;
                }
            }
            catch (Exception ex) when (ex is ArgumentException || ex is IOException || ex is UnauthorizedAccessException)
            {
                stderr.WriteLine("Error: " + ex.Message);
                return 1;
            }
        }

        private static int RunSkillsInit(string[] args, TextWriter stdout, TextWriter stderr)
        {
            if (args.Length > 0 && IsHelp(args[0]))
            {
                PrintSkillsHelp(stdout);
                return 0;
            }

            string root = ReadOption(args, "--root") ?? Directory.GetCurrentDirectory();
            List<string> targets = ReadMultiOption(args, "--target");
            List<string> skillFilter = ReadMultiOption(args, "--skill");
            bool allSkills = HasFlag(args, "--all-skills");
            if (allSkills == (skillFilter.Count > 0))
            {
                stderr.WriteLine("Choose --skill <name> (repeatable) or --all-skills. Run 'awith skills list' for names.");
                return 2;
            }
            bool force = HasFlag(args, "--force");
            bool withNotes = HasFlag(args, "--with-notes");

            SkillInstallReport report = SkillInstaller.Install(root, targets, skillFilter, force, withNotes);
            foreach (string created in report.Created) stdout.WriteLine("  [created] " + created);
            foreach (string overwritten in report.Overwritten) stdout.WriteLine("  [updated] " + overwritten);
            foreach (string skipped in report.Skipped) stdout.WriteLine("  [skipped] " + skipped);
            stdout.WriteLine($"Skills sync complete: {report.Created.Count} created, {report.Overwritten.Count} updated, {report.Skipped.Count} skipped.");
            return 0;
        }

        private static int RunUpm(string[] args, TextWriter stdout, TextWriter stderr)
        {
            if (args.Length < 2 || IsHelp(args[1]))
            {
                PrintUpmHelp(stdout);
                return args.Length < 2 ? 2 : 0;
            }

            string subcommand = args[1].ToLowerInvariant();
            string[] rest = new string[args.Length - 2];
            Array.Copy(args, 2, rest, 0, rest.Length);

            try
            {
                switch (subcommand)
                {
                    case "list":
                        foreach (UpmPackageDescriptor pkg in UpmManifestLinker.GetCatalog())
                            stdout.WriteLine($"{pkg.Alias,-20} {pkg.PackageId,-40} {pkg.RelativeRepoPath}");
                        return 0;
                    case "link":
                        return RunUpmLink(rest, stdout, stderr);
                    default:
                        stderr.WriteLine("Unknown upm command: " + args[1]);
                        PrintUpmHelp(stderr);
                        return 2;
                }
            }
            catch (Exception ex) when (ex is ArgumentException || ex is IOException || ex is UnauthorizedAccessException || ex is System.Text.Json.JsonException)
            {
                stderr.WriteLine("Error: " + ex.Message);
                return 1;
            }
        }

        private static int RunUpmLink(string[] args, TextWriter stdout, TextWriter stderr)
        {
            if (args.Length > 0 && IsHelp(args[0]))
            {
                PrintUpmHelp(stdout);
                return 0;
            }

            ValidateUpmLinkOptions(args);
            string manifestPath = ReadOption(args, "--manifest");
            if (string.IsNullOrWhiteSpace(manifestPath))
            {
                stderr.WriteLine("Missing required --manifest <UnityProject/Packages/manifest.json>.");
                PrintUpmHelp(stderr);
                return 2;
            }

            string mode = ReadOption(args, "--mode") ?? "file";
            string frameworkRoot = ReadOption(args, "--framework");
            string repoUrl = ReadOption(args, "--repo");
            string gitRef = ReadOption(args, "--ref");
            bool verificationOnly = HasFlag(args, "--verification-only");
            bool dryRun = HasFlag(args, "--dry-run");
            bool verifyTag = HasFlag(args, "--verify-tag");
            bool gitMode = string.Equals(mode.Trim(), "git", StringComparison.OrdinalIgnoreCase);
            if (verifyTag && !gitMode)
                throw new ArgumentException("--verify-tag requires --mode git.");

            List<string> packages = ReadMultiOption(args, "--packages");
            if (verificationOnly)
            {
                packages.Clear();
                packages.Add("unity-verification");
            }

            if (verifyTag)
                UpmManifestLinker.VerifyGitTag(repoUrl, gitRef);

            UpmLinkReport report = UpmManifestLinker.Link(
                manifestPath,
                mode,
                frameworkRoot,
                repoUrl,
                gitRef,
                packages,
                dryRun);

            string verb = dryRun ? "Would link" : "Linked";
            stdout.WriteLine($"{verb} {report.AppliedDependencies.Count} UPM package(s) in {report.ManifestPath}:");
            foreach (KeyValuePair<string, string> kv in report.AppliedDependencies)
                stdout.WriteLine($"  {kv.Key}: {kv.Value}");
            if (gitMode)
            {
                stdout.WriteLine(verifyTag
                    ? $"Verified Git tag '{gitRef.Trim()}'."
                    : "To check that a tag exists in the selected repository, use --verify-tag.");
            }
            return 0;
        }

        private static void ValidateUpmLinkOptions(string[] args)
        {
            for (int i = 0; i < args.Length; i++)
            {
                string option = args[i];
                switch (option.ToLowerInvariant())
                {
                    case "--manifest":
                    case "--mode":
                    case "--framework":
                    case "--repo":
                    case "--ref":
                        ReadRequiredOptionValue(args, ref i);
                        break;
                    case "--packages":
                        string value = ReadRequiredOptionValue(args, ref i);
                        if (Array.TrueForAll(value.Split(','), string.IsNullOrWhiteSpace))
                            throw new ArgumentException("Specify at least one package for --packages.");
                        break;
                    case "--verification-only":
                    case "--dry-run":
                    case "--verify-tag":
                        break;
                    default:
                        throw new ArgumentException($"Unknown upm link option '{option}'.");
                }
            }
        }

        private static string ReadRequiredOptionValue(string[] args, ref int index)
        {
            if (index + 1 >= args.Length || string.IsNullOrWhiteSpace(args[index + 1]) ||
                args[index + 1].StartsWith("--", StringComparison.Ordinal) ||
                string.Equals(args[index + 1], "-h", StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException($"Missing value for {args[index]}.");
            }

            return args[++index];
        }

        private static List<string> ReadMultiOption(string[] args, string optionName)
        {
            var values = new List<string>();
            for (int i = 0; i < args.Length; i++)
            {
                if (!string.Equals(args[i], optionName, StringComparison.OrdinalIgnoreCase)) continue;
                string raw = ReadRequiredOptionValue(args, ref i);
                foreach (string part in raw.Split(',', StringSplitOptions.RemoveEmptyEntries))
                {
                    string trimmed = part.Trim();
                    if (trimmed.Length > 0) values.Add(trimmed);
                }
            }
            return values;
        }

        private static bool HasFlag(string[] args, string flagName)
        {
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], flagName, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static string ReadOption(string[] args, string optionName)
        {
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], optionName, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            }
            return null;
        }

        private static string ReadPositional(string[] args)
        {
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i].StartsWith('-'))
                {
                    i++;
                    continue;
                }
                return args[i];
            }
            return null;
        }

        private static bool IsHelp(string arg) =>
            string.Equals(arg, "--help", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(arg, "-h", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(arg, "help", StringComparison.OrdinalIgnoreCase);

        private static void PrintHelp(TextWriter writer)
        {
            writer.WriteLine("awith - AwithGameFrame cross-platform engineering guardrails CLI");
            writer.WriteLine();
            writer.WriteLine("Commands:");
            writer.WriteLine("  awith check unity-meta --assets <dir>             Verify Unity .meta files and GUID uniqueness");
            writer.WriteLine("  awith check docs [--root <dir>]                   Verify local Markdown/MDC links stay valid inside root");
            writer.WriteLine("  awith check domain [--path <dir>] [--require-projects]  Audit project references and Domain source files");
            writer.WriteLine("  awith check coverage --results <dir> --threshold <Pkg>=<0.80>");
            writer.WriteLine("  awith skills list                                 List bundled low-token AI agent skills");
            writer.WriteLine("  awith skills init (--skill <name> | --all-skills) [--target agents|claude|cursor|codex|all] [--root <dir>] [--with-notes] [--force]");
            writer.WriteLine("  awith upm list                                    List available AwithGameFrame UPM packages");
            writer.WriteLine("  awith upm link --manifest <manifest.json> --framework <dir> [--verification-only] [--dry-run]");
            writer.WriteLine("  awith upm link --manifest <manifest.json> --mode git --ref <tag> [--verify-tag] [--packages <a,b>]");
            writer.WriteLine("  awith version                                     Print CLI version");
        }

        private static void PrintCheckHelp(TextWriter writer)
        {
            writer.WriteLine("Usage: awith check <unity-meta|docs|domain|coverage> [options]");
        }

        private static void PrintSkillsHelp(TextWriter writer)
        {
            writer.WriteLine("Usage:");
            writer.WriteLine("  awith skills list");
            writer.WriteLine("  awith skills init (--skill <name> | --all-skills) [--target agents|claude|cursor|codex|all] [--root <dir>] [--with-notes] [--force]");
        }

        private static void PrintUpmHelp(TextWriter writer)
        {
            writer.WriteLine("Usage:");
            writer.WriteLine("  awith upm list");
            writer.WriteLine("  awith upm link --manifest <Packages/manifest.json> --framework <FrameworkRoot> [--packages <core,unity,...>] [--verification-only] [--dry-run]");
            writer.WriteLine("  awith upm link --manifest <Packages/manifest.json> --mode git --ref <tag-or-commit> [--repo <gitUrl>] [--packages <core,unity,...>] [--verify-tag] [--dry-run]");
        }
    }
}
