using System;
using System.IO;
using NUnit.Framework;

namespace AwithGameFrame.Tests
{
    public sealed class AwithCliTests
    {
        private string tempRoot;

        [SetUp]
        public void SetUp()
        {
            tempRoot = Path.Combine(Path.GetTempPath(), "AwithCliTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);
        }

        [TearDown]
        public void TearDown()
        {
            if (tempRoot != null && Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, true);
        }

        [Test]
        public void UnityMetaCheckPassesValidTreeAndCatchesMissingAndDuplicateGuids()
        {
            string assets = Path.Combine(tempRoot, "Assets");
            Directory.CreateDirectory(assets);
            File.WriteAllText(Path.Combine(assets, "Hero.cs"), "public class Hero {}");
            File.WriteAllText(Path.Combine(assets, "Hero.cs.meta"), "fileFormatVersion: 2\nguid: 11111111222222223333333344444444\n");

            var (okCode, okOut, okErr) = Invoke("check", "unity-meta", "--assets", assets);
            Assert.That(okCode, Is.Zero, okErr);
            Assert.That(okOut, Does.Contain("1 .meta files, 1 unique GUIDs"));

            File.WriteAllText(Path.Combine(assets, "MissingMeta.cs"), "public class MissingMeta {}");
            File.WriteAllText(Path.Combine(assets, "Dup.cs"), "public class Dup {}");
            File.WriteAllText(Path.Combine(assets, "Dup.cs.meta"), "fileFormatVersion: 2\nguid: 11111111222222223333333344444444\n");

            var (failCode, _, failErr) = Invoke("check", "unity-meta", "--assets", assets);
            Assert.That(failCode, Is.EqualTo(1));
            Assert.That(failErr, Does.Contain("missing its .meta file"));
            Assert.That(failErr, Does.Contain("Duplicate Unity GUID"));
        }

        [Test]
        public void DocsCheckValidatesLinksAndRejectsBrokenAndEscapingTargets()
        {
            File.WriteAllText(Path.Combine(tempRoot, "README.md"), "[ok](docs/guide.md)\n`[ignored](nope.md)`\n");
            Directory.CreateDirectory(Path.Combine(tempRoot, "docs"));
            File.WriteAllText(Path.Combine(tempRoot, "docs", "guide.md"), "[home](../README.md)\n");

            var (okCode, okOut, okErr) = Invoke("check", "docs", "--root", tempRoot);
            Assert.That(okCode, Is.Zero, okErr);
            Assert.That(okOut, Does.Contain("2 documents, 2 local targets"));

            File.WriteAllText(Path.Combine(tempRoot, "docs", "broken.md"), "[missing](absent.md)\n[escape](../../../outside.md)\n");
            var (failCode, _, failErr) = Invoke("check", "docs", "--root", tempRoot);
            Assert.That(failCode, Is.EqualTo(1));
            Assert.That(failErr, Does.Contain("missing local link target"));
            Assert.That(failErr, Does.Contain("local link leaves repository"));
        }

        [Test]
        public void CoverageCheckEvaluatesCoberturaThresholds()
        {
            string xml = @"<?xml version=""1.0"" encoding=""utf-8""?>
<coverage line-rate=""0.88"" branch-rate=""0.75"">
  <packages>
    <package name=""MyGame.Domain"" line-rate=""0.91"" branch-rate=""0.80"" />
    <package name=""MyGame.Application"" line-rate=""0.62"" branch-rate=""0.50"" />
  </packages>
</coverage>";
            File.WriteAllText(Path.Combine(tempRoot, "coverage.cobertura.xml"), xml);

            var (okCode, okOut, okErr) = Invoke("check", "coverage", "--results", tempRoot, "--threshold", "MyGame.Domain=0.85");
            Assert.That(okCode, Is.Zero, okErr);
            Assert.That(okOut, Does.Contain("[PASS]"));

            var (failCode, failOut, failErr) = Invoke("check", "coverage", "--results", tempRoot, "--threshold", "MyGame.Application=0.80");
            Assert.That(failCode, Is.EqualTo(1));
            Assert.That(failOut, Does.Contain("[FAIL]"));
            Assert.That(failErr, Does.Contain("Coverage below threshold for MyGame.Application"));
        }

        [Test]
        public void DomainCheckDetectsForbiddenEngineAndIoReferences()
        {
            string domainDir = Path.Combine(tempRoot, "src", "Game.Domain");
            string runtimeDir = Path.Combine(domainDir, "Runtime");
            Directory.CreateDirectory(runtimeDir);
            File.WriteAllText(Path.Combine(domainDir, "Game.Domain.csproj"),
                "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>netstandard2.1</TargetFramework></PropertyGroup></Project>");
            File.WriteAllText(Path.Combine(runtimeDir, "Rules.cs"), "namespace Game.Domain { public static class Rules { public static int Add(int a, int b) => a + b; } }");

            var (okCode, okOut, okErr) = Invoke("check", "domain", "--path", tempRoot);
            Assert.That(okCode, Is.Zero, okErr);
            Assert.That(okOut, Does.Contain("1 *.Domain projects"));

            File.WriteAllText(Path.Combine(runtimeDir, "Leak.cs"), "using System.IO; namespace Game.Domain { public static class Leak {} }");
            var (failCode, _, failErr) = Invoke("check", "domain", "--path", tempRoot);
            Assert.That(failCode, Is.EqualTo(1));
            Assert.That(failErr, Does.Contain("System.IO"));
        }

        private static (int Code, string Stdout, string Stderr) Invoke(params string[] args)
        {
            using var stdout = new StringWriter();
            using var stderr = new StringWriter();
            int code = AwithGameFrame.Cli.Program.Run(args, stdout, stderr);
            return (code, stdout.ToString(), stderr.ToString());
        }
    }
}
