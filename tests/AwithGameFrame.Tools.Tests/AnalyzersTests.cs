using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using AwithGameFrame.Analyzers;
using AwithGameFrame.Core.Hosting;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using NUnit.Framework;

namespace AwithGameFrame.Tests
{
    public sealed class AnalyzersTests
    {
        [Test]
        public async Task DomainAssemblyReportsAwith001ForEngineAndIoDependencies()
        {
            const string source = @"
using System.IO;
using UnityEngine;

namespace MyGame.Domain
{
    public static class Combat
    {
        public static bool Exists(string p) => System.IO.File.Exists(p);
    }
}
";
            var diagnostics = await RunAsync("MyGame.Domain", source, new ArchitectureBoundaryAnalyzer());
            Assert.That(diagnostics.Select(d => d.Id), Has.Member("AWITH001"));
            Assert.That(diagnostics.Count(d => d.Id == "AWITH001"), Is.GreaterThanOrEqualTo(2));
        }

        [Test]
        public async Task ApplicationAssemblyAllowsSystemIoButRejectsUnityAndAspNetCore()
        {
            const string source = @"
using System.IO;
using UnityEngine;
using Microsoft.AspNetCore.Builder;

namespace MyGame.Application
{
    public static class SaveLoader
    {
        public static bool HasFile(string p) => File.Exists(p);
    }
}
";
            var diagnostics = await RunAsync("MyGame.Application", source, new ArchitectureBoundaryAnalyzer());
            Assert.That(diagnostics.Select(d => d.Id), Has.No.Member("AWITH001"));
            Assert.That(diagnostics.Count(d => d.Id == "AWITH002"), Is.EqualTo(2));
        }

        [Test]
        public async Task HostAssemblyWithoutLayerOptionDoesNotReportBoundaryErrors()
        {
            const string source = @"
using System.IO;

namespace MyGame.Client
{
    public static class Bootstrap
    {
        public static bool HasFile(string p) => File.Exists(p);
    }
}
";
            var diagnostics = await RunAsync("MyGame.Client", source, new ArchitectureBoundaryAnalyzer());
            Assert.That(diagnostics, Is.Empty);
        }

        [Test]
        public async Task ExplicitEditorConfigOptionActivatesDomainRulesOnAnyAssembly()
        {
            const string source = @"
namespace CustomRules
{
    public static class Loader
    {
        public static string Read(string p) => System.IO.File.ReadAllText(p);
    }
}
";
            var options = new Dictionary<string, string> { ["awith_architecture_layer"] = "domain" };
            var diagnostics = await RunAsync("CustomRules", source, new ArchitectureBoundaryAnalyzer(), options);
            Assert.That(diagnostics.Select(d => d.Id), Has.Member("AWITH001"));
        }

        [Test]
        public async Task AsyncVoidAnalyzerFlagsMethodsAndLocalFunctions()
        {
            const string source = @"
using System.Threading.Tasks;

namespace MyGame.Application
{
    public sealed class Runner
    {
        public async void BadMethod() => await Task.Yield();
        public async Task GoodMethod()
        {
            async void BadLocal() => await Task.Yield();
            await Task.Yield();
            BadLocal();
        }
    }
}
";
            var diagnostics = await RunAsync("MyGame.Application", source, new AsyncVoidAnalyzer());
            Assert.That(diagnostics.Count(d => d.Id == "AWITH003"), Is.EqualTo(2));
        }

        [Test]
        public async Task AsyncVoidAnalyzerFlagsAnonymousDispatcherActionsButAllowsTaskCallbacksAndOtherDelegates()
        {
            const string source = @"
using System;
using System.Threading.Tasks;
using AwithGameFrame.Core.Hosting;

public static class Callers
{
    public static async Task Run(MainThreadDispatcher dispatcher)
    {
        await dispatcher.InvokeAsync(async () => await Task.Yield());
        await dispatcher.InvokeAsync(async delegate { await Task.Yield(); });
        await dispatcher.InvokeAsync((Action)(async () => await Task.Yield()));
        await dispatcher.InvokeTaskAsync(async () => await Task.Yield());
        Action eventHandler = async () => await Task.Yield();
        Task operation = Task.CompletedTask;
        await dispatcher.InvokeAsync(() => operation = Task.Delay(1));
        await operation;
        eventHandler();
    }
}
";
            var diagnostics = await RunAsync("MyGame.Application", source, new AsyncVoidAnalyzer(), requireSuccessfulCompilation: true);
            Assert.That(diagnostics.Count(d => d.Id == "AWITH003" && d.GetMessage(CultureInfo.InvariantCulture).Contains("InvokeTaskAsync")),
                Is.EqualTo(3), string.Join(Environment.NewLine, diagnostics));
        }

        [Test]
        public async Task DomainDeterminismAnalyzerFlagsWallClockUnseededRandomAndNewGuid()
        {
            const string source = @"
using System;

namespace MyGame.Domain
{
    public static class Rules
    {
        public static long NowTicks() => DateTime.UtcNow.Ticks;
        public static int RollUnseeded() => new Random().Next();
        public static int RollSeeded(int seed) => new Random(seed).Next();
        public static Guid NextId() => Guid.NewGuid();
    }
}
";
            var diagnostics = await RunAsync("MyGame.Domain", source, new DomainDeterminismAnalyzer());
            Assert.That(diagnostics.Count(d => d.Id == "AWITH004"), Is.EqualTo(3));
        }

        private static async Task<ImmutableArray<Diagnostic>> RunAsync(
            string assemblyName,
            string source,
            DiagnosticAnalyzer analyzer,
            IReadOnlyDictionary<string, string> treeOptions = null,
            bool requireSuccessfulCompilation = false)
        {
            SyntaxTree tree = CSharpSyntaxTree.ParseText(source);
            var references = new List<MetadataReference>
            {
                MetadataReference.CreateFromFile(typeof(object).Assembly.Location),
                MetadataReference.CreateFromFile(typeof(System.IO.File).Assembly.Location),
                MetadataReference.CreateFromFile(typeof(Task).Assembly.Location),
                MetadataReference.CreateFromFile(typeof(MainThreadDispatcher).Assembly.Location),
                MetadataReference.CreateFromFile(System.Reflection.Assembly.Load("netstandard").Location),
                MetadataReference.CreateFromFile(System.Reflection.Assembly.Load("System.Runtime").Location)
            };

            CSharpCompilation compilation = CSharpCompilation.Create(
                assemblyName,
                new[] { tree },
                references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

            if (requireSuccessfulCompilation)
            {
                var errors = compilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
                Assert.That(errors, Is.Empty);
            }

            AnalyzerOptions analyzerOptions = treeOptions == null
                ? new AnalyzerOptions(ImmutableArray<AdditionalText>.Empty)
                : new AnalyzerOptions(
                    ImmutableArray<AdditionalText>.Empty,
                    new TestAnalyzerConfigOptionsProvider(treeOptions));

            CompilationWithAnalyzers withAnalyzers = compilation.WithAnalyzers(
                ImmutableArray.Create(analyzer),
                analyzerOptions);

            return await withAnalyzers.GetAnalyzerDiagnosticsAsync();
        }

        private sealed class TestAnalyzerConfigOptionsProvider : AnalyzerConfigOptionsProvider
        {
            private readonly TestAnalyzerConfigOptions options;

            public TestAnalyzerConfigOptionsProvider(IReadOnlyDictionary<string, string> values) =>
                options = new TestAnalyzerConfigOptions(values);

            public override AnalyzerConfigOptions GlobalOptions => options;
            public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => options;
            public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => options;
        }

        private sealed class TestAnalyzerConfigOptions : AnalyzerConfigOptions
        {
            private readonly IReadOnlyDictionary<string, string> values;

            public TestAnalyzerConfigOptions(IReadOnlyDictionary<string, string> values) => this.values = values;

            public override bool TryGetValue(string key, out string value) => values.TryGetValue(key, out value);
        }
    }
}
