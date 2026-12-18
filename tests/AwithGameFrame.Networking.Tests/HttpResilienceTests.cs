using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Runtime.Serialization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Networking;
using NUnit.Framework;

namespace AwithGameFrame.Tests
{
    public sealed class HttpResilienceTests
    {
        [DataContract]
        private sealed class EchoPayload
        {
            [DataMember(Name = "value")]
            public string Value { get; set; }
        }

        [Test]
        public async Task HttpRequestDispatcher_TracksForegroundBusyAndSerializesSequentialCalls()
        {
            var gate = new TaskCompletionSource<TransportResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
            var executionOrder = new List<string>();
            int callIndex = 0;

            var transport = new DelegateTransport(async (request, token) =>
            {
                int current = Interlocked.Increment(ref callIndex);
                executionOrder.Add("start-" + current);
                if (current == 1)
                {
                    await gate.Task.ConfigureAwait(false);
                }

                executionOrder.Add("end-" + current);
                return new TransportResponse(200, Encoding.UTF8.GetBytes("{\"status\":0,\"data\":{\"value\":\"ok-" + current + "\"}}"));
            });

            using var client = new ProtocolClient(new Uri("https://primary.example/api/"), transport, new DataContractJsonProtocolCodec());
            using var dispatcher = new HttpRequestDispatcher(client);
            var busyTransitions = new List<bool>();
            dispatcher.ForegroundBusyChanged += busyTransitions.Add;

            var endpoint = new ProtocolEndpoint<EchoPayload, EchoPayload>(HttpMethod.Post, "echo");
            Task<NetworkResult<EchoPayload>> first = dispatcher.SendAsync(endpoint, new EchoPayload { Value = "1" }, HttpCallOptions.SequentialForeground);
            Task<NetworkResult<EchoPayload>> second = dispatcher.SendAsync(endpoint, new EchoPayload { Value = "2" }, HttpCallOptions.SequentialForeground);
            Task<NetworkResult<EchoPayload>> background = dispatcher.SendAsync(endpoint, new EchoPayload { Value = "bg" }, HttpCallOptions.Background);

            await background;
            Assert.That(dispatcher.IsForegroundBusy, Is.True);
            Assert.That(dispatcher.ActiveForegroundCount, Is.EqualTo(2));

            gate.SetResult(new TransportResponse(200, Array.Empty<byte>()));
            NetworkResult<EchoPayload> firstResult = await first;
            NetworkResult<EchoPayload> secondResult = await second;

            Assert.Multiple(() =>
            {
                Assert.That(firstResult.IsSuccess, Is.True);
                Assert.That(secondResult.IsSuccess, Is.True);
                Assert.That(dispatcher.IsForegroundBusy, Is.False);
                Assert.That(dispatcher.ActiveForegroundCount, Is.Zero);
                Assert.That(busyTransitions, Is.EqualTo(new[] { true, false }));
                Assert.That(executionOrder.IndexOf("end-1"), Is.LessThan(executionOrder.IndexOf("start-3")));
            });
        }

        [Test]
        public async Task HttpRequestDispatcher_SequentialWaitCancellationReturnsCallerCancelledAndReleasesForeground()
        {
            var blocker = new TaskCompletionSource<TransportResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
            var transport = new DelegateTransport(async (_, token) =>
            {
                await blocker.Task.ConfigureAwait(false);
                return new TransportResponse(200, Encoding.UTF8.GetBytes("{\"status\":0,\"data\":{\"value\":\"done\"}}"));
            });

            using var client = new ProtocolClient(new Uri("https://primary.example/api/"), transport, new DataContractJsonProtocolCodec());
            using var dispatcher = new HttpRequestDispatcher(client);
            var endpoint = new ProtocolEndpoint<EchoPayload, EchoPayload>(HttpMethod.Post, "echo");

            Task<NetworkResult<EchoPayload>> first = dispatcher.SendAsync(endpoint, new EchoPayload { Value = "1" }, HttpCallOptions.SequentialForeground);
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            NetworkResult<EchoPayload> cancelled = await dispatcher.SendAsync(endpoint, new EchoPayload { Value = "2" }, HttpCallOptions.SequentialForeground, cts.Token);
            Assert.That(cancelled.Failure, Is.EqualTo(NetworkFailure.CallerCancelled));
            Assert.That(dispatcher.ActiveForegroundCount, Is.EqualTo(1));

            blocker.SetResult(new TransportResponse(200, Array.Empty<byte>()));
            await first;
            Assert.That(dispatcher.IsForegroundBusy, Is.False);
        }

        [Test]
        public async Task FailoverHttpTransport_TripsToBackupAfterThresholdAndRecoversPrimaryAfterCooldown()
        {
            DateTimeOffset now = new DateTimeOffset(2026, 12, 18, 8, 0, 0, TimeSpan.Zero);
            var requestedUris = new List<Uri>();
            bool primaryHealthy = false;

            var inner = new DelegateTransport((request, _) =>
            {
                requestedUris.Add(request.Uri);
                if (request.Uri.Host == "primary.example" && !primaryHealthy)
                {
                    throw new HttpRequestException("Primary unreachable.");
                }

                return Task.FromResult(new TransportResponse(200, Encoding.UTF8.GetBytes("{\"status\":0,\"data\":{\"value\":\"ok\"}}")));
            });

            var failover = new FailoverHttpTransport(
                inner,
                new[] { new Uri("https://primary.example/api/"), new Uri("https://backup.example/v2/") },
                failureThreshold: 2,
                cooldown: TimeSpan.FromSeconds(30),
                utcNow: () => now);

            var request = new TransportRequest(new Uri("https://primary.example/api/match/join?seat=1"), HttpMethod.Post);

            // First two calls fail on primary without implicit retries; second failure trips primary.
            Assert.ThrowsAsync<HttpRequestException>(() => failover.SendAsync(request, CancellationToken.None));
            Assert.That(failover.ActiveEndpointIndex, Is.EqualTo(0));

            Assert.ThrowsAsync<HttpRequestException>(() => failover.SendAsync(request, CancellationToken.None));
            Assert.That(failover.ActiveEndpointIndex, Is.EqualTo(1));
            Assert.That(failover.ActiveBaseUri, Is.EqualTo(new Uri("https://backup.example/v2/")));

            // Subsequent call routes to backup with rewritten base path and preserved query string.
            TransportResponse backupResponse = await failover.SendAsync(request, CancellationToken.None);
            Assert.That(backupResponse.StatusCode, Is.EqualTo(200));
            Assert.That(requestedUris[2].AbsoluteUri, Is.EqualTo("https://backup.example/v2/match/join?seat=1"));

            // After cooldown elapses and primary recovers, traffic automatically returns to primary.
            now = now.AddSeconds(31);
            primaryHealthy = true;
            TransportResponse recovered = await failover.SendAsync(request, CancellationToken.None);
            Assert.That(recovered.StatusCode, Is.EqualTo(200));
            Assert.That(failover.ActiveEndpointIndex, Is.EqualTo(0));
            Assert.That(requestedUris[3].AbsoluteUri, Is.EqualTo("https://primary.example/api/match/join?seat=1"));
        }

        [Test]
        public async Task FailoverHttpTransport_TripsOnServerErrorAndSupportsResetToPrimary()
        {
            var inner = new DelegateTransport((request, _) =>
            {
                int status = request.Uri.Host == "primary.example" ? 503 : 200;
                return Task.FromResult(new TransportResponse(status, Array.Empty<byte>()));
            });

            var failover = new FailoverHttpTransport(
                inner,
                new[] { new Uri("https://primary.example/api/"), new Uri("https://backup.example/api/") },
                failureThreshold: 1,
                failoverOnServerErrors: true);

            var request = new TransportRequest(new Uri("https://primary.example/api/status"), HttpMethod.Get);
            TransportResponse first = await failover.SendAsync(request, CancellationToken.None);
            Assert.That(first.StatusCode, Is.EqualTo(503));
            Assert.That(failover.ActiveEndpointIndex, Is.EqualTo(1));

            TransportResponse second = await failover.SendAsync(request, CancellationToken.None);
            Assert.That(second.StatusCode, Is.EqualTo(200));

            failover.ResetToPrimary();
            Assert.That(failover.ActiveEndpointIndex, Is.EqualTo(0));
        }

        [Test]
        public async Task HttpPushPullCoordinator_SortsDeduplicatesDrainsAndAcksMonotonically()
        {
            var feed = new ScriptedPushFeed(
                new HttpPushBatch(
                    new[]
                    {
                        new HttpPushMessage(3, "mail", new byte[] { 3 }),
                        new HttpPushMessage(1, "stale", new byte[] { 1 }),
                        new HttpPushMessage(2, "reward", new byte[] { 2 }),
                        new HttpPushMessage(2, "reward-dup", new byte[] { 2 })
                    },
                    remainingCount: 1),
                new HttpPushBatch(
                    new[]
                    {
                        new HttpPushMessage(4, "season", new byte[] { 4 })
                    },
                    remainingCount: 0));

            var deliveredIds = new List<long>();
            using var coordinator = new HttpPushPullCoordinator(
                feed,
                (message, _) =>
                {
                    deliveredIds.Add(message.Id);
                    return Task.CompletedTask;
                },
                initialProcessedId: 1);

            HttpPushPullResult result = await coordinator.NotifyForegroundResumedAsync();

            Assert.Multiple(() =>
            {
                Assert.That(deliveredIds, Is.EqualTo(new long[] { 2, 3, 4 }));
                Assert.That(result.AppliedCount, Is.EqualTo(3));
                Assert.That(result.DuplicateCount, Is.EqualTo(2));
                Assert.That(result.RemainingCount, Is.Zero);
                Assert.That(result.LastProcessedId, Is.EqualTo(4));
                Assert.That(result.Acknowledged, Is.True);
                Assert.That(feed.AckedCursors, Is.EqualTo(new long[] { 3, 4 }));
            });
        }

        [Test]
        public async Task HttpPushPullCoordinator_HandlerFailurePreservesUncommittedCursorForRetry()
        {
            var feed = new ScriptedPushFeed(
                new HttpPushBatch(
                    new[]
                    {
                        new HttpPushMessage(10, "ok"),
                        new HttpPushMessage(11, "boom")
                    },
                    remainingCount: 0),
                new HttpPushBatch(
                    new[]
                    {
                        new HttpPushMessage(10, "ok"),
                        new HttpPushMessage(11, "boom")
                    },
                    remainingCount: 0));

            bool shouldFail = true;
            var delivered = new List<long>();
            using var coordinator = new HttpPushPullCoordinator(
                feed,
                (message, _) =>
                {
                    if (message.Id == 11 && shouldFail)
                    {
                        throw new InvalidOperationException("Simulated apply failure.");
                    }

                    delivered.Add(message.Id);
                    return Task.CompletedTask;
                });

            Assert.ThrowsAsync<InvalidOperationException>(() => coordinator.PullOnceAsync());
            Assert.That(coordinator.LastProcessedId, Is.EqualTo(10));
            Assert.That(feed.AckedCursors, Is.Empty);

            shouldFail = false;
            HttpPushPullResult retryResult = await coordinator.PullOnceAsync();
            Assert.Multiple(() =>
            {
                Assert.That(delivered, Is.EqualTo(new long[] { 10, 11 }));
                Assert.That(retryResult.AppliedCount, Is.EqualTo(1));
                Assert.That(retryResult.DuplicateCount, Is.EqualTo(1));
                Assert.That(coordinator.LastProcessedId, Is.EqualTo(11));
                Assert.That(feed.AckedCursors, Is.EqualTo(new long[] { 11 }));
            });

            coordinator.ResetCursor(0);
            Assert.That(coordinator.LastProcessedId, Is.Zero);
        }

        private sealed class DelegateTransport : IHttpTransport
        {
            private readonly Func<TransportRequest, CancellationToken, Task<TransportResponse>> handler;

            public DelegateTransport(Func<TransportRequest, CancellationToken, Task<TransportResponse>> handler)
            {
                this.handler = handler;
            }

            public Task<TransportResponse> SendAsync(TransportRequest request, CancellationToken cancellationToken)
            {
                return handler(request, cancellationToken);
            }
        }

        private sealed class ScriptedPushFeed : IHttpPushFeed
        {
            private readonly Queue<HttpPushBatch> batches;
            public List<long> PulledCursors { get; } = new List<long>();
            public List<long> AckedCursors { get; } = new List<long>();

            public ScriptedPushFeed(params HttpPushBatch[] batches)
            {
                this.batches = new Queue<HttpPushBatch>(batches);
            }

            public Task<HttpPushBatch> PullAsync(long lastProcessedId, CancellationToken cancellationToken)
            {
                PulledCursors.Add(lastProcessedId);
                return Task.FromResult(batches.Count > 0 ? batches.Dequeue() : new HttpPushBatch(Array.Empty<HttpPushMessage>()));
            }

            public Task AcknowledgeAsync(long processedId, CancellationToken cancellationToken)
            {
                AckedCursors.Add(processedId);
                return Task.CompletedTask;
            }
        }
    }
}
