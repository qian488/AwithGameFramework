using Microsoft.CodeAnalysis;

namespace AwithGameFrame.Analyzers
{
    internal static class DiagnosticDescriptors
    {
        public const string DomainForbiddenDependencyId = "AWITH001";
        public const string ApplicationForbiddenDependencyId = "AWITH002";
        public const string AvoidAsyncVoidId = "AWITH003";
        public const string DomainNonDeterministicApiId = "AWITH004";

        public static readonly DiagnosticDescriptor DomainForbiddenDependency = new DiagnosticDescriptor(
            id: DomainForbiddenDependencyId,
            title: "Domain assemblies must remain pure BCL without engine or host I/O dependencies",
            messageFormat: "Domain code must not depend on '{0}' (keep engine, network, process, and file I/O outside Domain)",
            category: "AwithArchitecture",
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "Domain assemblies (*.Domain or awith_architecture_layer = domain) must depend only on pure BCL types so rules remain engine-independent and deterministically testable.");

        public static readonly DiagnosticDescriptor ApplicationForbiddenDependency = new DiagnosticDescriptor(
            id: ApplicationForbiddenDependencyId,
            title: "Application and portable assemblies must not reference engine or server hosting types",
            messageFormat: "Application/portable code must not depend on '{0}' (keep engine and server hosting types in adapter or server layers)",
            category: "AwithArchitecture",
            defaultSeverity: DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: "Application and portable assemblies (*.Application or awith_architecture_layer = application/portable) must remain independent of Unity, Godot, and ASP.NET Core.");

        public static readonly DiagnosticDescriptor AvoidAsyncVoid = new DiagnosticDescriptor(
            id: AvoidAsyncVoidId,
            title: "Avoid async void in game runtime and application code",
            messageFormat: "{0} uses 'async void', so return Task or use InvokeTaskAsync on MainThreadDispatcher to observe completion",
            category: "AwithReliability",
            defaultSeverity: DiagnosticSeverity.Warning,
            isEnabledByDefault: true,
            description: "Async void methods and callbacks bypass caller exception handling and lifecycle cancellation, causing silent failures or process crashes in Unity, Godot, and headless hosts.");

        public static readonly DiagnosticDescriptor DomainNonDeterministicApi = new DiagnosticDescriptor(
            id: DomainNonDeterministicApiId,
            title: "Avoid non-deterministic wall clock or unseeded Random APIs in Domain code",
            messageFormat: "Domain code should not call non-deterministic API '{0}'; pass explicit timestamps, ticks, or seeded RNG inputs instead",
            category: "AwithDeterminism",
            defaultSeverity: DiagnosticSeverity.Warning,
            isEnabledByDefault: true,
            description: "Pure Domain rules should receive time and randomness as explicit inputs so simulations and replays stay reproducible across platforms.");
    }
}
