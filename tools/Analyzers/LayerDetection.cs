using System;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace AwithGameFrame.Analyzers
{
    internal enum ArchitectureLayer
    {
        Unspecified,
        Domain,
        Application
    }

    internal static class LayerDetection
    {
        private const string LayerOptionKey = "awith_architecture_layer";

        public static ArchitectureLayer Resolve(Compilation compilation, AnalyzerConfigOptionsProvider optionsProvider, SyntaxTree tree)
        {
            if (optionsProvider != null && tree != null)
            {
                AnalyzerConfigOptions options = optionsProvider.GetOptions(tree);
                if (options.TryGetValue(LayerOptionKey, out string configured) && !string.IsNullOrWhiteSpace(configured))
                {
                    string normalized = configured.Trim().ToLowerInvariant();
                    if (normalized == "domain") return ArchitectureLayer.Domain;
                    if (normalized == "application" || normalized == "portable") return ArchitectureLayer.Application;
                    if (normalized == "none" || normalized == "host" || normalized == "adapter" || normalized == "client" || normalized == "server")
                        return ArchitectureLayer.Unspecified;
                }
            }

            string assemblyName = compilation?.AssemblyName ?? string.Empty;
            if (assemblyName.EndsWith(".Domain", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(assemblyName, "Domain", StringComparison.OrdinalIgnoreCase))
            {
                return ArchitectureLayer.Domain;
            }

            if (assemblyName.EndsWith(".Application", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(assemblyName, "Application", StringComparison.OrdinalIgnoreCase))
            {
                return ArchitectureLayer.Application;
            }

            return ArchitectureLayer.Unspecified;
        }
    }
}
