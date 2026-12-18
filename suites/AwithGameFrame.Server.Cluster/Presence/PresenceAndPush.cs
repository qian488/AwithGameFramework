using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AwithGameFrame.Server.Cluster.Presence
{
    /// <summary>Online routing entry mapping a player to their active gateway connection and room.</summary>
    public sealed class PlayerSessionRoute
    {
        /// <summary>Initializes a player session route entry.</summary>
        public PlayerSessionRoute(
            string playerId,
            string gatewayNodeId,
            string connectionId,
            DateTimeOffset updatedUtc,
            string activeRoomId = null)
        {
            if (string.IsNullOrWhiteSpace(playerId))
            {
                throw new ArgumentException("Player ID is required.", nameof(playerId));
            }

            if (string.IsNullOrWhiteSpace(gatewayNodeId))
            {
                throw new ArgumentException("Gateway node ID is required.", nameof(gatewayNodeId));
            }

            if (string.IsNullOrWhiteSpace(connectionId))
            {
                throw new ArgumentException("Connection ID is required.", nameof(connectionId));
            }

            PlayerId = playerId;
            GatewayNodeId = gatewayNodeId;
            ConnectionId = connectionId;
            UpdatedUtc = updatedUtc.ToUniversalTime();
            ActiveRoomId = activeRoomId;
        }

        /// <summary>Gets the player identifier.</summary>
        public string PlayerId { get; }

        /// <summary>Gets the gateway node currently terminating the player's connection.</summary>
        public string GatewayNodeId { get; }

        /// <summary>Gets the connection identifier on <see cref="GatewayNodeId"/>.</summary>
        public string ConnectionId { get; }

        /// <summary>Gets the active battle room identifier if the player is currently in a match.</summary>
        public string ActiveRoomId { get; }

        /// <summary>Gets the UTC timestamp when this route was last updated.</summary>
        public DateTimeOffset UpdatedUtc { get; }

        /// <summary>Returns a copy of this route with an updated active room ID.</summary>
        public PlayerSessionRoute WithActiveRoom(string roomId, DateTimeOffset utcNow)
        {
            return new PlayerSessionRoute(PlayerId, GatewayNodeId, ConnectionId, utcNow, roomId);
        }
    }

    /// <summary>Directory tracking where online players are connected across gateway nodes.</summary>
    public interface IPresenceDirectory
    {
        /// <summary>Registers or replaces a player's active gateway session route.</summary>
        Task BindAsync(PlayerSessionRoute route, CancellationToken cancellationToken = default);

        /// <summary>Updates the player's active room association if online.</summary>
        Task<bool> SetActiveRoomAsync(string playerId, string roomId, DateTimeOffset utcNow, CancellationToken cancellationToken = default);

        /// <summary>
        /// Unbinds <paramref name="playerId"/> only when the currently bound connection matches <paramref name="connectionId"/>,
        /// preventing delayed disconnects from wiping out a newer reconnect session.
        /// </summary>
        Task<bool> UnbindAsync(string playerId, string connectionId, CancellationToken cancellationToken = default);

        /// <summary>Finds the current online route for <paramref name="playerId"/>, or <c>null</c> if offline.</summary>
        Task<PlayerSessionRoute> FindAsync(string playerId, CancellationToken cancellationToken = default);
    }

    /// <summary>Thread-safe in-memory <see cref="IPresenceDirectory"/> reference implementation.</summary>
    public sealed class InMemoryPresenceDirectory : IPresenceDirectory
    {
        private readonly object sync = new object();
        private readonly Dictionary<string, PlayerSessionRoute> routes = new Dictionary<string, PlayerSessionRoute>(StringComparer.Ordinal);

        /// <inheritdoc />
        public Task BindAsync(PlayerSessionRoute route, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(route);

            cancellationToken.ThrowIfCancellationRequested();
            lock (sync)
            {
                routes[route.PlayerId] = route;
            }

            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public Task<bool> SetActiveRoomAsync(string playerId, string roomId, DateTimeOffset utcNow, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(playerId))
            {
                return Task.FromResult(false);
            }

            cancellationToken.ThrowIfCancellationRequested();
            lock (sync)
            {
                if (!routes.TryGetValue(playerId, out PlayerSessionRoute existing))
                {
                    return Task.FromResult(false);
                }

                routes[playerId] = existing.WithActiveRoom(roomId, utcNow);
                return Task.FromResult(true);
            }
        }

        /// <inheritdoc />
        public Task<bool> UnbindAsync(string playerId, string connectionId, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(playerId) || string.IsNullOrWhiteSpace(connectionId))
            {
                return Task.FromResult(false);
            }

            cancellationToken.ThrowIfCancellationRequested();
            lock (sync)
            {
                if (!routes.TryGetValue(playerId, out PlayerSessionRoute existing) ||
                    !string.Equals(existing.ConnectionId, connectionId, StringComparison.Ordinal))
                {
                    return Task.FromResult(false);
                }

                return Task.FromResult(routes.Remove(playerId));
            }
        }

        /// <inheritdoc />
        public Task<PlayerSessionRoute> FindAsync(string playerId, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(playerId))
            {
                return Task.FromResult<PlayerSessionRoute>(null);
            }

            cancellationToken.ThrowIfCancellationRequested();
            lock (sync)
            {
                routes.TryGetValue(playerId, out PlayerSessionRoute route);
                return Task.FromResult(route);
            }
        }
    }

    /// <summary>Ordered push message addressed to a single player.</summary>
    public sealed class TargetedPushEnvelope
    {
        /// <summary>Initializes a push envelope.</summary>
        public TargetedPushEnvelope(long sequenceId, string playerId, string topic, string payload, DateTimeOffset createdUtc)
        {
            if (sequenceId < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(sequenceId), "Sequence ID must be positive.");
            }

            if (string.IsNullOrWhiteSpace(playerId))
            {
                throw new ArgumentException("Player ID is required.", nameof(playerId));
            }

            if (string.IsNullOrWhiteSpace(topic))
            {
                throw new ArgumentException("Push topic is required.", nameof(topic));
            }

            SequenceId = sequenceId;
            PlayerId = playerId;
            Topic = topic;
            Payload = payload ?? string.Empty;
            CreatedUtc = createdUtc.ToUniversalTime();
        }

        /// <summary>Gets the per-player strictly increasing push sequence number.</summary>
        public long SequenceId { get; }

        /// <summary>Gets the recipient player identifier.</summary>
        public string PlayerId { get; }

        /// <summary>Gets the logical push topic (for example, <c>match.ready</c>).</summary>
        public string Topic { get; }

        /// <summary>Gets the serialized push payload.</summary>
        public string Payload { get; }

        /// <summary>Gets the UTC creation timestamp of this push.</summary>
        public DateTimeOffset CreatedUtc { get; }
    }

    /// <summary>Gateway push transport delivering a <see cref="TargetedPushEnvelope"/> to a player's gateway route.</summary>
    public interface IPushTransport
    {
        /// <summary>Delivers <paramref name="envelope"/> to the gateway specified by <paramref name="route"/>.</summary>
        Task<bool> DeliverAsync(PlayerSessionRoute route, TargetedPushEnvelope envelope, CancellationToken cancellationToken = default);
    }

    /// <summary>Resolves player routes from <see cref="IPresenceDirectory"/> and dispatches monotonic targeted pushes.</summary>
    public sealed class TargetedPushDispatcher
    {
        private readonly IPresenceDirectory directory;
        private readonly IPushTransport transport;
        private readonly ConcurrentDictionary<string, long> sequences = new ConcurrentDictionary<string, long>(StringComparer.Ordinal);
        private long deliveredCount;
        private long offlineDroppedCount;

        /// <summary>Initializes a targeted push dispatcher.</summary>
        public TargetedPushDispatcher(IPresenceDirectory directory, IPushTransport transport)
        {
            this.directory = directory ?? throw new ArgumentNullException(nameof(directory));
            this.transport = transport ?? throw new ArgumentNullException(nameof(transport));
        }

        /// <summary>Gets the total number of pushes successfully delivered to online routes.</summary>
        public long DeliveredCount => Interlocked.Read(ref deliveredCount);

        /// <summary>Gets the total number of pushes dropped because the recipient was offline or unreachable.</summary>
        public long OfflineDroppedCount => Interlocked.Read(ref offlineDroppedCount);

        /// <summary>Sends a monotonic push message to <paramref name="playerId"/> if currently online.</summary>
        public async Task<bool> SendAsync(
            string playerId,
            string topic,
            string payload,
            DateTimeOffset utcNow,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(playerId))
            {
                throw new ArgumentException("Player ID is required.", nameof(playerId));
            }

            if (string.IsNullOrWhiteSpace(topic))
            {
                throw new ArgumentException("Push topic is required.", nameof(topic));
            }

            PlayerSessionRoute route = await directory.FindAsync(playerId, cancellationToken).ConfigureAwait(false);
            if (route == null)
            {
                Interlocked.Increment(ref offlineDroppedCount);
                return false;
            }

            long seq = sequences.AddOrUpdate(playerId, 1L, (_, current) => current + 1L);
            var envelope = new TargetedPushEnvelope(seq, playerId, topic, payload, utcNow);
            bool delivered = await transport.DeliverAsync(route, envelope, cancellationToken).ConfigureAwait(false);
            if (delivered)
            {
                Interlocked.Increment(ref deliveredCount);
            }
            else
            {
                Interlocked.Increment(ref offlineDroppedCount);
            }

            return delivered;
        }
    }
}
