using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Core.Hosting;
using AwithGameFrame.Server.Cluster.Battle;
using AwithGameFrame.Server.Cluster.Gateway;
using AwithGameFrame.Server.Cluster.Logic;
using AwithGameFrame.Server.Cluster.Presence;
using AwithGameFrame.Server.Cluster.Topology;
using NUnit.Framework;

namespace AwithGameFrame.Server.Cluster.Tests
{
    [TestFixture]
    public sealed class ClusterPrimitivesTests
    {
        private sealed class PlayerAccount
        {
            public string PlayerId { get; set; }
            public int Gold { get; set; }
            public int MatchesPlayed { get; set; }

            public PlayerAccount Clone()
            {
                return new PlayerAccount
                {
                    PlayerId = PlayerId,
                    Gold = Gold,
                    MatchesPlayed = MatchesPlayed
                };
            }
        }

        private sealed class DictionaryAuthenticator : IGatewayAuthenticator
        {
            private readonly Dictionary<string, GatewayIdentity> tokens;

            public DictionaryAuthenticator(Dictionary<string, GatewayIdentity> tokens)
            {
                this.tokens = tokens;
            }

            public Task<GatewayIdentity> AuthenticateAsync(string authToken, CancellationToken cancellationToken = default)
            {
                tokens.TryGetValue(authToken ?? string.Empty, out GatewayIdentity identity);
                return Task.FromResult(identity);
            }
        }

        private sealed class EchoInvoker : IClusterNodeInvoker
        {
            public Task<GatewayResponse> InvokeAsync(
                ClusterNodeDescriptor targetNode,
                GatewayIdentity identity,
                GatewayRequest request,
                CancellationToken cancellationToken = default)
            {
                return Task.FromResult(new GatewayResponse(
                    GatewayStatusCode.Ok,
                    payload: $"{identity.PlayerId}->{targetNode.NodeId}:{request.Route}",
                    targetNodeId: targetNode.NodeId));
            }
        }

        private sealed class RecordingPushTransport : IPushTransport
        {
            public List<(PlayerSessionRoute Route, TargetedPushEnvelope Envelope)> Delivered { get; } = new();

            public Task<bool> DeliverAsync(
                PlayerSessionRoute route,
                TargetedPushEnvelope envelope,
                CancellationToken cancellationToken = default)
            {
                Delivered.Add((route, envelope));
                return Task.FromResult(true);
            }
        }

        private sealed class FaultingTickModule : GameModule
        {
            public override string Id => "FaultingTick";

            public override void Tick(GameContext context, double deltaSeconds)
            {
                throw new InvalidOperationException("Simulated room tick crash.");
            }
        }

        private sealed class CountingTickModule : GameModule
        {
            private int ticks;
            public override string Id => "CountingTick";
            public int Ticks => Volatile.Read(ref ticks);

            public override void Tick(GameContext context, double deltaSeconds)
            {
                Interlocked.Increment(ref ticks);
            }
        }

        [Test]
        public async Task ClusterRegistry_EvictsExpiredNodes_AndSelectsLeastLoadedHealthyNode()
        {
            var registry = new InMemoryClusterRegistry(leaseDuration: TimeSpan.FromSeconds(10));
            DateTimeOffset t0 = new DateTimeOffset(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);

            await registry.RegisterAsync(new ClusterNodeDescriptor("battle-a", ClusterNodeRole.Battle, "http://b-a:9001", 10, 6, t0, t0));
            await registry.RegisterAsync(new ClusterNodeDescriptor("battle-b", ClusterNodeRole.Battle, "http://b-b:9002", 10, 2, t0, t0));

            ClusterNodeDescriptor chosen = await registry.SelectLeastLoadedAsync(ClusterNodeRole.Battle, t0.AddSeconds(2));
            Assert.That(chosen?.NodeId, Is.EqualTo("battle-b"));

            // Refresh only battle-a at t0 + 8s; at t0 + 12s battle-b lease expires.
            await registry.HeartbeatAsync("battle-a", currentLoad: 3, utcNow: t0.AddSeconds(8));
            IReadOnlyList<ClusterNodeDescriptor> healthy = await registry.GetHealthyNodesAsync(ClusterNodeRole.Battle, t0.AddSeconds(12));

            Assert.That(healthy.Count, Is.EqualTo(1));
            Assert.That(healthy[0].NodeId, Is.EqualTo("battle-a"));
            Assert.That(healthy[0].CurrentLoad, Is.EqualTo(3));
        }

        [Test]
        public async Task GatewayRouter_EnforcesAuthRateLimitRoutingAndServiceUnavailable()
        {
            DateTimeOffset t0 = new DateTimeOffset(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);
            var registry = new InMemoryClusterRegistry();
            await registry.RegisterAsync(new ClusterNodeDescriptor("logic-1", ClusterNodeRole.Logic, "http://logic-1", 100, 10, t0, t0));

            var auth = new DictionaryAuthenticator(new Dictionary<string, GatewayIdentity>(StringComparer.Ordinal)
            {
                ["tok-p1"] = new GatewayIdentity("player-1", "sess-1")
            });
            var limiter = new TokenBucketRateLimiter(capacity: 2, refillTokensPerSecond: 1.0);
            var router = new GatewayRouter(registry, auth, limiter, new EchoInvoker());
            router.RegisterRoute("/logic/", ClusterNodeRole.Logic);
            router.RegisterRoute("/battle/", ClusterNodeRole.Battle);

            GatewayResponse notFound = await router.HandleAsync(new GatewayRequest("r0", "/unknown/ping", "tok-p1"), t0);
            Assert.That(notFound.StatusCode, Is.EqualTo(GatewayStatusCode.NotFound));

            GatewayResponse unauthorized = await router.HandleAsync(new GatewayRequest("r1", "/logic/profile", "bad-tok"), t0);
            Assert.That(unauthorized.StatusCode, Is.EqualTo(GatewayStatusCode.Unauthorized));

            GatewayResponse ok1 = await router.HandleAsync(new GatewayRequest("r2", "/logic/profile", "tok-p1"), t0);
            GatewayResponse ok2 = await router.HandleAsync(new GatewayRequest("r3", "/logic/profile", "tok-p1"), t0);
            GatewayResponse throttled = await router.HandleAsync(new GatewayRequest("r4", "/logic/profile", "tok-p1"), t0);
            Assert.That(ok1.StatusCode, Is.EqualTo(GatewayStatusCode.Ok));
            Assert.That(ok2.StatusCode, Is.EqualTo(GatewayStatusCode.Ok));
            Assert.That(throttled.StatusCode, Is.EqualTo(GatewayStatusCode.TooManyRequests));

            // After 1 second refill, token allows request; no Battle node registered -> 503.
            GatewayResponse unavailable = await router.HandleAsync(new GatewayRequest("r5", "/battle/join", "tok-p1"), t0.AddSeconds(1));
            Assert.That(unavailable.StatusCode, Is.EqualTo(GatewayStatusCode.ServiceUnavailable));
        }

        [Test]
        public async Task DistributedLockAndPlayerPipeline_EnforcesFencingTokenAndHotColdConsistency()
        {
            DateTimeOffset t0 = new DateTimeOffset(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);
            var locks = new InMemoryDistributedLockProvider();
            var store = new InMemoryHotColdPlayerStore<PlayerAccount>(
                id => new PlayerAccount { PlayerId = id, Gold = 100 },
                acc => acc.Clone());

            // Acquire lock, verify mutual exclusion, then expire lease and verify stale fencing token rejection.
            IDistributedLockLease lease1 = await locks.TryAcquireAsync("player:p1", TimeSpan.FromSeconds(5), t0);
            Assert.That(lease1, Is.Not.Null);
            Assert.That(await locks.TryAcquireAsync("player:p1", TimeSpan.FromSeconds(5), t0.AddSeconds(2)), Is.Null);

            IDistributedLockLease lease2 = await locks.TryAcquireAsync("player:p1", TimeSpan.FromSeconds(5), t0.AddSeconds(6));
            Assert.That(lease2, Is.Not.Null);
            Assert.That(lease2.FencingToken, Is.GreaterThan(lease1.FencingToken));

            await store.SaveAsync("p1", new PlayerAccount { PlayerId = "p1", Gold = 250 }, lease2.FencingToken);
            Assert.ThrowsAsync<InvalidOperationException>(() =>
                store.SaveAsync("p1", new PlayerAccount { PlayerId = "p1", Gold = 999 }, lease1.FencingToken));

            // Disposing stale lease1 must NOT release lease2.
            await lease1.DisposeAsync();
            Assert.That(await locks.TryAcquireAsync("player:p1", TimeSpan.FromSeconds(5), t0.AddSeconds(7)), Is.Null);
            await lease2.DisposeAsync();

            // Hot cache hit vs eviction cold fallback.
            PlayerAccount hotRead = await store.LoadAsync("p1");
            Assert.That(hotRead.Gold, Is.EqualTo(250));
            Assert.That(store.HotCacheHits, Is.EqualTo(1));

            Assert.That(store.EvictHot("p1"), Is.True);
            PlayerAccount coldRead = await store.LoadAsync("p1");
            Assert.That(coldRead.Gold, Is.EqualTo(250));
            Assert.That(store.ColdStoreReads, Is.EqualTo(1));

            // Concurrent pipeline mutations must serialize cleanly without losing updates.
            var pipeline = new PlayerCommandPipeline<PlayerAccount>(locks, store, maxAcquireAttempts: 50, retryDelay: TimeSpan.FromMilliseconds(2));
            Task[] tasks = new Task[6];
            for (int i = 0; i < tasks.Length; i++)
            {
                tasks[i] = pipeline.ExecuteAsync("p1", async (state, _) =>
                {
                    await Task.Delay(2);
                    state.Gold += 10;
                    state.MatchesPlayed++;
                    return state.Gold;
                }, t0.AddSeconds(20));
            }

            await Task.WhenAll(tasks);
            PlayerAccount finalState = await store.LoadAsync("p1");
            Assert.That(finalState.Gold, Is.EqualTo(310));
            Assert.That(finalState.MatchesPlayed, Is.EqualTo(6));
        }

        [Test]
        public async Task PresenceAndPush_ProtectsAgainstStaleDisconnectAndDeliversMonotonicSequences()
        {
            DateTimeOffset t0 = new DateTimeOffset(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);
            var presence = new InMemoryPresenceDirectory();
            var transport = new RecordingPushTransport();
            var dispatcher = new TargetedPushDispatcher(presence, transport);

            // Offline player drops cleanly.
            Assert.That(await dispatcher.SendAsync("p1", "mail.new", "hello", t0), Is.False);
            Assert.That(dispatcher.OfflineDroppedCount, Is.EqualTo(1));

            await presence.BindAsync(new PlayerSessionRoute("p1", "gw-1", "conn-old", t0));
            // Player reconnects on gw-2 before old socket disconnect arrives.
            await presence.BindAsync(new PlayerSessionRoute("p1", "gw-2", "conn-new", t0.AddSeconds(1)));
            Assert.That(await presence.UnbindAsync("p1", "conn-old"), Is.False, "Delayed disconnect from old socket must not unbind new session.");

            Assert.That(await dispatcher.SendAsync("p1", "match.ready", "room-1", t0.AddSeconds(2)), Is.True);
            Assert.That(await dispatcher.SendAsync("p1", "match.start", "room-1", t0.AddSeconds(3)), Is.True);

            Assert.That(dispatcher.DeliveredCount, Is.EqualTo(2));
            Assert.That(transport.Delivered.Count, Is.EqualTo(2));
            Assert.That(transport.Delivered[0].Route.GatewayNodeId, Is.EqualTo("gw-2"));
            Assert.That(transport.Delivered[0].Envelope.SequenceId, Is.EqualTo(1));
            Assert.That(transport.Delivered[1].Envelope.SequenceId, Is.EqualTo(2));
        }

        [Test]
        public async Task ShardedBattleHostPool_IsolatesFaultyRoomWithoutAffectingSiblingRoom()
        {
            await using var pool = new ShardedBattleHostPool(shardCount: 1, tickRate: 60, maxConsecutiveFaults: 2);
            var evicted = new TaskCompletionSource<(string RoomId, string Reason)>(TaskCreationOptions.RunContinuationsAsynchronously);
            pool.RoomEvicted += (roomId, reason, _) => evicted.TrySetResult((roomId, reason));

            var healthyModule = new CountingTickModule();
            await pool.CreateRoomAsync("room-healthy", host => host.AddModule(healthyModule));
            await pool.CreateRoomAsync("room-faulty", host => host.AddModule(new FaultingTickModule()));

            (string RoomId, string Reason) result = await evicted.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.That(result.RoomId, Is.EqualTo("room-faulty"));
            Assert.That(result.Reason, Is.EqualTo("consecutive_tick_faults"));
            Assert.That(pool.ActiveRoomCount, Is.EqualTo(1));

            int beforeTicks = healthyModule.Ticks;
            await Task.Delay(80);
            Assert.That(healthyModule.Ticks, Is.GreaterThan(beforeTicks), "Healthy sibling room on the same shard must keep ticking.");
        }
    }
}
