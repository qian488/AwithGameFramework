using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AwithGameFrame.Server.Cluster.Topology
{
    /// <summary>Functional role of a node within a game server cluster.</summary>
    public enum ClusterNodeRole
    {
        /// <summary>Client-facing edge gateway handling authentication, rate limiting, and routing.</summary>
        Gateway = 0,

        /// <summary>Stateless/locked player logic service coordinating state mutations and matchmaking.</summary>
        Logic = 1,

        /// <summary>Online session directory and targeted push routing service.</summary>
        Presence = 2,

        /// <summary>Authoritative real-time battle/room worker hosting sharded GameHost rooms.</summary>
        Battle = 3
    }

    /// <summary>Immutable descriptor representing a registered cluster node and its current load.</summary>
    public sealed class ClusterNodeDescriptor
    {
        /// <summary>Initializes a new cluster node descriptor.</summary>
        public ClusterNodeDescriptor(
            string nodeId,
            ClusterNodeRole role,
            string endpoint,
            int capacity,
            int currentLoad,
            DateTimeOffset registeredUtc,
            DateTimeOffset lastHeartbeatUtc,
            IReadOnlyDictionary<string, string> metadata = null)
        {
            if (string.IsNullOrWhiteSpace(nodeId))
            {
                throw new ArgumentException("Node ID is required.", nameof(nodeId));
            }

            if (string.IsNullOrWhiteSpace(endpoint))
            {
                throw new ArgumentException("Node endpoint is required.", nameof(endpoint));
            }

            if (capacity < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(capacity), "Node capacity must be at least 1.");
            }

            if (currentLoad < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(currentLoad), "Current load cannot be negative.");
            }

            NodeId = nodeId;
            Role = role;
            Endpoint = endpoint;
            Capacity = capacity;
            CurrentLoad = currentLoad;
            RegisteredUtc = registeredUtc.ToUniversalTime();
            LastHeartbeatUtc = lastHeartbeatUtc.ToUniversalTime();
            Metadata = metadata == null
                ? new Dictionary<string, string>(StringComparer.Ordinal)
                : new Dictionary<string, string>(metadata, StringComparer.Ordinal);
        }

        /// <summary>Gets the unique cluster node identifier.</summary>
        public string NodeId { get; }

        /// <summary>Gets the node's cluster role.</summary>
        public ClusterNodeRole Role { get; }

        /// <summary>Gets the routable network endpoint (URI or host:port).</summary>
        public string Endpoint { get; }

        /// <summary>Gets the configured maximum capacity units (for example, max rooms or connections).</summary>
        public int Capacity { get; }

        /// <summary>Gets the last reported active load on this node.</summary>
        public int CurrentLoad { get; }

        /// <summary>Gets the UTC timestamp when the node first registered.</summary>
        public DateTimeOffset RegisteredUtc { get; }

        /// <summary>Gets the UTC timestamp of the latest successful heartbeat.</summary>
        public DateTimeOffset LastHeartbeatUtc { get; }

        /// <summary>Gets optional key-value metadata tags for zone/version affinity.</summary>
        public IReadOnlyDictionary<string, string> Metadata { get; }

        /// <summary>Gets the normalized load ratio (<c>CurrentLoad / Capacity</c>).</summary>
        public double LoadRatio => (double)CurrentLoad / Capacity;

        /// <summary>Returns a copy of this descriptor with an updated load and heartbeat timestamp.</summary>
        public ClusterNodeDescriptor WithHeartbeat(int currentLoad, DateTimeOffset utcNow)
        {
            return new ClusterNodeDescriptor(
                NodeId,
                Role,
                Endpoint,
                Capacity,
                currentLoad,
                RegisteredUtc,
                utcNow,
                Metadata);
        }
    }

    /// <summary>Cluster membership and health-based node discovery contract (Redis/Consul/K8s replaceable).</summary>
    public interface IClusterRegistry
    {
        /// <summary>Registers or replaces a node descriptor.</summary>
        Task RegisterAsync(ClusterNodeDescriptor descriptor, CancellationToken cancellationToken = default);

        /// <summary>Updates a registered node's heartbeat timestamp and active load.</summary>
        Task<bool> HeartbeatAsync(string nodeId, int currentLoad, DateTimeOffset utcNow, CancellationToken cancellationToken = default);

        /// <summary>Removes a node from the registry.</summary>
        Task<bool> UnregisterAsync(string nodeId, CancellationToken cancellationToken = default);

        /// <summary>Lists all healthy (non-expired) nodes serving <paramref name="role"/>.</summary>
        Task<IReadOnlyList<ClusterNodeDescriptor>> GetHealthyNodesAsync(ClusterNodeRole role, DateTimeOffset utcNow, CancellationToken cancellationToken = default);

        /// <summary>Selects the least-loaded healthy node with available capacity for <paramref name="role"/>, or <c>null</c> if none exist.</summary>
        Task<ClusterNodeDescriptor> SelectLeastLoadedAsync(ClusterNodeRole role, DateTimeOffset utcNow, CancellationToken cancellationToken = default);
    }

    /// <summary>Thread-safe in-memory <see cref="IClusterRegistry"/> for local multi-node testing and single-host development.</summary>
    public sealed class InMemoryClusterRegistry : IClusterRegistry
    {
        private readonly object sync = new object();
        private readonly Dictionary<string, ClusterNodeDescriptor> nodes = new Dictionary<string, ClusterNodeDescriptor>(StringComparer.Ordinal);
        private readonly TimeSpan leaseDuration;

        /// <summary>Initializes an in-memory registry with the specified heartbeat lease duration.</summary>
        public InMemoryClusterRegistry(TimeSpan? leaseDuration = null)
        {
            TimeSpan resolved = leaseDuration ?? TimeSpan.FromSeconds(15);
            if (resolved <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(leaseDuration), "Lease duration must be positive.");
            }

            this.leaseDuration = resolved;
        }

        /// <inheritdoc />
        public Task RegisterAsync(ClusterNodeDescriptor descriptor, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(descriptor);

            cancellationToken.ThrowIfCancellationRequested();
            lock (sync)
            {
                nodes[descriptor.NodeId] = descriptor;
            }

            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public Task<bool> HeartbeatAsync(string nodeId, int currentLoad, DateTimeOffset utcNow, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(nodeId))
            {
                throw new ArgumentException("Node ID is required.", nameof(nodeId));
            }

            cancellationToken.ThrowIfCancellationRequested();
            lock (sync)
            {
                if (!nodes.TryGetValue(nodeId, out ClusterNodeDescriptor existing))
                {
                    return Task.FromResult(false);
                }

                nodes[nodeId] = existing.WithHeartbeat(currentLoad, utcNow);
                return Task.FromResult(true);
            }
        }

        /// <inheritdoc />
        public Task<bool> UnregisterAsync(string nodeId, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(nodeId))
            {
                return Task.FromResult(false);
            }

            cancellationToken.ThrowIfCancellationRequested();
            lock (sync)
            {
                return Task.FromResult(nodes.Remove(nodeId));
            }
        }

        /// <inheritdoc />
        public Task<IReadOnlyList<ClusterNodeDescriptor>> GetHealthyNodesAsync(ClusterNodeRole role, DateTimeOffset utcNow, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            DateTimeOffset now = utcNow.ToUniversalTime();
            lock (sync)
            {
                PruneExpiredLocked(now);
                var result = nodes.Values
                    .Where(node => node.Role == role)
                    .OrderBy(node => node.LoadRatio)
                    .ThenBy(node => node.NodeId, StringComparer.Ordinal)
                    .ToList();
                return Task.FromResult<IReadOnlyList<ClusterNodeDescriptor>>(result);
            }
        }

        /// <inheritdoc />
        public Task<ClusterNodeDescriptor> SelectLeastLoadedAsync(ClusterNodeRole role, DateTimeOffset utcNow, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            DateTimeOffset now = utcNow.ToUniversalTime();
            lock (sync)
            {
                PruneExpiredLocked(now);
                ClusterNodeDescriptor best = nodes.Values
                    .Where(node => node.Role == role && node.CurrentLoad < node.Capacity)
                    .OrderBy(node => node.LoadRatio)
                    .ThenBy(node => node.CurrentLoad)
                    .ThenBy(node => node.NodeId, StringComparer.Ordinal)
                    .FirstOrDefault();
                return Task.FromResult(best);
            }
        }

        private void PruneExpiredLocked(DateTimeOffset nowUtc)
        {
            List<string> expired = null;
            foreach (KeyValuePair<string, ClusterNodeDescriptor> pair in nodes)
            {
                if ((nowUtc - pair.Value.LastHeartbeatUtc) >= leaseDuration)
                {
                    expired ??= new List<string>();
                    expired.Add(pair.Key);
                }
            }

            if (expired == null)
            {
                return;
            }

            for (int i = 0; i < expired.Count; i++)
            {
                nodes.Remove(expired[i]);
            }
        }
    }
}
