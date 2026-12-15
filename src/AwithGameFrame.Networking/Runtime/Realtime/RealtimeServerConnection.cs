using System;
using System.Collections.Generic;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;

namespace AwithGameFrame.Networking.Realtime
{
    /// <summary>Runs one accepted WebSocket with a single writer and a bounded queue of server pushes.</summary>
    public sealed class RealtimeServerConnection
    {
        private readonly WebSocket socket;
        private readonly IRealtimeCodec codec;
        private readonly int maxPendingBatches;
        private readonly int maxMessageBytes;
        private readonly int maxOutgoingMessageBytes;
        private readonly int maxMessagesPerBatch;
        private readonly int maxPendingBytes;
        private readonly object gate = new object();
        private readonly Queue<byte[][]> pending = new Queue<byte[][]>();
        private TaskCompletionSource<bool> ready = CreateSignal();
        private int pendingBytes;
        private bool started;
        private bool ended;
        private bool aborted;

        /// <summary>Initializes a new <see cref="RealtimeServerConnection"/> around an accepted WebSocket and codec.</summary>
        public RealtimeServerConnection(WebSocket socket, IRealtimeCodec codec,
            int maxPendingBatches = 64, int maxMessageBytes = 1024 * 1024, int maxMessagesPerBatch = 256,
            int? maxOutgoingMessageBytes = null, int maxPendingBytes = 8 * 1024 * 1024)
        {
            this.socket = socket ?? throw new ArgumentNullException(nameof(socket));
            this.codec = codec ?? throw new ArgumentNullException(nameof(codec));
            if (maxPendingBatches <= 0) throw new ArgumentOutOfRangeException(nameof(maxPendingBatches));
            if (maxMessageBytes <= 0) throw new ArgumentOutOfRangeException(nameof(maxMessageBytes));
            if (maxMessagesPerBatch <= 0) throw new ArgumentOutOfRangeException(nameof(maxMessagesPerBatch));
            if (maxOutgoingMessageBytes <= 0) throw new ArgumentOutOfRangeException(nameof(maxOutgoingMessageBytes));
            if (maxPendingBytes <= 0) throw new ArgumentOutOfRangeException(nameof(maxPendingBytes));
            this.maxPendingBatches = maxPendingBatches;
            this.maxMessageBytes = maxMessageBytes;
            this.maxOutgoingMessageBytes = maxOutgoingMessageBytes ?? maxMessageBytes;
            this.maxMessagesPerBatch = maxMessagesPerBatch;
            this.maxPendingBytes = maxPendingBytes;
        }

        /// <summary>Queues a single outbound push message, returning <c>false</c> if the queue is full or the connection has ended.</summary>
        public bool TrySend(RealtimeMessage message) => TrySendBatch(new[] { message });

        /// <summary>Queues a whole batch in order. False means the queue is full or the connection has ended.</summary>
        public bool TrySendBatch(IReadOnlyList<RealtimeMessage> messages)
        {
            if (messages == null) throw new ArgumentNullException(nameof(messages));
            if (messages.Count == 0 || messages.Count > maxMessagesPerBatch)
                throw new ArgumentOutOfRangeException(nameof(messages));
            lock (gate)
            {
                if (ended || pending.Count >= maxPendingBatches) return false;
                var frames = new byte[messages.Count][];
                int batchBytes = 0;
                for (int i = 0; i < frames.Length; i++)
                {
                    var message = messages[i] ?? throw new ArgumentException("An outbound message is null.", nameof(messages));
                    if (message.Kind != RealtimeMessageKind.Push)
                        throw new ArgumentException("Only Push messages can be queued by the application.", nameof(messages));
                    frames[i] = Encode(message);
                    if (frames[i].Length > maxPendingBytes - pendingBytes - batchBytes) return false;
                    batchBytes += frames[i].Length;
                }
                Enqueue(frames, batchBytes);
                return true;
            }
        }

        /// <summary>Receives commands serially and sends queued pushes and Pong messages until the connection ends.</summary>
        public async Task RunAsync(Func<byte[], CancellationToken, Task> onCommand, CancellationToken cancellationToken)
        {
            if (onCommand == null) throw new ArgumentNullException(nameof(onCommand));
            lock (gate)
            {
                if (started) throw new InvalidOperationException("The connection can be run only once.");
                started = true;
                if (ended) return;
            }

            using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            Task sending = SendAsync(lifetime.Token);
            Task receiving = ReceiveAsync(onCommand, lifetime.Token);
            Task first = await Task.WhenAny(sending, receiving).ConfigureAwait(false);
            Task other = first == sending ? receiving : sending;
            try
            {
                await first.ConfigureAwait(false);
            }
            catch (Exception error) when (WasAborted() &&
                (error is OperationCanceledException || error is WebSocketException))
            {
                // The owner intentionally ended this transport.
            }
            finally
            {
                lock (gate) End();
                lifetime.Cancel();
                try { await other.ConfigureAwait(false); }
                catch (Exception) { /* The first completed pump owns the connection outcome. */ }
            }
            cancellationToken.ThrowIfCancellationRequested();
            if (!WasAborted() && socket.State == WebSocketState.CloseReceived)
            {
                using var close = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                close.CancelAfter(TimeSpan.FromSeconds(1));
                await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "Session closed", close.Token).ConfigureAwait(false);
            }
        }

        /// <summary>Aborts the socket and discards pending pushes.</summary>
        public void Abort()
        {
            lock (gate)
            {
                if (ended) return;
                aborted = true;
                End();
            }
            socket.Abort();
        }

        private async Task ReceiveAsync(Func<byte[], CancellationToken, Task> onCommand, CancellationToken cancellationToken)
        {
            var buffer = new byte[Math.Min(maxMessageBytes, 8192)];
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var frame = await RealtimeServerSession.ReadBinaryAsync(socket, buffer, maxMessageBytes, cancellationToken)
                    .ConfigureAwait(false);
                if (frame == null) return;
                RealtimeMessage message;
                lock (gate)
                {
                    if (ended) return;
                    message = codec.Decode(frame) ?? throw new RealtimeProtocolException("The codec returned no message.");
                    if (message.Kind == RealtimeMessageKind.Ping)
                    {
                        var pong = Encode(new RealtimeMessage(RealtimeMessageKind.Pong, heartbeatId: message.HeartbeatId));
                        if (pending.Count >= maxPendingBatches || pong.Length > maxPendingBytes - pendingBytes)
                            throw new RealtimeDisconnectedException("The outbound queue is full.");
                        Enqueue(new[] { pong }, pong.Length);
                        continue;
                    }
                }
                if (message.Kind != RealtimeMessageKind.Business)
                    throw new RealtimeProtocolException("The server accepts client commands and Ping messages.");
                cancellationToken.ThrowIfCancellationRequested();
                await onCommand(message.Payload, cancellationToken).ConfigureAwait(false);
            }
        }

        private async Task SendAsync(CancellationToken cancellationToken)
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                byte[][] frames = null;
                TaskCompletionSource<bool> wait = null;
                lock (gate)
                {
                    if (ended) return;
                    if (pending.Count > 0)
                    {
                        frames = pending.Dequeue();
                        foreach (var frame in frames) pendingBytes -= frame.Length;
                    }
                    else
                    {
                        if (ready.Task.IsCompleted) ready = CreateSignal();
                        wait = ready;
                    }
                }
                if (wait != null)
                {
                    using var registration = cancellationToken.Register(() => wait.TrySetCanceled(cancellationToken));
                    await wait.Task.ConfigureAwait(false);
                    continue;
                }
                foreach (var frame in frames)
                    await socket.SendAsync(new ArraySegment<byte>(frame), WebSocketMessageType.Binary, true, cancellationToken)
                        .ConfigureAwait(false);
            }
        }

        private byte[] Encode(RealtimeMessage message)
        {
            var frame = codec.Encode(message);
            if (frame == null || frame.Length > maxOutgoingMessageBytes)
                throw new RealtimeProtocolException("The outgoing message is invalid or exceeds the size limit.");
            return frame;
        }

        private void Enqueue(byte[][] frames, int batchBytes)
        {
            pending.Enqueue(frames);
            pendingBytes += batchBytes;
            ready.TrySetResult(true);
        }

        private void End()
        {
            ended = true;
            pending.Clear();
            pendingBytes = 0;
            ready.TrySetResult(true);
        }

        private bool WasAborted() { lock (gate) return aborted; }

        private static TaskCompletionSource<bool> CreateSignal() =>
            new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
