using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.AgentKit;
using NUnit.Framework;

namespace AwithGameFrame.Core.Tests
{
    [TestFixture]
    public class AgentKitTests
    {
        private string root;
        private Workspace workspace;
        private TaskSpec task;
        private string directory;

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), "awith-agent-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            Git("init"); Git("config", "user.email", "tests@example.invalid"); Git("config", "user.name", "Agent tests");
            File.WriteAllText(Path.Combine(root, ".gitignore"), "artifacts/\n");
            File.WriteAllText(Path.Combine(root, "README.md"), "original context");
            Directory.CreateDirectory(Path.Combine(root, "work"));
            File.WriteAllText(Path.Combine(root, "work", "source.md"), "source");
            Directory.CreateDirectory(Path.Combine(root, "agent"));
            WriteCatalog(false);
            WriteCapabilities();
            Git("add", "."); Git("commit", "-m", "initial");
            workspace = new Workspace(root);
            task = new TaskSpec
            {
                Id = "test",
                Objective = "Exercise an isolated agent task",
                ReadPaths = new[] { "README.md" },
                WritePaths = new[] { "work" },
                AllowedTools = new[] { "probe" },
                RequiredChecks = new[] { "probe" },
                Acceptance = new[] { "A human checks the result" }
            };
            TaskFiles.Save(Path.Combine(root, "template.json"), task);
            string path = TaskFiles.Create(workspace, "template.json", "test", null);
            directory = Path.GetDirectoryName(workspace.Resolve(path))!;
            ContextBundle.Build(workspace, task, directory);
        }

        [TearDown]
        public void TearDown()
        {
            if (!Directory.Exists(root)) return;
            Assert.That(Path.GetDirectoryName(root), Is.EqualTo(Path.TrimEndingDirectorySeparator(Path.GetTempPath())).IgnoreCase);
            Assert.That(Path.GetFileName(root), Does.StartWith("awith-agent-"));
            foreach (string file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)) File.SetAttributes(file, FileAttributes.Normal);
            Directory.Delete(root, true);
        }

        [Test]
        public async Task SuccessfulRunProducesEvidenceButStillNeedsExplicitHumanAcceptance()
        {
            var plan = ToolRunner.Plan(workspace, task, directory, "probe");
            var run = await ToolRunner.RunAsync(workspace, task, directory, plan, CancellationToken.None);
            Assert.That(run.Status, Is.EqualTo("passed"));
            Assert.That(run.ExitCode, Is.Zero);
            Assert.That(run.StdoutHash, Is.Not.Empty);
            var result = Evaluation.Evaluate(workspace, task, directory);
            Assert.That(result.Status, Is.EqualTo("ready-for-review"));
            Evaluation.Review(directory, result, "human reviewer", "accept", "Reviewed the stated acceptance criteria");
            Assert.That(Evaluation.Evaluate(workspace, task, directory).Status, Is.EqualTo("accepted"));

            File.WriteAllText(Path.Combine(root, "work", "source.md"), "new revision");
            var stale = Evaluation.Evaluate(workspace, task, directory);
            Assert.That(stale.ChecksPassed, Is.False);
            Assert.That(stale.Status, Is.EqualTo("failed"));
        }

        [Test]
        public async Task TicketHandoffDistinguishesChecksFromAcceptanceAndUnlocksDependentsAfterReview()
        {
            var spec = new BoardSpec { Id = "sample", Version = 1, Brief = "README.md", DecisionSource = "Synthetic test specification" };
            var first = new TicketSpec { Id = "first", Scope = task, Priority = 0, ExternalRef = "https://github.com/example/fixture/issues/19" };
            var nextScope = TaskFiles.Load<TaskSpec>(Path.Combine(root, "template.json"));
            spec.Tickets = new[] { first, new TicketSpec { Id = "next", Owner = "Fixture owner", Scope = nextScope, DependsOn = new[] { "first" } } };
            string specPath = "artifacts/ticket-spec.json";
            TaskFiles.Save(workspace.Resolve(specPath), spec);
            var board = TicketBoard.Import(workspace, specPath);
            TicketResult Run(string command, string id) => TicketBoard.Execute(new Workspace(root), command, board.Spec.Id, option => option switch
            {
                "ticket" => id,
                "owner" => "Fixture owner",
                "priority" => "1",
                "note" => "Synthetic triage",
                "snapshot" => "artifacts/tracker.json",
                _ => throw new ArgumentException(option)
            });
            Assert.Throws<InvalidOperationException>(() => Run("ticket-start", "first"));
            Run("ticket-triage", "first");
            Run("ticket-start", "first");
            Run("ticket-start", "first");
            Assert.Throws<InvalidOperationException>(() => Run("ticket-start", "next"));
            Assert.That(Run("ticket-handoff", "first").Handoff!.Status, Is.EqualTo("failed"));

            string slicePath = workspace.Resolve("artifacts/agent/tasks/" + board.State["first"].TaskId + "/task.json", true);
            string sliceDirectory = Path.GetDirectoryName(slicePath)!;
            var slice = TaskFiles.ReadTask(workspace, slicePath);
            ContextBundle.Build(workspace, slice, sliceDirectory);
            var plan = ToolRunner.Plan(workspace, slice, sliceDirectory, "probe");
            await ToolRunner.RunAsync(workspace, slice, sliceDirectory, plan, CancellationToken.None);
            var handoff = Run("ticket-handoff", "first").Handoff!;
            Assert.That(handoff.Status, Is.EqualTo("ready-for-review"));
            Assert.That(File.Exists(workspace.Resolve(handoff.Report)), Is.True);
            Assert.Throws<InvalidOperationException>(() => Run("ticket-start", "next"));

            string trackerPath = workspace.Resolve("artifacts/tracker.json");
            TaskFiles.Save(trackerPath, new[] { new { url = first.ExternalRef, title = "Fixture issue", state = "CLOSED" } });
            string trackerHash = Workspace.HashFile(trackerPath);
            string diff = System.Text.Json.JsonSerializer.Serialize(Run("board-tracker", "").View);
            Assert.That(diff, Does.Contain("review-state-difference").And.Contain("unlinked"));
            Assert.That(Workspace.HashFile(trackerPath), Is.EqualTo(trackerHash));

            Evaluation.Review(sliceDirectory, Evaluation.Evaluate(workspace, slice, sliceDirectory), "fixture reviewer", "accept", "Synthetic review fixture");
            Assert.That(Run("ticket-handoff", "first").Handoff!.Status, Is.EqualTo("accepted"));
            Assert.That(System.Text.Json.JsonSerializer.Serialize(Run("board-tracker", "").View), Does.Contain("aligned"));
            Run("ticket-start", "next");
        }

        [Test]
        public async Task TicketCollectRejectsBaselineMismatchAndOverlappingVerifiedWorktrees()
        {
            const string specPath = "artifacts/ticket-spec.json";
            const string sourcePath = "work/source.md";
            var spec = new BoardSpec
            {
                Id = "collection",
                Version = 1,
                Brief = "README.md",
                DecisionSource = "Synthetic test specification",
                Tickets = new[]
                {
                    new TicketSpec { Id = "first", Owner = "Fixture owner", Scope = task },
                    new TicketSpec { Id = "second", Owner = "Fixture owner", Scope = TaskFiles.Load<TaskSpec>(workspace.Resolve("template.json")) }
                }
            };
            TaskFiles.Save(workspace.Resolve(specPath), spec);
            var board = TicketBoard.Import(workspace, specPath);
            var workerRoots = new List<string>();
            string originalWorktrees = Git("worktree", "list", "--porcelain");

            string TicketFile(string id, string name) => $"artifacts/agent/tasks/{board.State[id].TaskId}/{name}";
            TicketResult Run(string command, string id, string workerRoot = null) =>
                TicketBoard.Execute(workspace, command, spec.Id, option => option switch
                {
                    "ticket" => id,
                    "worktree" => workerRoot,
                    _ => throw new ArgumentException(option)
                });

            async Task<Workspace> PrepareWorker(string id, string contents)
            {
                Run("ticket-start", id);
                string workerRoot = workspace.Resolve("artifacts/worktrees/" + id);
                Git("worktree", "add", "--detach", workerRoot, "HEAD");
                workerRoots.Add(workerRoot);
                var worker = new Workspace(workerRoot);
                // The original baseline includes the fixture's untracked template.
                File.Copy(workspace.Resolve("template.json", true), worker.Resolve("template.json"));
                string taskPath = TicketFile(id, "task.json");
                string workerDirectory = Path.GetDirectoryName(worker.Resolve(taskPath))!;
                Run("ticket-prepare", id, workerRoot);
                Run("ticket-prepare", id, workerRoot);

                File.WriteAllText(worker.Resolve(sourcePath), contents);
                var workerTask = TaskFiles.ReadTask(worker, taskPath);
                ContextBundle.Build(worker, workerTask, workerDirectory);
                var plan = ToolRunner.Plan(worker, workerTask, workerDirectory, "probe");
                var run = await ToolRunner.RunAsync(worker, workerTask, workerDirectory, plan, CancellationToken.None);
                Assert.That(run.Status, Is.EqualTo("passed"), id);
                var verified = Evaluation.Evaluate(worker, workerTask, workerDirectory);
                Assert.That(verified.Status, Is.EqualTo("ready-for-review"), id);
                Assert.That(verified.Changes.Select(change => change.Path), Is.EqualTo(new[] { sourcePath }), id);
                return worker;
            }

            try
            {
                var first = await PrepareWorker("first", "first worker edit");
                var second = await PrepareWorker("second", "second worker edit");
                string mainSource = workspace.Resolve(sourcePath, true);
                File.WriteAllText(mainSource, "staged main edit");
                Git("add", "--", sourcePath);
                File.WriteAllText(mainSource, "unstaged main edit");
                string untracked = workspace.Resolve("template.json", true);
                string untrackedHash = Workspace.HashFile(untracked);
                string originalHead = workspace.Head();
                string originalStatus = Git("status", "--porcelain=v1", "--untracked-files=all");
                string originalIndex = Git("show", ":" + sourcePath);

                string baselinePath = first.Resolve(TicketFile("first", "baseline.json"), true);
                byte[] originalBaseline = File.ReadAllBytes(baselinePath);
                TaskFiles.Save(baselinePath, first.CaptureBaseline());
                Assert.That(() => Run("ticket-prepare", "first", first.Root),
                    Throws.TypeOf<InvalidOperationException>().With.Message.Contains("different task package"));
                Assert.That(() => Run("ticket-collect", "first", first.Root),
                    Throws.TypeOf<InvalidOperationException>().With.Message.Contains("baseline differs"));
                File.WriteAllBytes(baselinePath, originalBaseline);

                var collected = Run("ticket-collect", "first", first.Root).Handoff!;
                Assert.That(collected.Status, Is.EqualTo("ready-for-review"));
                var overlap = Run("ticket-collect", "second", second.Root).Handoff!;
                Assert.That(overlap.Status, Is.EqualTo("failed"));
                const string diagnosis = "Overlapping worktree delivery with first: " + sourcePath;
                string report = workspace.Resolve(overlap.Report, true);
                Assert.That(File.ReadAllText(report), Does.Contain(diagnosis));
                var evaluation = TaskFiles.Load<EvaluationResult>(Path.Combine(Path.GetDirectoryName(report)!, "evaluation.json"));
                Assert.That(evaluation.ChecksPassed, Is.False);
                Assert.That(evaluation.Failures, Is.EqualTo(new[] { diagnosis }));

                Assert.That(File.ReadAllText(mainSource), Is.EqualTo("unstaged main edit"));
                Assert.That(Workspace.HashFile(untracked), Is.EqualTo(untrackedHash));
                Assert.That(Git("show", ":" + sourcePath), Is.EqualTo(originalIndex));
                Assert.That(workspace.Head(), Is.EqualTo(originalHead));
                Assert.That(Git("status", "--porcelain=v1", "--untracked-files=all"), Is.EqualTo(originalStatus));
            }
            finally
            {
                foreach (string workerRoot in workerRoots)
                    Git("worktree", "remove", "--force", workerRoot);
                Assert.That(workerRoots.Any(Directory.Exists), Is.False);
                Assert.That(Git("worktree", "list", "--porcelain"), Is.EqualTo(originalWorktrees));
            }
        }

        [Test]
        public void TicketBoardRejectsCyclesAndPreventsPickupAfterTheBriefChanges()
        {
            var ticket = new TicketSpec { Id = "first", Owner = "Fixture owner", Scope = task, DependsOn = new[] { "first" } };
            var spec = new BoardSpec { Id = "sample", Version = 1, Brief = "README.md", DecisionSource = "Synthetic test specification", Tickets = new[] { ticket } };
            string specPath = "artifacts/ticket-spec.json";
            TaskFiles.Save(workspace.Resolve(specPath), spec);
            Assert.That(() => TicketBoard.Import(workspace, specPath), Throws.TypeOf<InvalidDataException>().With.Message.Contains("cycle"));
            ticket.DependsOn = Array.Empty<string>();
            TaskFiles.Save(workspace.Resolve(specPath), spec);
            TicketBoard.Import(workspace, specPath);
            File.WriteAllText(workspace.Resolve("README.md"), "changed specification");
            Assert.That(() => TicketBoard.Execute(workspace, "ticket-start", spec.Id, _ => ticket.Id),
                Throws.TypeOf<InvalidOperationException>().With.Message.Contains("brief changed"));
        }

        [Test]
        public void MissingChecksAndScopeViolationsCannotBeReportedAsPassed()
        {
            var missing = Evaluation.Evaluate(workspace, task, directory);
            Assert.That(missing.ChecksPassed, Is.False);
            Assert.That(missing.Failures, Has.Some.Contains("not executed"));
            File.WriteAllText(Path.Combine(root, "outside.md"), "outside scope");
            Assert.Throws<InvalidOperationException>(() => ToolRunner.Plan(workspace, task, directory, "probe"));
            var outside = Evaluation.Evaluate(workspace, task, directory);
            Assert.That(outside.Failures, Has.Some.Contains("Scope violation"));
            Assert.That(File.ReadAllText(Evaluation.Report(outside, directory)), Does.Contain("FAILED"));
        }

        [Test]
        public void ContentDraftAllowsContextBeforeTheDesignSourceAndExperienceAreKnown()
        {
            var content = new TaskSpec
            {
                Id = "content-task",
                Objective = "Add a game content slice",
                RequestType = "game-content",
                ReadPaths = new[] { "README.md" },
                WritePaths = new[] { "work" },
                AllowedTools = new[] { "probe" },
                RequiredChecks = new[] { "probe" },
                Acceptance = new[] { "A human checks the content" }
            };
            TaskFiles.Save(Path.Combine(root, "content-template.json"), content);
            var taskPath = TaskFiles.Create(workspace, "content-template.json", "content-task", null);
            var taskDirectory = Path.GetDirectoryName(workspace.Resolve(taskPath))!;
            content = TaskFiles.ReadTask(workspace, taskPath);
            ContextBundle.Build(workspace, content, taskDirectory);

            Assert.That(() => ToolRunner.Plan(workspace, content, taskDirectory, "probe"),
                Throws.TypeOf<InvalidDataException>().With.Message.Contains("designSource"));

            content.DesignSource = "Accepted content brief";
            Assert.That(() => ToolRunner.Plan(workspace, content, taskDirectory, "probe"),
                Throws.TypeOf<InvalidDataException>().With.Message.Contains("experienceScope"));
            content.ExperienceScope = "Player enters the route and understands the Boss goal";
            Assert.That(() => ToolRunner.Plan(workspace, content, taskDirectory, "probe"),
                Throws.TypeOf<InvalidDataException>().With.Message.Contains("openDesignDecisions"));
            content.OpenDesignDecisions = Array.Empty<string>();
            TaskFiles.Save(workspace.Resolve(taskPath), content);
            ContextBundle.Build(workspace, content, taskDirectory);
            Assert.DoesNotThrow(() => ToolRunner.Plan(workspace, content, taskDirectory, "probe"));
        }

        [Test]
        public void UnresolvedDesignDecisionsAllowClarificationButBlockPlanning()
        {
            var content = new TaskSpec
            {
                Id = "content-clarification",
                Objective = "Clarify a game content slice",
                RequestType = "game-content",
                DesignSource = "Developer request under clarification",
                ExperienceScope = "The player understands the purpose of the content",
                OpenDesignDecisions = new[] { "Choose the enemy roster and difficulty" },
                ReadPaths = new[] { "README.md" },
                WritePaths = new[] { "work" },
                AllowedTools = new[] { "probe" },
                RequiredChecks = new[] { "probe" },
                Acceptance = new[] { "A human checks the clarified content brief" }
            };
            TaskFiles.Save(Path.Combine(root, "content-clarification.json"), content);
            string taskPath = TaskFiles.Create(workspace, "content-clarification.json", "content-clarification", null);
            string taskDirectory = Path.GetDirectoryName(workspace.Resolve(taskPath))!;
            var task = TaskFiles.ReadTask(workspace, taskPath);
            ContextBundle.Build(workspace, task, taskDirectory);

            Assert.That(() => ToolRunner.Plan(workspace, task, taskDirectory, "probe"),
                Throws.TypeOf<InvalidOperationException>().With.Message.Contains("openDesignDecisions"));

            task.OpenDesignDecisions = Array.Empty<string>();
            TaskFiles.Save(Path.Combine(taskDirectory, "task.json"), task);
            ContextBundle.Build(workspace, task, taskDirectory);
            Assert.DoesNotThrow(() => ToolRunner.Plan(workspace, task, taskDirectory, "probe"));
        }

        [Test]
        public void CapabilityCatalogCanFilterByExecutionModeAndText()
        {
            var capabilities = CapabilityCatalog.Find(workspace, new CapabilityQuery { Mode = "background" });
            Assert.That(capabilities, Is.Not.Empty);
            Assert.That(capabilities, Has.All.Property(nameof(CapabilityDescriptor.Modes)).Contain("background"));

            var editor = CapabilityCatalog.Find(workspace, new CapabilityQuery { Query = "editor" });
            Assert.That(editor, Has.Some.Property(nameof(CapabilityDescriptor.Id)).EqualTo("unity.editor.actions"));
        }

        [Test]
        public void CapabilityCatalogRejectsDuplicateIdsAndUnknownChecks()
        {
            var path = Path.Combine(root, "agent", "capabilities.json");
            var catalog = TaskFiles.Load<CapabilityCatalogDocument>(path);
            catalog.Capabilities = new[]
            {
                catalog.Capabilities[0],
                catalog.Capabilities[0]
            };
            TaskFiles.Save(path, catalog);
            Assert.That(() => CapabilityCatalog.Read(workspace),
                Throws.TypeOf<InvalidDataException>().With.Message.Contains("unique"));

            catalog.Capabilities = new[]
            {
                new CapabilityDescriptor
                {
                    Id = "workflow.invalid-check",
                    Kind = "workflow",
                    Description = "Invalid test capability",
                    Owner = "README.md",
                    EntryPoint = "test",
                    Modes = new[] { "manual" },
                    Checks = new[] { "missing-check" }
                }
            };
            TaskFiles.Save(path, catalog);
            Assert.That(() => CapabilityCatalog.Read(workspace),
                Throws.TypeOf<InvalidDataException>().With.Message.Contains("unknown check"));
        }

        [Test]
        public void ContextBudgetsAndDriftAreExplicitAndNeverSilentlyTruncated()
        {
            File.WriteAllText(Path.Combine(root, "README.md"), new string('x', 65537));
            Assert.Throws<InvalidOperationException>(() => ContextBundle.Build(workspace, task, directory));
            Assert.Throws<InvalidOperationException>(() => ContextBundle.ReadFresh(workspace, directory));
            Assert.That(Evaluation.Evaluate(workspace, task, directory).ChecksPassed, Is.False);
        }

        [Test]
        public void NewFilesAndChangedTaskSelectionInvalidateTheContextManifest()
        {
            task.ReadPaths = new[] { "work" };
            ContextBundle.Build(workspace, task, directory);
            File.WriteAllText(Path.Combine(root, "work", "new.md"), "new context");
            Assert.Throws<InvalidOperationException>(() => ContextBundle.ReadFresh(workspace, directory, task));
            ContextBundle.Build(workspace, task, directory);
            task.ReadPaths = new[] { "README.md" };
            Assert.Throws<InvalidOperationException>(() => ContextBundle.ReadFresh(workspace, directory, task));
        }

        [Test]
        public async Task RequiredApprovalDeniesWithoutLaunchingAndCannotBeReplayed()
        {
            WriteCatalog(true);
            task.WritePaths = new[] { "work", "agent" };
            ContextBundle.Build(workspace, task, directory);
            var deniedPlan = ToolRunner.Plan(workspace, task, directory, "probe");
            var denied = await ToolRunner.RunAsync(workspace, task, directory, deniedPlan, CancellationToken.None);
            Assert.That(denied.Status, Is.EqualTo("denied"));
            Assert.That(denied.ExitCode, Is.Null);
            Assert.That(File.Exists(Path.Combine(directory, "runs", deniedPlan.Id + ".stdout.log")), Is.False);
            var plan = ToolRunner.Plan(workspace, task, directory, "probe");
            ToolRunner.RecordApproval(directory, plan, "human", "approve", "Reviewed exact command");
            Assert.That((await ToolRunner.RunAsync(workspace, task, directory, plan, CancellationToken.None)).Status, Is.EqualTo("passed"));
            Assert.ThrowsAsync<InvalidOperationException>(() => ToolRunner.RunAsync(workspace, task, directory, plan, CancellationToken.None));
        }

        [Test]
        public void ChangingWorkOrArgumentsInvalidatesPreviouslyApprovedPlan()
        {
            WriteCatalog(true);
            task.WritePaths = new[] { "work", "agent" };
            ContextBundle.Build(workspace, task, directory);
            var plan = ToolRunner.Plan(workspace, task, directory, "probe");
            ToolRunner.RecordApproval(directory, plan, "human", "approve", "Reviewed exact command");
            File.WriteAllText(Path.Combine(root, "work", "source.md"), "edited after approval");
            Assert.ThrowsAsync<InvalidOperationException>(() => ToolRunner.RunAsync(workspace, task, directory, plan, CancellationToken.None));
            plan = ToolRunner.Plan(workspace, task, directory, "probe");
            plan.Arguments = new[] { "--different-command" };
            Assert.ThrowsAsync<InvalidOperationException>(() => ToolRunner.RunAsync(workspace, task, directory, plan, CancellationToken.None));
        }

        [TestCase("deny")]
        [TestCase("expired")]
        public async Task RejectedOrExpiredApprovalCannotStartProcess(string condition)
        {
            WriteCatalog(true);
            task.WritePaths = new[] { "work", "agent" };
            ContextBundle.Build(workspace, task, directory);
            var plan = ToolRunner.Plan(workspace, task, directory, "probe");
            ToolRunner.RecordApproval(directory, plan, "human", condition == "deny" ? "deny" : "approve", "Explicit decision");
            if (condition == "expired")
            {
                string path = Path.Combine(directory, "plans", plan.Id + ".approval.json");
                var approval = TaskFiles.Load<Approval>(path); approval.ExpiresUtc = DateTimeOffset.UtcNow.AddMinutes(-1);
                TaskFiles.Save(path, approval);
            }
            Assert.That((await ToolRunner.RunAsync(workspace, task, directory, plan, CancellationToken.None)).Status, Is.EqualTo("denied"));
        }

        [Test]
        public async Task FailedProcessAndModifiedEvidenceCannotPassEvaluation()
        {
            WriteCatalog(false, "dotnet", new[] { "--this-command-does-not-exist" });
            task.WritePaths = new[] { "work", "agent" };
            ContextBundle.Build(workspace, task, directory);
            var plan = ToolRunner.Plan(workspace, task, directory, "probe");
            var result = await ToolRunner.RunAsync(workspace, task, directory, plan, CancellationToken.None);
            Assert.That(result.Status, Is.EqualTo("failed"));
            Assert.That(result.ExitCode, Is.Not.Zero);
            Assert.That(Evaluation.Evaluate(workspace, task, directory).ChecksPassed, Is.False);
            WriteCatalog(false);
            plan = ToolRunner.Plan(workspace, task, directory, "probe");
            await ToolRunner.RunAsync(workspace, task, directory, plan, CancellationToken.None);
            File.AppendAllText(Path.Combine(directory, "runs", plan.Id + ".stdout.log"), "tampered");
            Assert.That(Evaluation.Evaluate(workspace, task, directory).Failures, Has.Some.Contains("log changed"));
        }

        [TestCase(false)]
        [TestCase(true)]
        public async Task TimeoutAndCancellationLeaveDistinctFailedEvidence(bool cancel)
        {
            WriteCatalog(false, "$powershell", new[] { "-NoProfile", "-Command", "Start-Sleep -Seconds 20" }, cancel ? 30 : 1);
            task.WritePaths = new[] { "work", "agent" };
            ContextBundle.Build(workspace, task, directory);
            var plan = ToolRunner.Plan(workspace, task, directory, "probe");
            using var cancellation = new CancellationTokenSource();
            if (cancel) cancellation.CancelAfter(TimeSpan.FromSeconds(1));
            var result = await ToolRunner.RunAsync(workspace, task, directory, plan, cancellation.Token);
            Assert.That(result.Status, Is.EqualTo(cancel ? "cancelled" : "timed-out"));
            Assert.That(result.DurationSeconds, Is.LessThan(15));
            Assert.That(result.ExitCode, Is.Null);
            Assert.That(Evaluation.Evaluate(workspace, task, directory).ChecksPassed, Is.False);
        }

        private void WriteCatalog(bool approval, string executable = "dotnet", string[] arguments = null, int seconds = 30)
        {
            TaskFiles.Save(Path.Combine(root, "agent", "tools.json"), new ToolCatalog
            {
                Tools = new[] {
                new ToolRecipe { Id = "probe", Executable = executable, Arguments = arguments ?? new[] { "--version" },
                    TimeoutSeconds = seconds, RequiresApproval = approval } }
            });
        }

        private void WriteCapabilities()
        {
            TaskFiles.Save(Path.Combine(root, "agent", "capabilities.json"), new CapabilityCatalogDocument
            {
                Capabilities = new[]
                {
                    new CapabilityDescriptor
                    {
                        Id = "workflow.probe",
                        Kind = "workflow",
                        Description = "Synthetic capability for the AgentKit fixture.",
                        Owner = "README.md",
                        EntryPoint = "probe",
                        Modes = new[] { "background", "manual" },
                        Checks = new[] { "probe" }
                    },
                    new CapabilityDescriptor
                    {
                        Id = "unity.editor.actions",
                        Kind = "editor",
                        Description = "Synthetic Unity editor capability for the AgentKit fixture.",
                        Owner = "README.md",
                        EntryPoint = "probe",
                        Modes = new[] { "background" },
                        Checks = new[] { "probe" }
                    }
                }
            });
        }

        private string Git(params string[] arguments)
        {
            var start = new ProcessStartInfo("git") { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            foreach (string argument in arguments) start.ArgumentList.Add(argument);
            using var process = Process.Start(start);
            var output = process.StandardOutput.ReadToEndAsync(); var errors = process.StandardError.ReadToEndAsync();
            process.WaitForExit();
            if (process.ExitCode != 0) throw new InvalidOperationException(errors.GetAwaiter().GetResult());
            return output.GetAwaiter().GetResult();
        }
    }
}
