using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading.Tasks;
using AwithGameFrame.Analyzers;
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
        public async Task AsyncVoidAnalyzerFlagsMethodsAndLocalFunctionsOnly()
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
            IReadOnlyDictionary<string, string> treeOptions = null)
        {
            SyntaxTree tree = CSharpSyntaxTree.ParseText(source);
            var references = new List<MetadataReference>
            {
                MetadataReference.CreateFromFile(typeof(object).Assembly.Location),
                MetadataReference.CreateFromFile(typeof(System.IO.File).Assembly.Location),
                MetadataReference.CreateFromFile(typeof(Task).Assembly.Location),
                MetadataReference.CreateFromFile(System.Reflection.Assembly.Load("System.Runtime").Location)
            };

            CSharpCompilation compilation = CSharpCompilation.Create(
                assemblyName,
                new[] { tree },
                references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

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
