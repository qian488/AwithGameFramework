using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace AwithGameFrame.Analyzers
{
    [DiagnosticAnalyzer(LanguageNames.CSharp)]
    public sealed class DomainDeterminismAnalyzer : DiagnosticAnalyzer
    {
        public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
            ImmutableArray.Create(DiagnosticDescriptors.DomainNonDeterministicApi);

        public override void Initialize(AnalysisContext context)
        {
            if (context == null) throw new ArgumentNullException(nameof(context));
            context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
            context.EnableConcurrentExecution();

            context.RegisterOperationAction(AnalyzePropertyReference, OperationKind.PropertyReference);
            context.RegisterOperationAction(AnalyzeObjectCreation, OperationKind.ObjectCreation);
            context.RegisterOperationAction(AnalyzeInvocation, OperationKind.Invocation);
        }

        private static void AnalyzePropertyReference(OperationAnalysisContext context)
        {
            if (LayerDetection.Resolve(context.Compilation, context.Options.AnalyzerConfigOptionsProvider, context.Operation.Syntax.SyntaxTree)
                != ArchitectureLayer.Domain)
            {
                return;
            }

            var reference = (IPropertyReferenceOperation)context.Operation;
            IPropertySymbol property = reference.Property;
            string typeName = GetFullTypeName(property.ContainingType);

            if ((typeName == "System.DateTime" || typeName == "System.DateTimeOffset") &&
                (property.Name == "Now" || property.Name == "UtcNow" || property.Name == "Today"))
            {
                Report(context, typeName + "." + property.Name);
                return;
            }

            if (typeName == "System.Random" && property.Name == "Shared")
            {
                Report(context, "System.Random.Shared");
            }
        }

        private static void AnalyzeObjectCreation(OperationAnalysisContext context)
        {
            if (LayerDetection.Resolve(context.Compilation, context.Options.AnalyzerConfigOptionsProvider, context.Operation.Syntax.SyntaxTree)
                != ArchitectureLayer.Domain)
            {
                return;
            }

            var creation = (IObjectCreationOperation)context.Operation;
            if (creation.Arguments.Length != 0) return;

            string typeName = GetFullTypeName(creation.Type as INamedTypeSymbol);
            if (typeName == "System.Random")
            {
                Report(context, "new System.Random()");
            }
        }

        private static void AnalyzeInvocation(OperationAnalysisContext context)
        {
            if (LayerDetection.Resolve(context.Compilation, context.Options.AnalyzerConfigOptionsProvider, context.Operation.Syntax.SyntaxTree)
                != ArchitectureLayer.Domain)
            {
                return;
            }

            var invocation = (IInvocationOperation)context.Operation;
            IMethodSymbol method = invocation.TargetMethod;
            string typeName = GetFullTypeName(method.ContainingType);
            if (typeName == "System.Guid" && method.Name == "NewGuid")
            {
                Report(context, "System.Guid.NewGuid()");
            }
        }

        private static void Report(OperationAnalysisContext context, string apiName)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                DiagnosticDescriptors.DomainNonDeterministicApi,
                context.Operation.Syntax.GetLocation(),
                apiName));
        }

        private static string GetFullTypeName(INamedTypeSymbol type)
        {
            if (type == null) return string.Empty;
            string ns = type.ContainingNamespace == null || type.ContainingNamespace.IsGlobalNamespace
                ? string.Empty
                : type.ContainingNamespace.ToDisplayString();
            return string.IsNullOrEmpty(ns) ? type.Name : ns + "." + type.Name;
        }
    }
}
