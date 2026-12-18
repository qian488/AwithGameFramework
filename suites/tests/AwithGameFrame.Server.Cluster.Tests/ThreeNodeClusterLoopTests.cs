using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Server.Cluster.Battle;
using AwithGameFrame.Server.Cluster.Gateway;
using AwithGameFrame.Server.Cluster.Logic;
using AwithGameFrame.Server.Cluster.Presence;
using AwithGameFrame.Server.Cluster.Topology;
using AwithGameFrame.Simulation;
using NUnit.Framework;

namespace AwithGameFrame.Server.Cluster.Tests
{
    [TestFixture]
    public sealed class ThreeNodeClusterLoopTests
    {
        private sealed class PlayerProfile
        {
            public string PlayerId { get; set; }
            public int Rating { get; set; }
            public int Wins { get; set; }

            public PlayerProfile Clone()
            {
                return new PlayerProfile
                {
                    PlayerId = PlayerId,
                    Rating = Rating,
                    Wins = Wins
                };
            }
        }

        private struct DuelFighter
        {
            public int Seat;
            public int Health;
            public int PendingAttack;
        }

        private sealed class DuelFighterCodec : ISimulationComponentCodec<DuelFighter>
        {
            public string TypeKey => "fighter";

            public void Write(BinaryWriter writer, in DuelFighter component)
            {
                writer.Write(component.Seat);
                writer.Write(component.Health);
                writer.Write(component.PendingAttack);
            }

            public DuelFighter Read(BinaryReader reader)
            {
                return new DuelFighter
                {
                    Seat = reader.ReadInt32(),
                    Health = reader.ReadInt32(),
                    PendingAttack = reader.ReadInt32()
                };
            }
        }

        private sealed class DuelResolveSystem : ISimulationSystem
        {
            public string Name => "DuelResolve";
            public SimulationPhase Phase => SimulationPhase.Logic;
            public int Order => 0;

            public void Step(SimulationWorld world, SimulationCommandBuffer commands)
            {
                SparseSet<DuelFighter> fighters = world.Pool<DuelFighter>();
                if (fighters.Count < 2)
                {
                    return;
                }

                for (int i = 0; i < fighters.Count; i++)
                {
                    ref DuelFighter attacker = ref fighters.GetValueRefAt(i);
                    if (attacker.PendingAttack <= 0)
                    {
                        continue;
                    }

                    int damage = attacker.PendingAttack;
                    attacker.PendingAttack = 0;
                    int targetIndex = (i + 1) % fighters.Count;
                    ref DuelFighter defender = ref fighters.GetValueRefAt(targetIndex);
                    defender.Health = Math.Max(0, defender.Health - damage);
                }
            }
        }

        private sealed class StaticTokenAuth : IGatewayAuthenticator
        {
            private readonly Dictionary<string, GatewayIdentity> map;

            public StaticTokenAuth(Dictionary<string, GatewayIdentity> map)
            {
                this.map = map;
            }

            public Task<GatewayIdentity> AuthenticateAsync(string authToken, CancellationToken cancellationToken = default)
            {
                map.TryGetValue(authToken ?? string.Empty, out GatewayIdentity identity);
                return Task.FromResult(identity);
            }
        }

        private sealed class InProcessPushSink : IPushTransport
        {
            public List<(string GatewayNodeId, TargetedPushEnvelope Envelope)> Messages { get; } = new();

            public Task<bool> DeliverAsync(
                PlayerSessionRoute route,
                TargetedPushEnvelope envelope,
                CancellationToken cancellationToken = default)
            {
                Messages.Add((route.GatewayNodeId, envelope));
                return Task.FromResult(true);
            }
        }

        private sealed class InProcessLogicInvoker : IClusterNodeInvoker
        {
            private readonly Func<ClusterNodeDescriptor, GatewayIdentity, GatewayRequest, CancellationToken, Task<GatewayResponse>> handler;

            public InProcessLogicInvoker(Func<ClusterNodeDescriptor, GatewayIdentity, GatewayRequest, CancellationToken, Task<GatewayResponse>> handler)
            {
                this.handler = handler;
            }

            public Task<GatewayResponse> InvokeAsync(
                ClusterNodeDescriptor targetNode,
                GatewayIdentity identity,
                GatewayRequest request,
                CancellationToken cancellationToken = default)
            {
                return handler(targetNode, identity, request, cancellationToken);
            }
        }

        [Test]
        public async Task EndToEnd_GatewayLogicPresenceBattle_WithDeterministicSimulation_CompletesAndSettlesIdempotently()
        {
            DateTimeOffset now = new DateTimeOffset(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);
            byte[] clusterSecret = Encoding.UTF8.GetBytes("awith-cluster-signing-secret-2026!");

            // Shared cluster infrastructure abstractions (replaceable with Redis/Consul/YARP in production).
            var registry = new InMemoryClusterRegistry(TimeSpan.FromSeconds(30));
            var lockProvider = new InMemoryDistributedLockProvider();
            var playerStore = new InMemoryHotColdPlayerStore<PlayerProfile>(
                id => new PlayerProfile { PlayerId = id, Rating = 1000, Wins = 0 },
                p => p.Clone());
            var playerPipeline = new PlayerCommandPipeline<PlayerProfile>(lockProvider, playerStore);
            var settlementLedger = new InMemorySettlementLedger();
            var presence = new InMemoryPresenceDirectory();
            var pushSink = new InProcessPushSink();
            var pushDispatcher = new TargetedPushDispatcher(presence, pushSink);

            // Register Gateway, Logic, and 2 BattleNodes.
            await registry.RegisterAsync(new ClusterNodeDescriptor("gw-1", ClusterNodeRole.Gateway, "http://gw-1", 1000, 2, now, now));
            await registry.RegisterAsync(new ClusterNodeDescriptor("logic-1", ClusterNodeRole.Logic, "http://logic-1", 500, 1, now, now));

            await using var battleNodeA = new BattleNodeCoordinator(
                "battle-a", "ws://battle-a:7001", capacity: 10, clusterSecret, registry, settlementLedger, shardCount: 2, tickRate: 60);
            await using var battleNodeB = new BattleNodeCoordinator(
                "battle-b", "ws://battle-b:7002", capacity: 10, clusterSecret, registry, settlementLedger, shardCount: 2, tickRate: 60);
            await battleNodeA.StartAsync(now);
            await battleNodeB.StartAsync(now);

            // Simulate battle-a already having higher load so Logic picks battle-b.
            await registry.HeartbeatAsync("battle-a", currentLoad: 5, utcNow: now);

            var battleNodes = new Dictionary<string, BattleNodeCoordinator>(StringComparer.Ordinal)
            {
                [battleNodeA.NodeId] = battleNodeA,
                [battleNodeB.NodeId] = battleNodeB
            };

            // Bind both players online on gw-1.
            await presence.BindAsync(new PlayerSessionRoute("p1", "gw-1", "conn-p1", now));
            await presence.BindAsync(new PlayerSessionRoute("p2", "gw-1", "conn-p2", now));

            string issuedTokenP1 = null;
            string issuedTokenP2 = null;
            BattleRoomAllocation allocatedRoom = null;
            EntityId p1Entity = EntityId.None;
            EntityId p2Entity = EntityId.None;

            // Logic node request handler invoked via GatewayRouter.
            var logicInvoker = new InProcessLogicInvoker(async (logicNode, identity, request, ct) =>
            {
                if (!string.Equals(request.Route, "/logic/match/create", StringComparison.Ordinal))
                {
                    return new GatewayResponse(GatewayStatusCode.NotFound, targetNodeId: logicNode.NodeId);
                }

                string opponentId = request.Payload;
                string roomId = "room-duel-001";

                // Acquire requester player lock via PlayerCommandPipeline before allocating room.
                await playerPipeline.ExecuteAsync(identity.PlayerId, async (profile, _) =>
                {
                    ClusterNodeDescriptor selectedBattle = await registry.SelectLeastLoadedAsync(ClusterNodeRole.Battle, now, ct);
                    Assert.That(selectedBattle, Is.Not.Null);
                    BattleNodeCoordinator coordinator = battleNodes[selectedBattle.NodeId];

                    allocatedRoom = await coordinator.AllocateRoomAsync(roomId, host =>
                    {
                        var world = new SimulationWorld(stepMilliseconds: 16, seed: 20261218UL);
                        world.RegisterComponentCodec(new DuelFighterCodec());
                        world.AddSystem(new DuelResolveSystem());

                        p1Entity = world.CreateEntity();
                        world.Set(p1Entity, new DuelFighter { Seat = 0, Health = 100, PendingAttack = 0 });
                        p2Entity = world.CreateEntity();
                        world.Set(p2Entity, new DuelFighter { Seat = 1, Health = 100, PendingAttack = 0 });

                        host.AddModule(new FixedStepSimulationModule(world));
                    }, now, ct);

                    DateTimeOffset tokenExpiry = now.AddMinutes(5);
                    issuedTokenP1 = coordinator.IssueAdmissionToken(roomId, identity.PlayerId, seat: 0, tokenExpiry);
                    issuedTokenP2 = coordinator.IssueAdmissionToken(roomId, opponentId, seat: 1, tokenExpiry);

                    await presence.SetActiveRoomAsync(identity.PlayerId, roomId, now, ct);
                    await presence.SetActiveRoomAsync(opponentId, roomId, now, ct);
                    await pushDispatcher.SendAsync(identity.PlayerId, "match.ready", $"{allocatedRoom.BattleNodeId}|{roomId}", now, ct);
                    await pushDispatcher.SendAsync(opponentId, "match.ready", $"{allocatedRoom.BattleNodeId}|{roomId}", now, ct);

                    return profile.Rating;
                }, now, ct);

                return new GatewayResponse(GatewayStatusCode.Ok, payload: allocatedRoom.RoomId, targetNodeId: logicNode.NodeId);
            });

            var gateway = new GatewayRouter(
                registry,
                new StaticTokenAuth(new Dictionary<string, GatewayIdentity>(StringComparer.Ordinal)
                {
                    ["bearer-p1"] = new GatewayIdentity("p1", "sess-p1")
                }),
                new TokenBucketRateLimiter(capacity: 10, refillTokensPerSecond: 5),
                logicInvoker);
            gateway.RegisterRoute("/logic/", ClusterNodeRole.Logic);

            // Step 1: Client creates match through Gateway -> Logic -> Presence/Push -> BattleNode.
            GatewayResponse createResp = await gateway.HandleAsync(
                new GatewayRequest("req-1", "/logic/match/create", "bearer-p1", payload: "p2", clientKey: "127.0.0.1"),
                now);

            Assert.That(createResp.IsSuccess, Is.True);
            Assert.That(createResp.TargetNodeId, Is.EqualTo("logic-1"));
            Assert.That(allocatedRoom, Is.Not.Null);
            Assert.That(allocatedRoom.BattleNodeId, Is.EqualTo("battle-b"), "Least-loaded battle node must be selected.");
            Assert.That(pushSink.Messages.Count, Is.EqualTo(2));
            Assert.That(pushSink.Messages[0].Envelope.Topic, Is.EqualTo("match.ready"));

            // Step 2: Battle node admission token verification (target accepts, wrong node rejects).
            Assert.That(battleNodeB.TryVerifyAdmission(issuedTokenP1, now.AddSeconds(1), out ClusterAdmissionClaim claimP1), Is.True);
            Assert.That(claimP1.PlayerId, Is.EqualTo("p1"));
            Assert.That(claimP1.Seat, Is.EqualTo(0));
            Assert.That(battleNodeA.TryVerifyAdmission(issuedTokenP1, now.AddSeconds(1), out _), Is.False, "Wrong battle node must reject admission token.");
            Assert.That(battleNodeB.TryVerifyAdmission(issuedTokenP2, now.AddSeconds(1), out ClusterAdmissionClaim claimP2), Is.True);
            Assert.That(claimP2.Seat, Is.EqualTo(1));

            // Step 3: Dispatch deterministic combat commands onto the authoritative room shard.
            await battleNodeB.DispatchToRoomAsync(allocatedRoom.RoomId, host =>
            {
                SimulationWorld world = host.Services.Get<SimulationWorld>();
                ref DuelFighter p1 = ref world.GetRef<DuelFighter>(p1Entity);
                p1.PendingAttack = 100;
            });

            // Wait for fixed-step shard loop to execute the combat resolution step.
            int defenderHealth = 100;
            string finalHash = null;
            for (int wait = 0; wait < 40 && defenderHealth > 0; wait++)
            {
                await Task.Delay(15);
                await battleNodeB.DispatchToRoomAsync(allocatedRoom.RoomId, host =>
                {
                    SimulationWorld world = host.Services.Get<SimulationWorld>();
                    defenderHealth = world.GetRef<DuelFighter>(p2Entity).Health;
                    if (defenderHealth == 0)
                    {
                        finalHash = world.ComputeStateHash();
                    }
                });
            }

            Assert.That(defenderHealth, Is.EqualTo(0), "Authoritative sharded SimulationWorld should resolve p1 lethal strike.");
            Assert.That(finalHash, Is.Not.Null.And.Not.Empty);

            // Step 4: Battle node submits settlement twice (simulating network retry); rewards must apply once.
            var settlement = new MatchSettlementRecord(
                matchId: "match-001",
                roomId: allocatedRoom.RoomId,
                battleNodeId: battleNodeB.NodeId,
                winnerPlayerId: "p1",
                finalStateHash: finalHash,
                settledUtc: now.AddSeconds(10),
                playerRewards: new Dictionary<string, int>(StringComparer.Ordinal)
                {
                    ["p1"] = 25,
                    ["p2"] = -15
                });

            async Task ApplySettlementAsync(MatchSettlementRecord record)
            {
                bool firstCommit = await battleNodeB.SubmitSettlementAsync(record);
                if (!firstCommit)
                {
                    return;
                }

                foreach (KeyValuePair<string, int> reward in record.PlayerRewards)
                {
                    await playerPipeline.ExecuteAsync(reward.Key, (profile, _) =>
                    {
                        profile.Rating += reward.Value;
                        if (string.Equals(reward.Key, record.WinnerPlayerId, StringComparison.Ordinal))
                        {
                            profile.Wins++;
                        }

                        return Task.FromResult(profile.Rating);
                    }, now.AddSeconds(11));
                }
            }

            await ApplySettlementAsync(settlement);
            await ApplySettlementAsync(settlement); // Duplicate retry must be idempotent.

            PlayerProfile p1After = await playerStore.LoadAsync("p1");
            PlayerProfile p2After = await playerStore.LoadAsync("p2");
            Assert.That(p1After.Rating, Is.EqualTo(1025));
            Assert.That(p1After.Wins, Is.EqualTo(1));
            Assert.That(p2After.Rating, Is.EqualTo(985));

            // Conflicting hash for the same matchId must throw.
            var tampered = new MatchSettlementRecord(
                "match-001", allocatedRoom.RoomId, battleNodeB.NodeId, "p2", "0000tamperedhash", now.AddSeconds(12), null);
            Assert.ThrowsAsync<InvalidOperationException>(() => battleNodeB.SubmitSettlementAsync(tampered));

            // Step 5: Close room and confirm cluster registry load drops back to 0.
            Assert.That(await battleNodeB.CloseRoomAsync(allocatedRoom.RoomId, now.AddSeconds(15)), Is.True);
            IReadOnlyList<ClusterNodeDescriptor> battleHealth = await registry.GetHealthyNodesAsync(ClusterNodeRole.Battle, now.AddSeconds(16));
            ClusterNodeDescriptor bDescriptor = battleHealth[0].NodeId == "battle-b" ? battleHealth[0] : battleHealth[1];
            Assert.That(bDescriptor.CurrentLoad, Is.EqualTo(0));
        }
    }
}
