using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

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
            context.RegisterOperationAction(AnalyzeDispatcherCallback, OperationKind.AnonymousFunction);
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

        private static void AnalyzeDispatcherCallback(OperationAnalysisContext context)
        {
            var callback = (IAnonymousFunctionOperation)context.Operation;
            if (!callback.Symbol.IsAsync || !callback.Symbol.ReturnsVoid) return;

            var parent = callback.Parent;
            while (parent is IDelegateCreationOperation or IConversionOperation or IParenthesizedOperation)
                parent = parent.Parent;
            if (parent is not IArgumentOperation { Parent: IInvocationOperation call } ||
                call.TargetMethod.Name != "InvokeAsync" ||
                call.TargetMethod.ContainingType.ToDisplayString() != "AwithGameFrame.Core.Hosting.MainThreadDispatcher") return;

            var function = (AnonymousFunctionExpressionSyntax)callback.Syntax;
            context.ReportDiagnostic(Diagnostic.Create(
                DiagnosticDescriptors.AvoidAsyncVoid,
                function.AsyncKeyword.GetLocation(),
                "The dispatcher callback"));
        }

        private static bool IsVoidReturn(TypeSyntax returnType)
        {
            return returnType is PredefinedTypeSyntax predefined &&
                   predefined.Keyword.IsKind(SyntaxKind.VoidKeyword);
        }
    }
}
