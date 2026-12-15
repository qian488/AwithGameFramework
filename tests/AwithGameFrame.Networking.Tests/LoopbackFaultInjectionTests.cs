using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AwithGameFrame.Networking.Realtime;
using NUnit.Framework;

namespace AwithGameFrame.Networking.Tests
{
    /// <summary>
    /// Reusable loopback fault-injection fixtures and end-to-end network resilience tests
    /// exercising real ClientWebSocketTransport, RealtimeServerConnection, RealtimeClient,
    /// DurableSubmissionSync, and SequencedReceiptLedger without depending on any game workspace.
    /// </summary>
    [TestFixture]
    public class LoopbackFaultInjectionTests
    {
        private static readonly BinaryRealtimeCodec Codec = new BinaryRealtimeCodec();

        [Test]
        public async Task Loopback_DropPushAndOutOfOrderGap_RecoversMissingSequenceInOrder()
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            using var server = new LoopbackFaultWebSocketServer(Codec);
            // Drop real-time push for seq 1 so seq 2 arrives as a gap, forcing IPushRecovery catch-up.
            server.DropPushSequences.Add(1);
            server.Start();

            var applied = new List<string>();
            var twoApplied = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var options = new RealtimeOptions(
                maxReconnectAttempts: 2,
                initialReconnectDelay: TimeSpan.FromMilliseconds(20),
                maxReconnectDelay: TimeSpan.FromMilliseconds(50),
                heartbeatInterval: TimeSpan.FromSeconds(5),
                heartbeatTimeout: TimeSpan.FromSeconds(5));

            await using var client = new RealtimeClient(
                server.Uri,
                new ClientWebSocketTransportFactory(),
                Codec,
                server.CreateRecovery(),
                options);

            Task session = client.RunSessionAsync(0, (push, _) =>
            {
                applied.Add($"{push.Sequence}:{Encoding.UTF8.GetString(push.Payload)}");
                if (applied.Count >= 2) twoApplied.TrySetResult(true);
                return Task.CompletedTask;
            }, cancellationToken: timeout.Token);

            await WaitUntilAsync(() => client.IsConnected, timeout.Token);

            await client.SendAsync(Encoding.UTF8.GetBytes("key-1|payload-1"), timeout.Token);
            await client.SendAsync(Encoding.UTF8.GetBytes("key-2|payload-2"), timeout.Token);

            await twoApplied.Task.WaitAsync(timeout.Token);

            Assert.That(applied, Is.EqualTo(new[] { "1:key-1|payload-1", "2:key-2|payload-2" }));
            Assert.That(client.LastAppliedSequence, Is.EqualTo(2));
            Assert.That(server.RecoveryCalls, Is.GreaterThanOrEqualTo(2)); // Initial recovery + gap recovery.

            await client.StopAsync();
            await AwaitCanceledAsync(session, timeout.Token);
        }

        [Test]
        public async Task Loopback_ServerAbortAfterCommit_ReconnectsRecoversReceiptAndPreservesIdempotency()
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            using var server = new LoopbackFaultWebSocketServer(Codec);
            // Commit seq 1 to the authoritative ledger, then abort the socket without pushing seq 1.
            server.AbortConnectionAfterCommitSequence.Add(1);
            server.Start();

            long cursor = 0;
            var pending = new ConcurrentQueue<byte[]>();
            var committed = new List<string>();
            var gate = new object();

            var options = new RealtimeOptions(
                maxReconnectAttempts: 4,
                initialReconnectDelay: TimeSpan.FromMilliseconds(25),
                maxReconnectDelay: TimeSpan.FromMilliseconds(100),
                heartbeatInterval: TimeSpan.FromSeconds(5),
                heartbeatTimeout: TimeSpan.FromSeconds(5));

            await using var client = new RealtimeClient(
                server.Uri,
                new ClientWebSocketTransportFactory(),
                Codec,
                server.CreateRecovery(),
                options);

            await using var sync = new DurableSubmissionSync(
                client,
                () => Interlocked.Read(ref cursor),
                _ => Task.FromResult(pending.TryPeek(out var next) ? next : null),
                (push, token) =>
                {
                    string text = Encoding.UTF8.GetString(push.Payload);
                    lock (gate)
                    {
                        committed.Add($"{push.Sequence}:{text}");
                        Interlocked.Exchange(ref cursor, push.Sequence);
                        if (pending.TryPeek(out var head) && Encoding.UTF8.GetString(head) == text)
                            pending.TryDequeue(out _);
                    }
                    return Task.CompletedTask;
                });

            await sync.ExchangeAsync(timeout.Token);
            await WaitUntilAsync(() => sync.IsConnected, timeout.Token);

            // Submit cmd-1; server commits it then immediately aborts the connection.
            pending.Enqueue(Encoding.UTF8.GetBytes("idemp-1|alpha"));
            await sync.ExchangeAsync(timeout.Token);

            // Client reconnects automatically and recovers receipt #1 via IPushRecovery.
            await WaitUntilAsync(() => Interlocked.Read(ref cursor) == 1 && sync.IsConnected, timeout.Token);

            // Re-submit the exact same idempotency key to prove ledger deduplication on a live socket.
            await client.SendAsync(Encoding.UTF8.GetBytes("idemp-1|alpha"), timeout.Token);
            // Submit a second distinct command so we know the server processed everything in order.
            pending.Enqueue(Encoding.UTF8.GetBytes("idemp-2|beta"));
            await sync.ExchangeAsync(timeout.Token);

            await WaitUntilAsync(() => Interlocked.Read(ref cursor) == 2, timeout.Token);

            Assert.That(server.AcceptedConnections, Is.GreaterThanOrEqualTo(2));
            Assert.That(server.LedgerSnapshot.Count, Is.EqualTo(2));
            Assert.That(committed, Is.EqualTo(new[] { "1:idemp-1|alpha", "2:idemp-2|beta" }));
            Assert.That(pending, Is.Empty);
        }

        [Test]
        public async Task Loopback_DuplicatePushesWithArtificialLatency_AppliedExactlyOnce()
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            using var server = new LoopbackFaultWebSocketServer(Codec);
            server.DuplicatePushCount = 3;
            server.Start();

            var faultFactory = new FaultInjectingTransportFactory(
                new ClientWebSocketTransportFactory(),
                sendDelay: TimeSpan.FromMilliseconds(15),
                receiveDelay: TimeSpan.FromMilliseconds(15));

            int applyCount = 0;
            var secondApplied = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var options = new RealtimeOptions(
                maxReconnectAttempts: 1,
                heartbeatInterval: TimeSpan.FromSeconds(5),
                heartbeatTimeout: TimeSpan.FromSeconds(5));

            await using var client = new RealtimeClient(
                server.Uri,
                faultFactory,
                Codec,
                server.CreateRecovery(),
                options);

            Task session = client.RunSessionAsync(0, (push, _) =>
            {
                Interlocked.Increment(ref applyCount);
                if (push.Sequence == 2) secondApplied.TrySetResult(true);
                return Task.CompletedTask;
            }, cancellationToken: timeout.Token);

            await WaitUntilAsync(() => client.IsConnected, timeout.Token);
            await client.SendAsync(Encoding.UTF8.GetBytes("dup-1|one"), timeout.Token);
            await client.SendAsync(Encoding.UTF8.GetBytes("dup-2|two"), timeout.Token);

            await secondApplied.Task.WaitAsync(timeout.Token);

            Assert.That(applyCount, Is.EqualTo(2));
            Assert.That(client.LastAppliedSequence, Is.EqualTo(2));
            Assert.That(faultFactory.DelayedSends, Is.GreaterThanOrEqualTo(2));
            Assert.That(faultFactory.DelayedReceives, Is.GreaterThanOrEqualTo(2));

            await client.StopAsync();
            await AwaitCanceledAsync(session, timeout.Token);
        }

        [Test]
        public async Task Loopback_TransientConnectFailures_EventuallyConnectsAndDeliversSubmission()
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            using var server = new LoopbackFaultWebSocketServer(Codec);
            server.Start();

            var faultFactory = new FaultInjectingTransportFactory(
                new ClientWebSocketTransportFactory(),
                failFirstConnectAttempts: 2);

            var received = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            var options = new RealtimeOptions(
                maxReconnectAttempts: 4,
                initialReconnectDelay: TimeSpan.FromMilliseconds(20),
                maxReconnectDelay: TimeSpan.FromMilliseconds(60),
                heartbeatInterval: TimeSpan.FromSeconds(5),
                heartbeatTimeout: TimeSpan.FromSeconds(5));

            await using var client = new RealtimeClient(
                server.Uri,
                faultFactory,
                Codec,
                server.CreateRecovery(),
                options);

            Task session = client.RunSessionAsync(0, (push, _) =>
            {
                received.TrySetResult($"{push.Sequence}:{Encoding.UTF8.GetString(push.Payload)}");
                return Task.CompletedTask;
            }, cancellationToken: timeout.Token);

            await WaitUntilAsync(() => client.IsConnected, timeout.Token);
            await client.SendAsync(Encoding.UTF8.GetBytes("retry-1|ok"), timeout.Token);

            string result = await received.Task.WaitAsync(timeout.Token);
            Assert.That(result, Is.EqualTo("1:retry-1|ok"));
            Assert.That(faultFactory.InjectedConnectFailures, Is.EqualTo(2));
            Assert.That(faultFactory.CreatedTransports, Is.EqualTo(3));

            await client.StopAsync();
            await AwaitCanceledAsync(session, timeout.Token);
        }

        [Test]
        public async Task Loopback_HeartbeatTimeoutUnderBlackholeServer_ReconnectsToHealthySession()
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            using var server = new LoopbackFaultWebSocketServer(Codec);
            // First accepted socket becomes a blackhole (ignores Ping/Pong and commands) to trigger heartbeat timeout.
            server.BlackholeConnectionIndices.Add(1);
            server.Start();

            var received = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            var options = new RealtimeOptions(
                maxReconnectAttempts: 3,
                initialReconnectDelay: TimeSpan.FromMilliseconds(25),
                maxReconnectDelay: TimeSpan.FromMilliseconds(80),
                heartbeatInterval: TimeSpan.FromMilliseconds(80),
                heartbeatTimeout: TimeSpan.FromMilliseconds(180));

            await using var client = new RealtimeClient(
                server.Uri,
                new ClientWebSocketTransportFactory(),
                Codec,
                server.CreateRecovery(),
                options);

            Task session = client.RunSessionAsync(0, (push, _) =>
            {
                received.TrySetResult($"{push.Sequence}:{Encoding.UTF8.GetString(push.Payload)}");
                return Task.CompletedTask;
            }, cancellationToken: timeout.Token);

            // Wait until the blackhole first connection times out on heartbeat and the second healthy connection is live.
            await WaitUntilAsync(() => server.AcceptedConnections >= 2 && client.IsConnected, timeout.Token);

            await client.SendAsync(Encoding.UTF8.GetBytes("after-blackhole|healthy"), timeout.Token);
            string result = await received.Task.WaitAsync(timeout.Token);

            Assert.That(result, Is.EqualTo("1:after-blackhole|healthy"));
            Assert.That(server.AcceptedConnections, Is.GreaterThanOrEqualTo(2));

            await client.StopAsync();
            await AwaitCanceledAsync(session, timeout.Token);
        }

        private static async Task WaitUntilAsync(Func<bool> condition, CancellationToken cancellationToken)
        {
            while (!condition())
            {
                cancellationToken.ThrowIfCancellationRequested();
                await Task.Delay(10, cancellationToken);
            }
        }

        private static async Task AwaitCanceledAsync(Task session, CancellationToken cancellationToken)
        {
            try { await session.WaitAsync(cancellationToken); }
            catch (OperationCanceledException) { }
            Assert.That(session.IsCanceled, Is.True);
        }

        /// <summary>
        /// Transport factory decorator that injects transient connect failures and artificial send/receive latency
        /// on top of a real <see cref="IWebSocketTransportFactory"/>.
        /// </summary>
        private sealed class FaultInjectingTransportFactory : IWebSocketTransportFactory
        {
            private readonly IWebSocketTransportFactory inner;
            private readonly int failFirstConnectAttempts;
            private readonly TimeSpan sendDelay;
            private readonly TimeSpan receiveDelay;
            private int createdTransports;
            private int connectAttempts;
            private int injectedConnectFailures;
            private int delayedSends;
            private int delayedReceives;

            internal int CreatedTransports => Volatile.Read(ref createdTransports);
            internal int InjectedConnectFailures => Volatile.Read(ref injectedConnectFailures);
            internal int DelayedSends => Volatile.Read(ref delayedSends);
            internal int DelayedReceives => Volatile.Read(ref delayedReceives);

            internal FaultInjectingTransportFactory(
                IWebSocketTransportFactory inner,
                int failFirstConnectAttempts = 0,
                TimeSpan sendDelay = default,
                TimeSpan receiveDelay = default)
            {
                this.inner = inner;
                this.failFirstConnectAttempts = failFirstConnectAttempts;
                this.sendDelay = sendDelay;
                this.receiveDelay = receiveDelay;
            }

            public IWebSocketTransport Create(int maxMessageBytes)
            {
                Interlocked.Increment(ref createdTransports);
                return new FaultInjectingTransport(this, inner.Create(maxMessageBytes));
            }

            private bool ShouldFailConnect()
            {
                int attempt = Interlocked.Increment(ref connectAttempts);
                if (attempt <= failFirstConnectAttempts)
                {
                    Interlocked.Increment(ref injectedConnectFailures);
                    return true;
                }
                return false;
            }

            private sealed class FaultInjectingTransport : IWebSocketTransport
            {
                private readonly FaultInjectingTransportFactory owner;
                private readonly IWebSocketTransport inner;

                internal FaultInjectingTransport(FaultInjectingTransportFactory owner, IWebSocketTransport inner)
                {
                    this.owner = owner;
                    this.inner = inner;
                }

                public Task ConnectAsync(Uri uri, IReadOnlyDictionary<string, string> headers, CancellationToken cancellationToken)
                {
                    if (owner.ShouldFailConnect())
                        return Task.FromException(new IOException("Injected transient connect failure."));
                    return inner.ConnectAsync(uri, headers, cancellationToken);
                }

                public async Task SendAsync(byte[] message, CancellationToken cancellationToken)
                {
                    if (owner.sendDelay > TimeSpan.Zero)
                    {
                        Interlocked.Increment(ref owner.delayedSends);
                        await Task.Delay(owner.sendDelay, cancellationToken).ConfigureAwait(false);
                    }
                    await inner.SendAsync(message, cancellationToken).ConfigureAwait(false);
                }

                public async Task<byte[]> ReceiveAsync(CancellationToken cancellationToken)
                {
                    byte[] payload = await inner.ReceiveAsync(cancellationToken).ConfigureAwait(false);
                    if (payload != null && owner.receiveDelay > TimeSpan.Zero)
                    {
                        Interlocked.Increment(ref owner.delayedReceives);
                        await Task.Delay(owner.receiveDelay, cancellationToken).ConfigureAwait(false);
                    }
                    return payload;
                }

                public Task CloseAsync(CancellationToken cancellationToken) => inner.CloseAsync(cancellationToken);

                public ValueTask DisposeAsync() => inner.DisposeAsync();
            }
        }

        private sealed class LoopbackReceipt
        {
            internal long Sequence { get; }
            internal string Key { get; }
            internal byte[] Payload { get; }

            internal LoopbackReceipt(long sequence, string key, byte[] payload)
            {
                Sequence = sequence;
                Key = key;
                Payload = payload;
            }
        }

        /// <summary>
        /// Localhost WebSocket server backed by <see cref="RealtimeServerConnection"/> and
        /// <see cref="SequencedReceiptLedger{TReceipt}"/> with scriptable push drop, duplication,
        /// post-commit abort, and heartbeat-blackhole fault injection.
        /// </summary>
        private sealed class LoopbackFaultWebSocketServer : IDisposable
        {
            private readonly HttpListener listener = new HttpListener();
            private readonly IRealtimeCodec codec;
            private readonly SequencedReceiptLedger<LoopbackReceipt> ledger;
            private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
            private readonly ConcurrentBag<Task> connectionTasks = new ConcurrentBag<Task>();
            private Task acceptLoop;
            private int acceptedConnections;
            private int recoveryCalls;

            internal Uri Uri { get; }
            internal HashSet<long> DropPushSequences { get; } = new HashSet<long>();
            internal HashSet<long> AbortConnectionAfterCommitSequence { get; } = new HashSet<long>();
            internal HashSet<int> BlackholeConnectionIndices { get; } = new HashSet<int>();
            internal int DuplicatePushCount { get; set; } = 1;

            internal int AcceptedConnections => Volatile.Read(ref acceptedConnections);
            internal int RecoveryCalls => Volatile.Read(ref recoveryCalls);
            internal IReadOnlyList<LoopbackReceipt> LedgerSnapshot => ledger.Snapshot;

            internal LoopbackFaultWebSocketServer(IRealtimeCodec codec)
            {
                this.codec = codec;
                ledger = new SequencedReceiptLedger<LoopbackReceipt>(
                    Array.Empty<LoopbackReceipt>(),
                    receipt => receipt.Key,
                    (_, _) => Task.CompletedTask);

                var portReservation = new TcpListener(IPAddress.Loopback, 0);
                portReservation.Start();
                int port = ((IPEndPoint)portReservation.LocalEndpoint).Port;
                portReservation.Stop();
                string route = "127.0.0.1:" + port + "/" + Guid.NewGuid().ToString("N") + "/";
                listener.Prefixes.Add("http://" + route);
                listener.Start();
                Uri = new Uri("ws://" + route);
            }

            internal void Start()
            {
                acceptLoop = Task.Run(AcceptLoopAsync);
            }

            internal IPushRecovery CreateRecovery() => new LedgerRecovery(this);

            private async Task AcceptLoopAsync()
            {
                while (!lifetime.IsCancellationRequested)
                {
                    HttpListenerContext context;
                    try { context = await listener.GetContextAsync().ConfigureAwait(false); }
                    catch (HttpListenerException) { break; }
                    catch (ObjectDisposedException) { break; }

                    int connectionIndex = Interlocked.Increment(ref acceptedConnections);
                    connectionTasks.Add(Task.Run(() => HandleConnectionAsync(context, connectionIndex)));
                }
            }

            private async Task HandleConnectionAsync(HttpListenerContext context, int connectionIndex)
            {
                WebSocket socket = null;
                try
                {
                    socket = (await context.AcceptWebSocketAsync(null).ConfigureAwait(false)).WebSocket;
                    if (BlackholeConnectionIndices.Contains(connectionIndex))
                    {
                        await RunBlackholeAsync(socket, lifetime.Token).ConfigureAwait(false);
                        return;
                    }

                    var connection = new RealtimeServerConnection(socket, codec);
                    await connection.RunAsync(async (payload, token) =>
                    {
                        string text = Encoding.UTF8.GetString(payload);
                        int separator = text.IndexOf('|');
                        string key = separator > 0 ? text.Substring(0, separator) : text;

                        var (status, receipt) = await ledger.CommitAsync(
                            key,
                            existing => existing.Payload.SequenceEqual(payload),
                            sequence => new LoopbackReceipt(sequence, key, (byte[])payload.Clone()),
                            token).ConfigureAwait(false);

                        if (status == ReceiptCommitStatus.Conflict || receipt == null)
                            return;

                        if (status == ReceiptCommitStatus.Committed &&
                            AbortConnectionAfterCommitSequence.Contains(receipt.Sequence))
                        {
                            connection.Abort();
                            return;
                        }

                        if (status == ReceiptCommitStatus.Committed &&
                            DropPushSequences.Contains(receipt.Sequence))
                            return;

                        int sends = Math.Max(1, DuplicatePushCount);
                        for (int i = 0; i < sends; i++)
                        {
                            connection.TrySend(new RealtimeMessage(
                                RealtimeMessageKind.Push,
                                receipt.Payload,
                                sequence: receipt.Sequence));
                        }
                    }, lifetime.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) { }
                catch (WebSocketException) { }
                catch (IOException) { }
                finally
                {
                    socket?.Dispose();
                }
            }

            private static async Task RunBlackholeAsync(WebSocket socket, CancellationToken cancellationToken)
            {
                var buffer = new byte[1024];
                while (!cancellationToken.IsCancellationRequested && socket.State == WebSocketState.Open)
                {
                    WebSocketReceiveResult result = await socket.ReceiveAsync(
                        new ArraySegment<byte>(buffer), cancellationToken).ConfigureAwait(false);
                    if (result.MessageType == WebSocketMessageType.Close)
                        break;
                }
            }

            public void Dispose()
            {
                lifetime.Cancel();
                try { listener.Close(); }
                catch (ObjectDisposedException) { }
                if (acceptLoop != null)
                {
                    try { acceptLoop.Wait(TimeSpan.FromSeconds(2)); }
                    catch (AggregateException) { }
                }
                try { Task.WhenAll(connectionTasks.ToArray()).Wait(TimeSpan.FromSeconds(2)); }
                catch (AggregateException) { }
                lifetime.Dispose();
            }

            private sealed class LedgerRecovery : IPushRecovery
            {
                private readonly LoopbackFaultWebSocketServer server;

                internal LedgerRecovery(LoopbackFaultWebSocketServer server) => this.server = server;

                public Task<PushRecoveryBatch> RecoverAsync(long afterSequence, CancellationToken cancellationToken)
                {
                    Interlocked.Increment(ref server.recoveryCalls);
                    var snapshot = server.ledger.Snapshot;
                    long through = snapshot.Count;
                    var pushes = new List<RealtimePush>();
                    foreach (var receipt in snapshot)
                    {
                        if (receipt.Sequence > afterSequence)
                            pushes.Add(new RealtimePush(receipt.Sequence, receipt.Payload));
                    }
                    return Task.FromResult(new PushRecoveryBatch(through, pushes));
                }
            }
        }
    }
}
