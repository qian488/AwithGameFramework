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
            catch (Exception ex) when (ex is ArgumentException || ex is IOException || ex is UnauthorizedAccessException)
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
            string root = ReadOption(args, "--path") ?? ReadPositional(args) ?? Directory.GetCurrentDirectory();
            DomainPurityReport report = DomainPurityChecker.Check(root);
            if (report.Failures.Count > 0)
            {
                stderr.WriteLine("Domain purity check failed:");
                foreach (string failure in report.Failures) stderr.WriteLine("  " + failure);
                return 1;
            }

            stdout.WriteLine($"Domain purity passed: {report.ProjectCount} *.Domain projects, {report.SourceFileCount} source files.");
            return 0;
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
            writer.WriteLine("  awith check domain [--path <dir>]                 Audit *.Domain.csproj and sources for engine/IO leaks");
            writer.WriteLine("  awith check coverage --results <dir> --threshold <Pkg>=<0.80>");
            writer.WriteLine("  awith version                                     Print CLI version");
        }

        private static void PrintCheckHelp(TextWriter writer)
        {
            writer.WriteLine("Usage: awith check <unity-meta|docs|domain|coverage> [options]");
        }
    }
}
