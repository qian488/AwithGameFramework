using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace AwithGameFrame.Analyzers
{
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class ArchitectureBoundaryAnalyzer : DiagnosticAnalyzer
    {
        private static readonly string[] EngineNamespaces =
        {
            "UnityEngine",
            "UnityEditor",
            "Godot",
            "Cysharp.Threading.Tasks",
            "UniTask"
        };

        private static readonly string[] DomainForbiddenNamespaces =
        {
            "UnityEngine",
            "UnityEditor",
            "Godot",
            "Cysharp.Threading.Tasks",
            "UniTask",
            "System.IO",
            "System.Net",
            "Microsoft.AspNetCore"
        };

        private static readonly string[] ApplicationForbiddenNamespaces =
        {
            "UnityEngine",
            "UnityEditor",
            "Godot",
            "Cysharp.Threading.Tasks",
            "UniTask",
            "Microsoft.AspNetCore"
        };

        private static readonly string[] DomainForbiddenTypeNames =
        {
            "System.Diagnostics.Process",
            "System.Environment"
        };

        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
            ImmutableArray.Create(
                DiagnosticDescriptors.DomainForbiddenDependency,
                DiagnosticDescriptors.ApplicationForbiddenDependency);

        public override void Initialize(AnalysisContext context)
        {
            if (context == null) throw new ArgumentNullException(nameof(context));
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();

            context.RegisterSyntaxNodeAction(AnalyzeUsingDirective, SyntaxKind.UsingDirective);
            context.RegisterSyntaxNodeAction(AnalyzeQualifiedName, SyntaxKind.QualifiedName);
            context.RegisterSyntaxNodeAction(AnalyzeMemberAccess, SyntaxKind.SimpleMemberAccessExpression);
        }

        private static void AnalyzeUsingDirective(SyntaxNodeAnalysisContext context)
        {
            ArchitectureLayer layer = LayerDetection.Resolve(context.Compilation, context.Options.AnalyzerConfigOptionsProvider, context.Node.SyntaxTree);
            if (layer == ArchitectureLayer.Unspecified) return;

            var directive = (UsingDirectiveSyntax)context.Node;
            string name = directive.Name?.ToString();
            if (string.IsNullOrEmpty(name)) return;

            CheckNamespaceOrType(context, layer, name, directive.Name.GetLocation());
        }

        private static void AnalyzeQualifiedName(SyntaxNodeAnalysisContext context)
        {
            if (context.Node.Parent is QualifiedNameSyntax || context.Node.Parent is UsingDirectiveSyntax)
                return;

            ArchitectureLayer layer = LayerDetection.Resolve(context.Compilation, context.Options.AnalyzerConfigOptionsProvider, context.Node.SyntaxTree);
            if (layer == ArchitectureLayer.Unspecified) return;

            string text = context.Node.ToString();
            CheckNamespaceOrType(context, layer, text, context.Node.GetLocation());
        }

        private static void AnalyzeMemberAccess(SyntaxNodeAnalysisContext context)
        {
            ArchitectureLayer layer = LayerDetection.Resolve(context.Compilation, context.Options.AnalyzerConfigOptionsProvider, context.Node.SyntaxTree);
            if (layer == ArchitectureLayer.Unspecified) return;

            var access = (MemberAccessExpressionSyntax)context.Node;
            SymbolInfo symbolInfo = context.SemanticModel.GetSymbolInfo(access, context.CancellationToken);
            ISymbol symbol = symbolInfo.Symbol;
            if (symbol == null)
            {
                if (access.Parent is not MemberAccessExpressionSyntax)
                {
                    CheckNamespaceOrType(context, layer, access.ToString(), access.GetLocation());
                }
                return;
            }

            if (symbol is INamespaceSymbol)
            {
                return;
            }

            INamedTypeSymbol containingType = symbol as INamedTypeSymbol ?? symbol.ContainingType;
            if (containingType == null) return;

            string fullTypeName = GetFullTypeName(containingType);
            CheckNamespaceOrType(context, layer, fullTypeName, access.GetLocation());
        }

        private static void CheckNamespaceOrType(SyntaxNodeAnalysisContext context, ArchitectureLayer layer, string name, Location location)
        {
            string normalized = StripGlobalPrefix(name);
            if (string.IsNullOrEmpty(normalized)) return;

            if (layer == ArchitectureLayer.Domain)
            {
                string match = FindForbiddenMatch(normalized, DomainForbiddenNamespaces, DomainForbiddenTypeNames);
                if (match != null)
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        DiagnosticDescriptors.DomainForbiddenDependency,
                        location,
                        match));
                }
                return;
            }

            if (layer == ArchitectureLayer.Application)
            {
                string match = FindForbiddenMatch(normalized, ApplicationForbiddenNamespaces, null);
                if (match != null)
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        DiagnosticDescriptors.ApplicationForbiddenDependency,
                        location,
                        match));
                }
            }
        }

        private static string FindForbiddenMatch(string name, string[] forbiddenNamespaces, string[] forbiddenTypes)
        {
            foreach (string ns in forbiddenNamespaces)
            {
                if (MatchesPrefix(name, ns)) return ns;
            }

            if (forbiddenTypes != null)
            {
                foreach (string typeName in forbiddenTypes)
                {
                    if (MatchesPrefix(name, typeName)) return typeName;
                }
            }

            return null;
        }

        private static bool MatchesPrefix(string value, string prefix)
        {
            if (string.Equals(value, prefix, StringComparison.Ordinal)) return true;
            return value.Length > prefix.Length &&
                   value.StartsWith(prefix, StringComparison.Ordinal) &&
                   value[prefix.Length] == '.';
        }

        private static string StripGlobalPrefix(string value)
        {
            const string globalPrefix = "global::";
            return value.StartsWith(globalPrefix, StringComparison.Ordinal)
                ? value.Substring(globalPrefix.Length)
                : value;
        }

        private static string GetFullTypeName(INamedTypeSymbol type)
        {
            string ns = type.ContainingNamespace == null || type.ContainingNamespace.IsGlobalNamespace
                ? string.Empty
                : type.ContainingNamespace.ToDisplayString();
            return string.IsNullOrEmpty(ns) ? type.Name : ns + "." + type.Name;
        }

        internal static bool IsEngineNamespace(string value)
        {
            string normalized = StripGlobalPrefix(value ?? string.Empty);
            foreach (string ns in EngineNamespaces)
            {
                if (MatchesPrefix(normalized, ns)) return true;
            }
            return false;
        }
    }
}
