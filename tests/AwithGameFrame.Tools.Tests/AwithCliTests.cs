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
                "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>netstandard2.1</TargetFramework></PropertyGroup><ItemGroup><PackageReference Include=\"AwithGameFrame.Analyzers\" Version=\"0.2.0\" PrivateAssets=\"all\" /><ProjectReference Include=\"../../../../tools/Analyzers/AwithGameFrame.Analyzers.csproj\" OutputItemType=\"Analyzer\" ReferenceOutputAssembly=\"false\" /></ItemGroup></Project>");
            File.WriteAllText(Path.Combine(runtimeDir, "Rules.cs"), "namespace Game.Domain { public static class Rules { public static int Add(int a, int b) => a + b; } }");

            var (okCode, okOut, okErr) = Invoke("check", "domain", "--path", tempRoot);
            Assert.That(okCode, Is.Zero, okErr);
            Assert.That(okOut, Does.Contain("1 *.Domain projects"));

            File.WriteAllText(Path.Combine(domainDir, "Game.Domain.csproj"),
                "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>netstandard2.1</TargetFramework></PropertyGroup><ItemGroup><PackageReference Include=\"AwithGameFrame.Core\" Version=\"0.2.0\" /></ItemGroup></Project>");
            var (refFailCode, _, refFailErr) = Invoke("check", "domain", "--path", tempRoot);
            Assert.That(refFailCode, Is.EqualTo(1));
            Assert.That(refFailErr, Does.Contain("AwithGameFrame.Core"));

            File.WriteAllText(Path.Combine(domainDir, "Game.Domain.csproj"),
                "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>netstandard2.1</TargetFramework></PropertyGroup></Project>");
            File.WriteAllText(Path.Combine(runtimeDir, "Leak.cs"), "using System.IO; namespace Game.Domain { public static class Leak {} }");
            var (failCode, _, failErr) = Invoke("check", "domain", "--path", tempRoot);
            Assert.That(failCode, Is.EqualTo(1));
            Assert.That(failErr, Does.Contain("System.IO"));
        }

        [Test]
        public void SkillsListAndInitInstallPortableSkillsAcrossTargetsWithoutClobbering()
        {
            var (listCode, listOut, listErr) = Invoke("skills", "list");
            Assert.That(listCode, Is.Zero, listErr);
            Assert.That(listOut, Does.Contain("awith-architecture-guardrails"));
            Assert.That(listOut, Does.Contain("awith-unity-verification"));
            Assert.That(listOut, Does.Contain("awith-safe-delivery"));
            Assert.That(listOut, Does.Contain("awith-diagnose-repro"));

            string repoDir = Path.Combine(tempRoot, "ExternalGame");
            Directory.CreateDirectory(repoDir);

            var (initCode, initOut, initErr) = Invoke("skills", "init", "--target", "all", "--root", repoDir);
            Assert.That(initCode, Is.Zero, initErr);
            Assert.That(initOut, Does.Contain("12 created, 0 updated, 0 skipped"));

            string agentsSkill = Path.Combine(repoDir, ".agents", "skills", "awith-unity-verification", "SKILL.md");
            string claudeSkill = Path.Combine(repoDir, ".claude", "skills", "awith-architecture-guardrails", "SKILL.md");
            string cursorRule = Path.Combine(repoDir, ".cursor", "rules", "awith-unity-verification.mdc");

            Assert.That(File.Exists(agentsSkill), Is.True);
            Assert.That(File.Exists(claudeSkill), Is.True);
            Assert.That(File.Exists(cursorRule), Is.True);

            string cursorText = File.ReadAllText(cursorRule);
            Assert.That(cursorText, Does.StartWith("---\ndescription:"));
            Assert.That(cursorText, Does.Contain("alwaysApply: false"));
            Assert.That(cursorText, Does.Contain("AWITH_STRIP_VERIFICATION"));

            File.WriteAllText(agentsSkill, "custom local edit");
            var (skipCode, skipOut, skipErr) = Invoke("skills", "init", "--target", "agents", "--skill", "awith-unity-verification", "--root", repoDir);
            Assert.That(skipCode, Is.Zero, skipErr);
            Assert.That(skipOut, Does.Contain("0 created, 0 updated, 1 skipped"));
            Assert.That(File.ReadAllText(agentsSkill), Is.EqualTo("custom local edit"));

            var (forceCode, forceOut, forceErr) = Invoke("skills", "init", "--target", "agents", "--skill", "awith-unity-verification", "--root", repoDir, "--force");
            Assert.That(forceCode, Is.Zero, forceErr);
            Assert.That(forceOut, Does.Contain("0 created, 1 updated, 0 skipped"));
            Assert.That(File.ReadAllText(agentsSkill), Does.Contain("com.awithgameframe.unity.verification"));
        }

        [Test]
        public void UpmLinkSupportsLocalFilePathsVerificationOnlyDryRunAndGitTagPinning()
        {
            string fakeFramework = Path.Combine(tempRoot, "AwithGameFramework");
            string verificationPkg = Path.Combine(fakeFramework, "adapters", "unity-verification");
            string corePkg = Path.Combine(fakeFramework, "src", "AwithGameFrame.Core");
            Directory.CreateDirectory(verificationPkg);
            Directory.CreateDirectory(corePkg);
            File.WriteAllText(Path.Combine(verificationPkg, "package.json"), "{ \"name\": \"com.awithgameframe.unity.verification\" }");
            File.WriteAllText(Path.Combine(corePkg, "package.json"), "{ \"name\": \"com.awithgameframe.core\" }");

            string packagesDir = Path.Combine(tempRoot, "MyGame", "client", "Packages");
            Directory.CreateDirectory(packagesDir);
            string manifestPath = Path.Combine(packagesDir, "manifest.json");
            string initialManifest = "{\n  \"dependencies\": {\n    \"com.unity.ugui\": \"1.0.0\"\n  }\n}\n";
            File.WriteAllText(manifestPath, initialManifest);

            var (dryCode, dryOut, dryErr) = Invoke(
                "upm", "link",
                "--manifest", manifestPath,
                "--framework", fakeFramework,
                "--verification-only",
                "--dry-run");
            Assert.That(dryCode, Is.Zero, dryErr);
            Assert.That(dryOut, Does.Contain("Would link 1 UPM package(s)"));
            Assert.That(File.ReadAllText(manifestPath), Is.EqualTo(initialManifest));

            var (fileCode, _, fileErr) = Invoke(
                "upm", "link",
                "--manifest", manifestPath,
                "--framework", fakeFramework,
                "--packages", "core,unity-verification");
            Assert.That(fileCode, Is.Zero, fileErr);

            string afterFile = File.ReadAllText(manifestPath);
            Assert.That(afterFile, Does.Contain("\"com.unity.ugui\": \"1.0.0\""));
            Assert.That(afterFile, Does.Contain("\"com.awithgameframe.core\": \"file:../../../AwithGameFramework/src/AwithGameFrame.Core\""));
            Assert.That(afterFile, Does.Contain("\"com.awithgameframe.unity.verification\": \"file:../../../AwithGameFramework/adapters/unity-verification\""));

            var (gitCode, _, gitErr) = Invoke(
                "upm", "link",
                "--manifest", manifestPath,
                "--mode", "git",
                "--ref", "v0.2.0",
                "--packages", "core,unity-verification");
            Assert.That(gitCode, Is.Zero, gitErr);

            string afterGit = File.ReadAllText(manifestPath);
            Assert.That(afterGit, Does.Contain("\"com.awithgameframe.core\": \"https://github.com/qian488/AwithGameFramework.git?path=src/AwithGameFrame.Core#v0.2.0\""));
            Assert.That(afterGit, Does.Contain("\"com.awithgameframe.unity.verification\": \"https://github.com/qian488/AwithGameFramework.git?path=adapters/unity-verification#v0.2.0\""));
        }

        [Test]
        public void SkillsInitWithNotesScaffoldsLowTokenNotesIndexWithoutClobberingCustomEdits()
        {
            string repoDir = Path.Combine(tempRoot, "NotesGame");
            Directory.CreateDirectory(repoDir);

            var (initCode, initOut, initErr) = Invoke("skills", "init", "--target", "agents", "--skill", "awith-safe-delivery", "--with-notes", "--root", repoDir);
            Assert.That(initCode, Is.Zero, initErr);
            Assert.That(initOut, Does.Contain("2 created, 0 updated, 0 skipped"));

            string notesIndex = Path.Combine(repoDir, ".agents", "notes", "README.md");
            Assert.That(File.Exists(notesIndex), Is.True);
            Assert.That(File.ReadAllText(notesIndex), Does.Contain("Project Engineering Notes"));

            File.WriteAllText(notesIndex, "# Custom team notes\n");
            var (skipCode, skipOut, skipErr) = Invoke("skills", "init", "--target", "agents", "--skill", "awith-safe-delivery", "--with-notes", "--root", repoDir);
            Assert.That(skipCode, Is.Zero, skipErr);
            Assert.That(skipOut, Does.Contain("0 created, 0 updated, 2 skipped"));
            Assert.That(File.ReadAllText(notesIndex), Is.EqualTo("# Custom team notes\n"));

            var (forceCode, forceOut, forceErr) = Invoke("skills", "init", "--target", "agents", "--skill", "awith-safe-delivery", "--with-notes", "--root", repoDir, "--force");
            Assert.That(forceCode, Is.Zero, forceErr);
            Assert.That(forceOut, Does.Contain("0 created, 2 updated, 0 skipped"));
            Assert.That(File.ReadAllText(notesIndex), Does.Contain("Project Engineering Notes"));
        }

        [Test]
        public void UpmLinkSupportsOptionalLayer4SimulationPackage()
        {
            string manifestPath = Path.Combine(tempRoot, "Packages", "manifest.json");
            Directory.CreateDirectory(Path.GetDirectoryName(manifestPath));
            File.WriteAllText(manifestPath, "{\"dependencies\":{}}\n");

            var (code, stdout, stderr) = Invoke(
                "upm", "link",
                "--manifest", manifestPath,
                "--mode", "git",
                "--ref", "v0.2.0",
                "--packages", "core,simulation");
            Assert.That(code, Is.Zero, stderr);
            Assert.That(stdout, Does.Contain("com.awithgameframe.simulation"));

            string content = File.ReadAllText(manifestPath);
            Assert.That(content, Does.Contain("com.awithgameframe.core"));
            Assert.That(content, Does.Contain("?path=suites/AwithGameFrame.Simulation#v0.2.0"));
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
