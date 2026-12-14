using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using AwithGameFrame.Core.Hosting;
using AwithGameFrame.Networking.Realtime;
using NUnit.Framework;

namespace AwithGameFrame.Networking.Tests
{
    [TestFixture]
    public class DurableSubmissionSyncTests
    {
        private static readonly Uri Endpoint = new Uri("ws://localhost/durable-sync");
        private static readonly BinaryRealtimeCodec Codec = new BinaryRealtimeCodec();

        [Test]
        public void ExchangeSendsPendingPayloadRecoversAndMarshalsReceiptToDispatcher()
        {
            var transport = new FakeTransport();
            var recovery = new FakeRecovery((cursor, _) => Task.Run(() =>
                new PushRecoveryBatch(1, new[] { new RealtimePush(1, Encoding.UTF8.GetBytes("ack-1")) })));
            var client = new RealtimeClient(Endpoint, new FakeFactory(transport), Codec, recovery,
                new RealtimeOptions(maxReconnectAttempts: 0));
            using var dispatcher = new MainThreadDispatcher();
            int hostThread = Environment.CurrentManagedThreadId;

            long cursor = 0;
            var pending = new Queue<byte[]>();
            var committed = new List<string>();
            int? commitThread = null;
            int? callbackThread = null;

            var sync = new DurableSubmissionSync(
                client,
                () => cursor,
                _ => Task.FromResult(pending.Count > 0 ? pending.Peek() : null),
                async (push, token) =>
                {
                    callbackThread = Environment.CurrentManagedThreadId;
                    string receipt = Encoding.UTF8.GetString(push.Payload);
                    await DurableSubmissionSync.InvokeOnDispatcherAsync(dispatcher, () =>
                    {
                        commitThread = Environment.CurrentManagedThreadId;
                        committed.Add($"{push.Sequence}:{receipt}");
                        cursor = push.Sequence;
                        if (push.Sequence == 2 && pending.Count > 0) pending.Dequeue();
                        return Task.CompletedTask;
                    }, token).ConfigureAwait(false);
                });
            try
            {
                // Starts session; pump dispatcher on host thread until initial recovery finishes.
                PumpTask(dispatcher, sync.ExchangeAsync());
                PumpUntil(dispatcher, () => committed.Count == 1 && sync.IsConnected);
                Assert.That(committed, Is.EqualTo(new[] { "1:ack-1" }));
                Assert.That(callbackThread, Is.Not.EqualTo(hostThread));
                Assert.That(commitThread, Is.EqualTo(hostThread));
                Assert.That(transport.Sent, Is.Empty);

                // Enqueues pending item after connect and confirms push receipt on dispatcher.
                pending.Enqueue(Encoding.UTF8.GetBytes("submit-2"));
                PumpTask(dispatcher, sync.ExchangeAsync());
                PumpUntil(dispatcher, () => transport.Sent.Count == 1);
                Assert.That(Encoding.UTF8.GetString(transport.Sent.TryDequeue(out var sent) ? sent.Payload : Array.Empty<byte>()),
                    Is.EqualTo("submit-2"));

                transport.Incoming(new RealtimeMessage(RealtimeMessageKind.Push, Encoding.UTF8.GetBytes("ack-2"), sequence: 2));
                PumpUntil(dispatcher, () => committed.Count == 2);
                Assert.That(committed, Is.EqualTo(new[] { "1:ack-1", "2:ack-2" }));
                Assert.That(pending, Is.Empty);
                Assert.That(sync.LastAppliedSequence, Is.EqualTo(2));

                // Calling ExchangeAsync when nothing is pending sends nothing.
                PumpTask(dispatcher, sync.ExchangeAsync());
                Assert.That(transport.Sent, Is.Empty);
            }
            finally
            {
                PumpTask(dispatcher, sync.DisposeAsync().AsTask());
            }
        }

        [Test]
        public async Task PriorSessionFailureSurfacesOnceAndSubsequentExchangeRecovers()
        {
            var first = new FakeTransport { OnConnect = _ => Task.FromException(new IOException("drop")) };
            var second = new FakeTransport();
            var recovery = new FakeRecovery((_, _) => Task.FromResult(new PushRecoveryBatch(0, Array.Empty<RealtimePush>())));
            await using var client = new RealtimeClient(Endpoint, new FakeFactory(first, second), Codec, recovery,
                new RealtimeOptions(maxReconnectAttempts: 0));
            byte[] nextPayload = null;

            await using var sync = new DurableSubmissionSync(
                client,
                () => 0,
                _ => Task.FromResult(nextPayload),
                (_, _) => Task.CompletedTask);

            await sync.ExchangeAsync();
            await WaitUntilAsync(() => first.DisposeCount == 1);

            // Wait until the failed session's completion task finishes tearing down and surfaces once.
            RealtimeDisconnectedException surfaced = null;
            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
            while (surfaced == null)
            {
                try { await sync.ExchangeAsync(); }
                catch (RealtimeDisconnectedException error) { surfaced = error; break; }
                if (DateTime.UtcNow >= deadline) Assert.Fail("Timed out waiting for prior session failure to surface.");
                await Task.Delay(5);
            }
            Assert.That(surfaced, Is.Not.Null);

            // Next ExchangeAsync starts a fresh session cleanly without rethrowing.
            await sync.ExchangeAsync();
            await WaitUntilAsync(() => sync.IsConnected);
            nextPayload = Encoding.UTF8.GetBytes("item");
            await sync.ExchangeAsync();
            Assert.That(second.Sent.Count, Is.EqualTo(1));
        }

        [Test]
        public async Task DisposeCleansUpOwnedResourceAndRejectsFurtherExchange()
        {
            var transport = new FakeTransport();
            var recovery = new FakeRecovery((_, _) => Task.FromResult(new PushRecoveryBatch(0, Array.Empty<RealtimePush>())));
            var client = new RealtimeClient(Endpoint, new FakeFactory(transport), Codec, recovery,
                new RealtimeOptions(maxReconnectAttempts: 0));
            var resource = new ProbeDisposable();

            var sync = new DurableSubmissionSync(
                client,
                () => 0,
                _ => Task.FromResult<byte[]>(null),
                (_, _) => Task.CompletedTask,
                ownsClient: true,
                ownedResource: resource);

            await sync.ExchangeAsync();
            await WaitUntilAsync(() => sync.IsConnected);

            await sync.DisposeAsync();
            await sync.DisposeAsync(); // Idempotent dispose.

            Assert.That(resource.Disposals, Is.EqualTo(1));
            Assert.That(transport.DisposeCount, Is.EqualTo(1));
            Assert.ThrowsAsync<ObjectDisposedException>(() => sync.ExchangeAsync());
        }

        private static void PumpTask(MainThreadDispatcher dispatcher, Task task)
        {
            PumpUntil(dispatcher, () => task.IsCompleted);
            task.GetAwaiter().GetResult();
        }

        private static void PumpUntil(MainThreadDispatcher dispatcher, Func<bool> condition)
        {
            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
            while (!condition())
            {
                dispatcher.RunPending(64);
                if (DateTime.UtcNow >= deadline) Assert.Fail("Timed out waiting for dispatcher condition.");
                Thread.Sleep(5);
            }
        }

        private static async Task WaitUntilAsync(Func<bool> condition)
        {
            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
            while (!condition())
            {
                if (DateTime.UtcNow >= deadline) Assert.Fail("Timed out waiting for condition.");
                await Task.Delay(5);
            }
        }

        private sealed class ProbeDisposable : IDisposable
        {
            internal int Disposals;
            public void Dispose() => Disposals++;
        }

        private sealed class FakeRecovery : IPushRecovery
        {
            private readonly Func<long, CancellationToken, Task<PushRecoveryBatch>> handler;
            internal FakeRecovery(Func<long, CancellationToken, Task<PushRecoveryBatch>> handler) => this.handler = handler;
            public Task<PushRecoveryBatch> RecoverAsync(long afterSequence, CancellationToken cancellationToken) =>
                handler(afterSequence, cancellationToken);
        }

        private sealed class FakeFactory : IWebSocketTransportFactory
        {
            private readonly FakeTransport[] transports;
            private int index;
            internal FakeFactory(params FakeTransport[] transports) => this.transports = transports;
            public IWebSocketTransport Create(int maxMessageBytes) => transports[Interlocked.Increment(ref index) - 1];
        }

        private sealed class FakeTransport : IWebSocketTransport
        {
            private readonly Channel<byte[]> incoming = Channel.CreateUnbounded<byte[]>();
            internal readonly ConcurrentQueue<RealtimeMessage> Sent = new ConcurrentQueue<RealtimeMessage>();
            internal Func<CancellationToken, Task> OnConnect = _ => Task.CompletedTask;
            internal int DisposeCount;

            public Task ConnectAsync(Uri uri, IReadOnlyDictionary<string, string> headers, CancellationToken cancellationToken) =>
                OnConnect(cancellationToken);

            public Task SendAsync(byte[] message, CancellationToken cancellationToken)
            {
                Sent.Enqueue(Codec.Decode(message));
                return Task.CompletedTask;
            }

            public Task<byte[]> ReceiveAsync(CancellationToken cancellationToken) =>
                incoming.Reader.ReadAsync(cancellationToken).AsTask();

            internal void Incoming(RealtimeMessage message) => incoming.Writer.TryWrite(Codec.Encode(message));
            public Task CloseAsync(CancellationToken cancellationToken) => Task.CompletedTask;
            public ValueTask DisposeAsync() { Interlocked.Increment(ref DisposeCount); return default; }
        }
    }
}
