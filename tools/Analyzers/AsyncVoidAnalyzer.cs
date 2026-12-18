using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace AwithGameFrame.Analyzers
{
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class AsyncVoidAnalyzer : DiagnosticAnalyzer
    {
        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
            ImmutableArray.Create(DiagnosticDescriptors.AvoidAsyncVoid);

        public override void Initialize(AnalysisContext context)
        {
            if (context == null) throw new ArgumentNullException(nameof(context));
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();

            context.RegisterSyntaxNodeAction(AnalyzeMethod, SyntaxKind.MethodDeclaration);
            context.RegisterSyntaxNodeAction(AnalyzeLocalFunction, SyntaxKind.LocalFunctionStatement);
        }

        private static void AnalyzeMethod(SyntaxNodeAnalysisContext context)
        {
            var method = (MethodDeclarationSyntax)context.Node;
            if (!HasAsyncModifier(method.Modifiers)) return;
            if (!IsVoidReturn(method.ReturnType)) return;

            context.ReportDiagnostic(Diagnostic.Create(
                DiagnosticDescriptors.AvoidAsyncVoid,
                method.Identifier.GetLocation(),
                method.Identifier.ValueText));
        }

        private static void AnalyzeLocalFunction(SyntaxNodeAnalysisContext context)
        {
            var function = (LocalFunctionStatementSyntax)context.Node;
            if (!HasAsyncModifier(function.Modifiers)) return;
            if (!IsVoidReturn(function.ReturnType)) return;

            context.ReportDiagnostic(Diagnostic.Create(
                DiagnosticDescriptors.AvoidAsyncVoid,
                function.Identifier.GetLocation(),
                function.Identifier.ValueText));
        }

        private static bool HasAsyncModifier(SyntaxTokenList modifiers)
        {
            foreach (SyntaxToken token in modifiers)
            {
                if (token.IsKind(SyntaxKind.AsyncKeyword)) return true;
            }
            return false;
        }

        private static bool IsVoidReturn(TypeSyntax returnType)
        {
            return returnType is PredefinedTypeSyntax predefined &&
                   predefined.Keyword.IsKind(SyntaxKind.VoidKeyword);
        }
    }
}
