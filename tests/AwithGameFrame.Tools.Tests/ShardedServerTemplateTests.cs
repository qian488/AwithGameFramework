using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Core.Hosting;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;
using NUnit.Framework;

namespace AwithGameFrame.Tests
{
    public sealed class ShardedServerTemplateTests
    {
        private sealed class CountingModule : GameModule
        {
            private readonly bool shouldFault;
            private int ticks;

            public CountingModule(string id, bool shouldFault = false)
            {
                Id = id;
                this.shouldFault = shouldFault;
            }

            public override string Id { get; }
            public int Ticks => Volatile.Read(ref ticks);

            public override void Tick(GameContext context, double deltaSeconds)
            {
                Interlocked.Increment(ref ticks);
                if (shouldFault)
                {
                    throw new InvalidOperationException("Simulated room tick failure.");
                }
            }
        }

        [Test]
        public async Task ShardedServerTemplateCompilesAndIsolatesFaultingRoomsAndVerifiesAdmissionTokens()
        {
            Assembly compiled = CompileServerTemplateAssembly();

            // 1. Verify RoomAdmissionToken signing, expiry, and tamper rejection.
            Type tokenType = compiled.GetType("SampleGame.Server.RoomAdmissionToken", throwOnError: true);
            MethodInfo issue = tokenType.GetMethod("Issue", BindingFlags.Public | BindingFlags.Static);
            MethodInfo tryVerify = tokenType.GetMethod("TryVerify", BindingFlags.Public | BindingFlags.Static);
            Assert.That(issue, Is.Not.Null);
            Assert.That(tryVerify, Is.Not.Null);

            byte[] secret = Encoding.UTF8.GetBytes("0123456789abcdef0123456789abcdef");
            DateTimeOffset now = new DateTimeOffset(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);
            string token = (string)issue.Invoke(null, new object[] { "room-alpha", "player-7", 1, now.AddMinutes(5), secret });

            object[] okArgs = { token, secret, now.AddMinutes(1), null };
            bool verified = (bool)tryVerify.Invoke(null, okArgs);
            Assert.That(verified, Is.True);
            object claim = okArgs[3];
            Assert.That(claim.GetType().GetProperty("RoomId").GetValue(claim), Is.EqualTo("room-alpha"));
            Assert.That(claim.GetType().GetProperty("PlayerId").GetValue(claim), Is.EqualTo("player-7"));
            Assert.That(claim.GetType().GetProperty("Seat").GetValue(claim), Is.EqualTo(1));

            object[] expiredArgs = { token, secret, now.AddMinutes(6), null };
            Assert.That((bool)tryVerify.Invoke(null, expiredArgs), Is.False);

            string tampered = string.Concat(token.AsSpan(0, token.Length - 2), token.EndsWith("AA", StringComparison.Ordinal) ? "BB" : "AA");
            object[] tamperedArgs = { tampered, secret, now.AddMinutes(1), null };
            Assert.That((bool)tryVerify.Invoke(null, tamperedArgs), Is.False);

            // 2. Verify ShardedGameHostPool routing, lock-free room ticks, and single-room fault eviction.
            Type poolType = compiled.GetType("SampleGame.Server.ShardedGameHostPool", throwOnError: true);
            object pool = Activator.CreateInstance(poolType, new object[] { 2, 60, 64, 2, null });
            var evicted = new ConcurrentQueue<(string RoomId, string Reason)>();
            EventInfo evictedEvent = poolType.GetEvent("RoomEvicted");
            evictedEvent.AddEventHandler(pool, new Action<string, string, Exception>((roomId, reason, _) => evicted.Enqueue((roomId, reason))));

            MethodInfo getShardIndex = poolType.GetMethod("GetShardIndex");
            MethodInfo createRoomAsync = poolType.GetMethod("CreateRoomAsync");
            MethodInfo enqueueAsync = poolType.GetMethod("EnqueueAsync");
            MethodInfo removeRoomAsync = poolType.GetMethod("RemoveRoomAsync");
            PropertyInfo activeRoomCount = poolType.GetProperty("ActiveRoomCount");

            try
            {
                int shardA1 = (int)getShardIndex.Invoke(pool, new object[] { "room-healthy" });
                int shardA2 = (int)getShardIndex.Invoke(pool, new object[] { "room-healthy" });
                Assert.That(shardA1, Is.EqualTo(shardA2));

                var healthyModule = new CountingModule("healthy");
                var faultyModule = new CountingModule("faulty", shouldFault: true);

                int createdHealthyShard = await (Task<int>)createRoomAsync.Invoke(
                    pool,
                    new object[] { "room-healthy", new Action<GameHost>(h => h.AddModule(healthyModule)), CancellationToken.None });
                Assert.That(createdHealthyShard, Is.EqualTo(shardA1));

                await (Task<int>)createRoomAsync.Invoke(
                    pool,
                    new object[] { "room-faulty", new Action<GameHost>(h => h.AddModule(faultyModule)), CancellationToken.None });

                // Queue a command directly onto the owning shard thread of room-healthy.
                bool ranOnShard = false;
                await (Task)enqueueAsync.Invoke(
                    pool,
                    new object[] { "room-healthy", new Action<GameHost>(_ => ranOnShard = true), CancellationToken.None });
                Assert.That(ranOnShard, Is.True);

                // Wait for the faulting room to trip its 2-fault breaker while healthy room keeps ticking.
                DateTime deadline = DateTime.UtcNow.AddSeconds(5);
                while (DateTime.UtcNow < deadline && (evicted.IsEmpty || healthyModule.Ticks < 5))
                {
                    await Task.Delay(20);
                }

                Assert.Multiple(() =>
                {
                    Assert.That(evicted.TryDequeue(out var ev), Is.True);
                    Assert.That(ev.RoomId, Is.EqualTo("room-faulty"));
                    Assert.That(ev.Reason, Is.EqualTo("consecutive_tick_faults"));
                    Assert.That(healthyModule.Ticks, Is.GreaterThanOrEqualTo(5));
                    Assert.That((int)activeRoomCount.GetValue(pool), Is.EqualTo(1));
                });

                bool removed = await (Task<bool>)removeRoomAsync.Invoke(pool, new object[] { "room-healthy" });
                Assert.That(removed, Is.True);
                Assert.That((int)activeRoomCount.GetValue(pool), Is.Zero);
            }
            finally
            {
                await ((IAsyncDisposable)pool).DisposeAsync();
            }
        }

        private static Assembly CompileServerTemplateAssembly()
        {
            string repoRoot = LocateRepositoryRoot();
            string runtimeDir = Path.Combine(repoRoot, "templates", "game-workspace", "server", "__GAME__.Server", "Runtime");
            string[] fileNames =
            {
                "HostSynchronizationContext.cs",
                "ShardedGameHostPool.cs",
                "RoomAdmissionToken.cs"
            };

            var parseOptions = new CSharpParseOptions(LanguageVersion.CSharp9);
            var trees = new List<SyntaxTree>();
            foreach (string fileName in fileNames)
            {
                string fullPath = Path.Combine(runtimeDir, fileName);
                string source = File.ReadAllText(fullPath).Replace("__GAME__", "SampleGame");
                trees.Add(CSharpSyntaxTree.ParseText(source, parseOptions, fullPath));
            }

            var references = new List<MetadataReference>();
            string trusted = (string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES");
            foreach (string path in trusted.Split(Path.PathSeparator))
            {
                if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                {
                    references.Add(MetadataReference.CreateFromFile(path));
                }
            }

            references.Add(MetadataReference.CreateFromFile(typeof(GameHost).Assembly.Location));

            CSharpCompilation compilation = CSharpCompilation.Create(
                "SampleGame.Server.TemplateTest",
                trees,
                references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

            using var stream = new MemoryStream();
            EmitResult emit = compilation.Emit(stream);
            if (!emit.Success)
            {
                string diagnostics = string.Join(Environment.NewLine, emit.Diagnostics.Select(d => d.ToString()));
                Assert.Fail("Server template compilation failed:" + Environment.NewLine + diagnostics);
            }

            return Assembly.Load(stream.ToArray());
        }

        private static string LocateRepositoryRoot()
        {
            DirectoryInfo current = new DirectoryInfo(AppContext.BaseDirectory);
            while (current != null)
            {
                if (File.Exists(Path.Combine(current.FullName, "AwithGameFrame.sln")))
                {
                    return current.FullName;
                }

                current = current.Parent;
            }

            throw new DirectoryNotFoundException("Could not locate repository root containing AwithGameFrame.sln.");
        }
    }
}
