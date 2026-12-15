using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace AwithGameFrame.Networking.Realtime
{
    /// <summary>Abstraction over a single binary WebSocket connection.</summary>
    public interface IWebSocketTransport : IAsyncDisposable
    {
        /// <summary>Opens the WebSocket connection to the specified URI with optional handshake headers.</summary>
        Task ConnectAsync(Uri uri, IReadOnlyDictionary<string, string> headers, CancellationToken cancellationToken);
        /// <summary>Sends one complete binary message over the WebSocket.</summary>
        Task SendAsync(byte[] message, CancellationToken cancellationToken);
        /// <summary>Returns one complete binary message, or null after the peer closes.</summary>
        Task<byte[]> ReceiveAsync(CancellationToken cancellationToken);
        /// <summary>Closes the outbound side of the WebSocket connection.</summary>
        Task CloseAsync(CancellationToken cancellationToken);
    }

    /// <summary>Factory for creating <see cref="IWebSocketTransport"/> instances for each connection attempt.</summary>
    public interface IWebSocketTransportFactory
    {
        /// <summary>Each call must return a new, independently owned transport.</summary>
        IWebSocketTransport Create(int maxMessageBytes);
    }

    /// <summary>Identifies the framing kind of a <see cref="RealtimeMessage"/>.</summary>
    public enum RealtimeMessageKind : byte
    {
        /// <summary>An unsequenced client-to-server business command.</summary>
        Business = 1,
        /// <summary>A monotonically sequenced server-to-client push message.</summary>
        Push = 2,
        /// <summary>An application-level heartbeat request.</summary>
        Ping = 3,
        /// <summary>An application-level heartbeat acknowledgment.</summary>
        Pong = 4
    }

    /// <summary>Immutable wire-level message exchanged between realtime client and server.</summary>
    public sealed class RealtimeMessage
    {
        /// <summary>Gets the message kind.</summary>
        public RealtimeMessageKind Kind { get; }
        /// <summary>Gets the positive sequence number for <see cref="RealtimeMessageKind.Push"/> messages, or zero otherwise.</summary>
        public long Sequence { get; }
        /// <summary>Gets the positive heartbeat identifier for Ping/Pong messages, or zero otherwise.</summary>
        public long HeartbeatId { get; }
        /// <summary>Gets the message payload bytes (always empty for heartbeat messages).</summary>
        public byte[] Payload { get; }

        /// <summary>Validates and initializes a new <see cref="RealtimeMessage"/>.</summary>
        public RealtimeMessage(RealtimeMessageKind kind, byte[] payload = null, long sequence = 0, long heartbeatId = 0)
        {
            if (kind < RealtimeMessageKind.Business || kind > RealtimeMessageKind.Pong)
                throw new ArgumentOutOfRangeException(nameof(kind));
            if (kind == RealtimeMessageKind.Push ? sequence <= 0 : sequence != 0)
                throw new ArgumentOutOfRangeException(nameof(sequence));
            bool heartbeat = kind == RealtimeMessageKind.Ping || kind == RealtimeMessageKind.Pong;
            if (heartbeat ? heartbeatId <= 0 : heartbeatId != 0)
                throw new ArgumentOutOfRangeException(nameof(heartbeatId));
            if (heartbeat && payload != null && payload.Length != 0)
                throw new ArgumentException("Heartbeat messages cannot contain a payload.", nameof(payload));
            Kind = kind;
            Sequence = sequence;
            HeartbeatId = heartbeatId;
            Payload = payload == null ? Array.Empty<byte>() : (byte[])payload.Clone();
        }
    }

    /// <summary>Encodes and decodes <see cref="RealtimeMessage"/> frames for transport.</summary>
    public interface IRealtimeCodec
    {
        /// <summary>Serializes a <see cref="RealtimeMessage"/> into binary wire bytes.</summary>
        byte[] Encode(RealtimeMessage message);
        /// <summary>Deserializes binary wire bytes into a <see cref="RealtimeMessage"/>.</summary>
        RealtimeMessage Decode(byte[] message);
    }

    /// <summary>Immutable sequenced server push delivered to the application.</summary>
    public sealed class RealtimePush
    {
        /// <summary>Gets the positive monotonic sequence number of this push.</summary>
        public long Sequence { get; }
        /// <summary>Gets the cloned payload bytes of this push.</summary>
        public byte[] Payload { get; }
        /// <summary>Initializes a new <see cref="RealtimePush"/> with the specified positive sequence and payload.</summary>
        public RealtimePush(long sequence, byte[] payload)
        {
            if (sequence <= 0) throw new ArgumentOutOfRangeException(nameof(sequence));
            Sequence = sequence;
            Payload = payload == null ? Array.Empty<byte>() : (byte[])payload.Clone();
        }
    }

    /// <summary>An authoritative snapshot of every push in (afterSequence, ThroughSequence].</summary>
    public sealed class PushRecoveryBatch
    {
        /// <summary>Gets the authoritative high-watermark sequence covered by this recovery batch.</summary>
        public long ThroughSequence { get; }
        /// <summary>Gets the contiguous, ordered pushes included in this recovery batch.</summary>
        public IReadOnlyList<RealtimePush> Pushes { get; }
        /// <summary>Initializes a new immutable <see cref="PushRecoveryBatch"/>.</summary>
        public PushRecoveryBatch(long throughSequence, IReadOnlyList<RealtimePush> pushes)
        {
            if (throughSequence < 0) throw new ArgumentOutOfRangeException(nameof(throughSequence));
            ThroughSequence = throughSequence;
            if (pushes == null) throw new ArgumentNullException(nameof(pushes));
            var copy = new RealtimePush[pushes.Count];
            for (int i = 0; i < copy.Length; i++)
                copy[i] = pushes[i] ?? throw new ArgumentException("A recovery push cannot be null.", nameof(pushes));
            Pushes = Array.AsReadOnly(copy);
        }
    }

    /// <summary>Provides authoritative recovery of missed sequenced pushes on connect or sequence gaps.</summary>
    public interface IPushRecovery
    {
        /// <summary>Fetch a complete, ordered snapshot after the last successfully applied sequence.</summary>
        Task<PushRecoveryBatch> RecoverAsync(long afterSequence, CancellationToken cancellationToken);
    }

    /// <summary>Thrown when a realtime wire frame or protocol state violates the realtime framing contract.</summary>
    public sealed class RealtimeProtocolException : Exception
    {
        /// <summary>Initializes a new <see cref="RealtimeProtocolException"/> with an error message and optional inner exception.</summary>
        public RealtimeProtocolException(string message, Exception innerException = null) : base(message, innerException) { }
    }

    /// <summary>Thrown when push recovery fails or returns an inconsistent sequence range.</summary>
    public sealed class PushRecoveryException : Exception
    {
        /// <summary>Initializes a new <see cref="PushRecoveryException"/> with an error message and optional inner exception.</summary>
        public PushRecoveryException(string message, Exception innerException = null) : base(message, innerException) { }
    }

    /// <summary>Thrown when the application push handler fails while applying a sequenced push.</summary>
    public sealed class PushApplicationException : Exception
    {
        /// <summary>Gets the sequence number of the push whose handler failed.</summary>
        public long Sequence { get; }
        /// <summary>Initializes a new <see cref="PushApplicationException"/> for the failed push sequence and cause.</summary>
        public PushApplicationException(long sequence, Exception innerException)
            : base("The push handler failed at sequence " + sequence + ". The cursor was not committed.", innerException)
        { Sequence = sequence; }
    }

    /// <summary>Thrown when a realtime connection is absent, closed, fails during send, or exhausts reconnect attempts.</summary>
    public sealed class RealtimeDisconnectedException : IOException
    {
        /// <summary>Initializes a new <see cref="RealtimeDisconnectedException"/> with an error message and optional inner exception.</summary>
        public RealtimeDisconnectedException(string message, Exception innerException = null) : base(message, innerException) { }
    }

    /// <summary>Configuration limits, timeouts, and backoff settings for <see cref="RealtimeClient"/>.</summary>
    public sealed class RealtimeOptions
    {
        /// <summary>Gets the maximum allowed wire size of an incoming or outgoing message in bytes.</summary>
        public int MaxMessageBytes { get; }
        /// <summary>Gets the maximum number of consecutive reconnect attempts before failing the session.</summary>
        public int MaxReconnectAttempts { get; }
        /// <summary>Gets the base delay before the first reconnect attempt.</summary>
        public TimeSpan InitialReconnectDelay { get; }
        /// <summary>Gets the upper bound for exponential reconnect backoff delays.</summary>
        public TimeSpan MaxReconnectDelay { get; }
        /// <summary>Gets the timeout applied to each WebSocket connect attempt.</summary>
        public TimeSpan ConnectTimeout { get; }
        /// <summary>Gets the interval between outbound application Ping messages.</summary>
        public TimeSpan HeartbeatInterval { get; }
        /// <summary>Gets the maximum time to wait for a matching Pong response before timing out.</summary>
        public TimeSpan HeartbeatTimeout { get; }
        /// <summary>Gets the timeout applied when closing the WebSocket during connection teardown.</summary>
        public TimeSpan CloseTimeout { get; }
        /// <summary>Gets the maximum number of received pushes buffered while awaiting application processing.</summary>
        public int MaxPendingPushes { get; }

        /// <summary>Validates and initializes a new <see cref="RealtimeOptions"/> instance.</summary>
        public RealtimeOptions(int maxMessageBytes = 1024 * 1024, int maxReconnectAttempts = 3,
            TimeSpan? initialReconnectDelay = null, TimeSpan? maxReconnectDelay = null,
            TimeSpan? connectTimeout = null, TimeSpan? heartbeatInterval = null,
            TimeSpan? heartbeatTimeout = null, TimeSpan? closeTimeout = null, int maxPendingPushes = 256)
        {
            if (maxMessageBytes <= 0) throw new ArgumentOutOfRangeException(nameof(maxMessageBytes));
            if (maxReconnectAttempts < 0) throw new ArgumentOutOfRangeException(nameof(maxReconnectAttempts));
            if (maxPendingPushes <= 0) throw new ArgumentOutOfRangeException(nameof(maxPendingPushes));
            MaxMessageBytes = maxMessageBytes;
            MaxReconnectAttempts = maxReconnectAttempts;
            MaxPendingPushes = maxPendingPushes;
            InitialReconnectDelay = Validate(initialReconnectDelay ?? TimeSpan.FromMilliseconds(250), nameof(initialReconnectDelay), true);
            MaxReconnectDelay = Validate(maxReconnectDelay ?? TimeSpan.FromSeconds(10), nameof(maxReconnectDelay), true);
            if (MaxReconnectDelay < InitialReconnectDelay) throw new ArgumentOutOfRangeException(nameof(maxReconnectDelay));
            ConnectTimeout = Validate(connectTimeout ?? TimeSpan.FromSeconds(15), nameof(connectTimeout));
            HeartbeatInterval = Validate(heartbeatInterval ?? TimeSpan.FromSeconds(15), nameof(heartbeatInterval));
            HeartbeatTimeout = Validate(heartbeatTimeout ?? TimeSpan.FromSeconds(10), nameof(heartbeatTimeout));
            CloseTimeout = Validate(closeTimeout ?? TimeSpan.FromSeconds(1), nameof(closeTimeout));
        }

        /// <summary>Computes the capped exponential backoff delay for the specified one-based retry attempt.</summary>
        public TimeSpan GetReconnectDelay(int retryNumber)
        {
            if (retryNumber <= 0) throw new ArgumentOutOfRangeException(nameof(retryNumber));
            double multiplier = Math.Pow(2, Math.Min(retryNumber - 1, 31));
            return TimeSpan.FromTicks((long)Math.Min(MaxReconnectDelay.Ticks, InitialReconnectDelay.Ticks * multiplier));
        }

        private static TimeSpan Validate(TimeSpan value, string name, bool allowZero = false)
        {
            if (value < TimeSpan.Zero || (!allowZero && value == TimeSpan.Zero) || value.TotalMilliseconds > int.MaxValue)
                throw new ArgumentOutOfRangeException(name);
            return value;
        }
    }
}
