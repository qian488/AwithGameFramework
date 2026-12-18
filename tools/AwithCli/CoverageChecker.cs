using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml.Linq;

namespace AwithGameFrame.Cli
{
    public sealed class CoverageReport
    {
        public List<string> SummaryLines { get; } = new List<string>();
        public List<string> Failures { get; } = new List<string>();
    }

    public static class CoverageChecker
    {
        public static CoverageReport Check(string resultsDirectory, IReadOnlyDictionary<string, double> thresholds)
        {
            if (string.IsNullOrWhiteSpace(resultsDirectory) || !Directory.Exists(resultsDirectory))
                throw new DirectoryNotFoundException("Coverage results directory not found: " + resultsDirectory);

            string[] files = Directory.GetFiles(resultsDirectory, "coverage.cobertura.xml", SearchOption.AllDirectories);
            if (files.Length == 0)
                throw new FileNotFoundException("No coverage.cobertura.xml files found under: " + resultsDirectory);

            var observed = new Dictionary<string, (double LineRate, double BranchRate)>(StringComparer.Ordinal);
            foreach (string file in files)
            {
                XDocument doc = XDocument.Load(file);
                foreach (XElement pkg in doc.Descendants("package"))
                {
                    string name = (string)pkg.Attribute("name");
                    if (string.IsNullOrEmpty(name) || !thresholds.ContainsKey(name)) continue;

                    double lineRate = ParseRate((string)pkg.Attribute("line-rate"));
                    double branchRate = ParseRate((string)pkg.Attribute("branch-rate"));
                    if (!observed.TryGetValue(name, out var existing) || lineRate > existing.LineRate)
                    {
                        observed[name] = (lineRate, branchRate);
                    }
                }
            }

            var report = new CoverageReport();
            foreach (KeyValuePair<string, double> pair in thresholds)
            {
                if (!observed.TryGetValue(pair.Key, out var metrics))
                {
                    report.Failures.Add($"Missing coverage data for package {pair.Key}.");
                    continue;
                }

                bool passed = metrics.LineRate >= pair.Value;
                string status = passed ? "PASS" : "FAIL";
                report.SummaryLines.Add(string.Format(
                    CultureInfo.InvariantCulture,
                    "Coverage {0,-28} Line={1,5:F1} % Branch={2,5:F1} % Min={3,5:F1} % [{4}]",
                    pair.Key,
                    metrics.LineRate * 100.0,
                    metrics.BranchRate * 100.0,
                    pair.Value * 100.0,
                    status));
                if (!passed)
                {
                    report.Failures.Add(string.Format(
                        CultureInfo.InvariantCulture,
                        "Coverage below threshold for {0}: {1:F1}% < {2:F1}%.",
                        pair.Key,
                        metrics.LineRate * 100.0,
                        pair.Value * 100.0));
                }
            }

            return report;
        }

        private static double ParseRate(string raw)
        {
            return double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
                ? value
                : 0.0;
        }
    }
}
